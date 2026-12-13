using System;
using System.Collections.Generic;
using System.Linq;
#if WPF
using System.Windows.Media;
#elif AVALONIA
using Avalonia;
using Avalonia.Media;
#endif
using MixDesk.Audio;

namespace MixDesk.ViewModels;

public sealed record SourceOption(SourceKind Kind, string Id, string Display, string Short)
{
    public override string ToString() => Display;
}

public sealed class SendVM : Observable
{
    readonly SendParams p;
    public ChannelVM Owner { get; }
    public BusVM Bus { get; }
    public SendVM(ChannelVM owner, BusVM bus, SendParams p) { Owner = owner; Bus = bus; this.p = p; }

    bool on; float level; bool pre;
    public bool On { get => on; set { Set(ref on, value, () => p.On = value); Owner.RaiseStrip(); } }
    public float Level { get => level; set { Set(ref level, value, () => p.LevelDb = value); Owner.RaiseStrip(); } }
    public bool Pre { get => pre; set => Set(ref pre, value, () => p.Pre = value); }
}

public sealed class BandVM : Observable
{
    readonly ChannelVM owner;
    readonly EqBand band;
    public int Index { get; }
    public string Label { get; }
#if WPF || AVALONIA
    public Color Color { get; }
#endif
    public BiquadType Type => band.Type;
    public bool HasQ => band.Type == BiquadType.Peak;
    public double MinFreq { get; }
    public double MaxFreq { get; }

    public BandVM(ChannelVM owner, int index, EqBand band)
    {
        this.owner = owner; this.band = band; Index = index;
        Label = new[] { "LF", "LM", "HM", "HF" }[index];
#if WPF || AVALONIA
        Color = new[] { Color.FromRgb(224, 92, 84), Color.FromRgb(232, 163, 58), Color.FromRgb(85, 196, 106), Color.FromRgb(90, 169, 240) }[index];
#endif
        (MinFreq, MaxFreq) = index switch { 0 => (30.0, 600.0), 1 => (80.0, 3000.0), 2 => (500.0, 12000.0), _ => (1500.0, 18000.0) };
        freq = band.Freq; q = band.Q;
    }

    float freq, gain, q;
    public float Freq { get => freq; set => Set(ref freq, Math.Clamp(value, (float)MinFreq, (float)MaxFreq), () => { band.Freq = freq; owner.Touch(); }); }
    public float Gain { get => gain; set => Set(ref gain, Math.Clamp(value, -15f, 15f), () => { band.GainDb = gain; owner.Touch(); }); }
    public float Q { get => q; set => Set(ref q, Math.Clamp(value, 0.3f, 8f), () => { band.Q = q; owner.Touch(); }); }
}

public sealed class ChannelVM : Observable
{
    public static readonly string[] Palette = { "#E0463E", "#E8A33A", "#E6D84A", "#4FBF5A", "#3FB8C9", "#3D7BE0", "#B05FD6", "#C9CDD2" };

    public InputChannel Engine { get; }
    readonly MainVM main;
    public IReadOnlyList<SendVM> Sends { get; }
    public IReadOnlyList<BandVM> Bands { get; }

    public ChannelVM(MainVM main, InputChannel engine)
    {
        this.main = main; Engine = engine;
        Sends = main.Buses.Select(b => new SendVM(this, b, engine.Sends[b.Index])).ToList();
        Bands = engine.Eq.Select((b, i) => new BandVM(this, i, b)).ToList();
    }

    /// <summary>Signals the DSP thread to recompute filter/dynamics coefficients and redraws curves.</summary>
    public void Touch() { Engine.ParamVersion++; Raise(nameof(CurveVersion)); }
    public int CurveVersion => Engine.ParamVersion;

    int number;
    public int Number { get => number; set => SetQuiet(ref number, value); }

    int page;
    /// <summary>Fader layer (0..3) this strip lives on.</summary>
    public int Page { get => page; set => Set(ref page, Math.Clamp(value, 0, MainVM.PageCount - 1)); }

    int slot = -1;
    /// <summary>Fixed strip position on its layer (0..11); strips keep their place, gaps are allowed. -1 = not placed yet.</summary>
    public int Slot { get => slot; set => Set(ref slot, value); }

    bool editingName;
    public bool IsEditingName { get => editingName; set => SetQuiet(ref editingName, value); }

    string name = "";
    public string Name { get => name; set => Set(ref name, value); }

    string color = Palette[0];
    public string ColorHex
    {
        get => color;
        set { if (Set(ref color, value)) { Raise("Accent"); Raise("AccentBrush"); Raise("LcdBrush"); } }
    }
#if WPF
    public Color Accent => (Color)ColorConverter.ConvertFromString(color);
    public Brush AccentBrush => new SolidColorBrush(Accent);
    public Brush LcdBrush
    {
        get
        {
            var c = Accent;
            // backlit LCD: brightest behind the middle of the glass, falling off to the edges
            Color K(double k) => Color.FromRgb((byte)Math.Min(255, c.R * k), (byte)Math.Min(255, c.G * k), (byte)Math.Min(255, c.B * k));
            var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
            b.GradientStops.Add(new GradientStop(K(0.48), 0));
            b.GradientStops.Add(new GradientStop(K(0.70), 0.45));
            b.GradientStops.Add(new GradientStop(K(0.58), 0.7));
            b.GradientStops.Add(new GradientStop(K(0.36), 1));
            b.Freeze();
            return b;
        }
    }
#elif AVALONIA
    public Color Accent => Color.Parse(color);
    public IBrush AccentBrush => new SolidColorBrush(Accent);
    public IBrush LcdBrush
    {
        get
        {
            var c = Accent;
            // backlit LCD: brightest behind the middle of the glass, falling off to the edges
            Color K(double k) => Color.FromRgb((byte)Math.Min(255, c.R * k), (byte)Math.Min(255, c.G * k), (byte)Math.Min(255, c.B * k));
            return new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(K(0.48), 0), new GradientStop(K(0.70), 0.45), new GradientStop(K(0.58), 0.7), new GradientStop(K(0.36), 1) },
            };
        }
    }
#endif

    SourceOption? source;
    public SourceOption? Source
    {
        get => source;
        set
        {
            if (value == null || Equals(source, value)) return;
            Set(ref source, value, () => Engine.SetSource(value.Kind, value.Id));
            Raise(nameof(SourceShort));
            Raise(nameof(IsApp));
            main.UpdateAppRouting();
        }
    }
    public string SourceShort => source?.Short ?? "—";
    public bool IsApp => source?.Kind == SourceKind.App;

    bool inDesk;
    /// <summary>
    /// "IM PULT": the app no longer plays to its own device but only through this channel,
    /// so fader, mute and EQ control what you hear. Turning it on with no send active opens MAIN.
    /// </summary>
    public bool InDesk
    {
        get => inDesk;
        set
        {
            if (!Set(ref inDesk, value)) return;
            if (value && !Sends.Any(s => s.On)) Sends[0].On = true;
            main.UpdateAppRouting();
        }
    }

    float trim; bool phase; bool hpfOn; float hpfFreq = 80;
    public float Trim { get => trim; set => Set(ref trim, value, () => Engine.TrimDb = value); }
    public bool Phase { get => phase; set => Set(ref phase, value, () => Engine.Phase = value); }
    public bool HpfOn { get => hpfOn; set => Set(ref hpfOn, value, () => { Engine.HpfOn = value; Touch(); }); }
    public float HpfFreq { get => hpfFreq; set => Set(ref hpfFreq, value, () => { Engine.HpfFreq = value; Touch(); }); }

    bool gateOn; float gateThr = -50, gateRel = 150;
    public bool GateOn { get => gateOn; set => Set(ref gateOn, value, () => { Engine.GateOn = value; Touch(); }); }
    public float GateThr { get => gateThr; set => Set(ref gateThr, value, () => { Engine.GateThr = value; Touch(); }); }
    public float GateRelease { get => gateRel; set => Set(ref gateRel, value, () => { Engine.GateRelease = value; Touch(); }); }

    bool compOn; float compThr = -18, compRatio = 3, compAtt = 10, compRel = 120, compMakeup;
    public bool CompOn { get => compOn; set => Set(ref compOn, value, () => { Engine.CompOn = value; Touch(); }); }
    public float CompThr { get => compThr; set => Set(ref compThr, value, () => { Engine.CompThr = value; Touch(); }); }
    public float CompRatio { get => compRatio; set => Set(ref compRatio, value, () => { Engine.CompRatio = value; Touch(); }); }
    public float CompAttack { get => compAtt; set => Set(ref compAtt, value, () => { Engine.CompAttack = value; Touch(); }); }
    public float CompRelease { get => compRel; set => Set(ref compRel, value, () => { Engine.CompRelease = value; Touch(); }); }
    public float CompMakeup { get => compMakeup; set => Set(ref compMakeup, value, () => { Engine.CompMakeup = value; Touch(); }); }

    bool eqOn = true;
    public bool EqOn { get => eqOn; set => Set(ref eqOn, value, () => { Engine.EqOn = value; Touch(); }); }

    float fader, pan; bool mute, solo;
    public float Fader { get => fader; set { Set(ref fader, value, () => Engine.FaderDb = value); RaiseStrip(); } }

    /// <summary>What the physical strip fader drives: channel level, or the send to the master mix when sends-on-fader is on.</summary>
    public float StripLevel
    {
        get => main.SofBus >= 0 ? Sends[main.SofBus].Level : fader;
        set { if (main.SofBus >= 0) { Sends[main.SofBus].Level = value; if (value > -79.9f) Sends[main.SofBus].On = true; } else Fader = value; }
    }
    public bool SofActive => main.SofBus >= 0;
    public bool SofSendOn => main.SofBus >= 0 && Sends[main.SofBus].On;
    public string StripCaption => main.SofBus >= 0 ? "SEND " + main.Buses[main.SofBus].Label : "";
    public void RaiseStrip() { Raise(nameof(StripLevel)); Raise(nameof(SofActive)); Raise(nameof(SofSendOn)); Raise(nameof(StripCaption)); }
    public float Pan { get => pan; set => Set(ref pan, value, () => Engine.Pan = value); }
    public bool Mute { get => mute; set => Set(ref mute, value, () => Engine.Mute = value); }
    public bool Solo { get => solo; set => Set(ref solo, value, () => { Engine.Solo = value; main.Engine.UpdateSolo(); }); }

    bool selected;
    public bool IsSelected { get => selected; set => SetQuiet(ref selected, value); }

    // meters
    double lvlL = -100, lvlR = -100, gr, inLvl = -100;
    bool gateOpen = true, sourceOk;
    string status = "";
    public double LevelL { get => lvlL; private set => SetQuiet(ref lvlL, value); }
    public double LevelR { get => lvlR; private set => SetQuiet(ref lvlR, value); }
    public double InputLevel { get => inLvl; private set => SetQuiet(ref inLvl, value); }
    public double GainReduction { get => gr; private set => SetQuiet(ref gr, value); }
    public bool GateOpen { get => gateOpen; private set => SetQuiet(ref gateOpen, value); }
    public bool SourceOk { get => sourceOk; private set => SetQuiet(ref sourceOk, value); }
    public string Status { get => status; private set => SetQuiet(ref status, value); }

    static double Decay(double shown, float peak) { double db = Db.ToDb(peak); return Math.Max(db, shown - 1.6); }

    public void Tick()
    {
        var e = Engine;
        float l = e.PeakL, r = e.PeakR, i = e.InPeak;
        e.PeakL = 0; e.PeakR = 0; e.InPeak = 0;
        LevelL = Math.Round(Decay(lvlL, l), 1);
        LevelR = Math.Round(Decay(lvlR, r), 1);
        InputLevel = Math.Round(Decay(inLvl, i), 1);
        GainReduction = Math.Round(Math.Max(e.GainReduction, gr - 0.8), 1);
        GateOpen = !gateOn || e.GateOpen;
        SourceOk = e.SourceRunning;
        Status = e.SourceStatus == "OK" ? "" : e.SourceStatus;
    }

    public ChannelState ToState() => new()
    {
        Name = Name, Page = page, Slot = slot, Color = ColorHex, SourceKind = source?.Kind ?? SourceKind.None, SourceId = source?.Id ?? "",
        Trim = trim, Phase = phase, HpfOn = hpfOn, HpfFreq = hpfFreq,
        GateOn = gateOn, GateThr = gateThr, GateRelease = gateRel,
        CompOn = compOn, CompThr = compThr, CompRatio = compRatio, CompAttack = compAtt, CompRelease = compRel, CompMakeup = compMakeup,
        EqOn = eqOn, Bands = Bands.Select(b => new BandState { Freq = b.Freq, Gain = b.Gain, Q = b.Q }).ToList(),
        Fader = fader, Pan = pan, Mute = mute, Solo = solo, InDesk = inDesk,
        Sends = Sends.Select(s => new SendState { On = s.On, Level = s.Level, Pre = s.Pre }).ToList(),
    };

    public void Apply(ChannelState s)
    {
        Name = s.Name; ColorHex = string.IsNullOrEmpty(s.Color) ? Palette[0] : s.Color;
        Trim = s.Trim; Phase = s.Phase; HpfOn = s.HpfOn; HpfFreq = s.HpfFreq;
        GateOn = s.GateOn; GateThr = s.GateThr; GateRelease = s.GateRelease;
        CompOn = s.CompOn; CompThr = s.CompThr; CompRatio = s.CompRatio; CompAttack = s.CompAttack; CompRelease = s.CompRelease; CompMakeup = s.CompMakeup;
        EqOn = s.EqOn;
        for (int i = 0; i < Bands.Count && i < s.Bands.Count; i++) { Bands[i].Freq = s.Bands[i].Freq; Bands[i].Gain = s.Bands[i].Gain; Bands[i].Q = s.Bands[i].Q; }
        Fader = s.Fader; Pan = s.Pan; Mute = s.Mute; Solo = s.Solo;
        for (int i = 0; i < Sends.Count && i < s.Sends.Count; i++) { Sends[i].On = s.Sends[i].On; Sends[i].Level = s.Sends[i].Level; Sends[i].Pre = s.Sends[i].Pre; }
        Source = main.FindOrAddSource(s.SourceKind, s.SourceId);
        // set the field directly: a loaded/recalled state must not open sends on its own
        if (inDesk != s.InDesk) { inDesk = s.InDesk; Raise(nameof(InDesk)); main.UpdateAppRouting(); }
        Touch();
    }
}
