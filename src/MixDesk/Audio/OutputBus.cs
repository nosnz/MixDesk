using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MixDesk.Audio;

/// <summary>A mix bus rendered to one playback device. Inputs push into per-input jitter rings.</summary>
public sealed class OutputBus : IDisposable
{
    public readonly int Index;
    public readonly string Label;
    public volatile float FaderDb;
    public volatile bool Mute;
    public volatile bool LimiterOn = true;
    public float PeakL, PeakR;
    public volatile string Status = "aus";
    public volatile bool Running;
    public volatile int LatencyMs;

    readonly Dictionary<object, StereoRing> rings = new();
    StereoRing[] ringArr = Array.Empty<StereoRing>();
    readonly object ringLock = new();
    readonly Limiter limiter = new();
    string deviceId = "";
    Thread? thread;
    volatile bool stop;
    float lastGain;

    public OutputBus(int index, string label) { Index = index; Label = label; }

    public string DeviceId => deviceId;
    public volatile int LastPadding;
    /// <summary>Current fill of every input ring, in frames (diagnostics).</summary>
    public int[] RingLevels() { var a = ringArr; var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i].Count; return r; }

    public void SetDevice(string id)
    {
        if (id == deviceId && thread != null) return;
        StopThread();
        deviceId = id ?? "";
        if (string.IsNullOrEmpty(deviceId)) { Status = "aus"; return; }
        stop = false;
        thread = new Thread(Loop) { IsBackground = true, Name = "MixDesk bus " + Label, Priority = ThreadPriority.Highest };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public bool Active => !string.IsNullOrEmpty(deviceId) && Running;

    public void Write(object source, float[] buf, int frames, float g0, float g1, int prefill)
    {
        if (!Running) return;
        StereoRing? r;
        lock (ringLock)
        {
            if (!rings.TryGetValue(source, out r))
            {
                r = new StereoRing(MixEngine.SampleRate); // 1 s capacity
                rings[source] = r;
                var a = new StereoRing[ringArr.Length + 1];
                ringArr.CopyTo(a, 0); a[^1] = r; ringArr = a;
            }
        }
        r.Write(buf, frames, g0, g1, prefill + Math.Max(960, prefill * 2), prefill);
    }

    public void RemoveSource(object source)
    {
        lock (ringLock)
        {
            if (rings.Remove(source, out var r))
            {
                var l = new List<StereoRing>(ringArr); l.Remove(r); ringArr = l.ToArray();
            }
        }
    }

    void Loop()
    {
        var mm = Mmcss.Enter();
        try
        {
            while (!stop)
            {
                try { RunOnce(); }
                catch (Exception ex) { Status = "Fehler: " + CaptureSource.ShortError(ex); }
                Running = false;
                for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(100);
            }
        }
        finally { Mmcss.Leave(mm); }
    }

    void RunOnce()
    {
        using var e = new MMDeviceEnumerator();
        using var dev = Devices.Resolve(e, DataFlow.Render, deviceId);
        if (dev == null) { Status = "Gerät fehlt"; return; }
        using var client = dev.AudioClient;
        int devCh = 2, period;
        bool ll = LowLatency.TryInit(client, out var llFmt, out int llPeriod);
        if (ll) { devCh = llFmt.Channels; period = llPeriod; }
        else
        {
            var fmt = WaveFormat.CreateIeeeFloatWaveFormat(MixEngine.SampleRate, 2);
            var flags = AudioClientStreamFlags.EventCallback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality;
            client.Initialize(AudioClientShareMode.Shared, flags, 30000, 0, fmt, Guid.Empty);
            period = (int)(client.DefaultDevicePeriod * MixEngine.SampleRate / 10_000_000);
        }
        using var evt = new AutoResetEvent(false);
        client.SetEventHandle(evt.SafeWaitHandle.DangerousGetHandle());
        var render = client.AudioRenderClient;
        int bufFrames = client.BufferSize;
        // keep only one engine period plus the safety margin queued instead of the whole device buffer
        int target = Math.Min(bufFrames, period + Math.Max(MixEngine.PrefillFrames, MixEngine.SampleRate / 500));
        var mix = new float[bufFrames * 2];
        LatencyMs = (int)Math.Round(target * 1000.0 / MixEngine.SampleRate + client.StreamLatency / 10000.0);

        foreach (var r in ringArr) r.Clear();
        int pre = Math.Min(period, bufFrames);
        render.GetBuffer(pre);
        render.ReleaseBuffer(pre, AudioClientBufferFlags.Silent);
        client.Start();
        Running = true;
        Status = ll ? $"OK · Low-Latency {period * 1000.0 / MixEngine.SampleRate:0.0} ms" : "OK";
        try
        {
            while (!stop)
            {
                if (!evt.WaitOne(200)) continue;
                int padding = client.CurrentPadding;
                LastPadding = padding;
                int avail = Math.Min(bufFrames - padding, target - padding);
                if (avail <= 0) continue;
                Array.Clear(mix, 0, avail * 2);
                var arr = ringArr;
                for (int i = 0; i < arr.Length; i++) arr[i].MixInto(mix, avail);

                float g = Mute ? 0f : Db.ToLin(FaderDb);
                float g0 = lastGain, step = (g - g0) / avail;
                float pl = 0, pr = 0;
                for (int i = 0; i < avail; i++)
                {
                    g0 += step;
                    mix[i * 2] *= g0; mix[i * 2 + 1] *= g0;
                }
                lastGain = g;
                if (LimiterOn) limiter.Process(mix, avail, MixEngine.SampleRate);
                for (int i = 0; i < avail * 2; i += 2)
                {
                    float l = Math.Clamp(mix[i], -1f, 1f), r = Math.Clamp(mix[i + 1], -1f, 1f);
                    mix[i] = l; mix[i + 1] = r;
                    if (l < 0) l = -l; if (r < 0) r = -r;
                    if (l > pl) pl = l; if (r > pr) pr = r;
                }
                if (pl > PeakL) PeakL = pl;
                if (pr > PeakR) PeakR = pr;
                IntPtr p = render.GetBuffer(avail);
                if (devCh == 2) Marshal.Copy(mix, 0, p, avail * 2);
                else unsafe
                {
                    float* d = (float*)p;
                    for (int i = 0; i < avail; i++)
                    {
                        if (devCh == 1) { d[i] = (mix[i * 2] + mix[i * 2 + 1]) * 0.5f; continue; }
                        d[i * devCh] = mix[i * 2];
                        d[i * devCh + 1] = mix[i * 2 + 1];
                        for (int c = 2; c < devCh; c++) d[i * devCh + c] = 0;
                    }
                }
                render.ReleaseBuffer(avail, AudioClientBufferFlags.None);
            }
        }
        finally
        {
            try { client.Stop(); } catch { }
            Running = false;
        }
    }

    void StopThread()
    {
        if (thread == null) return;
        stop = true;
        thread.Join(1500);
        thread = null;
        Running = false;
    }

    public void Dispose() => StopThread();
}
