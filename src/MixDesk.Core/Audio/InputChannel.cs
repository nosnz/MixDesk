using System;

namespace MixDesk.Audio;

public sealed class SendParams
{
    public volatile bool On;
    public volatile float LevelDb;
    public volatile bool Pre;
    internal float LastGain;
}

public sealed class EqBand
{
    public BiquadType Type;
    public volatile float Freq, GainDb, Q;
    public EqBand(BiquadType t, float f, float q) { Type = t; Freq = f; Q = q; }
}

/// <summary>One input strip: source, processing chain and sends.</summary>
public sealed class InputChannel : IDisposable
{
    readonly MixEngine engine;
    ICaptureStream? source;
    SourceKind sourceKind;
    string sourceId = "";

    // parameters (written by UI, read by audio thread)
    public volatile float TrimDb;
    public volatile bool Phase;
    public volatile bool HpfOn; public volatile float HpfFreq = 80;
    public volatile bool GateOn; public volatile float GateThr = -50, GateRelease = 150;
    public volatile bool CompOn; public volatile float CompThr = -18, CompRatio = 3, CompAttack = 10, CompRelease = 120, CompMakeup;
    public volatile bool EqOn = true;
    public readonly EqBand[] Eq =
    {
        new(BiquadType.LowShelf, 100, 0.7f),
        new(BiquadType.Peak, 400, 1.0f),
        new(BiquadType.Peak, 2500, 1.0f),
        new(BiquadType.HighShelf, 8000, 0.7f),
    };
    public volatile float FaderDb;
    public volatile float Pan;
    public volatile bool Mute, Solo;
    public readonly SendParams[] Sends = new SendParams[MixEngine.BusCount];

    // meters (written by audio thread)
    public float PeakL, PeakR, InPeak;
    public volatile float GainReduction;
    public volatile bool GateOpen = true;

    readonly Biquad hpf = new();
    readonly Biquad[] eq = { new(), new(), new(), new() };
    readonly Gate gate = new();
    readonly Compressor comp = new();
    float[] post = new float[4096], pre = new float[4096];
    float lastFaderL, lastFaderR;
    int dspVersion = -1;
    public volatile int ParamVersion;

    public InputChannel(MixEngine engine)
    {
        this.engine = engine;
        for (int i = 0; i < Sends.Length; i++) Sends[i] = new SendParams();
    }

    public string SourceStatus => source?.Status ?? "kein Eingang";
    public bool SourceRunning => source?.Running ?? false;
    public double SourcePeriodMs => source?.PeriodMs ?? FallbackPeriodMs;
    public double FallbackPeriodMs = 10;
    /// <summary>Raw input tap (before processing), for measurements.</summary>
    public event Action<float[], int>? Tap;
    /// <summary>Feeds samples as if they came from the source (tests).</summary>
    public void Inject(float[] buf, int frames) => OnData(buf, frames);

    public void SetSource(SourceKind kind, string id)
    {
        id ??= "";
        if (source != null && sourceKind == kind && sourceId == id) return;
        var old = source;
        source = null;
        old?.Dispose();
        sourceKind = kind; sourceId = id;
        if (kind != SourceKind.None) source = AudioBackend.Current.OpenCapture(kind, id, OnData);
    }

    void UpdateDsp()
    {
        float fs = MixEngine.SampleRate;
        hpf.Set(BiquadType.HighPass, fs, HpfFreq, 0, 0.707);
        hpf.Bypass = !HpfOn;
        for (int i = 0; i < 4; i++)
        {
            var b = Eq[i];
            eq[i].Set(b.Type, fs, b.Freq, b.GainDb, b.Q);
            eq[i].Bypass = !EqOn || Math.Abs(b.GainDb) < 0.05f;
        }
        gate.ThresholdDb = GateThr; gate.ReleaseMs = GateRelease;
        comp.ThresholdDb = CompThr; comp.Ratio = Math.Max(1f, CompRatio); comp.AttackMs = CompAttack; comp.ReleaseMs = CompRelease; comp.MakeupDb = CompMakeup;
    }

    void OnData(float[] src, int frames)
    {
        Tap?.Invoke(src, frames);
        int v = ParamVersion;
        if (v != dspVersion) { dspVersion = v; UpdateDsp(); }
        // process in blocks that fit our scratch buffers
        int off = 0;
        while (off < frames)
        {
            int n = Math.Min(frames - off, post.Length / 2);
            Array.Copy(src, off * 2, post, 0, n * 2);
            ProcessBlock(n);
            off += n;
        }
    }

    void ProcessBlock(int n)
    {
        float fs = MixEngine.SampleRate;
        var buf = post;
        float trim = Db.ToLin(TrimDb) * (Phase ? -1f : 1f);
        float inPk = 0;
        for (int i = 0; i < n * 2; i++)
        {
            float x = buf[i] * trim; buf[i] = x;
            if (x < 0) x = -x; if (x > inPk) inPk = x;
        }
        if (inPk > InPeak) InPeak = inPk;

        hpf.Process(buf, n);
        if (GateOn) gate.Process(buf, n, fs); else GateOpen = true;
        if (GateOn) GateOpen = gate.Open;
        if (CompOn) { comp.Process(buf, n, fs); GainReduction = comp.GainReduction; } else GainReduction = 0;
        for (int i = 0; i < 4; i++) eq[i].Process(buf, n);

        bool needPre = false;
        foreach (var s in Sends) if (s.On && s.Pre) { needPre = true; break; }
        if (needPre) Array.Copy(buf, pre, n * 2);

        bool muted = Mute || (engine.AnySolo && !Solo);
        float g = muted ? 0f : Db.ToLin(FaderDb);
        float pan = Pan;
        // constant-power pan law (-3 dB centre compensated to 0 dB)
        float angle = (pan + 1f) * MathF.PI / 4f;
        float gl = g * MathF.Cos(angle) * 1.41421356f, gr = g * MathF.Sin(angle) * 1.41421356f;
        if (gl > g) gl = g; if (gr > g) gr = g;
        float l0 = lastFaderL, r0 = lastFaderR, sl = (gl - l0) / n, sr = (gr - r0) / n;
        float pl = 0, pr = 0;
        for (int i = 0; i < n; i++)
        {
            l0 += sl; r0 += sr;
            float a = buf[i * 2] * l0, b = buf[i * 2 + 1] * r0;
            buf[i * 2] = a; buf[i * 2 + 1] = b;
            if (a < 0) a = -a; if (b < 0) b = -b;
            if (a > pl) pl = a; if (b > pr) pr = b;
        }
        lastFaderL = gl; lastFaderR = gr;
        if (pl > PeakL) PeakL = pl;
        if (pr > PeakR) PeakR = pr;

        var buses = engine.Buses;
        // jitter buffer per path: one capture packet plus the safety margin from the settings
        int prefill = MixEngine.PrefillFrames + (int)(SourcePeriodMs * MixEngine.SampleRate / 1000);
        for (int b = 0; b < Sends.Length; b++)
        {
            var s = Sends[b];
            float target = s.On ? Db.ToLin(s.LevelDb) * (s.Pre && muted ? 0f : 1f) : 0f;
            float last = s.LastGain;
            s.LastGain = target;
            if (target == 0f && last == 0f) continue;
            buses[b].Write(this, s.Pre ? pre : buf, n, last, target, prefill);
        }
    }

    public void Dispose()
    {
        var s = source; source = null;
        s?.Dispose();
        foreach (var b in engine.Buses) b.RemoveSource(this);
    }
}
