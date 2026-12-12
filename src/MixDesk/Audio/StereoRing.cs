using System;

namespace MixDesk.Audio;

/// <summary>Interleaved stereo float ring with jitter-buffer priming. Single writer, single reader, locked.</summary>
public sealed class StereoRing
{
    readonly float[] data;
    readonly int capFrames;
    int read, write, count; // in frames
    bool primed;
    int prefill = 480;
    readonly object gate = new();

    public StereoRing(int capacityFrames)
    {
        capFrames = capacityFrames;
        data = new float[capacityFrames * 2];
    }

    public int Count { get { lock (gate) return count; } }

    /// <summary>Write frames with a linear gain ramp g0→g1.</summary>
    public void Write(float[] src, int frames, float g0, float g1, int maxFrames, int prefill)
    {
        lock (gate)
        {
            this.prefill = prefill;
            if (frames > capFrames) frames = capFrames;
            if (count + frames > maxFrames)
            {
                // too far ahead (clock drift / reader stalled): drop oldest down to prefill
                int drop = Math.Min(count, count + frames - prefill);
                read = (read + drop) % capFrames; count -= drop;
            }
            float step = frames > 0 ? (g1 - g0) / frames : 0, g = g0;
            int w = write;
            for (int i = 0; i < frames; i++)
            {
                data[w * 2] = src[i * 2] * g;
                data[w * 2 + 1] = src[i * 2 + 1] * g;
                g += step;
                if (++w == capFrames) w = 0;
            }
            write = w; count += frames;
        }
    }

    /// <summary>Adds up to `frames` frames into dst (mix). Returns frames delivered.</summary>
    public int MixInto(float[] dst, int frames)
    {
        lock (gate)
        {
            if (!primed)
            {
                if (count < prefill) return 0;
                primed = true;
                // start exactly at the target fill: anything above it would only add delay
                int excess = count - prefill;
                if (excess > 0) { read = (read + excess) % capFrames; count -= excess; }
            }
            int n = Math.Min(frames, count);
            int r = read;
            for (int i = 0; i < n; i++)
            {
                dst[i * 2] += data[r * 2];
                dst[i * 2 + 1] += data[r * 2 + 1];
                if (++r == capFrames) r = 0;
            }
            read = r; count -= n;
            if (n < frames) primed = false; // underrun: re-prime
            return n;
        }
    }

    public void Clear() { lock (gate) { read = write = count = 0; primed = false; } }
}
