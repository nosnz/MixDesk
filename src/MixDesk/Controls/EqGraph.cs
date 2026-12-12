using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MixDesk.Audio;
using MixDesk.ViewModels;

namespace MixDesk.Controls;

/// <summary>Frequency-response display of HPF + 4-band EQ with draggable band handles.</summary>
public sealed class EqGraph : FrameworkElement
{
    public static readonly DependencyProperty ChannelProperty = DependencyProperty.Register(nameof(Channel), typeof(ChannelVM), typeof(EqGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnChannelChanged));
    public ChannelVM? Channel { get => (ChannelVM?)GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }

    static void OnChannelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var g = (EqGraph)d;
        if (e.OldValue is ChannelVM o) o.PropertyChanged -= g.OnVm;
        if (e.NewValue is ChannelVM n) n.PropertyChanged += g.OnVm;
    }

    void OnVm(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChannelVM.CurveVersion) or nameof(ChannelVM.ColorHex)) InvalidateVisual();
    }

    const double FMin = 20, FMax = 20000, GMax = 18;
    static readonly Brush Bg;
    static readonly Pen Grid = Gfx.Pen(Gfx.Brush(255, 31, 35, 41), 1);
    static readonly Pen GridZero = Gfx.Pen(Gfx.Brush(255, 58, 63, 70), 1);
    static readonly Brush Lbl = Gfx.Brush(255, 90, 104, 120);

    static EqGraph()
    {
        Bg = Gfx.Brush(255, 15, 18, 22);
    }

    public EqGraph() { Cursor = Cursors.Cross; ClipToBounds = true; }

    Rect Plot => new(26, 6, Math.Max(1, ActualWidth - 32), Math.Max(1, ActualHeight - 22));
    double X(double f) { var p = Plot; return p.Left + Math.Log(f / FMin) / Math.Log(FMax / FMin) * p.Width; }
    double F(double x) { var p = Plot; return FMin * Math.Pow(FMax / FMin, Math.Clamp((x - p.Left) / p.Width, 0, 1)); }
    double Y(double g) { var p = Plot; return p.Top + (GMax - g) / (2 * GMax) * p.Height; }
    double G(double y) { var p = Plot; return GMax - (y - p.Top) / p.Height * 2 * GMax; }

    double Response(ChannelVM c, double f)
    {
        double sum = 0;
        if (c.HpfOn) sum += Biquad.ResponseDb(BiquadType.HighPass, MixEngine.SampleRate, c.HpfFreq, 0, 0.707, f);
        if (c.EqOn)
            foreach (var b in c.Bands)
                if (Math.Abs(b.Gain) > 0.05) sum += Biquad.ResponseDb(b.Type, MixEngine.SampleRate, b.Freq, b.Gain, b.Q, f);
        return sum;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(Bg, Gfx.Pen(Gfx.Brush(255, 38, 42, 48), 1), new Rect(0.5, 0.5, w - 1, h - 1));
        var p = Plot;
        foreach (var f in new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 })
        {
            double x = X(f);
            dc.DrawLine(Grid, new Point(x, p.Top), new Point(x, p.Bottom));
            var t = Gfx.Text(f >= 1000 ? (f / 1000) + "k" : f.ToString(), 8.5, Lbl, Gfx.FaceCond, dpi);
            dc.DrawText(t, new Point(Math.Clamp(x - t.Width / 2, p.Left, p.Right - t.Width), p.Bottom + 3));
        }
        foreach (var g in new double[] { 12, 6, 0, -6, -12 })
        {
            double y = Y(g);
            dc.DrawLine(g == 0 ? GridZero : Grid, new Point(p.Left, y), new Point(p.Right, y));
            var t = Gfx.Text((g > 0 ? "+" : "") + g, 8.5, Lbl, Gfx.FaceCond, dpi);
            dc.DrawText(t, new Point(p.Left - t.Width - 4, y - t.Height / 2));
        }
        var c = Channel;
        if (c == null) return;

        // curve
        int n = Math.Max(60, (int)(p.Width / 3));
        var line = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var lc = line.Open())
        using (var fc = fill.Open())
        {
            fc.BeginFigure(new Point(p.Left, Y(0)), true, true);
            for (int i = 0; i <= n; i++)
            {
                double x = p.Left + p.Width * i / n;
                double y = Math.Clamp(Y(Response(c, F(x))), p.Top - 4, p.Bottom + 4);
                if (i == 0) lc.BeginFigure(new Point(x, y), false, false); else lc.LineTo(new Point(x, y), true, true);
                fc.LineTo(new Point(x, y), true, true);
            }
            fc.LineTo(new Point(p.Right, Y(0)), true, true);
        }
        line.Freeze(); fill.Freeze();
        var acc = Color.FromRgb(90, 169, 240);
        bool on = c.EqOn || c.HpfOn;
        var fillBrush = new SolidColorBrush(Gfx.WithAlpha(acc, (byte)(on ? 34 : 12)));
        dc.DrawGeometry(fillBrush, null, fill);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(on ? Color.FromRgb(225, 230, 236) : Color.FromRgb(90, 95, 102)), 1.6), line);

        // handles
        foreach (var b in c.Bands)
        {
            var pt = new Point(X(b.Freq), Y(b.Gain));
            bool active = c.EqOn;
            var col = active ? b.Color : Gfx.Mix(b.Color, Colors.Gray, 0.7);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(12, 16, 22)), new Pen(new SolidColorBrush(col), b == dragBand ? 2.5 : 1.6), pt, 7.5, 7.5);
            var t = Gfx.Text((b.Index + 1).ToString(), 9, new SolidColorBrush(col), Gfx.FaceBold, dpi);
            dc.DrawText(t, new Point(pt.X - t.Width / 2, pt.Y - t.Height / 2));
        }
        if (c.HpfOn)
        {
            var t = Gfx.Text("HPF " + Gfx.FormatValue("hz", c.HpfFreq), 9, new SolidColorBrush(acc), Gfx.FaceBold, dpi);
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
            double d = (new Point(X(b.Freq), Y(b.Gain)) - pt).Length;
            if (d < bd) { bd = d; best = b; }
        }
        return best;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var b = Hit(e.GetPosition(this));
        if (b == null) return;
        if (e.ClickCount == 2) { b.Gain = 0; return; }
        dragBand = b; CaptureMouse(); InvalidateVisual();
        if (Channel != null && !Channel.EqOn) Channel.EqOn = true;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragBand == null) return;
        var pt = e.GetPosition(this);
        dragBand.Freq = (float)Math.Round(F(pt.X));
        double g = G(pt.Y);
        dragBand.Gain = (float)Math.Round(Math.Abs(g) < 0.4 ? 0 : g, 1);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { dragBand = null; ReleaseMouseCapture(); InvalidateVisual(); }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var b = Hit(e.GetPosition(this));
        if (b == null || !b.HasQ) return;
        b.Q = (float)Math.Round(b.Q * (e.Delta > 0 ? 1.12 : 1 / 1.12), 2);
        e.Handled = true;
    }
}

/// <summary>Compressor transfer curve with live input dot.</summary>
public sealed class CompGraph : FrameworkElement
{
    public static readonly DependencyProperty ChannelProperty = DependencyProperty.Register(nameof(Channel), typeof(ChannelVM), typeof(CompGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnChannelChanged));
    public ChannelVM? Channel { get => (ChannelVM?)GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }

    static void OnChannelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var g = (CompGraph)d;
        if (e.OldValue is ChannelVM o) o.PropertyChanged -= g.OnVm;
        if (e.NewValue is ChannelVM n) n.PropertyChanged += g.OnVm;
    }

    void OnVm(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChannelVM.CurveVersion) or nameof(ChannelVM.InputLevel) or nameof(ChannelVM.CompOn)) InvalidateVisual();
    }

    static readonly Brush Bg;
    static readonly Pen Grid = Gfx.Pen(Gfx.Brush(255, 31, 35, 41), 1);
    static readonly Pen Diag = Gfx.Pen(Gfx.Brush(255, 48, 53, 60), 1);
    static CompGraph() { Bg = Gfx.Brush(255, 15, 18, 22); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, s = Math.Min(w, h);
        var r = new Rect((w - s) / 2 + 0.5, (h - s) / 2 + 0.5, s - 1, s - 1);
        dc.DrawRectangle(Bg, Gfx.Pen(Gfx.Brush(255, 38, 42, 48), 1), r);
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
                if (i == 0) ctx.BeginFigure(p, false, false); else ctx.LineTo(p, true, true);
            }
        }
        g.Freeze();
        var acc = c.CompOn ? Color.FromRgb(225, 230, 236) : Color.FromRgb(90, 95, 102);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(acc), 2), g);
        double lvl = Math.Clamp(c.InputLevel, min, 0);
        if (lvl > min + 1)
        {
            double outDb = c.CompOn ? comp.StaticCurve((float)lvl) + c.CompMakeup : lvl;
            var pt = new Point(X(lvl), Math.Clamp(Y(outDb), r.Top, r.Bottom));
                        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(90, 169, 240)), null, pt, 3.5, 3.5);
        }
    }
}
