using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace MixDesk.Controls;

/// <summary>
/// Console parts rendered offline with physically based light and soft shadows (godot/Bake.cs, 3x resolution).
/// Anchors are measured in the 1x layout pixels of each picture.
/// </summary>
internal static class Baked
{
    static readonly Dictionary<string, Bitmap?> cache = new();

    public static Bitmap? Get(string name)
    {
        if (cache.TryGetValue(name, out var img)) return img;
        try
        {
            using var s = AssetLoader.Open(new Uri($"avares://MixDesk/Assets/baked/{name}"));
            img = new Bitmap(s);
        }
        catch { img = null; }
        cache[name] = img;
        return img;
    }

    // fader cap picture: 46 x 66, index line at (23, 21.3), cap body 30 px wide
    public const double CapImgW = 46, CapImgH = 66, CapLineX = 23, CapLineY = 21.3;
    // knob picture: 44 x 50, skirt top centre at (21.85, 16.8), skirt radius 13.15
    public const double KnobImgW = 44, KnobImgH = 50, KnobCx = 21.85, KnobCy = 16.8, KnobR = 13.15;

    /// <summary>Draws a picture as a mask: <paramref name="fill"/> shows where the picture is opaque.</summary>
    public static void DrawMasked(DrawingContext dc, Bitmap mask, Rect r, IBrush fill)
    {
        using (dc.PushOpacityMask(new ImageBrush(mask) { Stretch = Stretch.Fill }, r))
            dc.DrawRectangle(fill, null, r);
    }
}

/// <summary>
/// "Motorised" travel for a control's displayed position (0..1): jumps while the user drags,
/// glides with an ease-in-out when the value is changed from outside (layer switch, scene recall).
/// </summary>
internal sealed class Motion
{
    readonly Control owner;
    readonly double msPerFullTravel, minMs;
    double from, to, durMs;
    long start;
    bool running, initialised;

    public double Shown { get; private set; }

    public Motion(Control owner, double msPerFullTravel = 420, double minMs = 120)
    {
        this.owner = owner; this.msPerFullTravel = msPerFullTravel; this.minMs = minMs;
    }

    public void Jump(double pos)
    {
        running = false;
        Shown = pos; initialised = true;
    }

    public void MoveTo(double pos)
    {
        if (!initialised || !owner.IsEffectivelyVisible) { Jump(pos); return; }
        double dist = Math.Abs(pos - Shown);
        if (dist < 0.002) { Jump(pos); return; }
        from = Shown; to = pos;
        durMs = minMs + msPerFullTravel * Math.Sqrt(dist);
        start = Stopwatch.GetTimestamp();
        if (!running) { running = true; Request(); }
    }

    void Request()
    {
        var top = TopLevel.GetTopLevel(owner);
        if (top == null) { Shown = to; running = false; owner.InvalidateVisual(); return; }
        top.RequestAnimationFrame(_ => Tick());
    }

    void Tick()
    {
        if (!running) return;
        double t = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency / durMs;
        if (t >= 1) { Shown = to; running = false; }
        else
        {
            // ease-in-out like a servo: quick start, soft landing
            double k = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
            Shown = from + (to - from) * k;
        }
        owner.InvalidateVisual();
        if (running) Request();
    }
}

/// <summary>
/// The one light source of the desk: a warm LED strip along the top edge of the window.
/// Controls ask how much of it reaches a point, so every highlight and sheen on the surface agrees.
/// </summary>
internal static class DeskLight
{
    public static readonly Color Warm = Color.FromRgb(255, 226, 184);

    /// <summary>0..1: strength of the strip's light at a point of <paramref name="v"/>.</summary>
    public static double At(Visual v, Point local)
    {
        try
        {
            if (TopLevel.GetTopLevel(v) is not TopLevel w || w.Bounds.Width < 10) return 0.5;
            if (v.TranslatePoint(local, w) is not Point p) return 0.5;
            double ny = Math.Max(0, p.Y - 40) / 520.0;          // distance below the strip
            double fall = 1 / (1 + ny * ny * 6.0);               // dark room: the strip only reaches the upper part of the desk
            double nx = (p.X - w.Bounds.Width / 2) / (w.Bounds.Width / 2);
            double side = 1 - 0.38 * nx * nx;                    // strip is brightest in the middle
            return Math.Clamp(fall * side, 0, 1);
        }
        catch { return 0.5; }
    }

    public static Color WarmA(double alpha) => Color.FromArgb((byte)Math.Clamp(alpha, 0, 255), Warm.R, Warm.G, Warm.B);
}

/// <summary>Wear textures for use from XAML ({x:Static c:WearBrushes.…}).</summary>
public static class WearBrushes
{
    /// <summary>Fingerprints and smears on the touchscreen glass.</summary>
    public static IBrush Smudges { get; } = Gfx.SmudgeBrush();
    /// <summary>Scratches and dust, for surfaces like the armrest.</summary>
    public static IBrush Scratches { get; } = Gfx.ScratchBrush(140, 60, 0.6);
}
