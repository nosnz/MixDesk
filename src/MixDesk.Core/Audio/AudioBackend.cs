using System;
using System.Collections.Generic;

namespace MixDesk.Audio;

public enum Flow { Render, Capture }

public enum SourceKind { None, Capture, Loopback, App, AllAppsExceptSelf }

public sealed record DeviceInfo(string Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>An app that plays audio. <see cref="Id"/> is what a channel stores (process name on Windows, binary on Linux).</summary>
public sealed record AppInfo(string Id, string Title);

/// <summary>One running capture: hands 48 kHz interleaved stereo float blocks to its callback until disposed.</summary>
public interface ICaptureStream : IDisposable
{
    string Status { get; }
    bool Running { get; }
    /// <summary>How often packets arrive, in ms.</summary>
    double PeriodMs { get; }
}

/// <summary>
/// Everything that talks to the operating system's audio: devices, app streams, capture, playback
/// and the "IM PULT" routing. The mixer, the view models and the UI only see this class.
/// </summary>
public abstract class AudioBackend
{
    static AudioBackend current = new NullBackend();
    /// <summary>The backend of this process; set once at startup.</summary>
    public static AudioBackend Current { get => current; set => current = value ?? new NullBackend(); }

    /// <summary>Device id meaning "whatever the system default is".</summary>
    public const string DefaultId = "default";

    /// <summary>"Windows" / "System": used in labels like "Windows-Standardausgabe".</summary>
    public abstract string SystemName { get; }

    // ---------- devices and apps ----------

    /// <summary>Active devices, sorted by name. Cached: must be cheap enough to call when a dropdown opens.</summary>
    public abstract List<DeviceInfo> ListDevices(Flow flow);
    public virtual void InvalidateDevices() { }
    /// <summary>Fills the device caches in the background so the first dropdown opens instantly.</summary>
    public virtual void Prefetch() { }
    public abstract List<AppInfo> ListApps();
    /// <summary>Concrete id of the current default playback device (for the first-run profile), or null.</summary>
    public abstract string? DefaultRenderDeviceId();

    public string? FindDevice(Flow flow, params string[] needles)
    {
        var all = ListDevices(flow);
        foreach (var n in needles)
        {
            var hit = all.Find(d => d.Name.Contains(n, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit.Id;
        }
        return null;
    }

    // ---------- streams ----------

    /// <summary>"PC-Sound": every app except MixDesk as one source.</summary>
    public abstract bool SupportsAllApps { get; }
    public virtual string AllAppsLabel => "PC-Sound: alle Apps außer MixDesk";
    public abstract ICaptureStream OpenCapture(SourceKind kind, string id, Action<float[], int> onData);
    /// <summary>
    /// Plays a bus on a device until disposed. The stream pulls its audio with <see cref="OutputBus.Render"/>
    /// and keeps <see cref="OutputBus.Status"/>, <see cref="OutputBus.Running"/> and <see cref="OutputBus.LatencyMs"/> current.
    /// </summary>
    public abstract IDisposable OpenRender(OutputBus bus, string deviceId);

    // ---------- "IM PULT": apps heard only through the console ----------

    public abstract bool SupportsAppRouting { get; }
    /// <summary>Finds or creates the silent device taken-over apps play to. Returns false (and a hint) when there is none.</summary>
    public abstract bool PrepareSilentSink(ISet<string> busDeviceIds, out string label);
    /// <summary>Sends the app's playback to the silent device.</summary>
    public abstract void TakeOverApp(string appId);
    /// <summary>Gives the app back to the system default device.</summary>
    public abstract void ReleaseApp(string appId);

    // ---------- defaults, texts, system integration ----------

    /// <summary>Device the STR (stream) mix plays to in the first-run profile (virtual cable), or null.</summary>
    public abstract string? StreamDeviceId();
    /// <summary>Setup page: is the virtual cable for Discord/OBS there?</summary>
    public abstract string StreamStatus { get; }
    /// <summary>Hint on the STR mix page.</summary>
    public abstract string StreamHint { get; }
    /// <summary>Apps in the first-run profile: (channel name, app id, colour, fader).</summary>
    public abstract IReadOnlyList<(string Name, string AppId, string Color, float Fader)> DefaultApps { get; }
    public abstract string SettingsLocation { get; }
    public abstract bool AutostartEnabled { get; set; }
    public virtual string AutostartLabel => "Mit " + SystemName + " starten (im Tray)";

    /// <summary>Called once when MixDesk exits (removes virtual devices it created).</summary>
    public virtual void Shutdown() { }
}

/// <summary>No audio at all (screenshot runs, unsupported systems).</summary>
public sealed class NullBackend : AudioBackend
{
    sealed class Dead : ICaptureStream
    {
        public string Status => "kein Audio-System";
        public bool Running => false;
        public double PeriodMs => 10;
        public void Dispose() { }
    }
    sealed class Nothing : IDisposable { public void Dispose() { } }

    public override string SystemName => "System";
    public override List<DeviceInfo> ListDevices(Flow flow) => new();
    public override List<AppInfo> ListApps() => new();
    public override string? DefaultRenderDeviceId() => null;
    public override bool SupportsAllApps => false;
    public override ICaptureStream OpenCapture(SourceKind kind, string id, Action<float[], int> onData) => new Dead();
    public override IDisposable OpenRender(OutputBus bus, string deviceId) { bus.Status = "kein Audio-System"; return new Nothing(); }
    public override bool SupportsAppRouting => false;
    public override bool PrepareSilentSink(ISet<string> busDeviceIds, out string label) { label = ""; return false; }
    public override void TakeOverApp(string appId) { }
    public override void ReleaseApp(string appId) { }
    public override string? StreamDeviceId() => null;
    public override string StreamStatus => "";
    public override string StreamHint => "";
    public override IReadOnlyList<(string Name, string AppId, string Color, float Fader)> DefaultApps => Array.Empty<(string, string, string, float)>();
    public override string SettingsLocation => "";
    public override bool AutostartEnabled { get => false; set { } }
}
