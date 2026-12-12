using System.Windows;
using System.Windows.Media;

namespace MixDesk.Controls;

/// <summary>Attached LED colour for illuminated console buttons.</summary>
public static class Led
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.RegisterAttached("Color", typeof(Brush), typeof(Led),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0, 200, 255)), FrameworkPropertyMetadataOptions.Inherits));
    public static Brush GetColor(DependencyObject o) => (Brush)o.GetValue(ColorProperty);
    public static void SetColor(DependencyObject o, Brush v) => o.SetValue(ColorProperty, v);

    /// <summary>Lit state for push buttons whose state is owned by the view model.</summary>
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool), typeof(Led), new PropertyMetadata(false));
    public static bool GetOn(DependencyObject o) => (bool)o.GetValue(OnProperty);
    public static void SetOn(DependencyObject o, bool v) => o.SetValue(OnProperty, v);
}
