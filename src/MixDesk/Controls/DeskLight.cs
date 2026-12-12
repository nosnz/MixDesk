using System;
using System.Windows;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>
/// The one light source of the desk: a warm LED strip along the top edge of the window.
/// Controls ask how much of it reaches a point, so every highlight and sheen on the surface agrees.
/// </summary>
internal static class DeskLight
{
    /// <summary>Warm white of the LED strip.</summary>
    public static readonly Color Warm = Color.FromRgb(255, 226, 184);

    /// <summary>0..1: strength of the strip's light at a point of <paramref name="v"/> (falls off with distance and toward the sides).</summary>
    public static double At(Visual v, Point local)
    {
        try
        {
            if (v is not UIElement { IsVisible: true } || Window.GetWindow(v) is not Window w || w.ActualWidth < 10) return 0.5;
            var p = v.TransformToAncestor(w).Transform(local);
            double ny = Math.Max(0, p.Y - 40) / 520.0;          // distance below the strip, ~0 at the top, ~1.6 at the front
            double fall = 1 / (1 + ny * ny * 6.0);               // dark room: the strip only reaches the upper part of the desk
            double nx = (p.X - w.ActualWidth / 2) / (w.ActualWidth / 2);
            double side = 1 - 0.38 * nx * nx;                    // strip is brightest in the middle
            return Math.Clamp(fall * side, 0, 1);
        }
        catch { return 0.5; }
    }

    public static Color WarmA(double alpha) => Color.FromArgb((byte)Math.Clamp(alpha, 0, 255), Warm.R, Warm.G, Warm.B);
}
