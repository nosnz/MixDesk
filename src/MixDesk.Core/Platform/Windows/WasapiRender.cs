using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MixDesk.Audio;

/// <summary>Plays one bus on a WASAPI render device (event driven, low-latency engine period where available).</summary>
internal sealed class WasapiRender : IDisposable
{
    readonly OutputBus bus;
    readonly string deviceId;
    readonly Thread thread;
    volatile bool stop;

    public WasapiRender(OutputBus bus, string deviceId)
    {
        this.bus = bus; this.deviceId = deviceId;
        thread = new Thread(Loop) { IsBackground = true, Name = "MixDesk bus " + bus.Label, Priority = ThreadPriority.Highest };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    void Loop()
    {
        var mm = Mmcss.Enter();
        try
        {
            while (!stop)
            {
                try { RunOnce(); }
                catch (Exception ex) { bus.Status = "Fehler: " + WasapiCapture.ShortError(ex); }
                bus.Running = false;
                for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(100);
            }
        }
        finally { Mmcss.Leave(mm); }
    }

    void RunOnce()
    {
        using var e = new MMDeviceEnumerator();
        using var dev = Devices.Resolve(e, DataFlow.Render, deviceId);
        if (dev == null) { bus.Status = "Gerät fehlt"; return; }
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
        bus.LatencyMs = (int)Math.Round(target * 1000.0 / MixEngine.SampleRate + client.StreamLatency / 10000.0);

        bus.ResetRings();
        int pre = Math.Min(period, bufFrames);
        render.GetBuffer(pre);
        render.ReleaseBuffer(pre, AudioClientBufferFlags.Silent);
        client.Start();
        bus.Running = true;
        bus.Status = ll ? $"OK · Low-Latency {period * 1000.0 / MixEngine.SampleRate:0.0} ms" : "OK";
        try
        {
            while (!stop)
            {
                if (!evt.WaitOne(200)) continue;
                int padding = client.CurrentPadding;
                bus.LastPadding = padding;
                int avail = Math.Min(bufFrames - padding, target - padding);
                if (avail <= 0) continue;
                bus.Render(mix, avail);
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
            bus.Running = false;
        }
    }

    public void Dispose()
    {
        stop = true;
        thread.Join(1500);
    }
}
