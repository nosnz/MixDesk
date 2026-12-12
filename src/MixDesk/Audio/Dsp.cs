using System;

namespace MixDesk.Audio;

public static class Db
{
    public const float Floor = -80f;
    public static float ToLin(float db) => db <= Floor ? 0f : MathF.Pow(10f, db / 20f);
    public static float ToDb(float lin) => lin <= 1e-5f ? -100f : 20f * MathF.Log10(lin);
}

public enum BiquadType { HighPass, LowShelf, Peak, HighShelf }

/// <summary>RBJ cookbook biquad, stereo, double precision state.</summary>
public sealed class Biquad
{
    double b0, b1, b2, a1, a2;
    double xl1, xl2, yl1, yl2, xr1, xr2, yr1, yr2;
    public bool Bypass = true;

    public void Set(BiquadType t, double fs, double f, double gainDb, double q)
    {
        f = Math.Clamp(f, 10, fs * 0.45);
        q = Math.Max(0.1, q);
        double A = Math.Pow(10, gainDb / 40), w = 2 * Math.PI * f / fs, cs = Math.Cos(w), sn = Math.Sin(w);
        double alpha = sn / (2 * q);
        double B0, B1, B2, A0, A1, A2;
        switch (t)
        {
            case BiquadType.HighPass:
                B0 = (1 + cs) / 2; B1 = -(1 + cs); B2 = (1 + cs) / 2; A0 = 1 + alpha; A1 = -2 * cs; A2 = 1 - alpha; break;
            case BiquadType.LowShelf:
                {
                    double s = 2 * Math.Sqrt(A) * alpha;
                    B0 = A * ((A + 1) - (A - 1) * cs + s); B1 = 2 * A * ((A - 1) - (A + 1) * cs); B2 = A * ((A + 1) - (A - 1) * cs - s);
                    A0 = (A + 1) + (A - 1) * cs + s; A1 = -2 * ((A - 1) + (A + 1) * cs); A2 = (A + 1) + (A - 1) * cs - s; break;
                }
            case BiquadType.HighShelf:
                {
                    double s = 2 * Math.Sqrt(A) * alpha;
                    B0 = A * ((A + 1) + (A - 1) * cs + s); B1 = -2 * A * ((A - 1) + (A + 1) * cs); B2 = A * ((A + 1) + (A - 1) * cs - s);
                    A0 = (A + 1) - (A - 1) * cs + s; A1 = 2 * ((A - 1) - (A + 1) * cs); A2 = (A + 1) - (A - 1) * cs - s; break;
                }
            default:
                B0 = 1 + alpha * A; B1 = -2 * cs; B2 = 1 - alpha * A; A0 = 1 + alpha / A; A1 = -2 * cs; A2 = 1 - alpha / A; break;
        }
        b0 = B0 / A0; b1 = B1 / A0; b2 = B2 / A0; a1 = A1 / A0; a2 = A2 / A0;
    }

    public void Reset() { xl1 = xl2 = yl1 = yl2 = xr1 = xr2 = yr1 = yr2 = 0; }

    public void Process(float[] buf, int frames)
    {
        if (Bypass) return;
        double xl1 = this.xl1, xl2 = this.xl2, yl1 = this.yl1, yl2 = this.yl2, xr1 = this.xr1, xr2 = this.xr2, yr1 = this.yr1, yr2 = this.yr2;
        for (int i = 0, n = frames * 2; i < n; i += 2)
        {
            double x = buf[i];
            double y = b0 * x + b1 * xl1 + b2 * xl2 - a1 * yl1 - a2 * yl2;
            xl2 = xl1; xl1 = x; yl2 = yl1; yl1 = y; buf[i] = (float)y;
            x = buf[i + 1];
            y = b0 * x + b1 * xr1 + b2 * xr2 - a1 * yr1 - a2 * yr2;
            xr2 = xr1; xr1 = x; yr2 = yr1; yr1 = y; buf[i + 1] = (float)y;
        }
        // denormal guard
        if (Math.Abs(yl1) < 1e-20) { yl1 = yl2 = 0; }
        if (Math.Abs(yr1) < 1e-20) { yr1 = yr2 = 0; }
        this.xl1 = xl1; this.xl2 = xl2; this.yl1 = yl1; this.yl2 = yl2; this.xr1 = xr1; this.xr2 = xr2; this.yr1 = yr1; this.yr2 = yr2;
    }

    /// <summary>Magnitude in dB at frequency f (for drawing curves).</summary>
    public static double ResponseDb(BiquadType t, double fs, double f0, double gainDb, double q, double f)
    {
        var bq = new Biquad(); bq.Set(t, fs, f0, gainDb, q);
        double w = 2 * Math.PI * f / fs;
        double cr = Math.Cos(w), ci = -Math.Sin(w), c2r = Math.Cos(2 * w), c2i = -Math.Sin(2 * w);
        double nr = bq.b0 + bq.b1 * cr + bq.b2 * c2r, ni = bq.b1 * ci + bq.b2 * c2i;
        double dr = 1 + bq.a1 * cr + bq.a2 * c2r, di = bq.a1 * ci + bq.a2 * c2i;
        double mag = Math.Sqrt((nr * nr + ni * ni) / (dr * dr + di * di));
        return 20 * Math.Log10(Math.Max(mag, 1e-9));
    }
}

public sealed class Gate
{
    float env, gain = 1f, hold;
    public float ThresholdDb = -50, ReleaseMs = 150, RangeDb = -80;
    public bool Open;

    public void Process(float[] buf, int frames, float fs)
    {
        float thr = Db.ToLin(ThresholdDb);
        float floor = Db.ToLin(RangeDb);
        float envRel = MathF.Exp(-1f / (0.010f * fs));
        float att = 1f - MathF.Exp(-1f / (0.0008f * fs));
        float rel = 1f - MathF.Exp(-1f / (Math.Max(5f, ReleaseMs) * 0.001f * fs));
        float holdSamples = 0.04f * fs;
        float env = this.env, gain = this.gain, hold = this.hold;
        for (int i = 0, n = frames * 2; i < n; i += 2)
        {
            float a = MathF.Max(MathF.Abs(buf[i]), MathF.Abs(buf[i + 1]));
            env = a > env ? a : env * envRel;
            float target;
            if (env >= thr) { hold = holdSamples; target = 1f; }
            else if (hold > 0) { hold--; target = 1f; }
            else target = floor;
            gain += (target - gain) * (target > gain ? att : rel);
            buf[i] *= gain; buf[i + 1] *= gain;
        }
        this.env = env < 1e-12f ? 0 : env; this.gain = gain; this.hold = hold;
        Open = gain > 0.5f;
    }
}

public sealed class Compressor
{
    float grDb;
    public float ThresholdDb = -18, Ratio = 3, AttackMs = 10, ReleaseMs = 120, MakeupDb = 0, KneeDb = 6;
    /// <summary>Current gain reduction in dB (positive number).</summary>
    public float GainReduction;

    public float StaticCurve(float inDb)
    {
        float over = inDb - ThresholdDb;
        if (2 * over < -KneeDb) return inDb;
        if (2 * MathF.Abs(over) <= KneeDb) { float x = over + KneeDb / 2; return inDb + (1 / Ratio - 1) * x * x / (2 * KneeDb); }
        return ThresholdDb + over / Ratio;
    }

    public void Process(float[] buf, int frames, float fs)
    {
        float att = MathF.Exp(-1f / (Math.Max(0.1f, AttackMs) * 0.001f * fs));
        float rel = MathF.Exp(-1f / (Math.Max(5f, ReleaseMs) * 0.001f * fs));
        float makeup = MakeupDb, grDb = this.grDb, maxGr = 0;
        for (int i = 0, n = frames * 2; i < n; i += 2)
        {
            float a = MathF.Max(MathF.Abs(buf[i]), MathF.Abs(buf[i + 1]));
            float inDb = a > 1e-6f ? 20f * MathF.Log10(a) : -120f;
            float target = inDb - StaticCurve(inDb);            // desired reduction >= 0
            grDb = target > grDb ? att * grDb + (1 - att) * target : rel * grDb + (1 - rel) * target;
            float g = MathF.Pow(10f, (makeup - grDb) / 20f);
            buf[i] *= g; buf[i + 1] *= g;
            if (grDb > maxGr) maxGr = grDb;
        }
        this.grDb = grDb;
        GainReduction = maxGr;
    }
}

/// <summary>Brickwall-ish safety limiter for buses.</summary>
public sealed class Limiter
{
    float gain = 1f;
    public float CeilingDb = -0.3f;
    public void Process(float[] buf, int frames, float fs)
    {
        float ceil = Db.ToLin(CeilingDb);
        float rel = 1f - MathF.Exp(-1f / (0.08f * fs));
        float g = gain;
        for (int i = 0, n = frames * 2; i < n; i += 2)
        {
            float a = MathF.Max(MathF.Abs(buf[i]), MathF.Abs(buf[i + 1]));
            float need = a * g > ceil ? ceil / a : 1f;
            g = need < g ? need : g + (1f - g) * rel;
            buf[i] *= g; buf[i + 1] *= g;
        }
        gain = g;
    }
}
