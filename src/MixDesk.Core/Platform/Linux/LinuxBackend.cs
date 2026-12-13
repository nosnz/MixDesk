using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MixDesk.Audio;

/// <summary>
/// Linux: PulseAudio or PipeWire (through pipewire-pulse). Streams use libpulse; device lists, app streams
/// and MixDesk's virtual devices go through pactl.
///
/// Virtual devices MixDesk creates while it runs (removed again on exit):
///   "MixDesk Stream"             sink the STR mix plays to, with "MixDesk Stream (Mikrofon)" as a microphone for Discord/OBS
///   "MixDesk PC-Sound"           choose it as system output; the "PC-Sound" channel records it
///   "MixDesk Stumm"              apps taken over with IM PULT play here, MixDesk records them per app
/// </summary>
public sealed class LinuxBackend : AudioBackend
{
    internal const string StreamSink = "mixdesk_stream", StreamMic = "mixdesk_stream_mic", PcSink = "mixdesk_pc", SilentSink = "mixdesk_silent";
    const string Prefix = "mixdesk_";

    public override string SystemName => "System";

    public static bool Supported => Pa.Available && Pactl.Available;

    // ---------- devices ----------

    readonly object gate = new();
    List<DeviceInfo>? sinks, sources;
    long listedAt;

    public override List<DeviceInfo> ListDevices(Flow flow)
    {
        lock (gate)
        {
            // pactl is quick, but dropdowns ask often: keep the lists for a few seconds
            if (sinks == null || Environment.TickCount64 - listedAt > 3000) Enumerate();
            return (flow == Flow.Render ? sinks! : sources!).ToList();
        }
    }

    void Enumerate()
    {
        sinks = new();
        foreach (var e in Pactl.List("sinks"))
        {
            string name = e.Field("Name");
            if (name.Length == 0) continue;
            // MixDesk's own sinks would feed back into the console; only the stream sink is a useful output
            if (name.StartsWith(Prefix) && name != StreamSink) continue;
            sinks.Add(new DeviceInfo(name, Describe(e, name)));
        }
        sources = new();
        foreach (var e in Pactl.List("sources"))
        {
            string name = e.Field("Name");
            if (name.Length == 0 || name.EndsWith(".monitor") || name.StartsWith(Prefix)) continue;
            if (e.Prop("device.class") == "monitor" || e.Field("Monitor of Sink") is var m && m.Length > 0 && m != "n/a") continue;
            sources.Add(new DeviceInfo(name, Describe(e, name)));
        }
        sinks.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        sources.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        listedAt = Environment.TickCount64;
    }

    static string Describe(Pactl.Entry e, string name)
    {
        string d = e.Field("Description");
        return d.Length > 0 ? d : e.Prop("device.description") is { Length: > 0 } p ? p : name;
    }

    public override void InvalidateDevices() { lock (gate) sinks = null; }
    public override void Prefetch() => System.Threading.Tasks.Task.Run(() => ListDevices(Flow.Render));

    public override string? DefaultRenderDeviceId() => RealDefaultSink();

    /// <summary>The default sink, unless it is one of MixDesk's own (then the first real one): playing there would feed back.</summary>
    internal static string? RealDefaultSink()
    {
        var def = Pactl.DefaultSink();
        if (!string.IsNullOrEmpty(def) && !def.StartsWith(Prefix)) return def;
        return Pactl.List("sinks").Select(e => e.Field("Name")).FirstOrDefault(n => n.Length > 0 && !n.StartsWith(Prefix));
    }

    // ---------- apps ----------

    internal readonly record struct AppStream(int Index, string AppId, string Title, bool Corked, string MonitorSource);

    static string AppIdOf(Pactl.Entry e)
    {
        string bin = e.Prop("application.process.binary");
        return bin.Length > 0 ? bin : e.Prop("application.name");
    }

    List<AppStream> AppStreams()
    {
        var res = new List<AppStream>();
        var sinkList = Pactl.List("sinks");
        string self = Environment.ProcessId.ToString();
        foreach (var e in Pactl.List("sink-inputs"))
        {
            if (e.Prop("application.process.id") == self) continue;
            string id = AppIdOf(e);
            if (id.Length == 0) continue;
            string title = e.Prop("application.name") is { Length: > 0 } n ? n : id;
            int.TryParse(e.Field("Sink"), out int sinkIdx);
            var sink = sinkList.FirstOrDefault(s => s.Index == sinkIdx);
            string monitor = sink?.Field("Monitor Source") is { Length: > 0 } ms ? ms : (sink?.Field("Name") ?? "") + ".monitor";
            res.Add(new AppStream(e.Index, id, title, e.Field("Corked") == "yes", monitor));
        }
        return res;
    }

    public override List<AppInfo> ListApps() =>
        AppStreams().GroupBy(a => a.AppId, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new AppInfo(g.Key, g.First().Title))
                    .OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The app's stream to record: the newest one that is playing, else the newest one.</summary>
    internal AppStream? FindAppStream(string appId)
    {
        var all = AppStreams().Where(a => a.AppId.Equals(appId, StringComparison.OrdinalIgnoreCase)).OrderByDescending(a => a.Index).ToList();
        if (all.Count == 0) return null;
        foreach (var a in all) if (!a.Corked) return a;
        return all[0];
    }

    // ---------- streams ----------

    public override bool SupportsAllApps => true;
    public override string AllAppsLabel => "PC-Sound: Ausgabe „MixDesk PC-Sound“";
    public override ICaptureStream OpenCapture(SourceKind kind, string id, Action<float[], int> onData) => new PulseCapture(this, kind, id, onData);
    public override IDisposable OpenRender(OutputBus bus, string deviceId) => new PulseRender(bus, deviceId);

    // ---------- virtual devices ----------

    readonly List<int> modules = new();
    bool virtualReady;

    /// <summary>Creates the stream sink + microphone and the PC-Sound sink if they are not there yet.</summary>
    internal void EnsureVirtualDevices()
    {
        lock (gate)
        {
            if (virtualReady) return;
            var sinkNames = Pactl.List("sinks").Select(e => e.Field("Name")).ToHashSet();
            var sourceNames = Pactl.List("sources").Select(e => e.Field("Name")).ToHashSet();
            if (!sinkNames.Contains(StreamSink)) NullSink(StreamSink, "MixDesk Stream");
            if (!sourceNames.Contains(StreamMic))
                Load("module-remap-source", "master=" + StreamSink + ".monitor", "source_name=" + StreamMic,
                     "source_properties='device.description=\"MixDesk Stream (Mikrofon)\"'");
            if (!sinkNames.Contains(PcSink)) NullSink(PcSink, "MixDesk PC-Sound");
            virtualReady = true;
            sinks = null;
        }
    }

    void NullSink(string name, string description) =>
        // pactl joins its arguments into one module argument string: the quoted value keeps the spaces of the name
        Load("module-null-sink", "sink_name=" + name, "sink_properties='device.description=\"" + description + "\"'", "rate=48000", "channels=2");

    void Load(params string[] args)
    {
        int idx = Pactl.LoadModule(args);
        if (idx >= 0) modules.Add(idx);
    }

    public override void Shutdown()
    {
        // give apps back first, then remove what MixDesk created (apps still on them fall back to the default)
        lock (gate)
        {
            foreach (var m in Enumerable.Reverse(modules)) Pactl.UnloadModule(m);
            modules.Clear();
            virtualReady = false;
        }
        PulseConnection.CloseShared();
    }

    // ---------- IM PULT ----------

    public override bool SupportsAppRouting => true;

    public override bool PrepareSilentSink(ISet<string> busDeviceIds, out string label)
    {
        lock (gate)
        {
            if (!Pactl.List("sinks").Any(e => e.Field("Name") == SilentSink)) NullSink(SilentSink, "MixDesk Stumm");
        }
        label = "MixDesk Stumm (virtuell)";
        return true;
    }

    public override void TakeOverApp(string appId)
    {
        foreach (var e in Pactl.List("sink-inputs"))
        {
            if (!AppIdOf(e).Equals(appId, StringComparison.OrdinalIgnoreCase)) continue;
            if (e.Prop("application.process.id") == Environment.ProcessId.ToString()) continue;
            var sinkName = Pactl.List("sinks").FirstOrDefault(s => s.Index.ToString() == e.Field("Sink"))?.Field("Name");
            if (sinkName != SilentSink) Pactl.MoveSinkInput(e.Index, SilentSink);
        }
    }

    public override void ReleaseApp(string appId)
    {
        var target = RealDefaultSink();
        if (target == null) return;
        var silentIdx = Pactl.List("sinks").FirstOrDefault(s => s.Field("Name") == SilentSink)?.Index;
        if (silentIdx == null) return;
        foreach (var e in Pactl.List("sink-inputs"))
            if (AppIdOf(e).Equals(appId, StringComparison.OrdinalIgnoreCase) && e.Field("Sink") == silentIdx.Value.ToString())
                Pactl.MoveSinkInput(e.Index, target);
    }

    // ---------- defaults and texts ----------

    public override string? StreamDeviceId() { EnsureVirtualDevices(); return StreamSink; }

    public override string StreamStatus =>
        "MixDesk legt „MixDesk Stream“ an: der Mix STR spielt dorthin, in Discord/OBS „MixDesk Stream (Mikrofon)“ als Mikrofon wählen. " +
        "Für den Kanal PC-Sound in den Systemeinstellungen „MixDesk PC-Sound“ als Ausgabe wählen.";

    public override string StreamHint =>
        "Für Discord/OBS: hier „MixDesk Stream“ wählen, dort „MixDesk Stream (Mikrofon)“ als Mikrofon.";

    public override IReadOnlyList<(string Name, string AppId, string Color, float Fader)> DefaultApps { get; } = new[]
    {
        ("Discord", "Discord", "#3D7BE0", 0f),
        ("TeamSpeak", "ts3client_linux_amd64", "#B05FD6", 0f),
        ("Spotify", "spotify", "#4FBF5A", -10f),
    };

    public override string SettingsLocation => "~/.config/MixDesk";

    static string AutostartFile => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "autostart", "mixdesk.desktop");

    public override string AutostartLabel => "Bei der Anmeldung starten (im Tray)";

    public override bool AutostartEnabled
    {
        get => File.Exists(AutostartFile);
        set
        {
            if (!value) { File.Delete(AutostartFile); return; }
            // an AppImage runs from a temporary mount: start the image itself
            string exe = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } img ? img : Environment.ProcessPath ?? "mixdesk";
            Directory.CreateDirectory(Path.GetDirectoryName(AutostartFile)!);
            File.WriteAllText(AutostartFile,
                "[Desktop Entry]\nType=Application\nName=MixDesk\nExec=\"" + exe + "\" --tray\nIcon=mixdesk\nX-GNOME-Autostart-enabled=true\n");
        }
    }
}
