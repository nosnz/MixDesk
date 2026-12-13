using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MixDesk.Audio;

/// <summary>Records a source (microphone, a sink's monitor) or one app's stream (monitor of its sink input).</summary>
internal sealed unsafe class PulseCapture : PulseStream, ICaptureStream
{
    readonly LinuxBackend backend;
    readonly SourceKind kind;
    readonly string id;
    readonly Action<float[], int> onData;
    float[] buf = new float[8192];
    volatile string status = "…";
    volatile bool running;
    int appStream = -1;
    long nextCheck;

    public string Status => status;
    public bool Running => running;
    public double PeriodMs { get; private set; } = 10;

    public PulseCapture(LinuxBackend backend, SourceKind kind, string id, Action<float[], int> onData) : base("capture " + kind)
    {
        this.backend = backend; this.kind = kind; this.id = id; this.onData = onData;
        Start();
    }

    protected override string StreamName => kind == SourceKind.App ? "MixDesk ← " + id : "MixDesk Eingang";
    protected override int RetryMs => kind == SourceKind.App ? 700 : 2000;
    protected override void SetStatus(string s, bool r) { status = s; running = r; }

    protected override bool Connect(PulseConnection conn, IntPtr s)
    {
        string? dev;
        switch (kind)
        {
            case SourceKind.Capture:
                dev = id == AudioBackend.DefaultId ? null : id;
                PeriodMs = 5;
                break;
            case SourceKind.Loopback:
                dev = id == AudioBackend.DefaultId ? "@DEFAULT_MONITOR@" : id + ".monitor";
                PeriodMs = 10;
                break;
            case SourceKind.AllAppsExceptSelf:
                backend.EnsureVirtualDevices();
                dev = LinuxBackend.PcSink + ".monitor";
                PeriodMs = 10;
                break;
            case SourceKind.App:
                {
                    var app = backend.FindAppStream(id);
                    if (app == null) { SetStatus("wartet auf " + id, false); return false; }
                    appStream = app.Value.Index;
                    // a sink input is monitored through the monitor source of the sink it plays to
                    dev = app.Value.MonitorSource;
                    if (Pa.pa_stream_set_monitor_stream(s, (uint)appStream) < 0) throw new InvalidOperationException(Pa.Error(conn.Context));
                    PeriodMs = 10;
                    nextCheck = Environment.TickCount64 + 2000;
                    break;
                }
            default: return false;
        }
        uint frag = (uint)(PeriodMs * MixEngine.SampleRate / 1000) * 8;
        var attr = new Pa.BufferAttr { MaxLength = Pa.Unset, TLength = Pa.Unset, Prebuf = Pa.Unset, MinReq = Pa.Unset, FragSize = frag };
        Pa.pa_stream_set_read_callback(s, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, nuint, IntPtr, void>)&OnRead, UserData);
        int flags = Pa.FlagAdjustLatency | (kind == SourceKind.App ? Pa.FlagDontMove : 0);
        if (Pa.pa_stream_connect_record(s, dev, ref attr, flags) < 0) throw new InvalidOperationException(Pa.Error(conn.Context));
        return true;
    }

    protected override void OnRunning(IntPtr s)
    {
        var a = Pa.pa_stream_get_buffer_attr(s);
        if (a != null && a->FragSize > 0 && a->FragSize != Pa.Unset) PeriodMs = Math.Max(1, a->FragSize / 8.0 * 1000 / MixEngine.SampleRate);
        SetStatus("OK", true);
    }

    protected override bool StillValid()
    {
        if (kind != SourceKind.App || Environment.TickCount64 < nextCheck) return true;
        nextCheck = Environment.TickCount64 + 2000;
        // the app closed this stream or opened a newer one (next song, call joined): follow it
        var app = backend.FindAppStream(id);
        return app != null && app.Value.Index == appStream;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static void OnRead(IntPtr s, nuint nbytes, IntPtr userdata)
    {
        var self = From<PulseCapture>(userdata);
        if (self == null || self.stop) return;
        try { self.Read(s); } catch { }
    }

    void Read(IntPtr s)
    {
        while (true)
        {
            void* data; nuint n;
            if (Pa.pa_stream_peek(s, &data, &n) < 0 || n == 0) return;
            int frames = (int)(n / 8);
            if (buf.Length < frames * 2) buf = new float[frames * 2];
            if (data == null) Array.Clear(buf, 0, frames * 2); // hole in the stream: silence keeps the timing
            else fixed (float* d = buf) Buffer.MemoryCopy(data, d, buf.Length * 4L, frames * 8L);
            Pa.pa_stream_drop(s);
            if (frames > 0) onData(buf, frames);
        }
    }
}

/// <summary>Plays one bus on a sink. The server asks for audio through the write callback.</summary>
internal sealed unsafe class PulseRender : PulseStream
{
    readonly OutputBus bus;
    readonly string deviceId;
    float[] mix = new float[8192];
    int targetFrames;

    public PulseRender(OutputBus bus, string deviceId) : base("bus " + bus.Label)
    {
        this.bus = bus; this.deviceId = deviceId;
        Start();
    }

    protected override string StreamName => "MixDesk " + bus.Label;
    protected override void SetStatus(string s, bool r) { bus.Status = s; bus.Running = r; }

    protected override bool Connect(PulseConnection conn, IntPtr s)
    {
        string? dev = deviceId == AudioBackend.DefaultId ? LinuxBackend.RealDefaultSink() : deviceId;
        // one 5 ms period plus the safety margin from the settings
        targetFrames = MixEngine.SampleRate / 200 + Math.Max(MixEngine.PrefillFrames, MixEngine.SampleRate / 500);
        var attr = new Pa.BufferAttr { MaxLength = Pa.Unset, TLength = (uint)targetFrames * 8, Prebuf = Pa.Unset, MinReq = Pa.Unset, FragSize = Pa.Unset };
        Pa.pa_stream_set_write_callback(s, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, nuint, IntPtr, void>)&OnWrite, UserData);
        bus.ResetRings();
        int flags = Pa.FlagAdjustLatency | Pa.FlagInterpolateTiming | Pa.FlagAutoTimingUpdate | Pa.FlagDontMove;
        if (Pa.pa_stream_connect_playback(s, dev, ref attr, flags, IntPtr.Zero, IntPtr.Zero) < 0) throw new InvalidOperationException(Pa.Error(conn.Context));
        return true;
    }

    protected override void OnRunning(IntPtr s)
    {
        var a = Pa.pa_stream_get_buffer_attr(s);
        int frames = a != null && a->TLength != Pa.Unset ? (int)(a->TLength / 8) : targetFrames;
        bus.LatencyMs = (int)Math.Round(frames * 1000.0 / MixEngine.SampleRate);
        SetStatus("OK", true);
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static void OnWrite(IntPtr s, nuint nbytes, IntPtr userdata)
    {
        var self = From<PulseRender>(userdata);
        if (self == null || self.stop) return;
        try { self.Write(s, (int)(nbytes / 8)); } catch { }
    }

    void Write(IntPtr s, int frames)
    {
        if (frames <= 0) return;
        if (mix.Length < frames * 2) mix = new float[frames * 2];
        bus.Render(mix, frames);
        fixed (float* p = mix) Pa.pa_stream_write(s, p, (nuint)(frames * 8), IntPtr.Zero, 0, 0);
    }
}
