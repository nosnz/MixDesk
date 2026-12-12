using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>Wear textures for use from XAML ({x:Static c:WearBrushes.…}).</summary>
public static class WearBrushes
{
    /// <summary>Fingerprints and smears on the touchscreen glass.</summary>
    public static Brush Smudges { get; } = Gfx.SmudgeBrush();
    /// <summary>Scratches and dust, for surfaces like the armrest.</summary>
    public static Brush Scratches { get; } = Gfx.ScratchBrush(140, 60, 0.6);
}
