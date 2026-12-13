using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MixDesk.Audio;

/// <summary>Runs one WASAPI capture stream on its own thread and hands 48 kHz stereo float blocks to a callback.</summary>
internal sealed class WasapiCapture : ICaptureStream
{
    public readonly SourceKind Kind;
    public readonly string Id;
    readonly Action<float[], int> onData;
    readonly Thread thread;
    volatile bool stop;
    volatile string status = "…";
    volatile bool running;
    public string Status { get => status; private set => status = value; }
    public bool Running { get => running; private set => running = value; }
    /// <summary>Engine period of this stream in ms (how often packets arrive).</summary>
    public double PeriodMs { get; private set; } = 10;

    public WasapiCapture(SourceKind kind, string id, Action<float[], int> onData)
    {
        Kind = kind; Id = id; this.onData = onData;
        thread = new Thread(Loop) { IsBackground = true, Name = "MixDesk capture " + kind, Priority = ThreadPriority.Highest };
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
                catch (Exception ex) { Status = "Fehler: " + ShortError(ex); }
                Running = false;
                for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(100);
            }
        }
        finally { Mmcss.Leave(mm); }
    }

    internal static string ShortError(Exception ex) => ex is COMException c ? $"0x{c.HResult:X8}" : ex.Message;

    void RunOnce()
    {
        AudioClient client;
        bool loopback;
        Process? watched = null;
        using var enumerator = new MMDeviceEnumerator();
        switch (Kind)
        {
            case SourceKind.Capture:
            case SourceKind.Loopback:
                {
                    var flow = Kind == SourceKind.Capture ? DataFlow.Capture : DataFlow.Render;
                    var dev = Devices.Resolve(enumerator, flow, Id);
                    if (dev == null) { Status = "Gerät fehlt"; return; }
                    client = dev.AudioClient;
                    loopback = Kind == SourceKind.Loopback;
                    break;
                }
            case SourceKind.App:
                {
                    int pid = AppSessions.FindPid(Id);
                    if (pid <= 0) { Status = "wartet auf " + Id; return; }
                    try { watched = Process.GetProcessById(pid); } catch { }
                    client = ProcessLoopback.Activate(pid, excludeTree: false);
                    loopback = true;
                    break;
                }
            case SourceKind.AllAppsExceptSelf:
                client = ProcessLoopback.Activate(Environment.ProcessId, excludeTree: true);
                loopback = true;
                break;
            default: return;
        }

        using var evt = new AutoResetEvent(false);
        try
        {
            var flags = AudioClientStreamFlags.EventCallback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality;
            if (loopback) flags |= AudioClientStreamFlags.Loopback;
            var fmt = WaveFormat.CreateIeeeFloatWaveFormat(MixEngine.SampleRate, 2);
            bool pcm16 = false;
            int devCh = 2; // channels in the capture buffer
            WaveFormat? llFmt = null; int llPeriod = 0;
            bool ll = Kind == SourceKind.Capture && LowLatency.TryInit(client, out llFmt, out llPeriod);
            if (ll) { devCh = llFmt!.Channels; PeriodMs = llPeriod * 1000.0 / MixEngine.SampleRate; }
            else try
            {
                client.Initialize(AudioClientShareMode.Shared, flags, 200000, 0, fmt, Guid.Empty);
                // process-loopback clients don't implement GetDevicePeriod (E_NOTIMPL)
                try { PeriodMs = client.DefaultDevicePeriod / 10000.0; } catch { PeriodMs = 10; }
            }
            catch (COMException) when (Kind is SourceKind.App or SourceKind.AllAppsExceptSelf)
            {
                // some builds only accept PCM for process loopback
                client.Dispose();
                client = Kind == SourceKind.App ? ProcessLoopback.Activate(AppSessions.FindPid(Id), false) : ProcessLoopback.Activate(Environment.ProcessId, true);
                fmt = new WaveFormat(MixEngine.SampleRate, 16, 2); pcm16 = true;
                client.Initialize(AudioClientShareMode.Shared, flags, 200000, 0, fmt, Guid.Empty);
                PeriodMs = 10;
            }
            if (Kind is SourceKind.App or SourceKind.AllAppsExceptSelf or SourceKind.Loopback) PeriodMs = Math.Max(PeriodMs, 10);
            client.SetEventHandle(evt.SafeWaitHandle.DangerousGetHandle());
            var cap = client.AudioCaptureClient;
            var buf = new float[MixEngine.SampleRate]; // 0.5 s stereo
            client.Start();
            Running = true;
            Status = ll ? $"OK · Low-Latency {PeriodMs:0.0} ms" : "OK";
            long lastCheck = Environment.TickCount64;
            try
            {
                while (!stop)
                {
                    evt.WaitOne(10);
                    int packet;
                    while (!stop && (packet = cap.GetNextPacketSize()) > 0)
                    {
                        IntPtr p = cap.GetBuffer(out int frames, out var bf);
                        int n = Math.Min(frames, buf.Length / 2);
                        if ((bf & AudioClientBufferFlags.Silent) != 0) Array.Clear(buf, 0, n * 2);
                        else if (devCh != 2) unsafe
                        {
                            // device format (low-latency path): mono -> both sides, multichannel -> first two
                            float* s = (float*)p;
                            for (int i = 0; i < n; i++)
                            {
                                float l = s[i * devCh];
                                buf[i * 2] = l;
                                buf[i * 2 + 1] = devCh > 1 ? s[i * devCh + 1] : l;
                            }
                        }
                        else if (!pcm16) Marshal.Copy(p, buf, 0, n * 2);
                        else unsafe
                        {
                            short* s = (short*)p;
                            for (int i = 0; i < n * 2; i++) buf[i] = s[i] / 32768f;
                        }
                        cap.ReleaseBuffer(frames);
                        if (n > 0) onData(buf, n);
                    }
                    if (watched != null && Environment.TickCount64 - lastCheck > 1500)
                    {
                        lastCheck = Environment.TickCount64;
                        try { if (watched.HasExited) { Status = "App beendet"; break; } } catch { }
                    }
                }
            }
            finally
            {
                try { client.Stop(); } catch { }
                Running = false;
            }
        }
        finally { client.Dispose(); }
    }

    public void Dispose()
    {
        stop = true;
        thread.Join(1500);
    }
}
