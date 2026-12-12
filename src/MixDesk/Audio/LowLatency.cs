using System;
using System.Reflection;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MixDesk.Audio;

/// <summary>
/// Windows 10+ low-latency shared mode (IAudioClient3): runs the stream at the smallest engine period
/// the driver offers (often 2-3 ms instead of 10 ms). Only for 48 kHz float mix formats; otherwise the
/// caller falls back to the normal 10 ms path.
/// </summary>
internal static class LowLatency
{
    [ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient3
    {
        // IAudioClient
        [PreserveSig] int Initialize(int a, int b, long c, long d, IntPtr e, IntPtr f);
        [PreserveSig] int GetBufferSize(out uint n);
        [PreserveSig] int GetStreamLatency(out long l);
        [PreserveSig] int GetCurrentPadding(out uint p);
        [PreserveSig] int IsFormatSupported(int a, IntPtr b, IntPtr c);
        [PreserveSig] int GetMixFormat(out IntPtr f);
        [PreserveSig] int GetDevicePeriod(out long a, out long b);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid g, out IntPtr o);
        // IAudioClient2
        [PreserveSig] int IsOffloadCapable(int cat, out int capable);
        [PreserveSig] int SetClientProperties(IntPtr p);
        [PreserveSig] int GetBufferSizeLimits(IntPtr f, int ev, out long min, out long max);
        // IAudioClient3
        [PreserveSig] int GetSharedModeEnginePeriod(IntPtr format, out uint defaultPeriod, out uint fundamental, out uint minPeriod, out uint maxPeriod);
        [PreserveSig] int GetCurrentSharedModeEnginePeriod(out IntPtr format, out uint period);
        [PreserveSig] int InitializeSharedAudioStream(uint flags, uint periodInFrames, IntPtr format, IntPtr sessionGuid);
    }

    static readonly FieldInfo? RawField = typeof(AudioClient).GetField("audioClientInterface", BindingFlags.NonPublic | BindingFlags.Instance);
    const uint EventCallback = 0x00040000;
    static readonly Guid IeeeFloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");

    public static volatile bool Enabled = true;

    /// <summary>Tries to initialise <paramref name="client"/> at the minimum engine period. Returns the device format and period on success.</summary>
    public static bool TryInit(AudioClient client, out WaveFormat format, out int periodFrames)
    {
        format = null!; periodFrames = 0;
        if (!Enabled || RawField?.GetValue(client) is not IAudioClient3 ac3) return false;
        WaveFormat mix;
        try { mix = client.MixFormat; } catch { return false; }
        bool isFloat = mix.Encoding == WaveFormatEncoding.IeeeFloat
                       || mix is WaveFormatExtensible ext && ext.SubFormat == IeeeFloatSubtype;
        if (mix.SampleRate != MixEngine.SampleRate || mix.BitsPerSample != 32 || !isFloat || mix.Channels < 1) return false;

        IntPtr pf = WaveFormat.MarshalToPtr(mix);
        try
        {
            if (ac3.GetSharedModeEnginePeriod(pf, out uint def, out uint fund, out uint min, out _) != 0) return false;
            if (min == 0 || min >= def) return false; // driver offers nothing smaller than the standard period
            // a little above the absolute minimum is far more robust on busy (gaming) systems
            uint period = Math.Min(def, Math.Max(min, (uint)Math.Ceiling(MixEngine.SampleRate * 0.003 / fund) * fund));
            if (ac3.InitializeSharedAudioStream(EventCallback, period, pf, IntPtr.Zero) != 0) return false;
            format = mix; periodFrames = (int)period;
            return true;
        }
        catch { return false; }
        finally { Marshal.FreeHGlobal(pf); }
    }
}
