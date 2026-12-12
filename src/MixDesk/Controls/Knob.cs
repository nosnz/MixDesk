using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>Rotary encoder with LED-ring value arc, drawn in OnRender.</summary>
public sealed class Knob : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Knob),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender,
            (d, e) => { var k = (Knob)d; double n = k.ToNorm((double)e.NewValue); if (k.dragging) k.motion.Jump(n); else k.motion.MoveTo(n); }));
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(Knob), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Knob)d).Resync()));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(Knob), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Knob)d).Resync()));
    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(nameof(DefaultValue), typeof(double), typeof(Knob), new PropertyMetadata(0.0));
    public static readonly DependencyProperty IsLogarithmicProperty = DependencyProperty.Register(nameof(IsLogarithmic), typeof(bool), typeof(Knob), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Knob)d).Resync()));
    public static readonly DependencyProperty BipolarProperty = DependencyProperty.Register(nameof(Bipolar), typeof(bool), typeof(Knob), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(Knob), new FrameworkPropertyMetadata(Color.FromRgb(0, 200, 255), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(Knob), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FormatProperty = DependencyProperty.Register(nameof(Format), typeof(string), typeof(Knob), new FrameworkPropertyMetadata("db", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(nameof(IsActive), typeof(bool), typeof(Knob), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlowColorProperty = DependencyProperty.Register(nameof(GlowColor), typeof(Color), typeof(Knob),
        new FrameworkPropertyMetadata(Colors.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Light under a translucent knob skirt (channel colour). Transparent = plain knob.</summary>
    public Color GlowColor { get => (Color)GetValue(GlowColorProperty); set => SetValue(GlowColorProperty, value); }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double DefaultValue { get => (double)GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public bool IsLogarithmic { get => (bool)GetValue(IsLogarithmicProperty); set => SetValue(IsLogarithmicProperty, value); }
    public bool Bipolar { get => (bool)GetValue(BipolarProperty); set => SetValue(BipolarProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Format { get => (string)GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
    /// <summary>Dims the LED ring when the section is switched off.</summary>
    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }


    static readonly Brush LabelBrush = Gfx.Brush(255, 169, 174, 180);
    static readonly Brush ValueBrush = Gfx.Brush(255, 196, 201, 206);
    static readonly Brush TickBrush = Gfx.Brush(255, 92, 97, 104);
    static readonly Pen TrackPen = Gfx.Pen(Color.FromRgb(42, 45, 50), 2, PenLineCap.Round);
    static readonly Pen SkirtEdge = Gfx.Pen(Gfx.Brush(255, 8, 8, 9), 1);
    static readonly Pen CapEdge = Gfx.Pen(Gfx.Brush(255, 58, 61, 66), 1);
    static readonly Pen PointerPen = Gfx.Pen(Color.FromRgb(236, 238, 240), 1.8, PenLineCap.Round);
    static readonly Brush SkirtBrush = Gfx.Brush(255, 16, 17, 19);
    static readonly Brush CapBrush;
    static readonly Brush ShadowBrush = Gfx.Brush(90, 0, 0, 0);

    static readonly Brush LedOff = Gfx.Brush(255, 34, 37, 41);
    static readonly Brush LedHot = Gfx.Brush(200, 255, 255, 255);
    static readonly Brush ShadowSoft = Gfx.Brush(45, 0, 0, 0);
    static readonly Pen FlatTrack = Gfx.Pen(Color.FromRgb(36, 42, 50), 3, PenLineCap.Round);
    static readonly Brush FlatDisc = Gfx.Brush(255, 24, 29, 35);
    static readonly Pen FlatEdge = Gfx.Pen(Gfx.Brush(255, 48, 56, 66), 1);

    public static readonly DependencyProperty FlatProperty = DependencyProperty.Register(nameof(Flat), typeof(bool), typeof(Knob),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Draw as an on-screen (touchscreen) control instead of a physical encoder.</summary>
    public bool Flat { get => (bool)GetValue(FlatProperty); set => SetValue(FlatProperty, value); }
    static readonly Pen RimHi = Gfx.Pen(Color.FromArgb(80, 255, 255, 255), 1.2, PenLineCap.Round);
    static readonly Pen CapRimHi = Gfx.Pen(Color.FromArgb(120, 255, 255, 255), 1, PenLineCap.Round);
    static readonly Pen CapRimLo = Gfx.Pen(Color.FromArgb(120, 0, 0, 0), 1, PenLineCap.Round);
    static readonly Pen RingLight = Gfx.Pen(Color.FromArgb(14, 255, 255, 255), 0.7);
    static readonly Pen RingDark = Gfx.Pen(Color.FromArgb(22, 0, 0, 0), 0.7);
    static readonly Brush WallBrush = MakeWall();
    static Brush MakeWall()
    {
        // rubber side wall: lit from above-left, darker on the right
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        b.GradientStops.Add(new GradientStop(Color.FromRgb(40, 42, 46), 0));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(58, 61, 66), 0.3));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(24, 25, 28), 0.75));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(12, 13, 14), 1));
        b.Freeze(); return b;
    }
    static readonly Pen Knurl = Gfx.Pen(Gfx.Brush(70, 255, 255, 255), 1);
    static readonly Brush CapSheen = Gfx.Brush(16, 255, 255, 255);

    static Knob()
    {
        var cap = new RadialGradientBrush(Color.FromRgb(74, 77, 82), Color.FromRgb(28, 29, 32)) { GradientOrigin = new Point(0.35, 0.25), Center = new Point(0.45, 0.4), RadiusX = 0.7, RadiusY = 0.7 };
        cap.Freeze(); CapBrush = cap;
    }
    public Knob()
    {
        Focusable = false;
        Cursor = Cursors.SizeNS;
        motion = new Motion(this, 300, 90);
    }

    double ToNorm(double v)
    {
        double min = Minimum, max = Maximum;
        if (max <= min) return 0;
        v = Math.Clamp(v, min, max);
        if (IsLogarithmic && min > 0) return Math.Log(v / min) / Math.Log(max / min);
        return (v - min) / (max - min);
    }

    double FromNorm(double n)
    {
        n = Math.Clamp(n, 0, 1);
        double min = Minimum, max = Maximum;
        if (IsLogarithmic && min > 0) return min * Math.Pow(max / min, n);
        return min + n * (max - min);
    }

    readonly Motion motion;
    bool dragging, hover;
    void Resync() => motion?.Jump(ToNorm(Value));
    Point dragStart;
    double dragNorm;

    protected override void OnMouseEnter(MouseEventArgs e) { hover = true; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { hover = false; InvalidateVisual(); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { Value = DefaultValue; e.Handled = true; return; }
        dragging = true; dragStart = e.GetPosition(this); dragNorm = ToNorm(Value);
        CaptureMouse(); e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        var p = e.GetPosition(this);
        double sens = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1000 : 220;
        double n = dragNorm + ((dragStart.Y - p.Y) + (p.X - dragStart.X) * 0.5) / sens;
        Value = Snap(FromNorm(n));
    }

    double Snap(double v)
    {
        // gentle detent at the default for bipolar controls
        if (Bipolar && Math.Abs(ToNorm(v) - ToNorm(DefaultValue)) < 0.012) return DefaultValue;
        return v;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { dragging = false; ReleaseMouseCapture(); InvalidateVisual(); }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.002 : 0.02;
        Value = Snap(FromNorm(ToNorm(Value) + Math.Sign(e.Delta) * step));
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, 56), Math.Min(s.Height, 74));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        const double top = 13, bottom = 14;
        double d = Math.Min(w - 4, h - top - bottom - 2);
        if (d < 10) return;
        var c = new Point(w / 2, top + d / 2);
        double rRing = d / 2 - 1.5;

        if (!string.IsNullOrEmpty(Label))
        {
            var lt = Gfx.Text(Label.ToUpperInvariant(), 9, LabelBrush, Gfx.FaceBold, dpi);
            dc.DrawText(lt, new Point(w / 2 - lt.Width / 2, 0));
        }

        if (Flat)
        {
            // on-screen control: printed arc, flat disc, no physical body
            double fn = motion.Shown, fa = -135 + 270 * fn;
            double fa0 = Bipolar ? -135 + 270 * ToNorm(DefaultValue) : -135;
            var fAccent = IsActive ? Accent : Gfx.Mix(Accent, Color.FromRgb(70, 73, 78), 0.72);
            dc.DrawGeometry(null, FlatTrack, Gfx.Arc(c, rRing, -135, 135));
            if (Math.Abs(fa - fa0) > 0.5)
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(fAccent), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Gfx.Arc(c, rRing, fa0, fa));
            double fr = rRing - 5;
            dc.DrawEllipse(FlatDisc, FlatEdge, c, fr, fr);
            double fRad = (fa - 90) * Math.PI / 180;
            dc.DrawLine(new Pen(new SolidColorBrush(fAccent), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                new Point(c.X + Math.Cos(fRad) * fr * 0.3, c.Y + Math.Sin(fRad) * fr * 0.3),
                new Point(c.X + Math.Cos(fRad) * fr * 0.9, c.Y + Math.Sin(fRad) * fr * 0.9));
            var fvt = Gfx.Text(Gfx.FormatValue(Format, Value), 10, dragging || hover ? new SolidColorBrush(Accent) : ValueBrush, Gfx.Face, dpi);
            dc.DrawText(fvt, new Point(w / 2 - fvt.Width / 2, h - bottom + 1));
            return;
        }

        // LED ring: discrete LEDs around the encoder, like a hardware endless rotary
        double n = motion.Shown;
        double a = -135 + 270 * n;
        double a0 = Bipolar ? -135 + 270 * ToNorm(DefaultValue) : -135;
        var accent = IsActive ? Accent : Gfx.Mix(Accent, Color.FromRgb(70, 73, 78), 0.72);
        const int leds = 15;
        double ledR = d >= 34 ? 1.5 : 1.2;
        var onBrush = new SolidColorBrush(accent); onBrush.Freeze();
        var glow = new SolidColorBrush(Gfx.WithAlpha(accent, IsActive ? (byte)55 : (byte)18)); glow.Freeze();
        double lo = Math.Min(a, a0), hi = Math.Max(a, a0);
        for (int i = 0; i < leds; i++)
        {
            double la = -135 + 270.0 * i / (leds - 1);
            double rad0 = (la - 90) * Math.PI / 180;
            var p = new Point(c.X + Math.Cos(rad0) * rRing, c.Y + Math.Sin(rad0) * rRing);
            bool on = la >= lo - 9 && la <= hi + 9 && (Math.Abs(a - a0) > 2 || Math.Abs(la - a) < 9.7);
            if (on)
            {
                dc.DrawEllipse(glow, null, p, ledR + 3.2, ledR + 3.2);
                dc.DrawEllipse(glow, null, p, ledR + 1.6, ledR + 1.6);
            }
            dc.DrawEllipse(on ? onBrush : LedOff, null, p, ledR, ledR);
            if (on && IsActive) dc.DrawEllipse(LedHot, null, p, ledR * 0.45, ledR * 0.45);
        }

        // knob: knurled rubber skirt, machined cap, white pointer
        double rs = rRing - 4.5;

        // rendered offline with real light and soft shadow (picture); only the pointer turns
        var bodyImg = Baked.Get("knob-body.png");
        if (bodyImg != null)
        {
            double s = rs / Baked.KnobR;
            var imgRect = new Rect(c.X - Baked.KnobCx * s, c.Y - Baked.KnobCy * s, Baked.KnobImgW * s, Baked.KnobImgH * s);
            dc.DrawImage(bodyImg, imgRect);
            var ringImg = Baked.Get("knob-ring.png");
            if (GlowColor.A > 0 && ringImg != null)
            {
                // the translucent base, lit from inside: the rendered ring shape tinted in the channel colour
                dc.PushOpacityMask(new ImageBrush(ringImg));
                dc.DrawRectangle(new SolidColorBrush(Gfx.Mix(GlowColor, Colors.White, 0.12)), null, imgRect);
                dc.Pop();
            }
            double pr = (a - 90) * Math.PI / 180;
            const double squash = 0.95;   // the cap top is seen slightly from the front
            dc.DrawLine(PointerPen,
                new Point(c.X + Math.Cos(pr) * rs * 0.2, c.Y + Math.Sin(pr) * rs * 0.2 * squash),
                new Point(c.X + Math.Cos(pr) * rs * 0.68, c.Y + Math.Sin(pr) * rs * 0.68 * squash));
            var vti = Gfx.Text(Gfx.FormatValue(Format, Value), 10, dragging || hover ? new SolidColorBrush(Accent) : ValueBrush, Gfx.Face, dpi);
            dc.DrawText(vti, new Point(w / 2 - vti.Width / 2, h - bottom + 1));
            return;
        }
        // 3D body: cast shadow toward the player, then the cylinder wall seen from slightly in front
        double hgt = Math.Max(2.5, rs * (GlowColor.A > 0 ? 0.36 : 0.22));
        dc.DrawEllipse(ShadowSoft, null, new Point(c.X + 1, c.Y + hgt + 3), rs + 2.5, rs + 1.5);
        dc.DrawEllipse(ShadowBrush, null, new Point(c.X + 0.5, c.Y + hgt + 1), rs + 0.8, rs + 0.5);
        var wall = new StreamGeometry();
        using (var g = wall.Open())
        {
            g.BeginFigure(new Point(c.X - rs, c.Y), true, true);
            g.LineTo(new Point(c.X - rs, c.Y + hgt), true, false);
            g.ArcTo(new Point(c.X + rs, c.Y + hgt), new Size(rs, rs), 0, false, SweepDirection.Counterclockwise, true, false);
            g.LineTo(new Point(c.X + rs, c.Y), true, false);
            g.ArcTo(new Point(c.X - rs, c.Y), new Size(rs, rs), 0, false, SweepDirection.Clockwise, true, false);
        }
        wall.Freeze();
        var gl = GlowColor;
        if (gl.A > 0)
        {
            // lit translucent skirt: light spills onto the panel around the knob and glows through the side wall
            var spill = new RadialGradientBrush();
            // light leaves the skirt at its base and drops off fast on the matte panel (≈1/d²)
            // like on real consoles the light stays in the translucent skirt; only a faint rim reaches the panel
            spill.GradientStops.Add(new GradientStop(Gfx.WithAlpha(gl, 45), 0.78));
            spill.GradientStops.Add(new GradientStop(Gfx.WithAlpha(gl, 10), 0.86));
            spill.GradientStops.Add(new GradientStop(Gfx.WithAlpha(gl, 0), 1));
            spill.Freeze();
            dc.DrawEllipse(spill, null, new Point(c.X, c.Y + hgt + 0.5), rs + 3, rs + 2);
            var litWall = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            litWall.GradientStops.Add(new GradientStop(Gfx.Mix(gl, Colors.Black, 0.6), 0));
            litWall.GradientStops.Add(new GradientStop(Gfx.Mix(gl, Colors.Black, 0.15), 0.35));
            litWall.GradientStops.Add(new GradientStop(Gfx.Mix(gl, Colors.Black, 0.3), 0.6));
            litWall.GradientStops.Add(new GradientStop(Gfx.Mix(gl, Colors.Black, 0.7), 1));
            litWall.Freeze();
            dc.DrawGeometry(litWall, SkirtEdge, wall);
        }
        else dc.DrawGeometry(WallBrush, SkirtEdge, wall);
        dc.DrawEllipse(SkirtBrush, SkirtEdge, c, rs, rs);
        double rot = a * Math.PI / 180;
        for (int i = 0; i < 24; i++)
        {
            double k = rot + i * Math.PI / 12;
            dc.DrawLine(Knurl, new Point(c.X + Math.Cos(k) * rs * 0.82, c.Y + Math.Sin(k) * rs * 0.82),
                               new Point(c.X + Math.Cos(k) * (rs - 0.8), c.Y + Math.Sin(k) * (rs - 0.8)));
        }
        double rc = rs * 0.74;
        // specular rim on the skirt, facing the desk light at the top
        double lit = DeskLight.At(this, c);
        var rimPen = new Pen(new SolidColorBrush(DeskLight.WarmA(30 + 130 * lit)), 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawGeometry(null, rimPen, Gfx.Arc(c, rs - 0.8, -70, 70));
        dc.DrawEllipse(CapBrush, CapEdge, c, rc, rc);
        // machined cap insert: fine concentric rings
        for (double rr = rc * 0.25; rr < rc - 0.8; rr += 1.6)
            dc.DrawEllipse(null, ((int)(rr * 10) & 1) == 0 ? RingLight : RingDark, c, rr, rr);
        dc.DrawEllipse(CapSheen, null, new Point(c.X - rc * 0.18, c.Y - rc * 0.25), rc * 0.6, rc * 0.45);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(DeskLight.WarmA(40 + 140 * lit)), 1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Gfx.Arc(c, rc - 0.6, -55, 55));
        dc.DrawGeometry(null, CapRimLo, Gfx.Arc(c, rc - 0.6, 125, 235));
        // knobs further from the strip sit in dimmer light
        dc.DrawEllipse(Gfx.Brush((byte)(60 * (1 - lit)), 0, 0, 0), null, c, rs, rs);
        double rad = (a - 90) * Math.PI / 180;
        dc.DrawLine(PointerPen,
            new Point(c.X + Math.Cos(rad) * rc * 0.25, c.Y + Math.Sin(rad) * rc * 0.25),
            new Point(c.X + Math.Cos(rad) * rs * 0.97, c.Y + Math.Sin(rad) * rs * 0.97));

        var vt = Gfx.Text(Gfx.FormatValue(Format, Value), 10, dragging || hover ? new SolidColorBrush(Accent) : ValueBrush, Gfx.Face, dpi);
        dc.DrawText(vt, new Point(w / 2 - vt.Width / 2, h - bottom + 1));
    }
}