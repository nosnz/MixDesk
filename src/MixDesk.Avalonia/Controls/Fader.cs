using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace MixDesk.Controls;

/// <summary>Long-throw console fader with dB scale, value in dB (-80 = -inf .. +10).</summary>
public sealed class Fader : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Fader, double>(nameof(Value), 0.0, defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<Color> CapColorProperty = AvaloniaProperty.Register<Fader, Color>(nameof(CapColor), Color.FromRgb(44, 46, 50));
    public static readonly StyledProperty<Color> LineColorProperty = AvaloniaProperty.Register<Fader, Color>(nameof(LineColor), Color.FromRgb(236, 238, 240));
    public static readonly StyledProperty<Color> GlowColorProperty = AvaloniaProperty.Register<Fader, Color>(nameof(GlowColor), Colors.Transparent);
    public static readonly StyledProperty<bool> DimmedProperty = AvaloniaProperty.Register<Fader, bool>(nameof(Dimmed));
    /// <summary>Physical strip position (motor memory): inherited from the strip container.</summary>
    public static readonly AttachedProperty<int> SlotProperty = AvaloniaProperty.RegisterAttached<Fader, Control, int>("Slot", -1, inherits: true);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Color CapColor { get => GetValue(CapColorProperty); set => SetValue(CapColorProperty, value); }
    public Color LineColor { get => GetValue(LineColorProperty); set => SetValue(LineColorProperty, value); }
    /// <summary>Colour of the lit track (channel colour). Transparent = unlit.</summary>
    public Color GlowColor { get => GetValue(GlowColorProperty); set => SetValue(GlowColorProperty, value); }
    /// <summary>Light at low level (channel muted).</summary>
    public bool Dimmed { get => GetValue(DimmedProperty); set => SetValue(DimmedProperty, value); }
    public static int GetSlot(Control c) => c.GetValue(SlotProperty);
    public static void SetSlot(Control c, int v) => c.SetValue(SlotProperty, v);

    static Fader()
    {
        AffectsRender<Fader>(ValueProperty, CapColorProperty, LineColorProperty, GlowColorProperty, DimmedProperty);
        ValueProperty.Changed.AddClassHandler<Fader>((f, e) =>
        {
            double p = DbToPos(f.Value);
            if (f.dragging) f.motion.Jump(p); else f.motion.MoveTo(p);
        });
    }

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

    const double CapStretch = 1.4;
    const double CapH = 40 * CapStretch, CapW = 30;
    static readonly IBrush SlotBrush = Gfx.Brush(255, 4, 5, 6);
    static readonly IPen SlotEdge = Gfx.PenB(255, 40, 42, 46, 1);
    static readonly IBrush ScaleBrush = Gfx.Brush(255, 150, 155, 162);
    static readonly IBrush ScaleZero = Gfx.Brush(255, 222, 226, 230);
    static readonly IPen TickPen = Gfx.PenB(255, 92, 97, 104, 1);
    static readonly IPen TickZero = Gfx.PenB(255, 170, 180, 190, 1);
    static readonly IPen SlotShade = Gfx.PenB(255, 0, 0, 0, 2);
    static readonly IPen SlotLip = Gfx.PenB(40, 255, 255, 255, 1);

    readonly Motion motion;
    public Fader()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        motion = new Motion(this, 520, 140);
        motion.Jump(DbToPos(0));
    }

    // ---- motor memory per physical fader position ----
    // When a strip's content is rebuilt on a layer change, the fader starts where the previous one stood and travels.
    static readonly Dictionary<int, double> lastShown = new();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        motion.Jump(DbToPos(Value));
        int slot = GetSlot(this);
        if (slot < 0) return;
        double target = DbToPos(Value);
        if (lastShown.TryGetValue(slot, out double p) && Math.Abs(p - target) > 0.002)
        {
            motion.Jump(p);
            Avalonia.Threading.Dispatcher.UIThread.Post(() => motion.MoveTo(target), Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    double TrackTop => CapH / 2 + 2;
    double TrackBottom => Bounds.Height - CapH / 2 - 8;

    bool dragging;
    double grabOffset;

    double YFor(double db) => TrackBottom - DbToPos(db) * (TrackBottom - TrackTop);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) { Value = 0; e.Handled = true; return; }
        double y = e.GetPosition(this).Y, capY = YFor(Value);
        grabOffset = Math.Abs(y - capY) <= CapH / 2 ? y - capY : 0;
        dragging = true;
        e.Pointer.Capture(this);
        SetFromY(y, e.KeyModifiers);
        e.Handled = true;
    }

    void SetFromY(double y, KeyModifiers mods)
    {
        double fine = mods.HasFlag(KeyModifiers.Shift) ? 0.25 : 1;
        double pos = (TrackBottom - (y - grabOffset)) / (TrackBottom - TrackTop);
        double db = PosToDb(Math.Clamp(pos, 0, 1));
        if (fine < 1) db = Value + (db - Value) * fine;
        if (Math.Abs(db) < 0.4) db = 0; // detent at unity
        Value = Math.Round(db, 1);
    }

    protected override void OnPointerMoved(PointerEventArgs e) { if (dragging) SetFromY(e.GetPosition(this).Y, e.KeyModifiers); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { dragging = false; e.Pointer.Capture(null); }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { dragging = false; }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : 1;
        double v = Value <= -79.9 && e.Delta.Y > 0 ? -60 : Value + Math.Sign(e.Delta.Y) * step;
        Value = Math.Clamp(Math.Round(v, 1), -80, 10);
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size s) => new(Math.Min(s.Width, 46), Math.Min(s.Height, 200));

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        int slotIdx = GetSlot(this);
        if (slotIdx >= 0 && IsEffectivelyVisible) lastShown[slotIdx] = motion.Shown;
        if (h < CapH * 2) return;
        double cx = Math.Clamp(w / 2 + 9, 20 + CapW / 2, w - CapW / 2 - 1);
        var gc = GlowColor;
        double xl0 = cx - CapW / 2 + 2, xl1 = cx - 6, xr0 = cx + 6, xr1 = cx + CapW / 2 - 2;

        foreach (var m in Marks)
        {
            double y = YFor(m);
            bool zero = m == 0;
            dc.DrawLine(zero ? TickZero : TickPen, new Point(xl0, y), new Point(xl1 + 1, y));
            dc.DrawLine(zero ? TickZero : TickPen, new Point(xr0 - 1, y), new Point(xr1, y));
            string s = m <= -80 ? "∞" : m > 0 ? "+" + m : m.ToString();
            var t = Gfx.Text(s, 8.5, zero ? ScaleZero : ScaleBrush, Gfx.FaceCond);
            dc.DrawText(t, new Point(cx - CapW / 2 - t.Width - 1, y - t.Height / 2));
        }

        // slot: a cut through the panel, dark, with the lower lip catching a little light
        var slot = new Rect(cx - 3.5, TrackTop - 8, 7, TrackBottom - TrackTop + 16);
        dc.DrawRectangle(SlotBrush, SlotEdge, slot, 3.5, 3.5);
        dc.DrawLine(SlotShade, new Point(slot.Left + 1.5, slot.Top + 3), new Point(slot.Left + 1.5, slot.Bottom - 3));
        dc.DrawLine(SlotLip, new Point(slot.Left + 3, slot.Bottom + 0.5), new Point(slot.Right - 3, slot.Bottom + 0.5));

        double capY = TrackBottom - motion.Shown * (TrackBottom - TrackTop);

        // lit track: a frosted light guide fills the slot from the bottom up to the cap
        if (gc.A > 0 && motion.Shown > 0.002)
        {
            double top = capY, bot = slot.Bottom - 1.5;
            if (bot - top > 1)
            {
                double k = Dimmed ? 0.35 : 1.0;
                var glow = Gfx.Mix(Color.FromRgb(8, 9, 10), gc, 0.62 * k);
                var edge = Gfx.Mix(Color.FromRgb(8, 9, 10), gc, 0.28 * k);
                var guide = Gfx.LinearAbs(new Point(slot.Left, 0), new Point(slot.Right, 0),
                    (edge, 0), (glow, 0.32), (Gfx.Mix(glow, Colors.White, 0.08 * k), 0.5), (glow, 0.68), (edge, 1));
                var inner = new Rect(slot.Left + 1, top, slot.Width - 2, bot - top);
                dc.DrawRectangle(guide, null, inner, 2.5, 2.5);
                var fade = Gfx.LinearAbs(new Point(0, top), new Point(0, bot), (Color.FromArgb(0, 0, 0, 0), 0), (Color.FromArgb(70, 0, 0, 0), 1));
                dc.DrawRectangle(fade, null, inner, 2.5, 2.5);
                // light on the slot lips and the panel beside it: a rendered light map, tinted in the channel colour
                var trackLight = Baked.Get("light-track.png");
                if (trackLight != null)
                {
                    var lr = new Rect(cx - 23, top, 46, bot - top);
                    var fadeEnds = Gfx.Linear(0, 0, 0, 1, (Color.FromArgb(0, 0, 0, 0), 0),
                        (Color.FromArgb(255, 0, 0, 0), Math.Min(0.4, 10 / Math.Max(1, lr.Height))), (Color.FromArgb(255, 0, 0, 0), 1));
                    using (dc.PushOpacityMask(fadeEnds, lr))
                        Baked.DrawMasked(dc, trackLight, lr, Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(gc, Colors.White, 0.15), (byte)(120 * k))));
                }
            }
        }

        // cap: rendered offline with real light and soft shadow, drawn so its index line sits on the value
        var sprite = Baked.Get(CapColor.R > CapColor.G * 2 && CapColor.R > 80 ? "fader-cap-red.png" : "fader-cap.png");
        if (sprite != null)
        {
            var capRect = new Rect(cx - Baked.CapLineX, capY - Baked.CapLineY * CapStretch, Baked.CapImgW, Baked.CapImgH * CapStretch);
            dc.DrawImage(sprite, capRect);
            var under = Baked.Get("light-cap-under.png");
            if (under != null && gc.A > 0 && motion.Shown > 0.002)
            {
                double k = Dimmed ? 0.35 : 1.0;
                using (dc.PushClip(new Rect(capRect.X, capRect.Y, capRect.Width, (Baked.CapLineY + 23) * CapStretch)))
                    Baked.DrawMasked(dc, under, capRect, Gfx.Brush(Gfx.WithAlpha(Gfx.Mix(gc, Colors.White, 0.2), (byte)(150 * k))));
            }
            // a coloured index line marks a special state (sends on fader)
            var lc = LineColor;
            bool plainLine = lc.R > 200 && lc.G > 200 && lc.B > 200 || lc.R < 40 && lc.G < 40 && lc.B < 40;
            if (!plainLine) dc.DrawRectangle(new SolidColorBrush(lc), null, new Rect(cx - 12.5, capY - 0.8, 25, 1.6));
            return;
        }

        // fallback if the picture is missing: plain drawn cap
        var cap = new Rect(cx - CapW / 2, capY - CapH / 2, CapW, CapH);
        dc.DrawRectangle(Gfx.Brush(120, 0, 0, 0), null, new Rect(cap.X - 1, cap.Y + 4, cap.Width + 2, cap.Height + 2), 4, 4);
        var cc = CapColor;
        var body = Gfx.Linear(0, 0, 0, 1, (Gfx.Mix(cc, Colors.White, 0.3), 0), (cc, 0.4), (Gfx.Mix(cc, Colors.Black, 0.5), 1));
        dc.DrawRectangle(body, Gfx.PenB(255, 6, 6, 7, 1), cap, 3.5, 3.5);
        dc.DrawRectangle(new SolidColorBrush(LineColor), null, new Rect(cap.Left + 2, capY - 1, cap.Width - 4, 2));
    }
}
