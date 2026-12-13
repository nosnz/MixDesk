using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;

namespace MixDesk.Controls;

internal static class Gfx
{
    // Bahnschrift on Windows; on Linux the first DIN-like or plain sans font that is installed
    static readonly FontFamily Family = new("Bahnschrift, Barlow, DIN Alternate, Noto Sans, DejaVu Sans, Liberation Sans, sans-serif");
    public static readonly Typeface Face = new(Family, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal);
    public static readonly Typeface FaceBold = new(Family, FontStyle.Normal, FontWeight.SemiBold, FontStretch.Normal);
    public static readonly Typeface FaceCond = new(Family, FontStyle.Normal, FontWeight.Normal, FontStretch.Condensed);

    /// <summary>Fine powder-coat grain: a tiling bitmap of tiny light and dark specks.</summary>
    public static readonly IBrush Grain = MakeGrain(256, 1, 13);
    /// <summary>Coarser, softer speckle for plastic (fader caps, key caps).</summary>
    public static readonly IBrush GrainSoft = MakeGrain(128, 7, 9);

    static IBrush MakeGrain(int size, int seed, int strength)
    {
        var px = new byte[size * size * 4];
        var rnd = new Random(seed);
        for (int i = 0; i < size * size; i++)
        {
            int v = rnd.Next(256);
            bool light = v > 128;
            byte a = (byte)(Math.Abs(v - 128) * strength / 128);
            byte c = light ? (byte)255 : (byte)0;
            byte pc = (byte)(c * a / 255); // premultiplied BGRA
            px[i * 4] = pc; px[i * 4 + 1] = pc; px[i * 4 + 2] = pc; px[i * 4 + 3] = a;
        }
        var bmp = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = bmp.Lock())
            for (int y = 0; y < size; y++) Marshal.Copy(px, y * size * 4, fb.Address + y * fb.RowBytes, size * 4);
        return Tile(bmp, size, size, 0, 0, 1);
    }

    static ImageBrush Tile(IImageBrushSource bmp, double w, double h, double ox, double oy, double opacity) => new(bmp)
    {
        TileMode = TileMode.Tile,
        Stretch = Stretch.None,
        AlignmentX = AlignmentX.Left,
        AlignmentY = AlignmentY.Top,
        DestinationRect = new RelativeRect(ox, oy, w, h, RelativeUnit.Absolute),
        Opacity = opacity,
    };

    /// <summary>Wear on powder coat: hairline scratches, a few deeper ones and dust specks. White on transparent.</summary>
    public static readonly RenderTargetBitmap Scratches = MakeScratches(512);

    static RenderTargetBitmap MakeScratches(int size)
    {
        var rtb = new RenderTargetBitmap(new PixelSize(size, size));
        var rnd = new Random(42);
        using (var dc = rtb.CreateDrawingContext())
        {
            // hairlines: mostly horizontal-ish, from sliding hands and cables
            for (int i = 0; i < 260; i++)
            {
                double x = rnd.NextDouble() * size, y = rnd.NextDouble() * size;
                double len = 4 + Math.Pow(rnd.NextDouble(), 2) * 70;
                double ang = rnd.NextDouble() < 0.75 ? (rnd.NextDouble() - 0.5) * 0.5 : rnd.NextDouble() * Math.PI;
                byte a = (byte)(25 + rnd.Next(70));
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)), 0.45 + rnd.NextDouble() * 0.4);
                var p0 = new Point(x, y);
                var p2 = new Point(x + Math.Cos(ang) * len, y + Math.Sin(ang) * len);
                var p1 = new Point((p0.X + p2.X) / 2 + (rnd.NextDouble() - 0.5) * len * 0.15, (p0.Y + p2.Y) / 2 + (rnd.NextDouble() - 0.5) * len * 0.15);
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(p0, false); c.QuadraticBezierTo(p1, p2); c.EndFigure(false); }
                dc.DrawGeometry(null, pen, g);
            }
            // a few deeper scratches that show bare metal
            for (int i = 0; i < 7; i++)
            {
                double x = rnd.NextDouble() * size, y = rnd.NextDouble() * size, ang = rnd.NextDouble() * Math.PI, len = 20 + rnd.NextDouble() * 60;
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 0.9), new Point(x, y), new Point(x + Math.Cos(ang) * len, y + Math.Sin(ang) * len));
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 0.8), new Point(x, y + 1), new Point(x + Math.Cos(ang) * len, y + 1 + Math.Sin(ang) * len));
            }
            // dust specks and tiny chips
            for (int i = 0; i < 900; i++)
            {
                double r = 0.3 + Math.Pow(rnd.NextDouble(), 4) * 1.4;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(20 + rnd.Next(80)), 255, 255, 255)), null,
                    new Point(rnd.NextDouble() * size, rnd.NextDouble() * size), r, r);
            }
        }
        return rtb;
    }

    /// <summary>Fingerprints and wipe smears on a touchscreen, white on transparent (stretched over the glass).</summary>
    public static readonly RenderTargetBitmap Smudges = MakeSmudges(800, 260);

    static RenderTargetBitmap MakeSmudges(int w, int h)
    {
        var rtb = new RenderTargetBitmap(new PixelSize(w, h));
        var rnd = new Random(7);
        using (var dc = rtb.CreateDrawingContext())
        {
            for (int i = 0; i < 3; i++)
            {
                var g = Radial(Color.FromArgb(10, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                dc.DrawEllipse(g, null, new Point(rnd.NextDouble() * w, rnd.NextDouble() * h), 90 + rnd.NextDouble() * 120, 18 + rnd.NextDouble() * 20);
            }
            for (int i = 0; i < 14; i++)
            {
                double cx = (rnd.NextDouble() < 0.4 ? rnd.NextDouble() * 0.14 : rnd.NextDouble()) * w;
                double cy = (0.25 + rnd.NextDouble() * 0.7) * h;
                double rx = 7 + rnd.NextDouble() * 4, ry = rx * 1.3, rot = (rnd.NextDouble() - 0.5) * 50;
                var m = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(rot * Math.PI / 180) * Matrix.CreateTranslation(cx, cy);
                using (dc.PushTransform(m))
                {
                    dc.DrawEllipse(Radial(Color.FromArgb(14, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, new Point(cx, cy), rx * 1.3, ry * 1.3);
                    for (double k = 0.25; k < 1.0; k += 0.11)
                    {
                        var arc = new Pen(new SolidColorBrush(Color.FromArgb((byte)(14 + rnd.Next(14)), 255, 255, 255)), 0.6);
                        dc.DrawGeometry(null, arc, Arc(new Point(cx, cy + ry * 0.1), rx * k, -110 + rnd.Next(30), 110 - rnd.Next(30), ry / rx));
                    }
                }
            }
        }
        return rtb;
    }

    public static IBrush SmudgeBrush() => new ImageBrush(Smudges) { Stretch = Stretch.Fill };

    /// <summary>Tiling brush of <see cref="Scratches"/>, shifted per surface so neighbours don't repeat the same pattern.</summary>
    public static IBrush ScratchBrush(double offsetX, double offsetY, double opacity) =>
        Tile(Scratches, 512, 512, -offsetX % 512, -offsetY % 512, Math.Clamp(opacity, 0, 1));

    public static RadialGradientBrush Radial(Color inner, Color outer) => new()
    {
        GradientStops = { new GradientStop(inner, 0), new GradientStop(outer, 1) },
    };

    public static LinearGradientBrush Linear(double x0, double y0, double x1, double y1, params (Color c, double o)[] stops)
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(x0, y0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(x1, y1, RelativeUnit.Relative),
        };
        foreach (var (c, o) in stops) b.GradientStops.Add(new GradientStop(c, o));
        return b;
    }

    public static LinearGradientBrush LinearAbs(Point p0, Point p1, params (Color c, double o)[] stops)
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(p0, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(p1, RelativeUnit.Absolute),
        };
        foreach (var (c, o) in stops) b.GradientStops.Add(new GradientStop(c, o));
        return b;
    }

    public static ImmutableSolidColorBrush Brush(Color c) => new(c);
    public static ImmutableSolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));
    public static ImmutablePen Pen(IImmutableBrush b, double w) => new(b, w);
    public static ImmutablePen Pen(Color c, double w, PenLineCap cap = PenLineCap.Flat) => new(new ImmutableSolidColorBrush(c), w, null, cap);
    public static ImmutablePen PenB(byte a, byte r, byte g, byte b, double w) => new(new ImmutableSolidColorBrush(Color.FromArgb(a, r, g, b)), w);

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    public static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static FormattedText Text(string s, double size, IBrush b, Typeface? face = null) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face ?? Face, size, b);

    public static Geometry Arc(Point c, double r, double a0Deg, double a1Deg) => Arc(c, r, a0Deg, a1Deg, 1);

    static Geometry Arc(Point c, double r, double a0Deg, double a1Deg, double squash)
    {
        if (a1Deg < a0Deg) (a0Deg, a1Deg) = (a1Deg, a0Deg);
        if (a1Deg - a0Deg < 0.01) a1Deg = a0Deg + 0.01;
        Point P(double deg) { double rad = (deg - 90) * Math.PI / 180; return new Point(c.X + r * Math.Cos(rad), c.Y + r * squash * Math.Sin(rad)); }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(a0Deg), false);
            ctx.ArcTo(P(a1Deg), new Size(r, r * squash), 0, a1Deg - a0Deg > 180, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        return g;
    }

    public static string FormatValue(string kind, double v) => kind switch
    {
        "db" => v <= -79.9 ? "-∞" : (v > 0.05 ? "+" : "") + v.ToString("0.0", CultureInfo.InvariantCulture),
        "dbi" => (v > 0.05 ? "+" : "") + v.ToString("0", CultureInfo.InvariantCulture) + " dB",
        "hz" => v >= 1000 ? (v / 1000).ToString(v >= 10000 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + "k" : v.ToString("0", CultureInfo.InvariantCulture),
        "ratio" => v >= 19.95 ? "∞:1" : v.ToString("0.0", CultureInfo.InvariantCulture) + ":1",
        "ms" => v < 10 ? v.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : v.ToString("0", CultureInfo.InvariantCulture) + " ms",
        "pan" => Math.Abs(v) < 0.01 ? "C" : (v < 0 ? "L" : "R") + Math.Round(Math.Abs(v) * 100).ToString(CultureInfo.InvariantCulture),
        "q" => v.ToString("0.00", CultureInfo.InvariantCulture),
        _ => v.ToString("0.0", CultureInfo.InvariantCulture),
    };
}
