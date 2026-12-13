using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using MixDesk.Audio;
using MixDesk.ViewModels;

namespace MixDesk.Controls;

/// <summary>Segmented LED meter with peak hold. Stereo, mono, or gain-reduction (top-down, amber).</summary>
public sealed class LedMeter : Control
{
    public static readonly StyledProperty<double> LevelLProperty = AvaloniaProperty.Register<LedMeter, double>(nameof(LevelL), -100);
    public static readonly StyledProperty<double> LevelRProperty = AvaloniaProperty.Register<LedMeter, double>(nameof(LevelR), -100);
    public static readonly StyledProperty<bool> StereoProperty = AvaloniaProperty.Register<LedMeter, bool>(nameof(Stereo), true);
    public static readonly StyledProperty<bool> GainReductionProperty = AvaloniaProperty.Register<LedMeter, bool>(nameof(GainReduction));

    public double LevelL { get => GetValue(LevelLProperty); set => SetValue(LevelLProperty, value); }
    public double LevelR { get => GetValue(LevelRProperty); set => SetValue(LevelRProperty, value); }
    public bool Stereo { get => GetValue(StereoProperty); set => SetValue(StereoProperty, value); }
    public bool GainReduction { get => GetValue(GainReductionProperty); set => SetValue(GainReductionProperty, value); }

    static LedMeter() => AffectsRender<LedMeter>(LevelLProperty, LevelRProperty, StereoProperty, GainReductionProperty);

    const double MinDb = -60, MaxDb = 0, GrMax = 24;
    static readonly Color Green = Color.FromRgb(76, 195, 95), Yellow = Color.FromRgb(227, 195, 65), Red = Color.FromRgb(229, 72, 63), Amber = Color.FromRgb(232, 163, 58);
    static readonly IBrush Bg = Gfx.Brush(255, 5, 6, 8);
    static readonly IPen BgEdge = Gfx.PenB(255, 34, 36, 40, 1);
    static readonly IBrush[] OnBrushes = new IBrush[4], OffBrushes = new IBrush[4], GlowBrushes = new IBrush[4], HotBrushes = new IBrush[4], SpillBrushes = new IBrush[4];

    static void InitBrushes()
    {
        if (OnBrushes[0] != null) return;
        var cols = new[] { Green, Yellow, Red, Amber };
        for (int i = 0; i < 4; i++)
        {
            OnBrushes[i] = Gfx.Brush(cols[i]);
            GlowBrushes[i] = Gfx.Brush(Gfx.WithAlpha(cols[i], 40));
            SpillBrushes[i] = Gfx.Brush(Gfx.WithAlpha(cols[i], 7));
            HotBrushes[i] = Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(cols[i], Colors.White, 0.6), 150));
            OffBrushes[i] = Gfx.Brush(Gfx.Mix(Color.FromRgb(10, 12, 14), cols[i], 0.13));
        }
    }

    readonly double[] hold = { -100, -100 };
    readonly long[] holdT = new long[2];

    int ColorIndex(double db) => GainReduction ? 3 : db > -3 ? 2 : db > -15 ? 1 : 0;

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, Stereo ? 14 : 7), Math.Min(s.Height, 100));

    public override void Render(DrawingContext dc)
    {
        InitBrushes();
        double w = Bounds.Width, h = Bounds.Height;
        if (h < 10) return;
        dc.DrawRectangle(Bg, BgEdge, new Rect(0.5, 0.5, w - 1, h - 1));
        int chans = Stereo ? 2 : 1;
        const double seg = 3, gap = 1.2;
        int n = Math.Max(4, (int)((h - 4) / (seg + gap)));
        double colW = (w - 3 - (chans - 1) * 1.5) / chans;
        long now = Environment.TickCount64;
        for (int ch = 0; ch < chans; ch++)
        {
            double lvl = ch == 0 ? LevelL : LevelR;
            double frac = GainReduction ? Math.Clamp(lvl / GrMax, 0, 1) : Math.Clamp((lvl - MinDb) / (MaxDb - MinDb), 0, 1);
            int lit = (int)Math.Round(frac * n);
            if (!GainReduction)
            {
                if (lvl >= hold[ch]) { hold[ch] = lvl; holdT[ch] = now; }
                else if (now - holdT[ch] > 1500) hold[ch] = Math.Max(lvl, hold[ch] - 1.0);
            }
            int holdSeg = GainReduction ? -1 : (int)Math.Round(Math.Clamp((hold[ch] - MinDb) / (MaxDb - MinDb), 0, 1) * n) - 1;
            double x = 1.5 + ch * (colW + 1.5);
            for (int i = 0; i < n; i++)
            {
                double db = GainReduction ? (i + 0.5) / n * GrMax : MinDb + (i + 0.5) / n * (MaxDb - MinDb);
                int ci = ColorIndex(db);
                bool on = i < lit || i == holdSeg && holdSeg > 0;
                double y = GainReduction ? 2 + i * (seg + gap) : h - 2 - (i + 1) * (seg + gap) + gap;
                if (on)
                {
                    dc.DrawRectangle(SpillBrushes[ci], null, new Rect(x - 5, y - 2, colW + 10, seg + 4));
                    dc.DrawRectangle(GlowBrushes[ci], null, new Rect(x - 1, y - 1, colW + 2, seg + 2));
                    dc.DrawRectangle(OnBrushes[ci], null, new Rect(x, y, colW, seg));
                    dc.DrawRectangle(HotBrushes[ci], null, new Rect(x + colW * 0.2, y + 0.6, colW * 0.6, seg - 1.2));
                }
                else dc.DrawRectangle(OffBrushes[ci], null, new Rect(x, y, colW, seg));
            }
        }
    }
}

/// <summary>Base for drawings of a channel that redraw when one of its properties changes.</summary>
public abstract class ChannelView : Control
{
    public static readonly StyledProperty<ChannelVM?> ChannelProperty = AvaloniaProperty.Register<ChannelView, ChannelVM?>(nameof(Channel));
    public ChannelVM? Channel { get => GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }

    static ChannelView()
    {
        ChannelProperty.Changed.AddClassHandler<ChannelView>((v, e) =>
        {
            if (e.OldValue is ChannelVM o) o.PropertyChanged -= v.OnVm;
            if (e.NewValue is ChannelVM n) n.PropertyChanged += v.OnVm;
            v.InvalidateVisual();
        });
    }

    void OnVm(object? s, PropertyChangedEventArgs e) { if (Redraws(e.PropertyName)) InvalidateVisual(); }
    protected abstract bool Redraws(string? property);

    protected static double Response(ChannelVM c, double f)
    {
        double sum = 0;
        if (c.HpfOn) sum += Biquad.ResponseDb(BiquadType.HighPass, MixEngine.SampleRate, c.HpfFreq, 0, 0.707, f);
        if (c.EqOn)
            foreach (var b in c.Bands)
                if (Math.Abs(b.Gain) > 0.05) sum += Biquad.ResponseDb(b.Type, MixEngine.SampleRate, b.Freq, b.Gain, b.Q, f);
        return sum;
    }
}

/// <summary>Frequency-response display of HPF + 4-band EQ with draggable band handles.</summary>
public sealed class EqGraph : ChannelView
{
    const double FMin = 20, FMax = 20000, GMax = 18;
    static readonly IBrush Bg = Gfx.Brush(255, 15, 18, 22);
    static readonly IPen Frame = Gfx.PenB(255, 38, 42, 48, 1);
    static readonly IPen Grid = Gfx.PenB(255, 31, 35, 41, 1);
    static readonly IPen GridZero = Gfx.PenB(255, 58, 63, 70, 1);
    static readonly IBrush Lbl = Gfx.Brush(255, 90, 104, 120);

    public EqGraph() { Cursor = new Cursor(StandardCursorType.Cross); ClipToBounds = true; }

    protected override bool Redraws(string? p) => p is nameof(ChannelVM.CurveVersion) or nameof(ChannelVM.ColorHex) or nameof(ChannelVM.EqOn) or nameof(ChannelVM.HpfOn);

    Rect Plot => new(26, 6, Math.Max(1, Bounds.Width - 32), Math.Max(1, Bounds.Height - 22));
    double X(double f) { var p = Plot; return p.Left + Math.Log(f / FMin) / Math.Log(FMax / FMin) * p.Width; }
    double F(double x) { var p = Plot; return FMin * Math.Pow(FMax / FMin, Math.Clamp((x - p.Left) / p.Width, 0, 1)); }
    double Y(double g) { var p = Plot; return p.Top + (GMax - g) / (2 * GMax) * p.Height; }
    double G(double y) { var p = Plot; return GMax - (y - p.Top) / p.Height * 2 * GMax; }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Bg, Frame, new Rect(0.5, 0.5, w - 1, h - 1));
        var p = Plot;
        foreach (var f in new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 })
        {
            double x = X(f);
            dc.DrawLine(Grid, new Point(x, p.Top), new Point(x, p.Bottom));
            var t = Gfx.Text(f >= 1000 ? (f / 1000) + "k" : f.ToString(), 8.5, Lbl, Gfx.FaceCond);
            dc.DrawText(t, new Point(Math.Clamp(x - t.Width / 2, p.Left, p.Right - t.Width), p.Bottom + 3));
        }
        foreach (var g in new double[] { 12, 6, 0, -6, -12 })
        {
            double y = Y(g);
            dc.DrawLine(g == 0 ? GridZero : Grid, new Point(p.Left, y), new Point(p.Right, y));
            var t = Gfx.Text((g > 0 ? "+" : "") + g, 8.5, Lbl, Gfx.FaceCond);
            dc.DrawText(t, new Point(p.Left - t.Width - 4, y - t.Height / 2));
        }
        var c = Channel;
        if (c == null) return;

        int n = Math.Max(60, (int)(p.Width / 3));
        var line = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var lc = line.Open())
        using (var fc = fill.Open())
        {
            fc.BeginFigure(new Point(p.Left, Y(0)), true);
            for (int i = 0; i <= n; i++)
            {
                double x = p.Left + p.Width * i / n;
                double y = Math.Clamp(Y(Response(c, F(x))), p.Top - 4, p.Bottom + 4);
                if (i == 0) lc.BeginFigure(new Point(x, y), false); else lc.LineTo(new Point(x, y));
                fc.LineTo(new Point(x, y));
            }
            fc.LineTo(new Point(p.Right, Y(0)));
            fc.EndFigure(true);
            lc.EndFigure(false);
        }
        var acc = Color.FromRgb(90, 169, 240);
        bool on = c.EqOn || c.HpfOn;
        dc.DrawGeometry(Gfx.Brush(Gfx.WithAlpha(acc, (byte)(on ? 34 : 12))), null, fill);
        dc.DrawGeometry(null, Gfx.Pen(on ? Color.FromRgb(225, 230, 236) : Color.FromRgb(90, 95, 102), 1.6), line);

        foreach (var b in c.Bands)
        {
            var pt = new Point(X(b.Freq), Y(b.Gain));
            var col = c.EqOn ? b.Color : Gfx.Mix(b.Color, Colors.Gray, 0.7);
            dc.DrawEllipse(Gfx.Brush(255, 12, 16, 22), Gfx.Pen(col, b == dragBand ? 2.5 : 1.6), pt, 7.5, 7.5);
            var t = Gfx.Text((b.Index + 1).ToString(), 9, Gfx.Brush(col), Gfx.FaceBold);
            dc.DrawText(t, new Point(pt.X - t.Width / 2, pt.Y - t.Height / 2));
        }
        if (c.HpfOn)
        {
            var t = Gfx.Text("HPF " + Gfx.FormatValue("hz", c.HpfFreq), 9, Gfx.Brush(acc), Gfx.FaceBold);
            dc.DrawText(t, new Point(Math.Min(X(c.HpfFreq) + 4, p.Right - t.Width), p.Bottom - t.Height - 2));
        }
    }

    BandVM? dragBand;

    BandVM? Hit(Point pt)
    {
        var c = Channel; if (c == null) return null;
        BandVM? best = null; double bd = 16;
        foreach (var b in c.Bands)
        {
            var v = new Point(X(b.Freq), Y(b.Gain)) - pt;
            double d = Math.Sqrt(v.X * v.X + v.Y * v.Y);
            if (d < bd) { bd = d; best = b; }
        }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var b = Hit(e.GetPosition(this));
        if (b == null) return;
        if (e.ClickCount == 2) { b.Gain = 0; return; }
        dragBand = b; e.Pointer.Capture(this); InvalidateVisual();
        if (Channel != null && !Channel.EqOn) Channel.EqOn = true;
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (dragBand == null) return;
        var pt = e.GetPosition(this);
        dragBand.Freq = (float)Math.Round(F(pt.X));
        double g = G(pt.Y);
        dragBand.Gain = (float)Math.Round(Math.Abs(g) < 0.4 ? 0 : g, 1);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { dragBand = null; e.Pointer.Capture(null); InvalidateVisual(); }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var b = Hit(e.GetPosition(this));
        if (b == null || !b.HasQ) return;
        b.Q = (float)Math.Round(b.Q * (e.Delta.Y > 0 ? 1.12 : 1 / 1.12), 2);
        e.Handled = true;
    }
}

/// <summary>Compressor transfer curve with live input dot.</summary>
public sealed class CompGraph : ChannelView
{
    static readonly IBrush Bg = Gfx.Brush(255, 15, 18, 22);
    static readonly IPen Frame = Gfx.PenB(255, 38, 42, 48, 1);
    static readonly IPen Grid = Gfx.PenB(255, 31, 35, 41, 1);
    static readonly IPen Diag = Gfx.PenB(255, 48, 53, 60, 1);

    protected override bool Redraws(string? p) => p is nameof(ChannelVM.CurveVersion) or nameof(ChannelVM.InputLevel) or nameof(ChannelVM.CompOn);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height, s = Math.Min(w, h);
        var r = new Rect((w - s) / 2 + 0.5, (h - s) / 2 + 0.5, s - 1, s - 1);
        dc.DrawRectangle(Bg, Frame, r);
        var c = Channel; if (c == null) return;
        const double min = -60;
        double X(double db) => r.Left + 4 + (db - min) / -min * (r.Width - 8);
        double Y(double db) => r.Bottom - 4 - (db - min) / -min * (r.Height - 8);
        for (double d = -48; d < 0; d += 12) { dc.DrawLine(Grid, new Point(X(d), r.Top + 4), new Point(X(d), r.Bottom - 4)); dc.DrawLine(Grid, new Point(r.Left + 4, Y(d)), new Point(r.Right - 4, Y(d))); }
        dc.DrawLine(Diag, new Point(X(min), Y(min)), new Point(X(0), Y(0)));
        var comp = new Compressor { ThresholdDb = c.CompThr, Ratio = Math.Max(1, c.CompRatio) };
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            for (int i = 0; i <= 60; i++)
            {
                double inDb = min + i;
                double outDb = c.CompOn ? comp.StaticCurve((float)inDb) + c.CompMakeup : inDb;
                var p = new Point(X(inDb), Math.Clamp(Y(outDb), r.Top, r.Bottom));
                if (i == 0) ctx.BeginFigure(p, false); else ctx.LineTo(p);
            }
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, Gfx.Pen(c.CompOn ? Color.FromRgb(225, 230, 236) : Color.FromRgb(90, 95, 102), 2), g);
        double lvl = Math.Clamp(c.InputLevel, min, 0);
        if (lvl > min + 1)
        {
            double outDb = c.CompOn ? comp.StaticCurve((float)lvl) + c.CompMakeup : lvl;
            dc.DrawEllipse(Gfx.Brush(255, 90, 169, 240), null, new Point(X(lvl), Math.Clamp(Y(outDb), r.Top, r.Bottom)), 3.5, 3.5);
        }
    }
}

/// <summary>Thumbnail of a channel's EQ curve for the overview screen (display only).</summary>
public sealed class MiniEq : ChannelView
{
    static readonly IBrush Bg = Gfx.Brush(255, 9, 11, 14);
    static readonly IPen Frame = Gfx.PenB(255, 38, 44, 52, 1);
    static readonly IPen Zero = Gfx.PenB(255, 40, 46, 54, 1);

    protected override bool Redraws(string? p) => p is nameof(ChannelVM.CurveVersion) or nameof(ChannelVM.ColorHex) or nameof(ChannelVM.EqOn) or nameof(ChannelVM.HpfOn);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        dc.DrawRectangle(Bg, Frame, new Rect(0.5, 0.5, w - 1, h - 1));
        dc.DrawLine(Zero, new Point(1, h / 2), new Point(w - 1, h / 2));
        var c = Channel;
        if (c == null) return;
        var col = c.EqOn || c.HpfOn ? c.Accent : Color.FromRgb(80, 86, 94);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (int i = 0; i <= (int)w - 2; i += 2)
            {
                double f = 20 * Math.Pow(1000, i / (w - 2));
                double y = Math.Clamp(h / 2 - Response(c, f) / 18 * (h / 2 - 2), 1, h - 1);
                var p = new Point(1 + i, y);
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
            }
            g.EndFigure(false);
        }
        dc.DrawGeometry(null, Gfx.Pen(col, 1.3), geo);
    }
}

/// <summary>One send on the overview screen: bus label, level bar, lit when the send is on. Click toggles it.</summary>
public sealed class SendBar : Control
{
    public static readonly StyledProperty<SendVM?> SendProperty = AvaloniaProperty.Register<SendBar, SendVM?>(nameof(Send));
    public SendVM? Send { get => GetValue(SendProperty); set => SetValue(SendProperty, value); }

    static SendBar()
    {
        SendProperty.Changed.AddClassHandler<SendBar>((v, e) =>
        {
            if (e.OldValue is SendVM o) o.PropertyChanged -= v.OnVm;
            if (e.NewValue is SendVM n) n.PropertyChanged += v.OnVm;
            v.InvalidateVisual();
        });
    }

    void OnVm(object? s, PropertyChangedEventArgs e) => InvalidateVisual();

    public SendBar()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, "Klick = Send an/aus · Mausrad = Pegel");
    }

    static readonly IBrush Track = Gfx.Brush(255, 20, 24, 29);
    static readonly IBrush LabelOn = Gfx.Brush(255, 220, 226, 232);
    static readonly IBrush LabelOff = Gfx.Brush(255, 92, 100, 110);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Send != null) Send.On = !Send.On;
        e.Handled = true;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Send == null) return;
        Send.Level = (float)Math.Clamp(Math.Round(Send.Level + Math.Sign(e.Delta.Y) * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.5 : 2), 1), -60, 10);
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, 80), 11);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var s = Send;
        if (s == null || w < 30) return;
        var t = Gfx.Text(s.Bus.Label, 8, s.On ? LabelOn : LabelOff, Gfx.FaceCond);
        dc.DrawText(t, new Point(0, (h - t.Height) / 2));
        double x0 = 25, bw = w - x0;
        var bar = new Rect(x0, 2.5, bw, h - 5);
        dc.DrawRectangle(Track, null, bar);
        double frac = Math.Clamp((s.Level + 60) / 70.0, 0, 1);
        if (frac > 0)
        {
            var col = s.On ? (s.Pre ? Color.FromRgb(90, 169, 240) : Color.FromRgb(85, 196, 106)) : Color.FromRgb(58, 64, 72);
            dc.DrawRectangle(Gfx.Brush(col), null, new Rect(bar.X, bar.Y, bar.Width * frac, bar.Height));
            if (s.On) dc.DrawRectangle(Gfx.Brush(Gfx.WithAlpha(col, 60)), null, new Rect(bar.X, bar.Y - 1.5, bar.Width * frac, bar.Height + 3));
        }
        double z = bar.X + bar.Width * (60 / 70.0);
        dc.DrawLine(Gfx.PenB(160, 255, 255, 255, 1), new Point(z, bar.Top - 1), new Point(z, bar.Bottom + 1));
    }
}
