using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace MixDesk.Controls;

/// <summary>Rotary encoder with LED-ring value arc, or a flat on-screen rotary (<see cref="Flat"/>).</summary>
public sealed class Knob : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Knob, double>(nameof(Value), 0.0, defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<Knob, double>(nameof(Minimum), 0.0);
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<Knob, double>(nameof(Maximum), 1.0);
    public static readonly StyledProperty<double> DefaultValueProperty = AvaloniaProperty.Register<Knob, double>(nameof(DefaultValue), 0.0);
    public static readonly StyledProperty<bool> IsLogarithmicProperty = AvaloniaProperty.Register<Knob, bool>(nameof(IsLogarithmic));
    public static readonly StyledProperty<bool> BipolarProperty = AvaloniaProperty.Register<Knob, bool>(nameof(Bipolar));
    public static readonly StyledProperty<Color> AccentProperty = AvaloniaProperty.Register<Knob, Color>(nameof(Accent), Color.FromRgb(90, 169, 240));
    public static readonly StyledProperty<string> LabelProperty = AvaloniaProperty.Register<Knob, string>(nameof(Label), "");
    public static readonly StyledProperty<string> FormatProperty = AvaloniaProperty.Register<Knob, string>(nameof(Format), "db");
    public static readonly StyledProperty<bool> IsActiveProperty = AvaloniaProperty.Register<Knob, bool>(nameof(IsActive), true);
    public static readonly StyledProperty<Color> GlowColorProperty = AvaloniaProperty.Register<Knob, Color>(nameof(GlowColor), Colors.Transparent);
    public static readonly StyledProperty<bool> FlatProperty = AvaloniaProperty.Register<Knob, bool>(nameof(Flat));

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double DefaultValue { get => GetValue(DefaultValueProperty); set => SetValue(DefaultValueProperty, value); }
    public bool IsLogarithmic { get => GetValue(IsLogarithmicProperty); set => SetValue(IsLogarithmicProperty, value); }
    public bool Bipolar { get => GetValue(BipolarProperty); set => SetValue(BipolarProperty, value); }
    public Color Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Format { get => GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
    /// <summary>Dims the LED ring when the section is switched off.</summary>
    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    /// <summary>Light under a translucent knob skirt (channel colour). Transparent = plain knob.</summary>
    public Color GlowColor { get => GetValue(GlowColorProperty); set => SetValue(GlowColorProperty, value); }
    /// <summary>Draw as an on-screen (touchscreen) control instead of a physical encoder.</summary>
    public bool Flat { get => GetValue(FlatProperty); set => SetValue(FlatProperty, value); }

    static Knob()
    {
        AffectsRender<Knob>(ValueProperty, MinimumProperty, MaximumProperty, IsLogarithmicProperty, BipolarProperty, AccentProperty,
            LabelProperty, FormatProperty, IsActiveProperty, GlowColorProperty, FlatProperty);
        ValueProperty.Changed.AddClassHandler<Knob>((k, _) =>
        {
            double n = k.ToNorm(k.Value);
            if (k.dragging) k.motion.Jump(n); else k.motion.MoveTo(n);
        });
        MinimumProperty.Changed.AddClassHandler<Knob>((k, _) => k.Resync());
        MaximumProperty.Changed.AddClassHandler<Knob>((k, _) => k.Resync());
        IsLogarithmicProperty.Changed.AddClassHandler<Knob>((k, _) => k.Resync());
    }

    static readonly IBrush LabelBrush = Gfx.Brush(255, 169, 174, 180);
    static readonly IBrush ValueBrush = Gfx.Brush(255, 196, 201, 206);
    static readonly IPen PointerPen = Gfx.Pen(Color.FromRgb(236, 238, 240), 1.8, PenLineCap.Round);
    static readonly IBrush LedOff = Gfx.Brush(255, 34, 37, 41);
    static readonly IBrush LedHot = Gfx.Brush(200, 255, 255, 255);
    static readonly IPen FlatTrack = Gfx.Pen(Color.FromRgb(36, 42, 50), 3, PenLineCap.Round);
    static readonly IBrush FlatDisc = Gfx.Brush(255, 24, 29, 35);
    static readonly IPen FlatEdge = Gfx.PenB(255, 48, 56, 66, 1);
    static readonly IBrush SkirtBrush = Gfx.Brush(255, 16, 17, 19);
    static readonly IPen SkirtEdge = Gfx.PenB(255, 8, 8, 9, 1);

    readonly Motion motion;
    bool dragging, hover;
    Point dragStart;
    double dragNorm;

    public Knob()
    {
        Focusable = false;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        motion = new Motion(this, 300, 90);
    }

    void Resync() => motion?.Jump(ToNorm(Value));

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Resync();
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

    double Snap(double v)
    {
        // gentle detent at the default for bipolar controls
        if (Bipolar && Math.Abs(ToNorm(v) - ToNorm(DefaultValue)) < 0.012) return DefaultValue;
        return v;
    }

    protected override void OnPointerEntered(PointerEventArgs e) { hover = true; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { hover = false; InvalidateVisual(); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) { Value = DefaultValue; e.Handled = true; return; }
        dragging = true; dragStart = e.GetPosition(this); dragNorm = ToNorm(Value);
        e.Pointer.Capture(this); e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!dragging) return;
        var p = e.GetPosition(this);
        double sens = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 1000 : 220;
        double n = dragNorm + ((dragStart.Y - p.Y) + (p.X - dragStart.X) * 0.5) / sens;
        Value = Snap(FromNorm(n));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { dragging = false; e.Pointer.Capture(null); InvalidateVisual(); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { dragging = false; }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.002 : 0.02;
        Value = Snap(FromNorm(ToNorm(Value) + Math.Sign(e.Delta.Y) * step));
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, 56), Math.Min(s.Height, 74));

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        const double top = 13, bottom = 14;
        double d = Math.Min(w - 4, h - top - bottom - 2);
        if (d < 10) return;
        var c = new Point(w / 2, top + d / 2);
        double rRing = d / 2 - 1.5;

        if (!string.IsNullOrEmpty(Label))
        {
            var lt = Gfx.Text(Label.ToUpperInvariant(), 9, LabelBrush, Gfx.FaceBold);
            dc.DrawText(lt, new Point(w / 2 - lt.Width / 2, 0));
        }
        IBrush valueBrush = dragging || hover ? new SolidColorBrush(Accent) : ValueBrush;

        if (Flat)
        {
            // on-screen control: printed arc, flat disc, no physical body
            double fn = motion.Shown, fa = -135 + 270 * fn;
            double fa0 = Bipolar ? -135 + 270 * ToNorm(DefaultValue) : -135;
            var fAccent = IsActive ? Accent : Gfx.Mix(Accent, Color.FromRgb(70, 73, 78), 0.72);
            dc.DrawGeometry(null, FlatTrack, Gfx.Arc(c, rRing, -135, 135));
            if (Math.Abs(fa - fa0) > 0.5)
                dc.DrawGeometry(null, Gfx.Pen(fAccent, 3, PenLineCap.Round), Gfx.Arc(c, rRing, fa0, fa));
            double fr = rRing - 5;
            dc.DrawEllipse(FlatDisc, FlatEdge, c, fr, fr);
            double fRad = (fa - 90) * Math.PI / 180;
            dc.DrawLine(Gfx.Pen(fAccent, 2, PenLineCap.Round),
                new Point(c.X + Math.Cos(fRad) * fr * 0.3, c.Y + Math.Sin(fRad) * fr * 0.3),
                new Point(c.X + Math.Cos(fRad) * fr * 0.9, c.Y + Math.Sin(fRad) * fr * 0.9));
            var fvt = Gfx.Text(Gfx.FormatValue(Format, Value), 10, valueBrush);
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
        var onBrush = Gfx.Brush(accent);
        var glow = Gfx.Brush(Gfx.WithAlpha(accent, IsActive ? (byte)55 : (byte)18));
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

        double rs = rRing - 4.5;
        var bodyImg = Baked.Get("knob-body.png");
        if (bodyImg != null)
        {
            // rendered offline with real light and soft shadow; only the pointer turns
            double s = rs / Baked.KnobR;
            var imgRect = new Rect(c.X - Baked.KnobCx * s, c.Y - Baked.KnobCy * s, Baked.KnobImgW * s, Baked.KnobImgH * s);
            dc.DrawImage(bodyImg, imgRect);
            var ringImg = Baked.Get("knob-ring.png");
            if (GlowColor.A > 0 && ringImg != null)
                Baked.DrawMasked(dc, ringImg, imgRect, Gfx.Brush(Gfx.Mix(GlowColor, Colors.White, 0.12)));
            double pr = (a - 90) * Math.PI / 180;
            const double squash = 0.95;
            dc.DrawLine(PointerPen,
                new Point(c.X + Math.Cos(pr) * rs * 0.2, c.Y + Math.Sin(pr) * rs * 0.2 * squash),
                new Point(c.X + Math.Cos(pr) * rs * 0.68, c.Y + Math.Sin(pr) * rs * 0.68 * squash));
        }
        else
        {
            // fallback if the picture is missing: plain drawn knob
            dc.DrawEllipse(SkirtBrush, SkirtEdge, c, rs, rs);
            double rad = (a - 90) * Math.PI / 180;
            dc.DrawLine(PointerPen, new Point(c.X + Math.Cos(rad) * rs * 0.25, c.Y + Math.Sin(rad) * rs * 0.25),
                                    new Point(c.X + Math.Cos(rad) * rs * 0.97, c.Y + Math.Sin(rad) * rs * 0.97));
        }
        var vt = Gfx.Text(Gfx.FormatValue(Format, Value), 10, valueBrush);
        dc.DrawText(vt, new Point(w / 2 - vt.Width / 2, h - bottom + 1));
    }
}
