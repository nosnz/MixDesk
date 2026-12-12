using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NAudio.CoreAudioApi;

namespace MixDesk.Audio;

public sealed record DeviceInfo(string Id, string Name)
{
    public override string ToString() => Name;
}

public static class Devices
{
    public const string DefaultId = "default";

    // Reading every endpoint's name opens its property store, which takes ~50 ms per device
    // (a second for 18 playback devices with Voicemeeter installed). The lists are therefore cached
    // and dropped only when Windows reports a device change.
    static readonly object gate = new();
    static List<DeviceInfo>? renderCache, captureCache;
    static MMDeviceEnumerator? watcher;
    static ChangeWatcher? watcherClient;

    public static List<DeviceInfo> List(DataFlow flow)
    {
        EnsureWatcher();
        lock (gate)
        {
            var cached = flow == DataFlow.Render ? renderCache : captureCache;
            if (cached != null) return cached.ToList();
        }
        var list = Enumerate(flow);
        lock (gate)
        {
            if (flow == DataFlow.Render) renderCache = list; else captureCache = list;
        }
        return list.ToList();
    }

    /// <summary>Fills both caches in the background so the first dropdown opens instantly.</summary>
    public static void Prefetch() => System.Threading.Tasks.Task.Run(() => { List(DataFlow.Render); List(DataFlow.Capture); });

    static List<DeviceInfo> Enumerate(DataFlow flow)
    {
        var list = new List<DeviceInfo>();
        try
        {
            using var e = new MMDeviceEnumerator();
            foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                try { list.Add(new DeviceInfo(d.ID, d.FriendlyName)); } catch { }
                d.Dispose();
            }
        }
        catch { }
        return list.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void Invalidate()
    {
        lock (gate) { renderCache = null; captureCache = null; }
    }

    static void EnsureWatcher()
    {
        if (watcher != null) return;
        lock (gate)
        {
            if (watcher != null) return;
            try
            {
                var e = new MMDeviceEnumerator();
                watcherClient = new ChangeWatcher();
                e.RegisterEndpointNotificationCallback(watcherClient);
                watcher = e;
            }
            catch { watcher = new MMDeviceEnumerator(); }
        }
    }

    sealed class ChangeWatcher : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Invalidate();
        public void OnDeviceAdded(string pwstrDeviceId) => Invalidate();
        public void OnDeviceRemoved(string deviceId) => Invalidate();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) { }
        public void OnPropertyValueChanged(string pwstrDeviceId, NAudio.CoreAudioApi.PropertyKey key)
        {
            // only a renamed device matters (PKEY_Device_FriendlyName); volume and format changes fire here constantly
            if (key.formatId == new Guid("a45c254e-df1c-4efd-8020-67d146a850e0") && key.propertyId == 14) Invalidate();
        }
    }

    public static MMDevice? Resolve(MMDeviceEnumerator e, DataFlow flow, string id)
    {
        try
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id == DefaultId) return e.GetDefaultAudioEndpoint(flow, flow == DataFlow.Capture ? Role.Communications : Role.Multimedia);
            var d = e.GetDevice(id);
            return d.State == DeviceState.Active ? d : null;
        }
        catch { return null; }
    }

    public static string? FindByName(DataFlow flow, params string[] needles)
    {
        var all = List(flow);
        foreach (var n in needles)
        {
            var hit = all.FirstOrDefault(d => d.Name.Contains(n, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit.Id;
        }
        return null;
    }
}

public sealed record AppInfo(string ProcessName, string Title);

public static class AppSessions
{
    /// <summary>Processes that currently own an audio session on any render device.</summary>
    public static List<AppInfo> List()
    {
        var map = new Dictionary<string, AppInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, _) in Sessions())
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                string name = p.ProcessName;
                if (name.Equals("MixDesk", StringComparison.OrdinalIgnoreCase)) continue;
                string title = name;
                try { if (!string.IsNullOrWhiteSpace(p.MainModule?.FileVersionInfo.FileDescription)) title = p.MainModule!.FileVersionInfo.FileDescription!; } catch { }
                map.TryAdd(name, new AppInfo(name, title));
            }
            catch { }
        }
        return map.Values.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static IEnumerable<(int pid, bool active)> Sessions()
    {
        var res = new List<(int, bool)>();
        try
        {
            using var e = new MMDeviceEnumerator();
            foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                try
                {
                    var s = d.AudioSessionManager.Sessions;
                    for (int i = 0; i < s.Count; i++)
                    {
                        var ss = s[i];
                        if (ss.IsSystemSoundsSession) continue;
                        int pid = (int)ss.GetProcessID;
                        if (pid > 0) res.Add((pid, ss.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive));
                    }
                }
                catch { }
                d.Dispose();
            }
        }
        catch { }
        return res;
    }

    /// <summary>PID to capture for a process name: prefers the process that owns an (active) audio session.</summary>
    public static int FindPid(string processName)
    {
        if (string.IsNullOrEmpty(processName)) return 0;
        int best = 0;
        foreach (var (pid, active) in Sessions())
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (!p.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase)) continue;
                if (active) return pid;
                if (best == 0) best = pid;
            }
            catch { }
        }
        if (best != 0) return best;
        var procs = Process.GetProcessesByName(processName);
        try
        {
            // fall back to the oldest one (usually the root of the tree)
            return procs.OrderBy(p => { try { return p.StartTime; } catch { return DateTime.MaxValue; } }).Select(p => p.Id).FirstOrDefault();
        }
        finally { foreach (var p in procs) p.Dispose(); }
    }
}
