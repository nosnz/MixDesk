using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MixDesk;

/// <summary>Small dark text-input dialog in the console style.</summary>
public static class Prompt
{
    public static string? Ask(Window owner, string title, string value)
    {
        var box = new TextBox { Text = value, FontSize = 14, Height = 30, MaxLength = 20, Margin = new Thickness(0, 10, 0, 14) };
        var ok = new Button { Content = "OK", Width = 90, IsDefault = true, Style = (Style)owner.FindResource("KeyButton") };
        var cancel = new Button { Content = "Abbrechen", Width = 90, IsCancel = true, Margin = new Thickness(8, 0, 0, 0), Style = (Style)owner.FindResource("KeyButton") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } };
        var panel = new StackPanel { Children = { new TextBlock { Text = title.ToUpperInvariant(), FontWeight = FontWeights.SemiBold, Foreground = (Brush)owner.FindResource("TextDim") }, box, buttons } };
        var w = new Window
        {
            Owner = owner, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, FontFamily = new FontFamily("Bahnschrift"), Foreground = owner.Foreground,
            Content = new Border
            {
                Width = 340, Padding = new Thickness(18), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromRgb(22, 27, 34)), BorderBrush = new SolidColorBrush(Color.FromRgb(51, 64, 77)),
                Child = panel,
            },
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        w.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); };
        return w.ShowDialog() == true ? box.Text : null;
    }
}
