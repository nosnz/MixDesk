using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MixDesk.Audio;
using MixDesk.ViewModels;

namespace MixDesk.Controls;

/// <summary>Thumbnail of a channel's EQ curve for the overview screen (display only).</summary>
public sealed class MiniEq : FrameworkElement
{
    public static readonly DependencyProperty ChannelProperty = DependencyProperty.Register(nameof(Channel), typeof(ChannelVM), typeof(MiniEq),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
        {
            var g = (MiniEq)d;
            if (e.OldValue is ChannelVM o) o.PropertyChanged -= g.OnVm;
            if (e.NewValue is ChannelVM n) n.PropertyChanged += g.OnVm;
        }));
    public ChannelVM? Channel { get => (ChannelVM?)GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }

    void OnVm(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChannelVM.CurveVersion) or nameof(ChannelVM.ColorHex) or nameof(ChannelVM.EqOn) or nameof(ChannelVM.HpfOn)) InvalidateVisual();
    }

    static readonly Brush Bg = Gfx.Brush(255, 9, 11, 14);
    static readonly Pen Frame = Gfx.Pen(Gfx.Brush(255, 38, 44, 52), 1);
    static readonly Pen Zero = Gfx.Pen(Gfx.Brush(255, 40, 46, 54), 1);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 8) return;
        dc.DrawRectangle(Bg, Frame, new Rect(0.5, 0.5, w - 1, h - 1));
        dc.DrawLine(Zero, new Point(1, h / 2), new Point(w - 1, h / 2));
        var c = Channel;
        if (c == null) return;
        bool active = c.EqOn || c.HpfOn;
        var col = active ? c.Accent : Color.FromRgb(80, 86, 94);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (int i = 0; i <= (int)w - 2; i += 2)
            {
                double f = 20 * Math.Pow(1000, i / (w - 2));
                double db = 0;
                if (c.HpfOn) db += Biquad.ResponseDb(BiquadType.HighPass, MixEngine.SampleRate, c.HpfFreq, 0, 0.707, f);
                if (c.EqOn) foreach (var b in c.Bands) if (Math.Abs(b.Gain) > 0.05) db += Biquad.ResponseDb(b.Type, MixEngine.SampleRate, b.Freq, b.Gain, b.Q, f);
                double y = Math.Clamp(h / 2 - db / 18 * (h / 2 - 2), 1, h - 1);
                var p = new Point(1 + i, y);
                if (i == 0) g.BeginFigure(p, false, false); else g.LineTo(p, true, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(col), 1.3), geo);
    }
}

/// <summary>One send on the overview screen: bus label, level bar, lit when the send is on. Click toggles it.</summary>
public sealed class SendBar : FrameworkElement
{
    public static readonly DependencyProperty SendProperty = DependencyProperty.Register(nameof(Send), typeof(SendVM), typeof(SendBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, e) =>
        {
            var g = (SendBar)d;
            if (e.OldValue is SendVM o) o.PropertyChanged -= g.OnVm;
            if (e.NewValue is SendVM n) n.PropertyChanged += g.OnVm;
        }));
    public SendVM? Send { get => (SendVM?)GetValue(SendProperty); set => SetValue(SendProperty, value); }

    void OnVm(object? s, PropertyChangedEventArgs e) => InvalidateVisual();

    public SendBar() { Cursor = Cursors.Hand; ToolTip = "Klick = Send an/aus · Mausrad = Pegel"; }

    static readonly Brush Track = Gfx.Brush(255, 20, 24, 29);
    static readonly Brush LabelOn = Gfx.Brush(255, 220, 226, 232);
    static readonly Brush LabelOff = Gfx.Brush(255, 92, 100, 110);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Send != null) Send.On = !Send.On;
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Send == null) return;
        Send.Level = (float)Math.Clamp(Math.Round(Send.Level + Math.Sign(e.Delta) * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.5 : 2), 1), -60, 10);
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, 80), 11);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var s = Send;
        if (s == null || w < 30) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var t = Gfx.Text(s.Bus.Label, 8, s.On ? LabelOn : LabelOff, Gfx.FaceCond, dpi);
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
        // 0 dB tick
        double z = bar.X + bar.Width * (60 / 70.0);
        dc.DrawLine(Gfx.Pen(Gfx.Brush(160, 255, 255, 255), 1), new Point(z, bar.Top - 1), new Point(z, bar.Bottom + 1));
    }
}
