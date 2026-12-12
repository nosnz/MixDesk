using System;
using System.Collections.Generic;
using System.Linq;

namespace MixDesk.Audio;

public sealed class MixEngine : IDisposable
{
    public const int SampleRate = 48000;
    public const int BusCount = 8;
    /// <summary>Main, five headphone mixes, the stream feed (virtual cable) and a recording mix.</summary>
    public static readonly string[] BusLabels = { "MAIN", "HP1", "HP2", "HP3", "HP4", "HP5", "STR", "REC" };
    public static readonly string[] DefaultBusNames = { "Lautsprecher", "Kopfhörer 1", "Kopfhörer 2", "Kopfhörer 3", "Kopfhörer 4", "Kopfhörer 5", "Discord/Stream", "Aufnahme" };
    public const int StreamBus = 6, RecordBus = 7;

    static volatile int prefill = 144;
    /// <summary>Safety margin of the jitter buffer (on top of one capture packet), in frames.</summary>
    public static int PrefillFrames => prefill;
    public static int MarginMs => prefill * 1000 / SampleRate;

    public static void SetLatencyMs(int ms) => prefill = Math.Clamp(ms, 1, 60) * SampleRate / 1000;

    public readonly OutputBus[] Buses = BusLabels.Select((l, i) => new OutputBus(i, l)).ToArray();
    public readonly List<InputChannel> Channels = new();

    public volatile bool AnySolo;

    public InputChannel AddChannel()
    {
        var c = new InputChannel(this);
        lock (Channels) Channels.Add(c);
        return c;
    }

    public void RemoveChannel(InputChannel c)
    {
        lock (Channels) Channels.Remove(c);
        c.Dispose();
        UpdateSolo();
    }

    public void UpdateSolo()
    {
        lock (Channels) AnySolo = Channels.Any(c => c.Solo);
    }

    public void Dispose()
    {
        lock (Channels) { foreach (var c in Channels) c.Dispose(); Channels.Clear(); }
        foreach (var b in Buses) b.Dispose();
    }
}
