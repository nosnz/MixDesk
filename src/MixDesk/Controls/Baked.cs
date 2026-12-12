using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MixDesk.Controls;

/// <summary>
/// Console parts rendered offline with physically based light and soft shadows (godot/Bake.cs, 3x resolution).
/// Drawing a picture costs next to nothing, so the desk looks real without any 3D work while running.
/// Anchors are measured in the 1x layout pixels of each picture.
/// </summary>
internal static class Baked
{
    static readonly Dictionary<string, ImageSource?> cache = new();

    public static ImageSource? Get(string name)
    {
        if (cache.TryGetValue(name, out var img)) return img;
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.UriSource = new Uri($"pack://application:,,,/Assets/baked/{name}");
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.EndInit();
            b.Freeze();
            img = b;
        }
        catch { img = null; }
        cache[name] = img;
        return img;
    }

    // fader cap picture: 46 x 66, index line at (23, 21.3), cap body 30 px wide
    public const double CapImgW = 46, CapImgH = 66, CapLineX = 23, CapLineY = 21.3;
    // knob picture: 44 x 50, skirt top centre at (21.85, 16.8), skirt radius 13.15
    public const double KnobImgW = 44, KnobImgH = 50, KnobCx = 21.85, KnobCy = 16.8, KnobR = 13.15;
}
