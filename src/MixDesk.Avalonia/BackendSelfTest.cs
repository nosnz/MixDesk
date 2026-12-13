using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MixDesk.Audio;

namespace MixDesk;

/// <summary>
/// `MixDesk --selftest out.txt`: exercises the audio backend without a window and writes what it saw.
/// On Linux it plays a test tone through the console into MixDesk's own virtual devices (nobody hears it),
/// records an app stream and takes it over (IM PULT). Exit code 0 = every check passed.
/// </summary>
internal static class BackendSelfTest
{
    public static int Run(string outFile)
    {
        var sb = new StringBuilder();
        int failed = 0;
        void Check(string what, bool ok, string detail = "")
        {
            sb.AppendLine($"[{(ok ? "OK  " : "FAIL")}] {what}{(detail.Length > 0 ? ": " + detail : "")}");
            if (!ok) failed++;
        }

        var backend = AudioBackend.Current;
        Process? player = null;
        try
        {
            sb.AppendLine("backend: " + backend.GetType().Name);
            Check("audio system available", backend is not NullBackend);
            if (backend is NullBackend) return Finish();
            if (backend is LinuxBackend lb) lb.EnsureVirtualDevices();
            backend.InvalidateDevices();
            var outs = backend.ListDevices(Flow.Render);
            var ins = backend.ListDevices(Flow.Capture);
            sb.AppendLine("render devices: " + string.Join(" | ", outs.Select(d => d.Name + " <" + d.Id + ">")));
            sb.AppendLine("capture devices: " + string.Join(" | ", ins.Select(d => d.Name + " <" + d.Id + ">")));
            sb.AppendLine("default output: " + backend.DefaultRenderDeviceId());
            // on Windows the stream device is VB-CABLE, which Discord may be listening to: no test tone there
            if (backend is not LinuxBackend) return Finish();

            using var engine = new MixEngine();
            string? stream = backend.StreamDeviceId();
            Check("stream device", stream != null, stream ?? "");

            // tone -> REC bus -> stream device -> its microphone / monitor
            var bus = engine.Buses[MixEngine.RecordBus];
            bus.SetDevice(stream ?? "");
            var tone = engine.AddChannel();
            tone.Sends[MixEngine.RecordBus].On = true;
            tone.Sends[MixEngine.RecordBus].LevelDb = 0;
            string micId = backend is LinuxBackend ? LinuxBackend.StreamMic : backend.FindDevice(Flow.Capture, "CABLE Output") ?? "";
            var mic = engine.AddChannel(); mic.SetSource(SourceKind.Capture, micId);
            var mon = engine.AddChannel(); mon.SetSource(SourceKind.Loopback, stream ?? "");
            for (int i = 0; i < 50 && !(bus.Running && mic.SourceRunning && mon.SourceRunning); i++) Thread.Sleep(100);
            Check("bus plays", bus.Running, bus.Status + $", {bus.LatencyMs} ms");
            Check("stream microphone records", mic.SourceRunning, mic.SourceStatus);
            Check("stream monitor records", mon.SourceRunning, mon.SourceStatus);

            float pMic = 0, pMon = 0, pBus = 0;
            var buf = new float[480 * 2];
            double phase = 0;
            var sw = Stopwatch.StartNew();
            long sent = 0;
            while (sw.ElapsedMilliseconds < 3000)
            {
                // a 1 kHz tone at -6 dBFS, delivered in 10 ms packets like a microphone
                long due = sent * 1000 / MixEngine.SampleRate;
                if (sw.ElapsedMilliseconds < due) { Thread.Sleep(1); continue; }
                for (int i = 0; i < 480; i++)
                {
                    float v = 0.5f * (float)Math.Sin(phase); phase += 2 * Math.PI * 1000 / MixEngine.SampleRate;
                    buf[i * 2] = v; buf[i * 2 + 1] = v;
                }
                tone.Inject(buf, 480);
                sent += 480;
                if (sw.ElapsedMilliseconds > 1000)
                {
                    pMic = Math.Max(pMic, mic.InPeak); pMon = Math.Max(pMon, mon.InPeak); pBus = Math.Max(pBus, bus.PeakL);
                }
                mic.InPeak = 0; mon.InPeak = 0; bus.PeakL = 0;
            }
            Check("tone leaves the bus", Db.ToDb(pBus) > -12, $"{Db.ToDb(pBus):0.0} dB");
            Check("tone arrives at the stream microphone", Db.ToDb(pMic) > -20, $"{Db.ToDb(pMic):0.0} dB");
            Check("tone arrives at the stream monitor", Db.ToDb(pMon) > -20, $"{Db.ToDb(pMon):0.0} dB");
            engine.RemoveChannel(mic); engine.RemoveChannel(mon); engine.RemoveChannel(tone);
            bus.SetDevice("");

            if (backend is LinuxBackend linux)
            {
                // an app playing a tone: recorded per app, then taken over and given back
                string wav = Path.Combine(Path.GetTempPath(), "mixdesk-selftest.wav");
                WriteTone(wav, 20);
                player = StartPlayer(wav);
                Check("test player started (paplay)", player != null);
                if (player != null)
                {
                    AppInfo? app = null;
                    for (int i = 0; i < 50 && app == null; i++) { Thread.Sleep(100); app = backend.ListApps().FirstOrDefault(IsPlayer); }
                    sb.AppendLine("apps: " + string.Join(" | ", backend.ListApps().Select(a => a.Title + " <" + a.Id + ">")));
                    Check("app stream listed", app != null, app?.Id ?? "");
                    if (app != null)
                    {
                        var ch = engine.AddChannel(); ch.SetSource(SourceKind.App, app.Id);
                        Check("app recorded", Peak(ch, 2500) > -20, $"{Peak(ch, 1500):0.0} dB, {ch.SourceStatus}");
                        Check("silent device ready", backend.PrepareSilentSink(new System.Collections.Generic.HashSet<string>(), out var label), label);
                        backend.TakeOverApp(app.Id);
                        Thread.Sleep(500);
                        Check("app moved to the silent device", AppSink(app.Id) == LinuxBackend.SilentSink, AppSink(app.Id));
                        Check("app recorded after take-over", Peak(ch, 3000) > -20, $"{Peak(ch, 1500):0.0} dB, {ch.SourceStatus}");
                        backend.ReleaseApp(app.Id);
                        Thread.Sleep(500);
                        Check("app given back", AppSink(app.Id) != LinuxBackend.SilentSink, AppSink(app.Id));
                        engine.RemoveChannel(ch);
                    }
                }
                // PC-Sound: whatever plays to "MixDesk PC-Sound"
                var pc = engine.AddChannel(); pc.SetSource(SourceKind.AllAppsExceptSelf, "");
                for (int i = 0; i < 30 && !pc.SourceRunning; i++) Thread.Sleep(100);
                Check("PC-Sound records", pc.SourceRunning, pc.SourceStatus);
                engine.RemoveChannel(pc);
            }
        }
        catch (Exception ex) { Check("no exception", false, ex.ToString()); }
        finally
        {
            try { player?.Kill(); } catch { }
            backend.Shutdown();
        }
        if (backend is LinuxBackend)
        {
            Pactl.Run(out var left, "list", "short", "modules");
            Check("virtual devices removed on exit", !left.Contains("mixdesk_"), "");
        }
        return Finish();

        int Finish()
        {
            sb.AppendLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            File.WriteAllText(outFile, sb.ToString());
            Console.WriteLine(sb.ToString());
            return failed == 0 ? 0 : 1;
        }
    }

    // paplay is a link to pacat: the stream's binary is "pacat", its application name "paplay"
    static bool IsPlayer(AppInfo a) => a.Id is "pacat" or "paplay" || a.Title.Contains("paplay", StringComparison.OrdinalIgnoreCase);

    static double Peak(InputChannel ch, int ms)
    {
        float p = 0;
        var until = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < until) { Thread.Sleep(50); p = Math.Max(p, ch.InPeak); ch.InPeak = 0; }
        return Db.ToDb(p);
    }

    static string AppSink(string appId)
    {
        var sinks = Pactl.List("sinks");
        var si = Pactl.List("sink-inputs").FirstOrDefault(e => e.Prop("application.process.binary").Contains(appId, StringComparison.OrdinalIgnoreCase)
                                                              || e.Prop("application.name").Contains(appId, StringComparison.OrdinalIgnoreCase));
        if (si == null) return "(kein Stream)";
        return sinks.FirstOrDefault(s => s.Index.ToString() == si.Field("Sink"))?.Field("Name") ?? si.Field("Sink");
    }

    static Process? StartPlayer(string wav)
    {
        try
        {
            var psi = new ProcessStartInfo("paplay") { UseShellExecute = false, RedirectStandardError = true };
            psi.ArgumentList.Add(wav);
            return Process.Start(psi);
        }
        catch { return null; }
    }

    /// <summary>A 48 kHz stereo 16-bit WAV with a 440 Hz tone at -6 dBFS.</summary>
    static void WriteTone(string path, int seconds)
    {
        int frames = 48000 * seconds;
        using var w = new BinaryWriter(File.Create(path));
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + frames * 4); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(48000 * 4); w.Write((short)4); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(frames * 4);
        for (int i = 0; i < frames; i++)
        {
            short v = (short)(16384 * Math.Sin(2 * Math.PI * 440 * i / 48000.0));
            w.Write(v); w.Write(v);
        }
    }
}
