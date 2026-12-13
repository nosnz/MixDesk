using System;
using System.Linq;
using System.Threading;
using System.Windows;
using MixDesk.ViewModels;
using Forms = System.Windows.Forms;

namespace MixDesk;

public partial class App : Application
{
    Mutex? single;
    EventWaitHandle? showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        MixDesk.Audio.AudioBackend.Current = new MixDesk.Audio.WindowsBackend();
        var args = e.Args;
        int st = Array.IndexOf(args, "--selftest");
        if (st >= 0)
        {
            SelfTest.Run(st + 1 < args.Length ? args[st + 1] : "selftest.txt");
            Shutdown();
            return;
        }

        int lt = Array.IndexOf(args, "--latency");
        if (lt >= 0)
        {
            double per = lt + 2 < args.Length && double.TryParse(args[lt + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : 10;
            LatencyTest.Run(lt + 1 < args.Length ? args[lt + 1] : "latency.txt", per);
            Shutdown();
            return;
        }

        // MixDesk.exe --set-default render|capture "<name part>" [console,multimedia,communications]
        int sd = Array.IndexOf(args, "--set-default");
        if (sd >= 0 && sd + 2 < args.Length)
        {
            try
            {
                var flow = args[sd + 1] == "capture" ? NAudio.CoreAudioApi.DataFlow.Capture : NAudio.CoreAudioApi.DataFlow.Render;
                var roles = sd + 3 < args.Length
                    ? args[sd + 3].Split(',').Select(r => Enum.Parse<NAudio.CoreAudioApi.Role>(r, true)).ToArray()
                    : Array.Empty<NAudio.CoreAudioApi.Role>();
                MixDesk.Audio.DefaultDevice.Set(flow, args[sd + 2], roles);
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }

        // MixDesk.exe --perf out.txt [--compact]: times channel and page switches (layout + render), then exits
        int perf = Array.IndexOf(args, "--perf");
        if (perf >= 0 && perf + 1 < args.Length)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            MainVM.ReadOnly = true;
            vm = new MainVM();
            ConsoleWindow w = args.Contains("--compact") ? new CompactWindow(vm) : new MainWindow(vm) { Width = 1760, Height = 990 };
            current = w; MainWindow = w; w.Show();
            string file = args[perf + 1];
            var pt = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            pt.Tick += (_, _) =>
            {
                pt.Stop();
                var sb = new System.Text.StringBuilder();
                void Measure(string what, Action a)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    a();
                    w.UpdateLayout();
                    Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                    sb.AppendLine($"{what,-40} {sw.Elapsed.TotalMilliseconds,8:0.0} ms");
                }
                foreach (var page in new[] { "channel", "sends", "overview", "outputs" })
                    Measure("page " + page, () => vm.ScreenPage = page);
                foreach (var page in new[] { "channel", "sends" })
                {
                    vm.ScreenPage = page;
                    foreach (var c in vm.Channels) Measure($"{page}: select {c.Name}", () => vm.Selected = c);
                }
                Measure("channel: select MAIN bus", () => { vm.ScreenPage = "channel"; vm.Selected = vm.Buses[0]; });
                Measure("sources dropdown refresh", () => vm.RefreshSources());
                System.IO.File.WriteAllText(file, sb.ToString());
                w.AllowClose = true; w.IsShot = true; w.Close();
            };
            pt.Start();
            return;
        }

        int shot = Array.IndexOf(args, "--shot");
        if (shot >= 0 && shot + 1 < args.Length)
        {
            // renders the window to a PNG and exits; "--bus" shows the A1 bus page, "--compact" the compact window
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            MainVM.ReadOnly = true; // a screenshot run must never overwrite the user's settings
            vm = new MainVM();
            ConsoleWindow w = args.Contains("--compact")
                ? new CompactWindow(vm) { WindowState = WindowState.Normal, Width = CompactWindow.DefaultWidth, Height = 1080, Left = 0, Top = 0 }
                : new MainWindow(vm) { WindowState = WindowState.Normal, Width = 1760, Height = 990 };
            current = w;
            MainWindow = w;
            w.Show();
            int pg = Array.IndexOf(args, "--page");
            w.ShotAndExit(args[shot + 1], args.Contains("--bus") ? w.ViewModel.Buses[MixDesk.Audio.MixEngine.StreamBus] : null,
                pg >= 0 && pg + 1 < args.Length ? args[pg + 1] : null);
            return;
        }

        // "MixDesk" and "MixDesk Compact" are two shortcuts to the same exe (--large / --compact):
        // one engine, one process; a second start only brings the wanted view to the front.
        bool? wantCompact = args.Contains("--compact") ? true : args.Contains("--large") ? false : null;
        single = new Mutex(true, "MixDesk.SingleInstance", out bool first);
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "MixDesk.Show");
        var compactSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "MixDesk.ShowCompact");
        var largeSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "MixDesk.ShowLarge");
        if (!first)
        {
            (wantCompact == true ? compactSignal : wantCompact == false ? largeSignal : showSignal).Set();
            Shutdown();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        vm = new MainVM();
        if (wantCompact is bool wc) vm.State.Compact = wc;
        SetupTray();
        current = CreateView(vm.State.Compact);
        MainWindow = current;
        var signals = new WaitHandle[] { showSignal, compactSignal, largeSignal };
        var t = new Thread(() =>
        {
            while (true)
            {
                int i = WaitHandle.WaitAny(signals);
                Dispatcher.BeginInvoke(() =>
                {
                    if (i == 1) SwitchView(true);
                    else if (i == 2) SwitchView(false);
                    current?.ShowFromTray();
                });
            }
        }) { IsBackground = true };
        t.Start();
        if (!args.Contains("--tray")) current.Show();
    }

    // ---------- one engine, two views ----------

    MainVM? vm;
    ConsoleWindow? current;
    Forms.NotifyIcon? tray;
    bool quitting;

    ConsoleWindow CreateView(bool compact) => compact ? new CompactWindow(vm!) : new MainWindow(vm!);

    /// <summary>Replaces the open window by the other view; engine, channels and settings stay as they are.</summary>
    public void SwitchView(bool compact)
    {
        if (vm == null || current == null || (current is CompactWindow) == compact) return;
        vm.State.Compact = compact;
        vm.Save();
        var old = current;
        var next = CreateView(compact);
        current = next;
        MainWindow = next;
        old.Switching = true;
        old.AllowClose = true;
        old.Close();
        next.Show();
        next.Activate();
        vm.UiVisible = true;
    }

    void SetupTray()
    {
        tray = new Forms.NotifyIcon
        {
            Text = "MixDesk",
            Visible = true,
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
        };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("MixDesk öffnen", null, (_, _) => { SwitchView(false); current?.ShowFromTray(); });
        menu.Items.Add("MixDesk Compact öffnen", null, (_, _) => { SwitchView(true); current?.ShowFromTray(); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => ExitApp());
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) current?.ShowFromTray(); };
    }

    void ExitApp()
    {
        if (current == null) { Quit(); return; }
        current.AllowClose = true;
        current.Close(); // -> Quit()
    }

    /// <summary>Ends MixDesk: saves, stops the engine, removes the tray icon.</summary>
    public void Quit()
    {
        if (quitting) return;
        quitting = true;
        vm?.Dispose();
        if (tray != null) { tray.Visible = false; tray.Dispose(); }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { single?.ReleaseMutex(); } catch { }
        base.OnExit(e);
    }
}
