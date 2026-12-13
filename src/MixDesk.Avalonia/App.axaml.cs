using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MixDesk.Audio;
using MixDesk.ViewModels;

namespace MixDesk;

public partial class App : Application
{
    MainVM? vm;
    MainWindow? window;
    TrayIcon? tray;
    DispatcherTimer? pump;
    bool quitting;

    public static App Instance => (App)Current!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desk) return;
        var args = desk.Args ?? Array.Empty<string>();

        int shot = Array.IndexOf(args, "--shot");
        if (shot >= 0 && shot + 1 < args.Length)
        {
            // renders the console to a PNG and exits; never writes the user's settings
            MainVM.ReadOnly = true;
            vm = new MainVM();
            StartPump();
            window = new MainWindow(vm) { Width = 1760, Height = 990 };
            int pg = Array.IndexOf(args, "--page");
            window.Show();
            window.ShotAndExit(args[shot + 1], args.Contains("--bus") ? vm.Buses[MixEngine.StreamBus] : null,
                pg >= 0 && pg + 1 < args.Length ? args[pg + 1] : null);
            return;
        }

        if (AudioBackend.Current is LinuxBackend lb) lb.EnsureVirtualDevices();
        AudioBackend.Current.Prefetch();
        vm = new MainVM();
        StartPump();
        SetupTray();
        window = new MainWindow(vm);
        Program.ListenForOtherStarts(_ => Dispatcher.UIThread.Post(ShowWindow));
        if (!args.Contains("--tray")) window.Show();
    }

    void StartPump()
    {
        // meters (30/s), debounced autosave and app routing all run from MainVM.Pump
        pump = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => vm?.Pump());
        pump.Start();
    }

    internal static WindowIcon AppIcon()
    {
        using var s = AssetLoader.Open(new Uri("avares://MixDesk/Assets/mixdesk.png"));
        return new WindowIcon(new Bitmap(s));
    }

    void SetupTray()
    {
        try
        {
            var menu = new NativeMenu();
            var open = new NativeMenuItem("MixDesk öffnen");
            open.Click += (_, _) => ShowWindow();
            var quit = new NativeMenuItem("Beenden");
            quit.Click += (_, _) => Quit();
            menu.Items.Add(open);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(quit);
            tray = new TrayIcon { Icon = AppIcon(), ToolTipText = "MixDesk", Menu = menu, IsVisible = true };
            tray.Clicked += (_, _) => ShowWindow();
            TrayIcon.SetIcons(this, new TrayIcons { tray });
        }
        catch { tray = null; } // desktops without a tray: closing the window then quits
    }

    internal bool HasTray => tray != null;

    public void ShowWindow()
    {
        if (window == null) return;
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>Ends MixDesk: gives apps back, saves, stops the engine, removes virtual devices.</summary>
    public void Quit()
    {
        if (quitting) return;
        quitting = true;
        pump?.Stop();
        try { vm?.Dispose(); } catch { }
        AudioBackend.Current.Shutdown(); // removes only what this run created
        if (tray != null) tray.IsVisible = false;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desk) desk.Shutdown();
    }
}
