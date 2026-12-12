using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MixDesk.Audio;
using NAudio.CoreAudioApi;

namespace MixDesk;

/// <summary>`MixDesk.exe --selftest out.txt`: opens every kind of source for a few seconds and writes what it saw. Plays nothing.</summary>
public static class SelfTest
{
    public static void Run(string outFile)
    {
        var sb = new StringBuilder();
        try
        {
            sb.AppendLine("Capture devices:"); foreach (var d in Devices.List(DataFlow.Capture)) sb.AppendLine("  " + d.Name);
            sb.AppendLine("Render devices:"); foreach (var d in Devices.List(DataFlow.Render)) sb.AppendLine("  " + d.Name);
            using (var en = new MMDeviceEnumerator())
            {
                foreach (var (flow, role) in new[] { (DataFlow.Render, Role.Multimedia), (DataFlow.Render, Role.Communications), (DataFlow.Capture, Role.Multimedia), (DataFlow.Capture, Role.Communications) })
                    try { sb.AppendLine($"default {flow}/{role}: {en.GetDefaultAudioEndpoint(flow, role).FriendlyName}"); } catch { }
            }
            var apps = AppSessions.List();
            sb.AppendLine("Audio apps: " + string.Join(", ", apps.Select(a => a.ProcessName + " (" + a.Title + ")")));

            using var engine = new MixEngine();
            // what a running MixDesk sends into VB-CABLE (= what Discord hears)
            var cableOut = Devices.FindByName(DataFlow.Capture, "CABLE Output");
            if (cableOut != null)
            {
                var cab = engine.AddChannel(); cab.SetSource(SourceKind.Capture, cableOut);
                float pc = 0;
                for (int i = 0; i < 30; i++) { Thread.Sleep(100); pc = Math.Max(pc, cab.InPeak); cab.InPeak = 0; }
                sb.AppendLine($"CABLE Output (Discord hears): {cab.SourceStatus} peak {Db.ToDb(pc):0.0} dB");
                engine.RemoveChannel(cab);
            }
            var mic = engine.AddChannel(); mic.SetSource(SourceKind.Capture, Devices.FindByName(DataFlow.Capture, "RØDE", "RODE") ?? Devices.DefaultId);
            var desk = engine.AddChannel(); desk.SetSource(SourceKind.Loopback, Devices.DefaultId);
            var all = engine.AddChannel(); all.SetSource(SourceKind.AllAppsExceptSelf, "");
            InputChannel? app = null;
            if (apps.Count > 0) { app = engine.AddChannel(); app.SetSource(SourceKind.App, apps[0].ProcessName); }
            float pm = 0, pd = 0, pa = 0, pp = 0;
            for (int i = 0; i < 30; i++)
            {
                Thread.Sleep(100);
                pm = Math.Max(pm, mic.InPeak); pd = Math.Max(pd, desk.InPeak); pa = Math.Max(pa, all.InPeak); if (app != null) pp = Math.Max(pp, app.InPeak);
            }
            sb.AppendLine($"mic: {mic.SourceStatus} peak {Db.ToDb(pm):0.0} dB");
            sb.AppendLine($"default loopback: {desk.SourceStatus} peak {Db.ToDb(pd):0.0} dB");
            sb.AppendLine($"all apps except self: {all.SourceStatus} peak {Db.ToDb(pa):0.0} dB");
            if (app != null) sb.AppendLine($"app {apps[0].ProcessName}: {app.SourceStatus} peak {Db.ToDb(pp):0.0} dB");

            // render path: open default output with a silent bus
            engine.Buses[0].SetDevice(Devices.DefaultId);
            Thread.Sleep(800);
            sb.AppendLine($"bus A1 default out: {engine.Buses[0].Status} latency {engine.Buses[0].LatencyMs} ms");
            engine.Buses[0].SetDevice("");

            // end-to-end: mic -> bus B2 on a silent virtual render device -> loopback of that device
            foreach (var name in new[] { "Steam Streaming Speakers", "Voicemeeter AUX Input" })
            {
                var sink = Devices.FindByName(DataFlow.Render, name);
                if (sink == null) continue;
                var bus = engine.Buses[MixEngine.RecordBus];
                bus.SetDevice(sink);
                mic.Sends[MixEngine.RecordBus].On = true; mic.Sends[MixEngine.RecordBus].LevelDb = 0;
                var probe = engine.AddChannel(); probe.SetSource(SourceKind.Loopback, sink);
                float pb = 0, pi = 0, pbus = 0;
                for (int i = 0; i < 30; i++)
                {
                    Thread.Sleep(100);
                    pb = Math.Max(pb, probe.InPeak); pi = Math.Max(pi, mic.PeakL); pbus = Math.Max(pbus, bus.PeakL);
                    probe.InPeak = 0; mic.PeakL = 0; bus.PeakL = 0;
                }
                sb.AppendLine($"route mic -> '{name}': bus {bus.Status}, mic post {Db.ToDb(pi):0.0} dB, bus {Db.ToDb(pbus):0.0} dB, arrived at device {Db.ToDb(pb):0.0} dB");
                mic.Sends[MixEngine.RecordBus].On = false;
                engine.RemoveChannel(probe);
                bus.SetDevice("");
                break;
            }
        }
        catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); }
        File.WriteAllText(outFile, sb.ToString());
    }
}
