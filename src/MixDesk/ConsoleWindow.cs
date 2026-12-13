using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MixDesk.ViewModels;

namespace MixDesk;

/// <summary>
/// Shared behaviour of the big console window and the compact one: both are views on the same MainVM
/// (one engine), the app object owns the view model and the tray icon.
/// </summary>
public class ConsoleWindow : Window
{
    protected MainVM vm = null!;

    /// <summary>Set when the window may really close (exit, view switch, screenshot) instead of hiding to the tray.</summary>
    internal bool AllowClose;
    /// <summary>Set when the window is replaced by the other view: closing it does not end the app.</summary>
    internal bool Switching;
    internal bool IsShot;

    public MainVM ViewModel => vm;

    protected void Attach(MainVM model)
    {
        vm = model;
        DataContext = vm;
        vm.UiVisible = false;
        IsVisibleChanged += (_, _) => UpdateUiVisible();
        StateChanged += (_, _) => UpdateUiVisible();
    }

    void UpdateUiVisible()
    {
        if (Switching) return;
        vm.UiVisible = IsVisible && WindowState != WindowState.Minimized;
    }

    /// <summary>Own taskbar button / pin per view: "MixDesk" and "MixDesk Compact" look like two programs.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TaskbarIdentity.Apply(new System.Windows.Interop.WindowInteropHelper(this).Handle, this is CompactWindow);
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Remember size/position in the settings (called before the window closes).</summary>
    protected virtual void SaveGeometry() { }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!AllowClose && vm.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        if (!IsShot) SaveGeometry();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (!Switching) ((App)Application.Current).Quit();
    }

    // ---------- chrome ----------

    protected void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    protected void Max_Click(object s, RoutedEventArgs e) => ToggleMaximize();
    protected virtual void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    protected void Close_Click(object s, RoutedEventArgs e) => Close();
    protected void Compact_Click(object s, RoutedEventArgs e) => ((App)Application.Current).SwitchView(true);
    protected void Large_Click(object s, RoutedEventArgs e) => ((App)Application.Current).SwitchView(false);

    // ---------- strips ----------

    protected void Strip_Select(object s, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not ChannelVM c) return;
        vm.Selected = c;
        if (e.ClickCount == 2) c.IsEditingName = true;
    }

    protected void NameEdit_VisibleChanged(object s, DependencyPropertyChangedEventArgs e)
    {
        if (s is TextBox tb && tb.IsVisible)
            Dispatcher.BeginInvoke(() => { tb.Focus(); Keyboard.Focus(tb); tb.SelectAll(); }, DispatcherPriority.Input);
    }

    protected void NameEdit_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape && ((FrameworkElement)s).DataContext is ChannelVM c)
        {
            c.IsEditingName = false;
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    protected void NameEdit_LostFocus(object s, KeyboardFocusChangedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is ChannelVM c) c.IsEditingName = false;
    }

    /// <summary>An empty strip was clicked: the new channel goes exactly onto that strip (gaps stay where they are).</summary>
    protected void EmptySlot_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not SlotVM slot || slot.Number < 1) { AddChannel_Click(s, e); return; }
        int pos = slot.Number - 1;
        var c = vm.AddChannel(null, pos / MainVM.PageSize, pos % MainVM.PageSize);
        if (c != null) vm.Selected = c;
    }

    protected void MixKey_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not BusVM b) return;
        vm.Master = b;
        if (vm.Selected is BusVM) vm.Selected = b;
    }

    protected void MasterSel_Click(object s, RoutedEventArgs e)
    {
        vm.Selected = vm.Selected == vm.Master ? vm.SelectedChannel ?? (object)vm.Master : vm.Master;
        vm.ShowOverview = false;
    }

    protected void Overview_Select(object s, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not ChannelVM c) return;
        vm.Selected = c;
        if (e.ClickCount == 2) vm.ShowOverview = false;
    }

    // ---------- layers ----------

    protected void Page_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is PageVM p) vm.ShowPage(p.Index);
    }

    protected void Page_RightClick(object s, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not PageVM p) return;
        var name = Prompt.Ask(this, "Layer umbenennen", p.Name);
        if (!string.IsNullOrWhiteSpace(name)) { p.Name = name.Trim(); vm.Save(); }
    }

    protected void Strip_SelectClick(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is ChannelVM c) vm.Selected = c;
    }

    protected void Bus_Select(object s, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is BusVM b) vm.Selected = b;
    }

    protected void Bus_SelectClick(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is BusVM b) vm.Selected = b;
    }

    protected void Palette_Click(object s, MouseButtonEventArgs e)
    {
        if (vm.Selected is ChannelVM c && ((FrameworkElement)s).Tag is string hex) c.ColorHex = hex;
    }

    protected void RemoveChannel_Click(object s, RoutedEventArgs e)
    {
        if (vm.Selected is not ChannelVM c) return;
        var r = MessageBox.Show(this, $"Kanal „{c.Name}“ entfernen?", "MixDesk", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) vm.RemoveChannel(c);
    }

    protected virtual void AddChannel_Click(object s, RoutedEventArgs e)
    {
        var c = vm.AddChannel();
        if (c == null) return;
        if (c.Page != vm.CurrentPage) vm.ShowPage(c.Page);
        vm.Selected = c;
    }

    protected void Sources_DropDownOpened(object? s, EventArgs e) => vm.RefreshSources();

    protected void Refresh_Click(object s, RoutedEventArgs e) { MixDesk.Audio.AudioBackend.Current.InvalidateDevices(); vm.RefreshSources(); }

    // ---------- scenes ----------

    protected void Scene_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is SceneVM sc) vm.SceneClicked(sc);
    }

    protected void Scene_RightClick(object s, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not SceneVM sc || !sc.HasData) return;
        if (MessageBox.Show(this, $"Szene {sc.Number} löschen?", "MixDesk", MessageBoxButton.YesNo) == MessageBoxResult.Yes) vm.ClearScene(sc);
    }

    // ---------- settings ----------

    protected void Latency_Click(object s, RoutedEventArgs e) => vm.LatencyMs = int.Parse((string)((Button)s).Tag);

    // ---------- touchscreen menu ----------

    protected void Menu_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).Tag is string page) vm.ScreenPage = page;
    }

    /// <summary>Opens a mix on the screen: who sends what to it.</summary>
    protected void Bus_Open(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not BusVM b) return;
        vm.Selected = b;
        vm.ScreenPage = "channel";
    }

    // ---------- screenshot helper (MixDesk.exe --shot file.png) ----------

    public void ShotAndExit(string file, object? select, string? page = null)
    {
        IsShot = true;
        if (select != null) { vm.Selected = select; vm.ShowOverview = false; }
        if (page != null) vm.ScreenPage = page;
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            var dpi = VisualTreeHelper.GetDpi(this);
            var rtb = new RenderTargetBitmap((int)(ActualWidth * dpi.DpiScaleX), (int)(ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(this);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var f = File.Create(file)) enc.Save(f);
            AllowClose = true;
            Close();
        };
        t.Start();
    }
}
