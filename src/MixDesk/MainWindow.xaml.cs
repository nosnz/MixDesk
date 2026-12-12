using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MixDesk.ViewModels;
using Forms = System.Windows.Forms;

namespace MixDesk;

/// <summary>The full console: big touchscreen, 12 strips, master section.</summary>
public partial class MainWindow : ConsoleWindow
{
    bool fullscreen;
    Rect restoreBounds;

    public MainWindow(MainVM model)
    {
        InitializeComponent();
        Attach(model);
        var st = vm.State;
        if (st.WindowWidth > 600 && st.WindowHeight > 400) { Width = st.WindowWidth; Height = st.WindowHeight; }
        // the maximize key gives true fullscreen: the whole monitor, MixDesk's own bar on top, no taskbar
        SourceInitialized += (_, _) => { if (st.Maximized) SetFullscreen(true); };
        StateChanged += (_, _) =>
        {
            // Win+Up / Aero snap maximize also becomes fullscreen
            if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; SetFullscreen(true); }
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F11) { SetFullscreen(!fullscreen); e.Handled = true; } };
    }

    protected override void ToggleMaximize() => SetFullscreen(!fullscreen);

    /// <summary>Covers the monitor the window is on; Windows then keeps the taskbar behind it.</summary>
    void SetFullscreen(bool on)
    {
        if (on == fullscreen) return;
        if (on)
        {
            restoreBounds = new Rect(Left, Top, Width, Height);
            var hwnd = new WindowInteropHelper(this).Handle;
            var px = Forms.Screen.FromHandle(hwnd).Bounds;
            var dpi = VisualTreeHelper.GetDpi(this);
            ResizeMode = ResizeMode.NoResize;
            Left = px.Left / dpi.DpiScaleX;
            Top = px.Top / dpi.DpiScaleY;
            Width = px.Width / dpi.DpiScaleX;
            Height = px.Height / dpi.DpiScaleY;
        }
        else
        {
            ResizeMode = ResizeMode.CanResize;
            if (restoreBounds.Width > 600 && restoreBounds.Height > 400)
            {
                Left = restoreBounds.Left; Top = restoreBounds.Top; Width = restoreBounds.Width; Height = restoreBounds.Height;
            }
            else
            {
                Width = 1760; Height = 990;
                var wa = SystemParameters.WorkArea;
                Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Top + (wa.Height - Height) / 2;
            }
        }
        fullscreen = on;
        Root.Margin = new Thickness(0);
        MaxKey.ToolTip = on ? "Vollbild beenden (F11)" : "Vollbild (F11)";
        MaxKey.Content = on ? "" : "";
    }

    protected override void SaveGeometry()
    {
        vm.State.Maximized = fullscreen;
        var r = fullscreen ? restoreBounds : new Rect(Left, Top, Width, Height);
        if (WindowState == WindowState.Normal && r.Width > 600 && r.Height > 400) { vm.State.WindowWidth = r.Width; vm.State.WindowHeight = r.Height; }
    }
}
