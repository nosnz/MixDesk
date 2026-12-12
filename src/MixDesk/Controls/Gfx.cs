using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace MixDesk.Controls;

internal static class Gfx
{
    public static readonly Typeface Face = new(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    public static readonly Typeface FaceBold = new(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    public static readonly Typeface FaceCond = new(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.Normal, FontStretches.Condensed);

    /// <summary>Fine powder-coat grain: a tiling bitmap of tiny light and dark specks.</summary>
    public static readonly Brush Grain = MakeGrain(256, 1, 13);
    /// <summary>Coarser, softer speckle for plastic (fader caps, key caps).</summary>
    public static readonly Brush GrainSoft = MakeGrain(128, 7, 9);

    static Brush MakeGrain(int size, int seed, int strength)
    {
        var px = new byte[size * size * 4];
        var rnd = new Random(seed);
        for (int i = 0; i < size * size; i++)
        {
            int v = rnd.Next(256);
            bool light = v > 128;
            byte a = (byte)(Math.Abs(v - 128) * strength / 128);
            byte c = light ? (byte)255 : (byte)0;
            // premultiplied BGRA
            byte pc = (byte)(c * a / 255);
            px[i * 4] = pc; px[i * 4 + 1] = pc; px[i * 4 + 2] = pc; px[i * 4 + 3] = a;
        }
        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, px, size * 4);
        bmp.Freeze();
        var b = new ImageBrush(bmp) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, size, size), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
        RenderOptions.SetCachingHint(b, CachingHint.Cache);
        b.Freeze();
        return b;
    }

    /// <summary>Wear on powder coat: hairline scratches (mostly along the strips), a few deeper ones and dust specks. White on transparent; scale its opacity by how much light falls there.</summary>
    public static readonly ImageSource Scratches = MakeScratches(512);

    static ImageSource MakeScratches(int size)
    {
        var dv = new DrawingVisual();
        var rnd = new Random(42);
        using (var dc = dv.RenderOpen())
        {
            // hairlines: mostly horizontal-ish, from sliding hands and cables
            for (int i = 0; i < 260; i++)
            {
                double x = rnd.NextDouble() * size, y = rnd.NextDouble() * size;
                double len = 4 + Math.Pow(rnd.NextDouble(), 2) * 70;
                double ang = (rnd.NextDouble() < 0.75 ? (rnd.NextDouble() - 0.5) * 0.5 : rnd.NextDouble() * Math.PI);
                byte a = (byte)(25 + rnd.Next(70));
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)), 0.45 + rnd.NextDouble() * 0.4);
                // slightly curved, like a real scratch
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    var p0 = new Point(x, y);
                    var p2 = new Point(x + Math.Cos(ang) * len, y + Math.Sin(ang) * len);
                    var p1 = new Point((p0.X + p2.X) / 2 + (rnd.NextDouble() - 0.5) * len * 0.15, (p0.Y + p2.Y) / 2 + (rnd.NextDouble() - 0.5) * len * 0.15);
                    c.BeginFigure(p0, false, false);
                    c.QuadraticBezierTo(p1, p2, true, false);
                }
                dc.DrawGeometry(null, pen, g);
            }
            // a few deeper scratches that show bare metal
            for (int i = 0; i < 7; i++)
            {
                double x = rnd.NextDouble() * size, y = rnd.NextDouble() * size, ang = rnd.NextDouble() * Math.PI, len = 20 + rnd.NextDouble() * 60;
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), 0.9),
                    new Point(x, y), new Point(x + Math.Cos(ang) * len, y + Math.Sin(ang) * len));
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 0.8),
                    new Point(x, y + 1), new Point(x + Math.Cos(ang) * len, y + 1 + Math.Sin(ang) * len));
            }
            // dust specks and tiny chips
            for (int i = 0; i < 900; i++)
            {
                double r = 0.3 + Math.Pow(rnd.NextDouble(), 4) * 1.4;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(20 + rnd.Next(80)), 255, 255, 255)), null,
                    new Point(rnd.NextDouble() * size, rnd.NextDouble() * size), r, r);
            }
        }
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    /// <summary>Fingerprints and wipe smears on a touchscreen, white on transparent (stretched over the glass).</summary>
    public static readonly ImageSource Smudges = MakeSmudges(800, 260);

    static ImageSource MakeSmudges(int w, int h)
    {
        var dv = new DrawingVisual();
        var rnd = new Random(7);
        using (var dc = dv.RenderOpen())
        {
            // wipe smears: soft broad strokes left by a sleeve
            for (int i = 0; i < 3; i++)
            {
                var g = new RadialGradientBrush();
                g.GradientStops.Add(new GradientStop(Color.FromArgb(10, 255, 255, 255), 0));
                g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
                dc.DrawEllipse(g, null, new Point(rnd.NextDouble() * w, rnd.NextDouble() * h), 90 + rnd.NextDouble() * 120, 18 + rnd.NextDouble() * 20);
            }
            // fingerprints, mostly where menus and the overview get touched (left side and lower half)
            for (int i = 0; i < 14; i++)
            {
                double cx = (rnd.NextDouble() < 0.4 ? rnd.NextDouble() * 0.14 : rnd.NextDouble()) * w;
                double cy = (0.25 + rnd.NextDouble() * 0.7) * h;
                double rx = 7 + rnd.NextDouble() * 4, ry = rx * 1.3, rot = (rnd.NextDouble() - 0.5) * 50;
                dc.PushTransform(new RotateTransform(rot, cx, cy));
                var pad = new RadialGradientBrush();
                pad.GradientStops.Add(new GradientStop(Color.FromArgb(14, 255, 255, 255), 0));
                pad.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
                dc.DrawEllipse(pad, null, new Point(cx, cy), rx * 1.3, ry * 1.3);
                for (double k = 0.25; k < 1.0; k += 0.11)
                {
                    var arc = new Pen(new SolidColorBrush(Color.FromArgb((byte)(14 + rnd.Next(14)), 255, 255, 255)), 0.6);
                    dc.DrawGeometry(null, arc, Arc(new Point(cx, cy + ry * 0.1), rx * k, -110 + rnd.Next(30), 110 - rnd.Next(30), ry / rx));
                }
                dc.Pop();
            }
        }
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    static Geometry Arc(Point c, double r, double a0, double a1, double squash)
    {
        Point P(double deg) { double rad = (deg - 90) * Math.PI / 180; return new Point(c.X + r * Math.Cos(rad), c.Y + r * squash * Math.Sin(rad)); }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(a0), false, false);
            ctx.ArcTo(P(a1), new Size(r, r * squash), 0, a1 - a0 > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    public static ImageBrush SmudgeBrush()
    {
        var b = new ImageBrush(Smudges) { Stretch = Stretch.Fill };
        b.Freeze();
        return b;
    }

    /// <summary>Tiling brush of <see cref="Scratches"/>, shifted per surface so neighbours don't repeat the same pattern.</summary>
    public static Brush ScratchBrush(double offsetX, double offsetY, double opacity)
    {
        var b = new ImageBrush(Scratches)
        {
            TileMode = TileMode.Tile, Stretch = Stretch.None, ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(-offsetX % 512, -offsetY % 512, 512, 512), Opacity = Math.Clamp(opacity, 0, 1),
        };
        b.Freeze();
        return b;
    }

    public static SolidColorBrush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => Brush(Color.FromArgb(a, r, g, b));
    public static Pen Pen(Brush b, double w) { var p = new Pen(b, w); p.Freeze(); return p; }
    public static Pen Pen(Color c, double w, PenLineCap cap = PenLineCap.Flat)
    {
        var p = new Pen(Brush(c), w) { StartLineCap = cap, EndLineCap = cap }; p.Freeze(); return p;
    }

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    public static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static FormattedText Text(string s, double size, Brush b, Typeface? face = null, double dpi = 1.0) =>
        new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face ?? Face, size, b, dpi);

    public static Geometry Arc(Point c, double r, double a0Deg, double a1Deg)
    {
        if (a1Deg < a0Deg) (a0Deg, a1Deg) = (a1Deg, a0Deg);
        if (a1Deg - a0Deg < 0.01) a1Deg = a0Deg + 0.01;
        Point P(double deg) { double rad = (deg - 90) * Math.PI / 180; return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad)); }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(a0Deg), false, false);
            ctx.ArcTo(P(a1Deg), new Size(r, r), 0, a1Deg - a0Deg > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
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
