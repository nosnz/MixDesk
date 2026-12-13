using System;
using System.Collections.Generic;
using System.Linq;
#if WPF
using System.Windows.Media;
#elif AVALONIA
using Avalonia.Media;
#endif
using MixDesk.Audio;

namespace MixDesk.ViewModels;

public sealed class BusVM : Observable
{
    public static readonly string[] Colors = { "#D9DDE2", "#55C46A", "#55C46A", "#55C46A", "#55C46A", "#55C46A", "#E8A33A", "#E8A33A" };
    public bool IsHeadphone => Index is >= 1 and <= 5;

    public OutputBus Engine { get; }
    readonly MainVM main;
    public int Index => Engine.Index;
    public string Label => Engine.Label;
    public bool IsVirtual => Index == MixEngine.StreamBus;
#if WPF
    public Color Accent => (Color)ColorConverter.ConvertFromString(Colors[Index]);
    public Brush AccentBrush => new SolidColorBrush(Accent);
#elif AVALONIA
    public Color Accent => Color.Parse(Colors[Index]);
    public IBrush AccentBrush => new SolidColorBrush(Accent);
#endif

    public BusVM(MainVM main, OutputBus engine) { this.main = main; Engine = engine; }

    string name = "";
    public string Name { get => name; set => Set(ref name, value); }

    DeviceInfo? device;
    public DeviceInfo? Device
    {
        get => device;
        set
        {
            if (value == null || Equals(device, value)) return;
            Set(ref device, value, () => Engine.SetDevice(value.Id));
            Raise(nameof(DeviceShort));
        }
    }
    public string DeviceShort
    {
        get
        {
            if (device == null || device.Id == "") return "nicht belegt";
            if (device.Id == AudioBackend.DefaultId) return AudioBackend.Current.SystemName + "-Standard";
            var n = device.Name;
            int p = n.IndexOf(" (", StringComparison.Ordinal);
            if (p <= 0) return n;
            string head = n[..p], inner = n.EndsWith(")") ? n[(p + 2)..^1] : n;
            return head is "Kopfhörer" or "Lautsprecher" or "Headphones" or "Speakers" or "Line" ? head + " · " + inner : head;
        }
    }

    float fader; bool mute, limiter = true;
    public float Fader { get => fader; set => Set(ref fader, value, () => Engine.FaderDb = value); }
    public bool Mute { get => mute; set => Set(ref mute, value, () => Engine.Mute = value); }
    public bool Limiter { get => limiter; set => Set(ref limiter, value, () => Engine.LimiterOn = value); }

    bool selected, isMaster;
    public bool IsSelected { get => selected; set => SetQuiet(ref selected, value); }
    public bool IsMaster { get => isMaster; set => SetQuiet(ref isMaster, value); }

    /// <summary>Every channel's send to this bus (for the bus page).</summary>
    public IEnumerable<SendVM> IncomingSends => main.Channels.Select(c => c.Sends[Index]).ToList();
    public void RefreshSends() => Raise(nameof(IncomingSends));

    double lvlL = -100, lvlR = -100;
    bool running; string status = ""; int latency;
    public double LevelL { get => lvlL; private set => SetQuiet(ref lvlL, value); }
    public double LevelR { get => lvlR; private set => SetQuiet(ref lvlR, value); }
    public bool Running { get => running; private set => SetQuiet(ref running, value); }
    public string Status { get => status; private set => SetQuiet(ref status, value); }
    public int LatencyMs { get => latency; private set => SetQuiet(ref latency, value); }

    public void Tick()
    {
        var e = Engine;
        float l = e.PeakL, r = e.PeakR; e.PeakL = 0; e.PeakR = 0;
        LevelL = Math.Round(Math.Max(Db.ToDb(l), lvlL - 1.6), 1);
        LevelR = Math.Round(Math.Max(Db.ToDb(r), lvlR - 1.6), 1);
        Running = e.Running;
        Status = e.Status == "OK" ? "läuft" : e.Status;
        LatencyMs = e.LatencyMs;
    }

    public BusState ToState() => new() { Name = Name, DeviceId = device?.Id ?? "", Fader = fader, Mute = mute, Limiter = limiter };

    public void Apply(BusState s, bool withDevice)
    {
        Name = s.Name; Fader = s.Fader; Mute = s.Mute; Limiter = s.Limiter;
        if (withDevice) Device = main.FindOrAddDevice(s.DeviceId);
    }
}

public sealed class SceneVM : Observable
{
    public int Index { get; }
    public SceneVM(int i) { Index = i; }
    public string Number => (Index + 1).ToString();
    bool has, current;
    string name = "";
    public bool HasData { get => has; set => SetQuiet(ref has, value); }
    public bool IsCurrent { get => current; set => SetQuiet(ref current, value); }
    public string Name { get => name; set => SetQuiet(ref name, value); }
}

public sealed class PageVM : Observable
{
    public int Index { get; }
    public PageVM(int i) { Index = i; }
    public string Range => $"CH {Index * MainVM.PageSize + 1}–{(Index + 1) * MainVM.PageSize}";
    string name = "";
    bool current; int count;
    public string Name { get => name; set => Set(ref name, value); }
    public bool IsCurrent { get => current; set => SetQuiet(ref current, value); }
    public int Count { get => count; set { SetQuiet(ref count, value); Raise(nameof(CountText)); } }
    public string CountText => count + " / " + MainVM.PageSize;
}
/// <summary>One of the 8 physical strip positions; its channel changes with the layer, so faders can travel.</summary>
public sealed class SlotVM : Observable
{
    public int Index { get; }
    public SlotVM(int i) { Index = i; }
    ChannelVM? channel;
    public ChannelVM? Channel { get => channel; set => SetQuiet(ref channel, value); }
    int number;
    /// <summary>Strip number printed under the fader for the current layer.</summary>
    public int Number { get => number; set => SetQuiet(ref number, value); }
}