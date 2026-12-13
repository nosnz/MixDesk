using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MixDesk;

/// <summary>Small modal questions in the console's look (rename, confirm).</summary>
internal static class Dialogs
{
    static Window Frame(string title, Control body)
    {
        return new Window
        {
            Title = title,
            Width = 380,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#16191D")),
            Content = new Border { Padding = new Thickness(16), Child = body },
        };
    }

    static Button Key(string text, bool primary)
    {
        var b = new Button { Content = text, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        b.Classes.Add("plain");
        if (primary) b.IsDefault = true; else b.IsCancel = true;
        return b;
    }

    public static async Task<string?> Ask(Window owner, string title, string value)
    {
        var box = new TextBox { Text = value, Height = 26, MaxLength = 20 };
        var ok = Key("OK", true);
        var cancel = Key("Abbrechen", false);
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 13 });
        panel.Children.Add(box);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } });
        var w = Frame(title, panel);
        string? result = null;
        ok.Click += (_, _) => { result = box.Text; w.Close(); };
        cancel.Click += (_, _) => w.Close();
        w.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        await w.ShowDialog(owner);
        return result;
    }

    public static async Task<bool> Confirm(Window owner, string question)
    {
        var yes = Key("Ja", true);
        var no = Key("Nein", false);
        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(new TextBlock { Text = question, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { yes, no } });
        var w = Frame("MixDesk", panel);
        bool result = false;
        yes.Click += (_, _) => { result = true; w.Close(); };
        no.Click += (_, _) => w.Close();
        await w.ShowDialog(owner);
        return result;
    }
}
