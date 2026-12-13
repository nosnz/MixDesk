using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MixDesk.Audio;
using MixDesk.ViewModels;

namespace MixDesk;

/// <summary>The full console: big touchscreen, 12 strips, master section.</summary>
public partial class MainWindow : Window
{
    readonly MainVM vm;
    internal bool AllowClose;
    bool isShot, fullscreen;

    public MainWindow() : this(new MainVM()) { } // designer

    public MainWindow(MainVM model)
    {
        vm = model;
        InitializeComponent();
        DataContext = vm;
        Icon = App.AppIcon();
        vm.UiVisible = false;
        var st = vm.State;
        if (st.WindowWidth > 600 && st.WindowHeight > 400) { Width = st.WindowWidth; Height = st.WindowHeight; }
        Opened += (_, _) => { UpdateUiVisible(); if (st.Maximized && !MainVM.ReadOnly) SetFullscreen(true); };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty || e.Property == WindowStateProperty) UpdateUiVisible();
        };
        KeyDown += (_, e) => { if (e.Key == Key.F11) { SetFullscreen(!fullscreen); e.Handled = true; } };
    }

    void UpdateUiVisible() => vm.UiVisible = IsVisible && WindowState != WindowState.Minimized;

    // ---------- window ----------

    void TitleBar_PointerPressed(object? s, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is Button) return;
        if (e.ClickCount == 2) { SetFullscreen(!fullscreen); return; }
        if (!fullscreen) BeginMoveDrag(e);
    }

    void Resize_PointerPressed(object? s, PointerPressedEventArgs e)
    {
        if (fullscreen || s is not Control c || !Enum.TryParse<WindowEdge>(c.Tag as string, out var edge)) return;
        BeginResizeDrag(edge, e);
        e.Handled = true;
    }

    void Min_Click(object? s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object? s, RoutedEventArgs e) => SetFullscreen(!fullscreen);
    void Close_Click(object? s, RoutedEventArgs e) => Close();

    void SetFullscreen(bool on)
    {
        if (on == fullscreen) return;
        fullscreen = on;
        WindowState = on ? WindowState.FullScreen : WindowState.Normal;
        ToolTip.SetTip(MaxKey, on ? "Vollbild beenden (F11)" : "Vollbild (F11)");
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!AllowClose && !isShot && vm.CloseToTray && App.Instance.HasTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        if (!isShot)
        {
            vm.State.Maximized = fullscreen;
            if (!fullscreen && WindowState == WindowState.Normal && Width > 600 && Height > 400) { vm.State.WindowWidth = Width; vm.State.WindowHeight = Height; }
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        App.Instance.Quit();
    }

    // ---------- strips ----------

    void Strip_Select(object? s, PointerPressedEventArgs e)
    {
        if (((Control)s!).DataContext is not ChannelVM c) return;
        vm.Selected = c;
        if (e.ClickCount == 2) c.IsEditingName = true;
    }

    void NameEdit_PropertyChanged(object? s, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && s is TextBox tb && tb.IsVisible)
            Dispatcher.UIThread.Post(() => { tb.Focus(); tb.SelectAll(); }, DispatcherPriority.Input);
    }

    void NameEdit_KeyDown(object? s, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape && ((Control)s!).DataContext is ChannelVM c)
        {
            c.IsEditingName = false;
            Focus();
            e.Handled = true;
        }
    }

    void NameEdit_LostFocus(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is ChannelVM c) c.IsEditingName = false;
    }

    /// <summary>An empty strip was clicked: the new channel goes exactly onto that strip.</summary>
    void EmptySlot_Click(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is not SlotVM slot || slot.Number < 1) return;
        int pos = slot.Number - 1;
        var c = vm.AddChannel(null, pos / MainVM.PageSize, pos % MainVM.PageSize);
        if (c != null) vm.Selected = c;
    }

    void Strip_SelectClick(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is ChannelVM c) vm.Selected = c;
    }

    void MixKey_Click(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is not BusVM b) return;
        vm.Master = b;
        if (vm.Selected is BusVM) vm.Selected = b;
    }

    void MasterSel_Click(object? s, RoutedEventArgs e)
    {
        vm.Selected = vm.Selected == vm.Master ? vm.SelectedChannel ?? (object)vm.Master : vm.Master;
        vm.ShowOverview = false;
    }

    void Overview_Select(object? s, PointerPressedEventArgs e)
    {
        if (((Control)s!).DataContext is not ChannelVM c) return;
        vm.Selected = c;
        if (e.ClickCount == 2) vm.ShowOverview = false;
    }

    // ---------- layers ----------

    void Page_Click(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is PageVM p) vm.ShowPage(p.Index);
    }

    async void Page_PointerReleased(object? s, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right || ((Control)s!).DataContext is not PageVM p) return;
        e.Handled = true;
        var name = await Dialogs.Ask(this, "Layer umbenennen", p.Name);
        if (!string.IsNullOrWhiteSpace(name)) { p.Name = name.Trim(); vm.Save(); }
    }

    void Palette_Click(object? s, PointerPressedEventArgs e)
    {
        if (vm.Selected is ChannelVM c && ((Control)s!).Tag is string hex) c.ColorHex = hex;
    }

    async void RemoveChannel_Click(object? s, RoutedEventArgs e)
    {
        if (vm.Selected is not ChannelVM c) return;
        if (await Dialogs.Confirm(this, $"Kanal „{c.Name}“ entfernen?")) vm.RemoveChannel(c);
    }

    void Sources_DropDownOpened(object? s, EventArgs e) => vm.RefreshSources();

    void Refresh_Click(object? s, RoutedEventArgs e) { AudioBackend.Current.InvalidateDevices(); vm.RefreshSources(); }

    // ---------- scenes ----------

    void Scene_Click(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is SceneVM sc) vm.SceneClicked(sc);
    }

    async void Scene_PointerReleased(object? s, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Right || ((Control)s!).DataContext is not SceneVM sc || !sc.HasData) return;
        e.Handled = true;
        if (await Dialogs.Confirm(this, $"Szene {sc.Number} löschen?")) vm.ClearScene(sc);
    }

    // ---------- settings and menu ----------

    void Latency_Click(object? s, RoutedEventArgs e) => vm.LatencyMs = int.Parse((string)((Control)s!).Tag!);

    void Menu_Click(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).Tag is string page) vm.ScreenPage = page;
    }

    /// <summary>Opens a mix on the screen: who sends what to it.</summary>
    void Bus_Open(object? s, RoutedEventArgs e)
    {
        if (((Control)s!).DataContext is not BusVM b) return;
        vm.Selected = b;
        vm.ScreenPage = "channel";
    }

    // ---------- screenshot helper (MixDesk --shot file.png) ----------

    public void ShotAndExit(string file, object? select, string? page)
    {
        isShot = true;
        if (select != null) { vm.Selected = select; vm.ShowOverview = false; }
        if (page != null) vm.ScreenPage = page;
        DispatcherTimer.RunOnce(() =>
        {
            var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
            using (var rtb = new RenderTargetBitmap(size))
            {
                rtb.Render(this);
                rtb.Save(file);
            }
            AllowClose = true;
            Close();
        }, TimeSpan.FromSeconds(3));
    }
}
