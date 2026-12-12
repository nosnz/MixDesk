using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>Long-throw console fader with dB scale, value in dB (-80 = -inf .. +10).</summary>
public sealed class Fader : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Fader),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender,
            (d, e) => { var f = (Fader)d; double p = DbToPos((double)e.NewValue); if (f.dragging) f.motion.Jump(p); else f.motion.MoveTo(p); }));
    public static readonly DependencyProperty CapColorProperty = DependencyProperty.Register(nameof(CapColor), typeof(Color), typeof(Fader),
        new FrameworkPropertyMetadata(Color.FromRgb(44, 46, 50), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LineColorProperty = DependencyProperty.Register(nameof(LineColor), typeof(Color), typeof(Fader),
        new FrameworkPropertyMetadata(Color.FromRgb(236, 238, 240), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlowColorProperty = DependencyProperty.Register(nameof(GlowColor), typeof(Color), typeof(Fader),
        new FrameworkPropertyMetadata(Colors.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Backlight colour of the scale ladder beside the slot. Transparent = unlit silkscreen.</summary>
    public Color GlowColor { get => (Color)GetValue(GlowColorProperty); set => SetValue(GlowColorProperty, value); }

    public static readonly DependencyProperty DimmedProperty = DependencyProperty.Register(nameof(Dimmed), typeof(bool), typeof(Fader),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Light the scale ladder instead of the fader's track (lighting-desk style). Off by default.</summary>
    public bool ScaleBacklit { get; set; }
    /// <summary>Backlight at low level (channel muted).</summary>
    public bool Dimmed { get => (bool)GetValue(DimmedProperty); set => SetValue(DimmedProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Color CapColor { get => (Color)GetValue(CapColorProperty); set => SetValue(CapColorProperty, value); }
    public Color LineColor { get => (Color)GetValue(LineColorProperty); set => SetValue(LineColorProperty, value); }

    // console taper: (dB, position)
    static readonly (double db, double pos)[] Taper =
    {
        (-80, 0), (-60, 0.05), (-50, 0.10), (-40, 0.16), (-30, 0.26), (-20, 0.38), (-10, 0.55), (-5, 0.665), (0, 0.78), (5, 0.89), (10, 1.0)
    };
    static readonly double[] Marks = { 10, 5, 0, -5, -10, -20, -30, -40, -60, -80 };

    public static double DbToPos(double db)
    {
        if (db <= Taper[0].db) return 0;
        for (int i = 1; i < Taper.Length; i++)
            if (db <= Taper[i].db)
            {
                var (d0, p0) = Taper[i - 1]; var (d1, p1) = Taper[i];
                return p0 + (db - d0) / (d1 - d0) * (p1 - p0);
            }
        return 1;
    }

    public static double PosToDb(double pos)
    {
        if (pos <= 0) return -80;
        for (int i = 1; i < Taper.Length; i++)
            if (pos <= Taper[i].pos)
            {
                var (d0, p0) = Taper[i - 1]; var (d1, p1) = Taper[i];
                return d0 + (pos - p0) / (p1 - p0) * (d1 - d0);
            }
        return 10;
    }

    // longer caps give the finger more to push; the baked picture is stretched by CapStretch around its index line
    const double CapStretch = 1.4;
    const double CapH = 40 * CapStretch, CapW = 30;
    static readonly Brush SlotBrush = Gfx.Brush(255, 4, 5, 6);
    static readonly Pen SlotEdge = Gfx.Pen(Gfx.Brush(255, 40, 42, 46), 1);
    static readonly Brush ScaleBrush = Gfx.Brush(255, 150, 155, 162);
    static readonly Brush ScaleZero = Gfx.Brush(255, 222, 226, 230);
    static readonly Pen TickPen = Gfx.Pen(Gfx.Brush(255, 92, 97, 104), 1);
    static readonly Pen TickZero = Gfx.Pen(Gfx.Brush(255, 170, 180, 190), 1);
    static readonly Brush Shadow = Gfx.Brush(120, 0, 0, 0);
    static readonly Brush Shadow2 = Gfx.Brush(28, 0, 0, 0);
    static readonly Brush CapSideShade = MakeSideShade();
    static readonly Brush CapPolish = MakePolish();
    static readonly Brush CapScratches = Gfx.ScratchBrush(37, 211, 0.45);
    static Brush MakePolish()
    {
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Color.FromArgb(34, 255, 255, 255), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(12, 255, 255, 255), 0.6));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
        b.Freeze(); return b;
    }
    static Brush MakeSideShade()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(50, 255, 255, 255), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.18));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.7));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(110, 0, 0, 0), 1));
        b.Freeze(); return b;
    }
    static readonly Pen SlotShade = Gfx.Pen(Gfx.Brush(255, 0, 0, 0), 2);
    static readonly Pen SlotLip = Gfx.Pen(Gfx.Brush(40, 255, 255, 255), 1);
    static readonly Pen Groove = Gfx.Pen(Gfx.Brush(90, 0, 0, 0), 1);
    static readonly Pen GrooveHi = Gfx.Pen(Gfx.Brush(35, 255, 255, 255), 1);

    readonly Motion motion;
    public Fader()
    {
        Cursor = Cursors.Hand; motion = new Motion(this, 520, 140); motion.Jump(DbToPos(0));
        Loaded += (_, _) => TravelFromLastPosition();
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) TravelFromLastPosition(); };
    }

    // ---- motor memory per physical fader position ----
    // A strip's visuals are rebuilt when its slot switches between an empty and a used channel on a layer change.
    // The fader at that position then starts where the previous one stood and travels to its value, like a motor fader.
    public static readonly DependencyProperty SlotProperty = DependencyProperty.RegisterAttached("Slot", typeof(int), typeof(Fader),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.Inherits));
    public static int GetSlot(DependencyObject d) => (int)d.GetValue(SlotProperty);
    public static void SetSlot(DependencyObject d, int v) => d.SetValue(SlotProperty, v);

    static readonly System.Collections.Generic.Dictionary<int, double> lastShown = new();

    void TravelFromLastPosition()
    {
        int slot = GetSlot(this);
        if (slot < 0 || !IsVisible) return;
        double target = DbToPos(Value);
        if (lastShown.TryGetValue(slot, out double p) && Math.Abs(p - target) > 0.002)
        {
            motion.Jump(p);
            motion.MoveTo(target);
            InvalidateVisual();
        }
    }

    double TrackTop => CapH / 2 + 2;
    double TrackBottom => ActualHeight - CapH / 2 - 8;

    bool dragging;
    double grabOffset;

    double YFor(double db) => TrackBottom - DbToPos(db) * (TrackBottom - TrackTop);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { Value = 0; e.Handled = true; return; }
        double y = e.GetPosition(this).Y, capY = YFor(Value);
        grabOffset = Math.Abs(y - capY) <= CapH / 2 ? y - capY : 0;
        dragging = true; CaptureMouse();
        SetFromY(y);
        e.Handled = true;
    }

    void SetFromY(double y)
    {
        double fine = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.25 : 1;
        double pos = (TrackBottom - (y - grabOffset)) / (TrackBottom - TrackTop);
        double db = PosToDb(Math.Clamp(pos, 0, 1));
        if (fine < 1) db = Value + (db - Value) * fine;
        if (Math.Abs(db) < 0.4) db = 0; // detent at unity
        Value = Math.Round(db, 1);
    }

    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) SetFromY(e.GetPosition(this).Y); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { dragging = false; ReleaseMouseCapture(); }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.1 : 1;
        double v = Value <= -79.9 && e.Delta > 0 ? -60 : Value + Math.Sign(e.Delta) * step;
        Value = Math.Clamp(Math.Round(v, 1), -80, 10);
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, 46), Math.Min(s.Height, 200));

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        int slotIdx = GetSlot(this);
        if (slotIdx >= 0 && IsVisible) lastShown[slotIdx] = motion.Shown;
        if (h < CapH * 2) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        // cap centred in the column, leaving room for the scale on the left
        double cx = Math.Clamp(w / 2 + 9, 20 + CapW / 2, w - CapW / 2 - 1);

        // scale: a translucent ladder printed beside the slot. With a GlowColor it is backlit in that colour
        // (like an executor fader on a lighting desk): crisp lit dashes, no light thrown onto the panel.
        // Dimmed (channel muted) lowers the backlight; without a colour the ladder is plain silkscreen.
        var gc = GlowColor;
        bool backlit = ScaleBacklit && gc.A > 0; // off: the colour lights the fader's track instead (below)
        double level = Dimmed ? 0.3 : 1.0;
        double xl0 = cx - CapW / 2 + 2, xl1 = cx - 6, xr0 = cx + 6, xr1 = cx + CapW / 2 - 2;
        if (backlit)
        {
            var dash = Gfx.Pen(Gfx.Brush(Gfx.WithAlpha(gc, (byte)(150 * level))), 1);
            var dashMajor = Gfx.Pen(Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(gc, Colors.White, 0.35), (byte)(235 * level))), 1.2);
            var bleed = Gfx.Pen(Gfx.Brush(Gfx.WithAlpha(gc, (byte)(26 * level))), 3);
            // fine ladder between the marks
            for (double y = TrackTop; y <= TrackBottom + 0.1; y += 4)
            {
                double yy = Math.Round(y) + 0.5;
                dc.DrawLine(bleed, new Point(xl0 + 3, yy), new Point(xl1, yy));
                dc.DrawLine(bleed, new Point(xr0, yy), new Point(xr1 - 3, yy));
                dc.DrawLine(dash, new Point(xl0 + 3, yy), new Point(xl1, yy));
                dc.DrawLine(dash, new Point(xr0, yy), new Point(xr1 - 3, yy));
            }
            foreach (var m in Marks)
            {
                double yy = Math.Round(YFor(m)) + 0.5;
                dc.DrawLine(dashMajor, new Point(xl0, yy), new Point(xl1, yy));
                dc.DrawLine(dashMajor, new Point(xr0, yy), new Point(xr1, yy));
            }
        }
        foreach (var m in Marks)
        {
            double y = YFor(m);
            bool zero = m == 0;
            if (!backlit)
            {
                dc.DrawLine(zero ? TickZero : TickPen, new Point(xl0, y), new Point(xl1 + 1, y));
                dc.DrawLine(zero ? TickZero : TickPen, new Point(xr0 - 1, y), new Point(xr1, y));
            }
            string s = m <= -80 ? "∞" : m > 0 ? "+" + m : m.ToString();
            var t = Gfx.Text(s, 8.5, zero ? ScaleZero : ScaleBrush, Gfx.FaceCond, dpi);
            dc.DrawText(t, new Point(cx - CapW / 2 - t.Width - 1, y - t.Height / 2));
        }

        // slot: a cut through the panel, dark, with the lower lip catching a little light
        var slot = new Rect(cx - 3.5, TrackTop - 8, 7, TrackBottom - TrackTop + 16);
        dc.DrawRoundedRectangle(SlotBrush, SlotEdge, slot, 3.5, 3.5);
        dc.DrawLine(SlotShade, new Point(slot.Left + 1.5, slot.Top + 3), new Point(slot.Left + 1.5, slot.Bottom - 3));
        dc.DrawLine(SlotLip, new Point(slot.Left + 3, slot.Bottom + 0.5), new Point(slot.Right - 3, slot.Bottom + 0.5));

        double capY = TrackBottom - motion.Shown * (TrackBottom - TrackTop);

        // lit track: a frosted light guide fills the slot from the bottom up to the cap.
        // Diffused, not a bare LED: even, muted colour across the slot, darker toward its walls,
        // no white-hot core and only a hairline of light on the panel edge.
        if (!backlit && gc.A > 0 && motion.Shown > 0.002)
        {
            double top = capY, bot = slot.Bottom - 1.5;
            if (bot - top > 1)
            {
                double k = Dimmed ? 0.35 : 1.0;
                var glow = Gfx.Mix(Color.FromRgb(8, 9, 10), gc, 0.62 * k);
                var edge = Gfx.Mix(Color.FromRgb(8, 9, 10), gc, 0.28 * k);
                var guide = new LinearGradientBrush { StartPoint = new Point(slot.Left, 0), EndPoint = new Point(slot.Right, 0), MappingMode = BrushMappingMode.Absolute };
                guide.GradientStops.Add(new GradientStop(edge, 0));
                guide.GradientStops.Add(new GradientStop(glow, 0.32));
                guide.GradientStops.Add(new GradientStop(Gfx.Mix(glow, Colors.White, 0.08 * k), 0.5));
                guide.GradientStops.Add(new GradientStop(glow, 0.68));
                guide.GradientStops.Add(new GradientStop(edge, 1));
                guide.Freeze();
                var inner = new Rect(slot.Left + 1, top, slot.Width - 2, bot - top);
                dc.DrawRoundedRectangle(guide, null, inner, 2.5, 2.5);
                // a little darker toward the bottom, like light fading along a diffuser
                var fade = new LinearGradientBrush { StartPoint = new Point(0, top), EndPoint = new Point(0, bot), MappingMode = BrushMappingMode.Absolute };
                fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0));
                fade.GradientStops.Add(new GradientStop(Color.FromArgb(70, 0, 0, 0), 1));
                fade.Freeze();
                dc.DrawRoundedRectangle(fade, null, inner, 2.5, 2.5);
                // light on the slot lips and the panel beside it: a rendered light map, tinted in the channel colour
                var trackLight = Baked.Get("light-track.png");
                if (trackLight != null)
                {
                    var lr = new Rect(cx - 23, top, 46, bot - top);
                    var fadeEnds = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                    fadeEnds.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0));
                    fadeEnds.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), Math.Min(0.4, 10 / Math.Max(1, lr.Height))));
                    fadeEnds.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 1));
                    fadeEnds.Freeze();
                    dc.PushOpacityMask(fadeEnds);
                    dc.PushOpacityMask(new ImageBrush(trackLight) { Stretch = Stretch.Fill });
                    dc.DrawRectangle(Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(gc, Colors.White, 0.15), (byte)(120 * k))), null, lr);
                    dc.Pop(); dc.Pop();
                }
                else
                {
                    var rim = Gfx.Pen(Gfx.Brush(Gfx.WithAlpha(gc, (byte)(45 * k))), 1);
                    dc.DrawLine(rim, new Point(slot.Left - 0.5, top + 2), new Point(slot.Left - 0.5, bot - 2));
                    dc.DrawLine(rim, new Point(slot.Right + 0.5, top + 2), new Point(slot.Right + 0.5, bot - 2));
                }
            }
        }

        // cap: rendered offline with real light and soft shadow (picture), drawn so its index line sits on the value
        var sprite = Baked.Get(CapColor.R > CapColor.G * 2 && CapColor.R > 80 ? "fader-cap-red.png" : "fader-cap.png");
        if (sprite != null)
        {
            var capRect = new Rect(cx - Baked.CapLineX, capY - Baked.CapLineY * CapStretch, Baked.CapImgW, Baked.CapImgH * CapStretch);
            dc.DrawImage(sprite, capRect);
            // the lit track below lights the cap's front from underneath (rendered light map, tinted)
            var under = Baked.Get("light-cap-under.png");
            if (under != null && gc.A > 0 && motion.Shown > 0.002 && !backlit)
            {
                double k = Dimmed ? 0.35 : 1.0;
                dc.PushClip(new RectangleGeometry(new Rect(capRect.X, capRect.Y, capRect.Width, (Baked.CapLineY + 23) * CapStretch)));
                dc.PushOpacityMask(new ImageBrush(under) { Stretch = Stretch.Fill });
                dc.DrawRectangle(Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(gc, Colors.White, 0.2), (byte)(150 * k))), null, capRect);
                dc.Pop(); dc.Pop();
            }
            // a coloured index line marks a special state (sends on fader)
            bool plainLine = LineColor.R > 200 && LineColor.G > 200 && LineColor.B > 200 || LineColor.R < 40 && LineColor.G < 40 && LineColor.B < 40;
            if (!plainLine) dc.DrawRectangle(new SolidColorBrush(LineColor), null, new Rect(cx - 12.5, capY - 0.8, 25, 1.6));
            return;
        }

        // fallback if the picture is missing: drawn cap
        var cap = new Rect(cx - CapW / 2, capY - CapH / 2, CapW, CapH);
        // long soft shadow cast toward the player (light from the top of the desk)
        for (int i = 0; i < 4; i++)
            dc.DrawRoundedRectangle(Shadow2, null, new Rect(cap.X - 2 + i * 0.5, cap.Y + 6 + i * 3, cap.Width + 4 - i, cap.Height + 2), 5, 5);
        dc.DrawRoundedRectangle(Shadow, null, new Rect(cap.X - 1, cap.Y + 4, cap.Width + 2, cap.Height + 2), 4, 4);
        // the cap body seen from the front: a visible front wall under the top face
        var cc = CapColor;
        var wall = new Rect(cap.X + 0.5, cap.Bottom - 4, cap.Width - 1, 8);
        bool ledOn = false;
        // the front wall looks straight down the lit slot, so it takes on the LED colour
        var wallTop = ledOn ? Gfx.Mix(Gfx.Mix(cc, Colors.Black, 0.45), gc, 0.5) : Gfx.Mix(cc, Colors.Black, 0.45);
        var wallBrush = new LinearGradientBrush(wallTop, Gfx.Mix(cc, Colors.Black, 0.8), 90); wallBrush.Freeze();
        dc.DrawRoundedRectangle(wallBrush, Gfx.Pen(Gfx.Brush(255, 6, 6, 7), 1), wall, 3, 3);
        // moulded cap, profile from back to front: lit back slope, flat, concave finger dip, flat, shaded front slope
        var body = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.White, 0.42), 0));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.White, 0.22), 0.07));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.White, 0.08), 0.20));
        body.GradientStops.Add(new GradientStop(cc, 0.32));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.Black, 0.32), 0.44));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.Black, 0.18), 0.50));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.White, 0.14), 0.58));
        body.GradientStops.Add(new GradientStop(cc, 0.70));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.Black, 0.30), 0.80));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(cc, Colors.Black, 0.62), 1));
        body.Freeze();
        dc.DrawRoundedRectangle(body, Gfx.Pen(Gfx.Brush(255, 6, 6, 7), 1), cap, 3.5, 3.5);
        dc.PushClip(new RectangleGeometry(cap, 3.5, 3.5));
        // rounded sides: light falls from the upper left, the right flank sits in shadow
        dc.DrawRectangle(CapSideShade, null, cap);
        dc.DrawRectangle(Gfx.GrainSoft, null, cap);
        // specular highlight along the back edge and on the rim of the dip
        // how much of the desk light reaches the cap where it stands now: caps pushed up shine more
        double lit = DeskLight.At(this, new Point(cx, cap.Top));
        dc.DrawRectangle(Gfx.Brush(DeskLight.WarmA(40 + 150 * lit)), null, new Rect(cap.Left + 4, cap.Top + 1.5, cap.Width - 10, 1.2));
        dc.DrawRectangle(Gfx.Brush(DeskLight.WarmA(18 + 60 * lit)), null, new Rect(cap.Left + 2, cap.Top + 2.7, cap.Width - 6, 3));
        dc.DrawRectangle(Gfx.Brush(DeskLight.WarmA(15 + 55 * lit)), null, new Rect(cap.Left + 3, cap.Top + cap.Height * 0.57, cap.Width - 8, 1));
        // worn finger spot: the matte texture is rubbed glossy in the dip, with a few fine scratches
        dc.DrawEllipse(CapPolish, null, new Point(cx - 1, capY + 1), cap.Width * 0.36, cap.Height * 0.2);
        dc.DrawRectangle(CapScratches, null, cap);
        // the part of the cap in its own shadow gets darker the less light arrives
        dc.DrawRectangle(Gfx.Brush((byte)(110 * (1 - lit)), 0, 0, 0), null, cap);
        dc.Pop();
        // index line, slightly glowing like a printed luminous stripe
        dc.DrawRectangle(Gfx.Brush(Gfx.WithAlpha(LineColor, 60)), null, new Rect(cap.Left + 1, capY - 2.5, cap.Width - 2, 5));
        dc.DrawRectangle(new SolidColorBrush(LineColor), null, new Rect(cap.Left + 2, capY - 1, cap.Width - 4, 2));
    }
}
