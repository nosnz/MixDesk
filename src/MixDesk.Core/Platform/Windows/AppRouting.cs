using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace MixDesk.Audio;

/// <summary>
/// Per-app output device, the same setting as "Volume mixer → app → output device" in Windows
/// (undocumented Windows.Media.Internal.AudioPolicyConfig, as EarTrumpet uses it).
/// MixDesk sends an app it takes over to a silent device, captures it per process and plays it
/// through the console, so fader, mute and EQ really control what you hear.
/// </summary>
internal static unsafe class AppRouting
{
    const string RenderInterface = "{e6327cad-dcec-4949-ae8a-991e976a79d2}";
    static readonly Guid IidWin10_21H2 = new("ab3d4648-e242-459f-b02f-541c70306324");
    static readonly Guid IidOlder = new("2a59116d-6c4f-45e0-a74f-707e3fef9258");
    // IUnknown (3) + IInspectable (3) + 19 volume-group/chat members come first
    const int SlotSet = 25, SlotGet = 26;

    static IntPtr factory;
    static bool tried;

    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr hstring);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr hstring);
    [DllImport("combase.dll")] static extern char* WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

    static IntPtr Factory()
    {
        if (tried) return factory;
        tried = true;
        try
        {
            const string cls = "Windows.Media.Internal.AudioPolicyConfig";
            if (WindowsCreateString(cls, cls.Length, out var h) != 0) return IntPtr.Zero;
            try
            {
                var iid = Environment.OSVersion.Version.Build >= 21390 ? IidWin10_21H2 : IidOlder;
                if (RoGetActivationFactory(h, ref iid, out var f) == 0) factory = f;
            }
            finally { WindowsDeleteString(h); }
        }
        catch { factory = IntPtr.Zero; }
        return factory;
    }

    public static bool Supported => Factory() != IntPtr.Zero;

    static string? ToInterfacePath(string? mmDeviceId) =>
        string.IsNullOrEmpty(mmDeviceId) ? null : $@"\\?\SWD#MMDEVAPI#{mmDeviceId}#{RenderInterface}";

    /// <summary>Sends the process's playback to the device (MMDevice id), or back to the Windows default when null.</summary>
    public static bool SetOutput(int pid, string? mmDeviceId)
    {
        var f = Factory();
        if (f == IntPtr.Zero) return false;
        IntPtr h = IntPtr.Zero;
        try
        {
            string? path = ToInterfacePath(mmDeviceId);
            if (path != null && WindowsCreateString(path, path.Length, out h) != 0) return false;
            var set = (delegate* unmanaged<IntPtr, uint, int, int, IntPtr, int>)(*(IntPtr**)f)[SlotSet];
            int a = set(f, (uint)pid, 0 /*eRender*/, 0 /*eConsole*/, h);
            int b = set(f, (uint)pid, 0 /*eRender*/, 1 /*eMultimedia*/, h);
            return a == 0 && b == 0;
        }
        catch { return false; }
        finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
    }

    /// <summary>The process's own output device (MMDevice id), or null when it follows the Windows default.</summary>
    public static string? GetOutput(int pid)
    {
        var f = Factory();
        if (f == IntPtr.Zero) return null;
        try
        {
            var get = (delegate* unmanaged<IntPtr, uint, int, int, IntPtr*, int>)(*(IntPtr**)f)[SlotGet];
            IntPtr h = IntPtr.Zero;
            if (get(f, (uint)pid, 0, 1 /*eMultimedia*/, &h) != 0 || h == IntPtr.Zero) return null;
            try
            {
                var p = WindowsGetStringRawBuffer(h, out uint len);
                string s = new string(p, 0, (int)len);
                // \\?\SWD#MMDEVAPI#{0.0.0.00000000}.{guid}#{e6327cad-...}
                var parts = s.Split('#');
                return parts.Length >= 3 ? parts[2] : (s.Length > 0 ? s : null);
            }
            finally { WindowsDeleteString(h); }
        }
        catch { return null; }
    }

    /// <summary>Applies the output to every running process of the app (Spotify, Discord … run several).</summary>
    public static int SetAppOutput(string processName, string? mmDeviceId)
    {
        int n = 0;
        foreach (var p in Process.GetProcessesByName(processName))
        {
            using (p)
            {
                try
                {
                    if (!string.Equals(GetOutput(p.Id), mmDeviceId, StringComparison.OrdinalIgnoreCase) && SetOutput(p.Id, mmDeviceId)) n++;
                }
                catch { }
            }
        }
        return n;
    }

    /// <summary>A playback device nobody hears: a virtual input of Voicemeeter (not running) or Steam's streaming speakers.</summary>
    public static DeviceInfo? FindSilentSink(Func<string, bool> inUse)
    {
        var all = Devices.List(DataFlow.Render).Where(d => !inUse(d.Id)).ToList();
        string[] prefer = { "Voicemeeter In 5", "Voicemeeter In 4", "Voicemeeter In 3", "Voicemeeter VAIO3", "Voicemeeter AUX", "Voicemeeter In 2", "Voicemeeter In 1", "Voicemeeter Input", "Steam Streaming Speakers" };
        foreach (var name in prefer)
        {
            var d = all.FirstOrDefault(x => x.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (d != null) return d;
        }
        return null;
    }
}
