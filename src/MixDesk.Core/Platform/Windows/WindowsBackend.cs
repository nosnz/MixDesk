using System;
using System.Collections.Generic;
using NAudio.CoreAudioApi;

namespace MixDesk.Audio;

/// <summary>Windows: WASAPI streams, per-process loopback, per-app output device (AudioPolicyConfig).</summary>
public sealed class WindowsBackend : AudioBackend
{
    public override string SystemName => "Windows";

    static DataFlow ToFlow(Flow f) => f == Flow.Render ? DataFlow.Render : DataFlow.Capture;

    public override List<DeviceInfo> ListDevices(Flow flow) => Devices.List(ToFlow(flow));
    public override void InvalidateDevices() => Devices.Invalidate();
    public override void Prefetch() => Devices.Prefetch();
    public override List<AppInfo> ListApps() => AppSessions.List();

    public override string? DefaultRenderDeviceId()
    {
        try
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            // VB-CABLE as the Windows default would send the main mix straight back into Discord
            return d.FriendlyName.Contains("CABLE", StringComparison.OrdinalIgnoreCase) ? null : d.ID;
        }
        catch { return null; }
    }

    public override bool SupportsAllApps => ProcessLoopback.Supported;
    public override ICaptureStream OpenCapture(SourceKind kind, string id, Action<float[], int> onData) => new WasapiCapture(kind, id, onData);
    public override IDisposable OpenRender(OutputBus bus, string deviceId) => new WasapiRender(bus, deviceId);

    // ---------- IM PULT ----------

    string? silentId;
    public override bool SupportsAppRouting => AppRouting.Supported;

    public override bool PrepareSilentSink(ISet<string> busDeviceIds, out string label)
    {
        var sink = AppRouting.FindSilentSink(id => busDeviceIds.Contains(id));
        silentId = sink?.Id;
        label = sink?.Name ?? "kein stummes Gerät gefunden (Voicemeeter oder Steam Streaming Speakers)";
        return sink != null;
    }

    public override void TakeOverApp(string appId) { if (silentId != null) AppRouting.SetAppOutput(appId, silentId); }
    public override void ReleaseApp(string appId) => AppRouting.SetAppOutput(appId, null);

    // ---------- defaults and texts ----------

    public override string? StreamDeviceId() => FindDevice(Flow.Render, "CABLE Input");

    public override string StreamStatus => StreamDeviceId() != null
        ? "VB-CABLE gefunden ✓ – auf dem Ausgang STR als Gerät gewählt, in Discord/OBS „CABLE Output“ als Mikrofon."
        : "VB-CABLE nicht installiert – kostenlos bei vb-audio.com, danach „Geräte neu einlesen“.";

    public override string StreamHint =>
        "Für Discord/OBS: hier „CABLE Input (VB-Audio Virtual Cable)“ wählen, dort „CABLE Output“ als Mikrofon. VB-CABLE gibt es kostenlos bei vb-audio.com.";

    public override IReadOnlyList<(string Name, string AppId, string Color, float Fader)> DefaultApps { get; } = new[]
    {
        ("Discord", "Discord", "#3D7BE0", 0f),
        ("TeamSpeak", "ts3client_win64", "#B05FD6", 0f),
        ("Spotify", "Spotify", "#4FBF5A", -10f),
    };

    public override string SettingsLocation => @"%APPDATA%\MixDesk";

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public override bool AutostartEnabled
    {
        get
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("MixDesk") is string;
        }
        set
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("MixDesk", $"\"{Environment.ProcessPath}\" --tray");
            else k.DeleteValue("MixDesk", false);
        }
    }
}
