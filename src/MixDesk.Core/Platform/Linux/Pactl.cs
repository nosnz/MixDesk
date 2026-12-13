using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace MixDesk.Audio;

/// <summary>
/// Device lists, app streams and virtual devices through the `pactl` command (PulseAudio, or pipewire-pulse on
/// PipeWire systems). Its long text output is parsed with LC_ALL=C, which every version prints the same way.
/// </summary>
internal static class Pactl
{
    public sealed class Entry
    {
        public int Index;
        public readonly Dictionary<string, string> Fields = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Props = new(StringComparer.OrdinalIgnoreCase);
        public string Field(string key) => Fields.TryGetValue(key, out var v) ? v : "";
        public string Prop(string key) => Props.TryGetValue(key, out var v) ? v : "";
    }

    public static bool Available => Run(out _, "info");

    /// <summary>Runs pactl; false when it is missing, fails or hangs.</summary>
    public static bool Run(out string output, params string[] args)
    {
        output = "";
        try
        {
            var psi = new ProcessStartInfo("pactl")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["LC_ALL"] = "C";
            using var p = Process.Start(psi);
            if (p == null) return false;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(4000)) { try { p.Kill(); } catch { } return false; }
            output = stdout.Result;
            _ = stderr.Result;
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    static readonly Regex Header = new(@"^\S.*#(\d+)\s*$", RegexOptions.Compiled);
    static readonly Regex PropLine = new("^\t\t([^=]+?) = \"(.*)\"\\s*$", RegexOptions.Compiled);

    /// <summary>`pactl list sinks|sources|sink-inputs|modules` as entries with their fields and properties.</summary>
    public static List<Entry> List(string what)
    {
        var res = new List<Entry>();
        if (!Run(out var text, "list", what)) return res;
        Entry? cur = null;
        bool inProps = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var h = Header.Match(line);
            if (h.Success) { cur = new Entry { Index = int.Parse(h.Groups[1].Value) }; res.Add(cur); inProps = false; continue; }
            if (cur == null || line.Length == 0) continue;
            if (line.StartsWith("\t\t"))
            {
                if (!inProps) continue;
                var m = PropLine.Match(line);
                if (m.Success) cur.Props[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Replace("\\\"", "\"");
                continue;
            }
            if (line.StartsWith("\t") && !line.StartsWith("\t "))
            {
                int c = line.IndexOf(':');
                if (c < 0) continue;
                string key = line[1..c].Trim(), val = line[(c + 1)..].Trim();
                inProps = key == "Properties";
                if (!inProps) cur.Fields[key] = val;
            }
        }
        return res;
    }

    public static string? DefaultSink() => Run(out var s, "get-default-sink") ? s.Trim() : null;

    /// <summary>Loads a module; returns its index or -1.</summary>
    public static int LoadModule(params string[] args)
    {
        var all = new List<string> { "load-module" };
        all.AddRange(args);
        return Run(out var s, all.ToArray()) && int.TryParse(s.Trim(), out int idx) ? idx : -1;
    }

    public static void UnloadModule(int index) => Run(out _, "unload-module", index.ToString());

    public static bool MoveSinkInput(int index, string sink) => Run(out _, "move-sink-input", index.ToString(), sink);
}
