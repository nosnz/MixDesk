using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>
/// A piece of console chassis behind its content: anodised metal with a fine brushed grain,
/// bevelled edges and optional corner screws. Recessed = a well cut into the surface (fader bay, screen bezel).
/// </summary>
public sealed class Plate : Decorator
{
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Color), typeof(Plate),
        new FrameworkPropertyMetadata(Color.FromRgb(40, 42, 46), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ScrewsProperty = DependencyProperty.Register(nameof(Screws), typeof(bool), typeof(Plate),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty RecessedProperty = DependencyProperty.Register(nameof(Recessed), typeof(bool), typeof(Plate),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(nameof(Padding), typeof(Thickness), typeof(Plate),
        new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(Plate),
        new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public Color Tone { get => (Color)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public bool Screws { get => (bool)GetValue(ScrewsProperty); set => SetValue(ScrewsProperty, value); }
    public bool Recessed { get => (bool)GetValue(RecessedProperty); set => SetValue(RecessedProperty, value); }
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    public static readonly DependencyProperty DepthProperty = DependencyProperty.Register(nameof(Depth), typeof(double), typeof(Plate),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsArrange));
    /// <summary>Height of the plate's front edge in px: a raised section shows its front face below the top surface.</summary>
    public double Depth { get => (double)GetValue(DepthProperty); set => SetValue(DepthProperty, value); }

    protected override Size MeasureOverride(Size s)
    {
        var p = Padding;
        var inner = new Size(Math.Max(0, s.Width - p.Left - p.Right), Math.Max(0, s.Height - p.Top - p.Bottom));
        if (Child == null) return new Size(p.Left + p.Right, p.Top + p.Bottom);
        Child.Measure(inner);
        return new Size(Child.DesiredSize.Width + p.Left + p.Right, Child.DesiredSize.Height + p.Top + p.Bottom);
    }

    protected override Size ArrangeOverride(Size s)
    {
        var p = Padding;
        Child?.Arrange(new Rect(p.Left, p.Top, Math.Max(0, s.Width - p.Left - p.Right), Math.Max(0, s.Height - p.Top - p.Bottom - Depth)));
        return s;
    }

    static readonly Pen Grain1 = Gfx.Pen(Gfx.Brush(10, 255, 255, 255), 1);
    static readonly Pen Grain2 = Gfx.Pen(Gfx.Brush(16, 0, 0, 0), 1);
    static readonly Pen EdgeDark = Gfx.Pen(Gfx.Brush(255, 6, 7, 8), 1);
    static readonly Pen BevelHi = Gfx.Pen(Gfx.Brush(46, 255, 255, 255), 1);
    static readonly Pen BevelLo = Gfx.Pen(Gfx.Brush(120, 0, 0, 0), 1);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4) return;
        double r = Radius;
        var rect = new Rect(0.5, 0.5, w - 1, h - 1);
        var t = Tone;

        if (Recessed)
        {
            // a well: darker floor, shadow along the top/left inner edge, light catch on the bottom lip
            var floor = new LinearGradientBrush(Gfx.Mix(t, Colors.Black, 0.25), Gfx.Mix(t, Colors.Black, 0.05), 90); floor.Freeze();
            dc.DrawRoundedRectangle(floor, EdgeDark, rect, r, r);
            for (int i = 0; i < 6; i++)
            {
                var sh = Gfx.Pen(Gfx.Brush((byte)(70 - i * 11), 0, 0, 0), 1);
                dc.DrawLine(sh, new Point(r + 1, 1.5 + i), new Point(w - r - 1, 1.5 + i));
            }
            dc.DrawLine(BevelHi, new Point(r, h - 0.5), new Point(w - r, h - 0.5));
            return;
        }

        // drop shadow under the plate
        dc.DrawRoundedRectangle(Gfx.Brush(40, 0, 0, 0), null, new Rect(-2, 4, w + 4, h + 2), r + 2, r + 2);
        dc.DrawRoundedRectangle(Gfx.Brush(90, 0, 0, 0), null, new Rect(1, 3, w - 1, h - 2), r, r);

        double dep = Math.Min(Depth, h / 3);
        if (dep > 0)
        {
            // front face of a raised section: darker, lit a little at its top edge
            var face = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            face.GradientStops.Add(new GradientStop(Gfx.Mix(t, Colors.White, 0.10), 0));
            face.GradientStops.Add(new GradientStop(Gfx.Mix(t, Colors.Black, 0.45), 0.25));
            face.GradientStops.Add(new GradientStop(Gfx.Mix(t, Colors.Black, 0.75), 1));
            face.Freeze();
            dc.DrawRoundedRectangle(face, EdgeDark, new Rect(0.5, h - dep - r, w - 1, dep + r - 0.5), r, r);
            h -= dep;
            rect = new Rect(0.5, 0.5, w - 1, h - 1);
        }

        var body = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        body.GradientStops.Add(new GradientStop(Gfx.Mix(t, Colors.White, 0.07), 0));
        body.GradientStops.Add(new GradientStop(t, 0.35));
        body.GradientStops.Add(new GradientStop(Gfx.Mix(t, Colors.Black, 0.18), 1));
        body.Freeze();
        dc.DrawRoundedRectangle(body, EdgeDark, rect, r, r);

        // matte powder coat: fine grain, then the room light falling on the surface from above
        dc.PushClip(new RectangleGeometry(new Rect(1, 1, w - 2, h - 2), r, r));
        dc.DrawRectangle(Gfx.Grain, null, new Rect(0, 0, w, h));
        // light from the desk's LED strip: how much reaches this plate's top and bottom, and its sides
        double lTop = DeskLight.At(this, new Point(w / 2, 0)), lBot = DeskLight.At(this, new Point(w / 2, h));
        double lLeft = DeskLight.At(this, new Point(0, h / 2)), lMid = DeskLight.At(this, new Point(w / 2, h / 2)), lRight = DeskLight.At(this, new Point(w, h / 2));
        // wear: scratches and dust only show where light catches them
        var scratchFade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        scratchFade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * Math.Clamp(0.12 + 0.9 * lTop, 0, 1)), 0, 0, 0), 0));
        scratchFade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * Math.Clamp(0.12 + 0.9 * lBot, 0, 1)), 0, 0, 0), 1));
        scratchFade.Freeze();
        dc.PushOpacityMask(scratchFade);
        dc.DrawRectangle(Gfx.ScratchBrush(w * 7.3 + h * 1.7, w * 2.1 + h * 5.9, 0.55), null, new Rect(0, 0, w, h));
        dc.Pop();
        var wash = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        wash.GradientStops.Add(new GradientStop(DeskLight.WarmA(40 * lTop), 0));
        wash.GradientStops.Add(new GradientStop(DeskLight.WarmA(40 * (lTop * 0.55 + lBot * 0.45)), 0.35));
        wash.GradientStops.Add(new GradientStop(DeskLight.WarmA(40 * lBot), 1));
        wash.Freeze();
        dc.DrawRectangle(wash, null, new Rect(0, 0, w, h));
        // dark room: what the strip doesn't reach sinks into black
        var dark = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        dark.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(150 * (1 - lTop)), 0, 0, 0), 0));
        dark.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(150 * (1 - lBot)), 0, 0, 0), 1));
        dark.Freeze();
        dc.DrawRectangle(dark, null, new Rect(0, 0, w, h));
        // the light fades toward the far ends of the strip
        double dl = Math.Clamp(1 - lLeft / Math.Max(0.01, lMid), 0, 1), dr = Math.Clamp(1 - lRight / Math.Max(0.01, lMid), 0, 1);
        if (dl + dr > 0.01)
        {
            var sides = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            sides.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(150 * dl), 0, 0, 0), 0));
            sides.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.5));
            sides.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(150 * dr), 0, 0, 0), 1));
            sides.Freeze();
            dc.DrawRectangle(sides, null, new Rect(0, 0, w, h));
        }
        dc.Pop();

        // machined chamfer: the top edge faces the strip and catches its warm light, the front edge is in shadow
        for (int i = 0; i < 4; i++)
        {
            double hi = (70 - i * 16) * (0.35 + 0.9 * lTop);
            byte lo = (byte)(140 - i * 32), side = (byte)(22 - i * 5), sideLo = (byte)(60 - i * 14);
            dc.DrawLine(Gfx.Pen(Gfx.Brush(DeskLight.WarmA(hi)), 1), new Point(r, 1.5 + i), new Point(w - r, 1.5 + i));
            dc.DrawLine(Gfx.Pen(Gfx.Brush(lo, 0, 0, 0), 1), new Point(r, h - 1.5 - i), new Point(w - r, h - 1.5 - i));
            // sides: lit on the one facing the strip's middle
            bool leftOfCentre = lLeft < lRight;
            dc.DrawLine(Gfx.Pen(Gfx.Brush(DeskLight.WarmA(side * (0.5 + lMid))), 1), new Point(leftOfCentre ? w - 1.5 - i : 1.5 + i, r), new Point(leftOfCentre ? w - 1.5 - i : 1.5 + i, h - r));
            dc.DrawLine(Gfx.Pen(Gfx.Brush(sideLo, 0, 0, 0), 1), new Point(leftOfCentre ? 1.5 + i : w - 1.5 - i, r), new Point(leftOfCentre ? 1.5 + i : w - 1.5 - i, h - r));
        }

        // chipped paint along the edges, mostly the top edge and the corners where things get knocked
        var rnd = new Random((int)(w * 31 + h * 17));
        int nicks = (int)(w / 35);
        for (int i = 0; i < nicks; i++)
        {
            double x = r + rnd.NextDouble() * (w - 2 * r), len = 0.8 + Math.Pow(rnd.NextDouble(), 2) * 5;
            double y = 1.2 + rnd.NextDouble() * 2.2;
            dc.DrawLine(Gfx.Pen(Gfx.Brush(DeskLight.WarmA((50 + rnd.Next(110)) * (0.25 + lTop))), 0.9), new Point(x, y), new Point(x + len, y + (rnd.NextDouble() - 0.5)));
        }
        for (int i = 0; i < nicks / 3; i++)
        {
            double x = r + rnd.NextDouble() * (w - 2 * r);
            dc.DrawLine(Gfx.Pen(Gfx.Brush(DeskLight.WarmA((30 + rnd.Next(60)) * (0.2 + lBot))), 0.8), new Point(x, h - 2.2), new Point(x + 0.8 + rnd.NextDouble() * 3, h - 2.2));
        }
        foreach (var corner in new[] { new Point(3, 3), new Point(w - 3, 3), new Point(3, h - 3), new Point(w - 3, h - 3) })
            for (int i = 0; i < 4; i++)
            {
                double a = rnd.NextDouble() * Math.PI * 2, d = rnd.NextDouble() * 3;
                dc.DrawEllipse(Gfx.Brush(DeskLight.WarmA((40 + rnd.Next(80)) * (0.3 + lMid))), null,
                    new Point(corner.X + Math.Cos(a) * d, corner.Y + Math.Sin(a) * d), 0.5 + rnd.NextDouble() * 0.7, 0.4 + rnd.NextDouble() * 0.5);
            }

        if (Screws && w > 60 && h > 60)
        {
            DrawScrew(dc, new Point(8, 8), 0.6);
            DrawScrew(dc, new Point(w - 8, 8), 2.1);
            DrawScrew(dc, new Point(8, h - 8), 1.2);
            DrawScrew(dc, new Point(w - 8, h - 8), 0.2);
        }
    }

    static readonly Brush ScrewHead;
    static readonly Pen ScrewSlot = Gfx.Pen(Gfx.Brush(255, 12, 13, 14), 1.3);
    static Plate()
    {
        var g = new RadialGradientBrush(Color.FromRgb(92, 96, 102), Color.FromRgb(30, 32, 35)) { GradientOrigin = new Point(0.35, 0.3) };
        g.Freeze(); ScrewHead = g;
    }

    internal static void DrawScrew(DrawingContext dc, Point c, double angle)
    {
        dc.DrawEllipse(Gfx.Brush(150, 0, 0, 0), null, new Point(c.X, c.Y + 0.8), 3.6, 3.6);
        dc.DrawEllipse(ScrewHead, EdgeDark, c, 3.2, 3.2);
        double dx = Math.Cos(angle) * 2.3, dy = Math.Sin(angle) * 2.3;
        dc.DrawLine(ScrewSlot, new Point(c.X - dx, c.Y - dy), new Point(c.X + dx, c.Y + dy));
        dc.DrawLine(ScrewSlot, new Point(c.X - dy, c.Y + dx), new Point(c.X + dy, c.Y - dx));
    }
}
