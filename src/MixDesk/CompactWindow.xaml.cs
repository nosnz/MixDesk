using System;
using System.Windows;
using MixDesk.ViewModels;

namespace MixDesk;

/// <summary>
/// Compact console for half a 1080p screen (960 wide, full height): six strips per bank,
/// master section and a small touchscreen. Same MainVM as the big window – only another view.
/// </summary>
public partial class CompactWindow : ConsoleWindow
{
    public const double DefaultWidth = 960;

    public CompactWindow(MainVM model)
    {
        InitializeComponent();
        Attach(model);
        PlaceOnScreen();
        if (vm.SelectedChannel != null) vm.ShowInCompact(vm.SelectedChannel);
    }

    /// <summary>Right half of the work area by default; the last position when it is still on a screen.</summary>
    void PlaceOnScreen()
    {
        var wa = SystemParameters.WorkArea;
        var st = vm.State;
        Width = DefaultWidth;
        Height = Math.Min(1080, st.CompactHeight is double h && h > 600 ? Math.Min(h, wa.Height) : wa.Height);
        double left = wa.Right - Width, top = wa.Top;
        if (st.CompactLeft is double l && st.CompactTop is double t
            && l >= SystemParameters.VirtualScreenLeft - 20 && l + 100 <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
            && t >= SystemParameters.VirtualScreenTop - 20 && t + 100 <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        { left = l; top = t; }
        Left = left; Top = top;
    }

    protected override void SaveGeometry()
    {
        if (WindowState != WindowState.Normal) return;
        vm.State.CompactLeft = Left;
        vm.State.CompactTop = Top;
        vm.State.CompactHeight = Height;
    }

    void Bank_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).Tag is string t && int.TryParse(t, out int b)) vm.CompactBank = b;
    }

    protected override void AddChannel_Click(object s, RoutedEventArgs e)
    {
        var c = vm.AddChannel();
        if (c == null) return;
        vm.ShowInCompact(c);
        vm.Selected = c;
    }
}
