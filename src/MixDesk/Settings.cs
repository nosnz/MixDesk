using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using MixDesk.Audio;

namespace MixDesk;

public sealed class SendState { public bool On { get; set; } public float Level { get; set; } public bool Pre { get; set; } }
public sealed class BandState { public float Freq { get; set; } public float Gain { get; set; } public float Q { get; set; } }

public sealed class ChannelState
{
    public string Name { get; set; } = "";
    public int Page { get; set; }
    /// <summary>Strip position on the layer (0..11); -1 in settings from before fixed positions existed.</summary>
    public int Slot { get; set; } = -1;
    public string Color { get; set; } = "#00C8FF";
    public SourceKind SourceKind { get; set; }
    public string SourceId { get; set; } = "";
    public float Trim { get; set; }
    public bool Phase { get; set; }
    public bool HpfOn { get; set; }
    public float HpfFreq { get; set; } = 80;
    public bool GateOn { get; set; }
    public float GateThr { get; set; } = -50;
    public float GateRelease { get; set; } = 150;
    public bool CompOn { get; set; }
    public float CompThr { get; set; } = -18;
    public float CompRatio { get; set; } = 3;
    public float CompAttack { get; set; } = 10;
    public float CompRelease { get; set; } = 120;
    public float CompMakeup { get; set; }
    public bool EqOn { get; set; } = true;
    public List<BandState> Bands { get; set; } = new();
    public float Fader { get; set; }
    public float Pan { get; set; }
    public bool Mute { get; set; }
    public bool Solo { get; set; }
    /// <summary>App source only: MixDesk takes the app over (its own output goes to a silent device, you hear it through the console).</summary>
    public bool InDesk { get; set; }
    public List<SendState> Sends { get; set; } = new();
}

public sealed class BusState
{
    public string Name { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public float Fader { get; set; }
    public bool Mute { get; set; }
    public bool Limiter { get; set; } = true;
}

public sealed class SceneState
{
    public string Name { get; set; } = "";
    public List<ChannelState> Channels { get; set; } = new();
    public List<BusState> Buses { get; set; } = new();
}

public sealed class AppState
{
    public List<ChannelState> Channels { get; set; } = new();
    public List<BusState> Buses { get; set; } = new();
    public Dictionary<int, SceneState> Scenes { get; set; } = new();
    public List<string> PageNames { get; set; } = new();
    public bool StartMinimized { get; set; }
    public bool CloseToTray { get; set; } = true;
    public int LatencyMs { get; set; } = 3;
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public bool Maximized { get; set; }
    /// <summary>Last used view: true = compact window (half a 1080p screen), false = full console.</summary>
    public bool Compact { get; set; }
    public double? CompactLeft { get; set; }
    public double? CompactTop { get; set; }
    public double? CompactHeight { get; set; }
    /// <summary>Apps MixDesk has redirected to the silent device; restored on exit and after a crash.</summary>
    public List<string> RedirectedApps { get; set; } = new();

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MixDesk");
    public static string FilePath => Path.Combine(Dir, "settings.json");
    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static AppState? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var s = JsonSerializer.Deserialize<AppState>(File.ReadAllText(FilePath), Opts);
            if (s != null && s.Buses.Count == 5)
            {
                // 1.0 layout (A1 A2 A3 B1 B2) -> 8 mixes with five headphone outputs
                try { File.Copy(FilePath, FilePath + ".v1", true); } catch { }
                s.Buses = MigrateBuses(s.Buses);
                foreach (var c in s.Channels) c.Sends = MigrateSends(c.Sends);
                foreach (var sc in s.Scenes.Values)
                {
                    sc.Buses = MigrateBuses(sc.Buses);
                    foreach (var c in sc.Channels) c.Sends = MigrateSends(c.Sends);
                }
            }
            return s;
        }
        catch
        {
            try { File.Copy(FilePath, FilePath + ".broken", true); } catch { }
            return null;
        }
    }

    // old index -> new index: A1 stays main, A2/A3 become HP1/HP2, B1/B2 move behind the five headphone mixes
    static readonly int[] OldToNew = { 0, 1, 2, 6, 7 };

    static List<BusState> MigrateBuses(List<BusState> old)
    {
        if (old.Count != 5) return old;
        var n = new List<BusState>();
        for (int i = 0; i < MixEngine.BusCount; i++) n.Add(new BusState { Name = MixEngine.DefaultBusNames[i] });
        for (int i = 0; i < 5; i++) n[OldToNew[i]] = old[i];
        if (n[1].Name is "Kopfhörer" or "") n[1].Name = "Kopfhörer 1";
        if (n[2].Name is "Aux" or "") n[2].Name = "Kopfhörer 2";
        return n;
    }

    static List<SendState> MigrateSends(List<SendState> old)
    {
        if (old.Count != 5) return old;
        var n = new List<SendState>();
        for (int i = 0; i < MixEngine.BusCount; i++) n.Add(new SendState());
        for (int i = 0; i < 5; i++) n[OldToNew[i]] = old[i];
        return n;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opts));
            File.Move(tmp, FilePath, true);
        }
        catch { }
    }
}

public static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "MixDesk";

    public static bool Enabled
    {
        get
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
            return k?.GetValue(Name) is string;
        }
        set
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
            if (value) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --tray");
            else k.DeleteValue(Name, false);
        }
    }
}
