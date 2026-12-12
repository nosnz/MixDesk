using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using MixDesk.Audio;
using NAudio.CoreAudioApi;

namespace MixDesk;

/// <summary>
/// `MixDesk.exe --latency out.txt [periodMs]`: injects clicks into a channel as if from a microphone with the given packet size,
/// routes them through a bus to VB-CABLE and times their arrival at CABLE Output. Inaudible (the cable is not a speaker).
/// Result = MixDesk buffering + output stream + cable; the microphone's own packet time comes on top.
/// </summary>
public static class LatencyTest
{
    public static void Run(string outFile, double periodMs)
    {
        var sb = new StringBuilder();
        try
        {
            var cableIn = Devices.FindByName(DataFlow.Render, "CABLE Input");
            var cableOut = Devices.FindByName(DataFlow.Capture, "CABLE Output");
            if (cableIn == null || cableOut == null) { File.WriteAllText(outFile, "VB-CABLE fehlt"); return; }

            using var engine = new MixEngine();
            MixEngine.SetLatencyMs(AppState.Load()?.LatencyMs ?? 3);
            var bus = engine.Buses[MixEngine.RecordBus];
            bus.SetDevice(cableIn);
            var src = engine.AddChannel();
            src.FallbackPeriodMs = periodMs;
            src.Sends[MixEngine.RecordBus].On = true;
            var probe = engine.AddChannel();
            var sw = Stopwatch.StartNew();
            var detections = new List<double>();
            double lastDetect = -1;
            probe.Tap += (buf, n) =>
            {
                double now = sw.Elapsed.TotalMilliseconds;
                for (int i = 0; i < n; i++)
                    if (Math.Abs(buf[i * 2]) > 0.3)
                    {
                        double t = now - (n - i) * 1000.0 / MixEngine.SampleRate; // time this sample was captured (approx.)
                        if (t - lastDetect > 100) { lock (detections) detections.Add(t); lastDetect = t; }
                        break;
                    }
            };
            // loopback of the bus device = what MixDesk hands to Windows (without the cable driver's own buffer)
            bool viaLoopback = Environment.GetCommandLineArgs().Contains("--loopback");
            if (viaLoopback) probe.SetSource(SourceKind.Loopback, cableIn); else probe.SetSource(SourceKind.Capture, cableOut);
            for (int i = 0; i < 40 && !(bus.Running && probe.SourceRunning); i++) Thread.Sleep(100);
            Thread.Sleep(500);
            sb.AppendLine($"bus: {bus.Status}, Ausgangs-Latenz {bus.LatencyMs} ms; probe: {probe.SourceStatus}; Sicherheitspuffer {MixEngine.MarginMs} ms; simulierte Mikro-Pakete {periodMs} ms");

            // inject packets of periodMs with a click every 300 ms
            int frames = (int)Math.Round(periodMs * MixEngine.SampleRate / 1000);
            var pkt = new float[frames * 2];
            var injected = new List<double>();
            var levels = new List<(int ring, int pad)>();
            double start = sw.Elapsed.TotalMilliseconds;
            long sent = 0;
            int clicks = 0;
            while (clicks < 12)
            {
                double due = start + sent * 1000.0 / MixEngine.SampleRate + periodMs;
                while (sw.Elapsed.TotalMilliseconds < due) Thread.SpinWait(200);
                Array.Clear(pkt);
                double pktStart = start + sent * 1000.0 / MixEngine.SampleRate;
                double nextClick = start + 200 + clicks * 300;
                if (nextClick >= pktStart && nextClick < pktStart + periodMs)
                {
                    int at = (int)((nextClick - pktStart) * MixEngine.SampleRate / 1000);
                    for (int k = 0; k < 24 && at + k < frames; k++) { pkt[(at + k) * 2] = 0.9f; pkt[(at + k) * 2 + 1] = 0.9f; }
                    // the packet is "captured" at the end of its period: that is when a real mic delivers it
                    injected.Add(nextClick);
                    clicks++;
                }
                src.Inject(pkt, frames);
                sent += frames;
                if (sent % (frames * 20) == 0) { var lv = bus.RingLevels(); lock (levels) levels.Add((lv.Length > 0 ? lv[0] : -1, bus.LastPadding)); }
            }
            Thread.Sleep(500);

            var lat = new List<double>();
            lock (detections)
                foreach (var inj in injected)
                {
                    var d = detections.FirstOrDefault(x => x > inj && x - inj < 400);
                    if (d > 0) lat.Add(d - inj);
                }
            if (levels.Count > 0) sb.AppendLine("Ring/Padding (Frames): " + string.Join("  ", levels.Select(l => l.ring + "/" + l.pad)));
            if (lat.Count == 0) sb.AppendLine("keine Klicks erkannt");
            else
            {
                lat.Sort();
                sb.AppendLine($"Durchlauf (Klick erzeugt -> " + (Environment.GetCommandLineArgs().Contains("--loopback") ? "Windows-Ausgang" : "Kabel-Ausgang") + $"): min {lat[0]:0.0} ms, median {lat[lat.Count / 2]:0.0} ms, max {lat[^1]:0.0} ms ({lat.Count}/{injected.Count} erkannt)");
            }
        }
        catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); }
        File.WriteAllText(outFile, sb.ToString());
    }
}
