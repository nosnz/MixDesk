using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace MixDesk.Controls;

/// <summary>
/// A piece of console chassis behind its content: powder-coated metal with fine grain,
/// bevelled edges and optional corner screws, lit by the desk's LED strip.
/// </summary>
public sealed class Plate : Decorator
{
    public static readonly StyledProperty<Color> ToneProperty = AvaloniaProperty.Register<Plate, Color>(nameof(Tone), Color.FromRgb(40, 42, 46));
    public static readonly StyledProperty<bool> ScrewsProperty = AvaloniaProperty.Register<Plate, bool>(nameof(Screws), true);
    public static readonly StyledProperty<double> RadiusProperty = AvaloniaProperty.Register<Plate, double>(nameof(Radius), 4.0);
    /// <summary>Height of the plate's front edge in px: a raised section shows its front face below the top surface.</summary>
    public static readonly StyledProperty<double> DepthProperty = AvaloniaProperty.Register<Plate, double>(nameof(Depth));

    public Color Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public bool Screws { get => GetValue(ScrewsProperty); set => SetValue(ScrewsProperty, value); }
    public double Radius { get => GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public double Depth { get => GetValue(DepthProperty); set => SetValue(DepthProperty, value); }

    static Plate()
    {
        AffectsRender<Plate>(ToneProperty, ScrewsProperty, RadiusProperty, DepthProperty);
        AffectsArrange<Plate>(DepthProperty);
    }

    protected override Size ArrangeOverride(Size s)
    {
        var p = Padding;
        Child?.Arrange(new Rect(p.Left, p.Top, Math.Max(0, s.Width - p.Left - p.Right), Math.Max(0, s.Height - p.Top - p.Bottom - Depth)));
        return s;
    }

    static readonly IPen EdgeDark = Gfx.PenB(255, 6, 7, 8, 1);
    static readonly IBrush ScrewHead = new RadialGradientBrush
    {
        GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromRgb(92, 96, 102), 0), new GradientStop(Color.FromRgb(30, 32, 35), 1) },
    };
    static readonly IPen ScrewSlot = Gfx.PenB(255, 12, 13, 14, 1.3);

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 4 || h < 4) return;
        double r = Radius;
        var rect = new Rect(0.5, 0.5, w - 1, h - 1);
        var t = Tone;

        // drop shadow under the plate
        dc.DrawRectangle(Gfx.Brush(40, 0, 0, 0), null, new Rect(-2, 4, w + 4, h + 2), r + 2, r + 2);
        dc.DrawRectangle(Gfx.Brush(90, 0, 0, 0), null, new Rect(1, 3, w - 1, h - 2), r, r);

        double dep = Math.Min(Depth, h / 3);
        if (dep > 0)
        {
            // front face of a raised section: darker, lit a little at its top edge
            var face = Gfx.Linear(0, 0, 0, 1, (Gfx.Mix(t, Colors.White, 0.10), 0), (Gfx.Mix(t, Colors.Black, 0.45), 0.25), (Gfx.Mix(t, Colors.Black, 0.75), 1));
            dc.DrawRectangle(face, EdgeDark, new Rect(0.5, h - dep - r, w - 1, dep + r - 0.5), r, r);
            h -= dep;
            rect = new Rect(0.5, 0.5, w - 1, h - 1);
        }

        var body = Gfx.Linear(0, 0, 0, 1, (Gfx.Mix(t, Colors.White, 0.07), 0), (t, 0.35), (Gfx.Mix(t, Colors.Black, 0.18), 1));
        dc.DrawRectangle(body, EdgeDark, rect, r, r);

        double lTop = DeskLight.At(this, new Point(w / 2, 0)), lBot = DeskLight.At(this, new Point(w / 2, h));
        double lLeft = DeskLight.At(this, new Point(0, h / 2)), lMid = DeskLight.At(this, new Point(w / 2, h / 2)), lRight = DeskLight.At(this, new Point(w, h / 2));
        var inner = new Rect(0, 0, w, h);
        using (dc.PushClip(new RoundedRect(new Rect(1, 1, w - 2, h - 2), r)))
        {
            // matte powder coat: fine grain, then the room light falling on the surface from above
            dc.DrawRectangle(Gfx.Grain, null, inner);
            // wear: scratches and dust only show where light catches them
            var scratchFade = Gfx.Linear(0, 0, 0, 1,
                (Color.FromArgb((byte)(255 * Math.Clamp(0.12 + 0.9 * lTop, 0, 1)), 0, 0, 0), 0),
                (Color.FromArgb((byte)(255 * Math.Clamp(0.12 + 0.9 * lBot, 0, 1)), 0, 0, 0), 1));
            using (dc.PushOpacityMask(scratchFade, inner))
                dc.DrawRectangle(Gfx.ScratchBrush(w * 7.3 + h * 1.7, w * 2.1 + h * 5.9, 0.55), null, inner);
            dc.DrawRectangle(Gfx.Linear(0, 0, 0, 1, (DeskLight.WarmA(40 * lTop), 0), (DeskLight.WarmA(40 * (lTop * 0.55 + lBot * 0.45)), 0.35), (DeskLight.WarmA(40 * lBot), 1)), null, inner);
            // dark room: what the strip doesn't reach sinks into black
            dc.DrawRectangle(Gfx.Linear(0, 0, 0, 1, (Color.FromArgb((byte)(150 * (1 - lTop)), 0, 0, 0), 0), (Color.FromArgb((byte)(150 * (1 - lBot)), 0, 0, 0), 1)), null, inner);
            double dl = Math.Clamp(1 - lLeft / Math.Max(0.01, lMid), 0, 1), dr = Math.Clamp(1 - lRight / Math.Max(0.01, lMid), 0, 1);
            if (dl + dr > 0.01)
                dc.DrawRectangle(Gfx.Linear(0, 0, 1, 0, (Color.FromArgb((byte)(150 * dl), 0, 0, 0), 0), (Color.FromArgb(0, 0, 0, 0), 0.5), (Color.FromArgb((byte)(150 * dr), 0, 0, 0), 1)), null, inner);
        }

        // machined chamfer: the top edge faces the strip and catches its warm light, the front edge is in shadow
        bool leftOfCentre = lLeft < lRight;
        for (int i = 0; i < 4; i++)
        {
            double hi = (70 - i * 16) * (0.35 + 0.9 * lTop);
            byte lo = (byte)(140 - i * 32), side = (byte)(22 - i * 5), sideLo = (byte)(60 - i * 14);
            dc.DrawLine(Gfx.Pen(DeskLight.WarmA(hi), 1), new Point(r, 1.5 + i), new Point(w - r, 1.5 + i));
            dc.DrawLine(Gfx.PenB(lo, 0, 0, 0, 1), new Point(r, h - 1.5 - i), new Point(w - r, h - 1.5 - i));
            dc.DrawLine(Gfx.Pen(DeskLight.WarmA(side * (0.5 + lMid)), 1), new Point(leftOfCentre ? w - 1.5 - i : 1.5 + i, r), new Point(leftOfCentre ? w - 1.5 - i : 1.5 + i, h - r));
            dc.DrawLine(Gfx.PenB(sideLo, 0, 0, 0, 1), new Point(leftOfCentre ? 1.5 + i : w - 1.5 - i, r), new Point(leftOfCentre ? 1.5 + i : w - 1.5 - i, h - r));
        }

        // chipped paint along the edges, mostly the top edge and the corners
        var rnd = new Random((int)(w * 31 + h * 17));
        int nicks = (int)(w / 35);
        for (int i = 0; i < nicks; i++)
        {
            double x = r + rnd.NextDouble() * (w - 2 * r), len = 0.8 + Math.Pow(rnd.NextDouble(), 2) * 5;
            double y = 1.2 + rnd.NextDouble() * 2.2;
            dc.DrawLine(Gfx.Pen(DeskLight.WarmA((50 + rnd.Next(110)) * (0.25 + lTop)), 0.9), new Point(x, y), new Point(x + len, y + (rnd.NextDouble() - 0.5)));
        }
        for (int i = 0; i < nicks / 3; i++)
        {
            double x = r + rnd.NextDouble() * (w - 2 * r);
            dc.DrawLine(Gfx.Pen(DeskLight.WarmA((30 + rnd.Next(60)) * (0.2 + lBot)), 0.8), new Point(x, h - 2.2), new Point(x + 0.8 + rnd.NextDouble() * 3, h - 2.2));
        }

        if (Screws && w > 60 && h > 60)
        {
            DrawScrew(dc, new Point(8, 8), 0.6);
            DrawScrew(dc, new Point(w - 8, 8), 2.1);
            DrawScrew(dc, new Point(8, h - 8), 1.2);
            DrawScrew(dc, new Point(w - 8, h - 8), 0.2);
        }
    }

    static void DrawScrew(DrawingContext dc, Point c, double angle)
    {
        dc.DrawEllipse(Gfx.Brush(150, 0, 0, 0), null, new Point(c.X, c.Y + 0.8), 3.6, 3.6);
        dc.DrawEllipse(ScrewHead, EdgeDark, c, 3.2, 3.2);
        double dx = Math.Cos(angle) * 2.3, dy = Math.Sin(angle) * 2.3;
        dc.DrawLine(ScrewSlot, new Point(c.X - dx, c.Y - dy), new Point(c.X + dx, c.Y + dy));
        dc.DrawLine(ScrewSlot, new Point(c.X - dy, c.Y + dx), new Point(c.X + dy, c.Y - dx));
    }
}
