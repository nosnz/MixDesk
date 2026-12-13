using System;
using System.Collections.Generic;

namespace MixDesk.Audio;

/// <summary>
/// A mix bus rendered to one playback device. Inputs push into per-input jitter rings; the backend's
/// playback stream pulls the mix with <see cref="Render"/>.
/// </summary>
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
    IDisposable? stream;
    float lastGain;

    public OutputBus(int index, string label) { Index = index; Label = label; }

    public string DeviceId => deviceId;
    public volatile int LastPadding;
    /// <summary>Current fill of every input ring, in frames (diagnostics).</summary>
    public int[] RingLevels() { var a = ringArr; var r = new int[a.Length]; for (int i = 0; i < a.Length; i++) r[i] = a[i].Count; return r; }

    public void SetDevice(string id)
    {
        id ??= "";
        if (id == deviceId && stream != null) return;
        StopStream();
        deviceId = id;
        if (string.IsNullOrEmpty(deviceId)) { Status = "aus"; return; }
        stream = AudioBackend.Current.OpenRender(this, deviceId);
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

    /// <summary>Empties every input ring (a playback stream starts: old audio would only add delay).</summary>
    public void ResetRings()
    {
        foreach (var r in ringArr) r.Clear();
    }

    /// <summary>
    /// Produces the next <paramref name="frames"/> frames of this mix (interleaved stereo, clamped to ±1)
    /// into <paramref name="mix"/>: all inputs, bus fader, limiter, meters. Called on the playback thread.
    /// </summary>
    public void Render(float[] mix, int frames)
    {
        Array.Clear(mix, 0, frames * 2);
        var arr = ringArr;
        for (int i = 0; i < arr.Length; i++) arr[i].MixInto(mix, frames);

        float g = Mute ? 0f : Db.ToLin(FaderDb);
        float g0 = lastGain, step = (g - g0) / frames;
        for (int i = 0; i < frames; i++)
        {
            g0 += step;
            mix[i * 2] *= g0; mix[i * 2 + 1] *= g0;
        }
        lastGain = g;
        if (LimiterOn) limiter.Process(mix, frames, MixEngine.SampleRate);
        float pl = 0, pr = 0;
        for (int i = 0; i < frames * 2; i += 2)
        {
            float l = Math.Clamp(mix[i], -1f, 1f), r = Math.Clamp(mix[i + 1], -1f, 1f);
            mix[i] = l; mix[i + 1] = r;
            if (l < 0) l = -l; if (r < 0) r = -r;
            if (l > pl) pl = l; if (r > pr) pr = r;
        }
        if (pl > PeakL) PeakL = pl;
        if (pr > PeakR) PeakR = pr;
    }

    void StopStream()
    {
        var s = stream; stream = null;
        s?.Dispose();
        Running = false;
    }

    public void Dispose() => StopStream();
}
