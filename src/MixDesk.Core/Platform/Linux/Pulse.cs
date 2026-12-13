using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace MixDesk.Audio;

/// <summary>
/// The parts of libpulse MixDesk uses. On PipeWire systems pipewire-pulse serves the same API,
/// so this covers PulseAudio and PipeWire alike.
/// </summary>
internal static unsafe class Pa
{
    const string Lib = "libpulse.so.0";

    public const int SampleFloat32LE = 5;
    public const int ContextReady = 4, ContextFailed = 5, ContextTerminated = 6;
    public const int StreamCreating = 1, StreamReady = 2, StreamFailed = 3, StreamTerminated = 4;
    public const int FlagInterpolateTiming = 0x2, FlagAutoTimingUpdate = 0x8, FlagDontMove = 0x200, FlagAdjustLatency = 0x2000;
    public const uint Unset = uint.MaxValue;

    [StructLayout(LayoutKind.Sequential)]
    public struct SampleSpec { public int Format; public uint Rate; public byte Channels; }

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferAttr { public uint MaxLength, TLength, Prebuf, MinReq, FragSize; }

    [DllImport(Lib)] public static extern IntPtr pa_threaded_mainloop_new();
    [DllImport(Lib)] public static extern void pa_threaded_mainloop_free(IntPtr m);
    [DllImport(Lib)] public static extern int pa_threaded_mainloop_start(IntPtr m);
    [DllImport(Lib)] public static extern void pa_threaded_mainloop_stop(IntPtr m);
    [DllImport(Lib)] public static extern void pa_threaded_mainloop_lock(IntPtr m);
    [DllImport(Lib)] public static extern void pa_threaded_mainloop_unlock(IntPtr m);
    [DllImport(Lib)] public static extern void pa_threaded_mainloop_wait(IntPtr m);
    [DllImport(Lib)] public static extern void pa_threaded_mainloop_signal(IntPtr m, int waitForAccept);
    [DllImport(Lib)] public static extern IntPtr pa_threaded_mainloop_get_api(IntPtr m);

    [DllImport(Lib)] public static extern IntPtr pa_context_new(IntPtr api, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Lib)] public static extern void pa_context_unref(IntPtr c);
    [DllImport(Lib)] public static extern void pa_context_set_state_callback(IntPtr c, IntPtr cb, IntPtr userdata);
    [DllImport(Lib)] public static extern int pa_context_connect(IntPtr c, IntPtr server, int flags, IntPtr spawnApi);
    [DllImport(Lib)] public static extern void pa_context_disconnect(IntPtr c);
    [DllImport(Lib)] public static extern int pa_context_get_state(IntPtr c);
    [DllImport(Lib)] public static extern int pa_context_errno(IntPtr c);
    [DllImport(Lib)] public static extern IntPtr pa_strerror(int error);

    [DllImport(Lib)] public static extern IntPtr pa_stream_new(IntPtr c, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, ref SampleSpec ss, IntPtr map);
    [DllImport(Lib)] public static extern void pa_stream_unref(IntPtr s);
    [DllImport(Lib)] public static extern int pa_stream_get_state(IntPtr s);
    [DllImport(Lib)] public static extern int pa_stream_connect_playback(IntPtr s, [MarshalAs(UnmanagedType.LPUTF8Str)] string? dev, ref BufferAttr attr, int flags, IntPtr volume, IntPtr syncStream);
    [DllImport(Lib)] public static extern int pa_stream_connect_record(IntPtr s, [MarshalAs(UnmanagedType.LPUTF8Str)] string? dev, ref BufferAttr attr, int flags);
    [DllImport(Lib)] public static extern int pa_stream_disconnect(IntPtr s);
    [DllImport(Lib)] public static extern int pa_stream_write(IntPtr s, void* data, nuint nbytes, IntPtr freeCb, long offset, int seek);
    [DllImport(Lib)] public static extern int pa_stream_peek(IntPtr s, void** data, nuint* nbytes);
    [DllImport(Lib)] public static extern int pa_stream_drop(IntPtr s);
    [DllImport(Lib)] public static extern void pa_stream_set_write_callback(IntPtr s, IntPtr cb, IntPtr userdata);
    [DllImport(Lib)] public static extern void pa_stream_set_read_callback(IntPtr s, IntPtr cb, IntPtr userdata);
    [DllImport(Lib)] public static extern void pa_stream_set_state_callback(IntPtr s, IntPtr cb, IntPtr userdata);
    [DllImport(Lib)] public static extern int pa_stream_set_monitor_stream(IntPtr s, uint sinkInputIndex);
    [DllImport(Lib)] public static extern BufferAttr* pa_stream_get_buffer_attr(IntPtr s);

    public static string Error(IntPtr context) => Marshal.PtrToStringUTF8(pa_strerror(pa_context_errno(context))) ?? "Fehler";

    public static bool Available
    {
        get
        {
            try { return NativeLibrary.TryLoad(Lib, out var h) && h != IntPtr.Zero; }
            catch { return false; }
        }
    }
}

/// <summary>One connection to the sound server, shared by all streams; replaced when the server goes away.</summary>
internal sealed unsafe class PulseConnection
{
    static readonly object gate = new();
    static PulseConnection? shared;

    public readonly IntPtr Mainloop, Context;
    volatile bool dead;

    public static PulseConnection Get()
    {
        lock (gate)
        {
            if (shared != null && !shared.dead && shared.IsAlive()) return shared;
            shared?.Close();
            shared = new PulseConnection();
            return shared;
        }
    }

    public static void CloseShared()
    {
        lock (gate) { shared?.Close(); shared = null; }
    }

    PulseConnection()
    {
        Mainloop = Pa.pa_threaded_mainloop_new();
        if (Mainloop == IntPtr.Zero) throw new InvalidOperationException("libpulse: kein Mainloop");
        Context = Pa.pa_context_new(Pa.pa_threaded_mainloop_get_api(Mainloop), "MixDesk");
        Pa.pa_context_set_state_callback(Context, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&OnContextState, Mainloop);
        if (Pa.pa_context_connect(Context, IntPtr.Zero, 0, IntPtr.Zero) < 0)
        {
            string err = Pa.Error(Context);
            Pa.pa_context_unref(Context);
            Pa.pa_threaded_mainloop_free(Mainloop);
            throw new InvalidOperationException("Soundserver nicht erreichbar: " + err);
        }
        Pa.pa_threaded_mainloop_start(Mainloop);
        string? error = null;
        Lock();
        try
        {
            while (true)
            {
                int st = Pa.pa_context_get_state(Context);
                if (st == Pa.ContextReady) break;
                // every state change signals the mainloop, so this wait always returns
                if (st is Pa.ContextFailed or Pa.ContextTerminated) { error = Pa.Error(Context); break; }
                Pa.pa_threaded_mainloop_wait(Mainloop);
            }
        }
        finally { Unlock(); }
        if (error != null)
        {
            Close();
            throw new InvalidOperationException("Soundserver nicht erreichbar: " + error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static void OnContextState(IntPtr context, IntPtr mainloop) => Pa.pa_threaded_mainloop_signal(mainloop, 0);

    public void Lock() => Pa.pa_threaded_mainloop_lock(Mainloop);
    public void Unlock() => Pa.pa_threaded_mainloop_unlock(Mainloop);

    bool IsAlive()
    {
        Lock();
        try { return Pa.pa_context_get_state(Context) == Pa.ContextReady; }
        finally { Unlock(); }
    }

    void Close()
    {
        dead = true;
        try
        {
            Pa.pa_threaded_mainloop_stop(Mainloop);
            Pa.pa_context_disconnect(Context);
            Pa.pa_context_unref(Context);
            Pa.pa_threaded_mainloop_free(Mainloop);
        }
        catch { }
    }
}

/// <summary>
/// A stream with its own supervisor thread: connects, watches the stream and reconnects after errors
/// (device unplugged, sound server restarted). Audio callbacks run on the sound server's mainloop thread.
/// </summary>
internal abstract unsafe class PulseStream : IDisposable
{
    readonly Thread thread;
    protected volatile bool stop;
    GCHandle self;
    protected virtual int RetryMs => 2000;

    protected PulseStream(string name)
    {
        self = GCHandle.Alloc(this);
        thread = new Thread(Loop) { IsBackground = true, Name = "MixDesk " + name };
    }

    protected void Start() => thread.Start();

    protected abstract void SetStatus(string status, bool running);
    /// <summary>Sets up and connects the stream (called with the mainloop locked). Returns false to wait and retry.</summary>
    protected abstract bool Connect(PulseConnection conn, IntPtr stream);
    protected abstract string StreamName { get; }
    /// <summary>Checked about every 100 ms while running; false ends the stream so it is reopened.</summary>
    protected virtual bool StillValid() => true;
    protected virtual void OnRunning(IntPtr stream) { }

    protected IntPtr UserData => GCHandle.ToIntPtr(self);
    protected static T? From<T>(IntPtr userdata) where T : class => GCHandle.FromIntPtr(userdata).Target as T;

    void Loop()
    {
        while (!stop)
        {
            try { RunOnce(); }
            catch (Exception ex) { SetStatus("Fehler: " + ex.Message, false); }
            for (int i = 0; i < RetryMs / 100 && !stop; i++) Thread.Sleep(100);
        }
    }

    void RunOnce()
    {
        var conn = PulseConnection.Get();
        var spec = new Pa.SampleSpec { Format = Pa.SampleFloat32LE, Rate = MixEngine.SampleRate, Channels = 2 };
        IntPtr s;
        conn.Lock();
        try
        {
            s = Pa.pa_stream_new(conn.Context, StreamName, ref spec, IntPtr.Zero);
            if (s == IntPtr.Zero) throw new InvalidOperationException(Pa.Error(conn.Context));
            if (!Connect(conn, s)) { Pa.pa_stream_unref(s); return; }
        }
        finally { conn.Unlock(); }

        try
        {
            // wait for the server to accept the stream
            long until = Environment.TickCount64 + 5000;
            while (!stop)
            {
                int st = State(conn, s);
                if (st == Pa.StreamReady) break;
                if (st is Pa.StreamFailed or Pa.StreamTerminated) { SetStatus("Fehler: " + LastError(conn), false); return; }
                if (Environment.TickCount64 > until) { SetStatus("Fehler: keine Antwort vom Soundserver", false); return; }
                Thread.Sleep(20);
            }
            conn.Lock();
            try { OnRunning(s); } finally { conn.Unlock(); }
            while (!stop)
            {
                int st = State(conn, s);
                if (st != Pa.StreamReady) { SetStatus("getrennt", false); return; }
                if (!StillValid()) return;
                Thread.Sleep(100);
            }
        }
        finally
        {
            conn.Lock();
            try
            {
                Pa.pa_stream_set_read_callback(s, IntPtr.Zero, IntPtr.Zero);
                Pa.pa_stream_set_write_callback(s, IntPtr.Zero, IntPtr.Zero);
                Pa.pa_stream_disconnect(s);
                Pa.pa_stream_unref(s);
            }
            finally { conn.Unlock(); }
            SetStatus(stop ? "aus" : "getrennt", false);
        }
    }

    static int State(PulseConnection conn, IntPtr s)
    {
        conn.Lock();
        try { return Pa.pa_stream_get_state(s); } finally { conn.Unlock(); }
    }

    static string LastError(PulseConnection conn)
    {
        conn.Lock();
        try { return Pa.Error(conn.Context); } finally { conn.Unlock(); }
    }

    public void Dispose()
    {
        stop = true;
        if (thread.IsAlive) thread.Join(2000);
        // the stream's callbacks are cleared when its thread ends; only then may the handle go
        if (!thread.IsAlive && self.IsAllocated) self.Free();
    }
}
