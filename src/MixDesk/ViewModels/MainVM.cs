using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
#if WPF
using System.Windows.Threading;
#endif
using MixDesk.Audio;
using NAudio.CoreAudioApi;

namespace MixDesk.ViewModels;

public sealed class MainVM : Observable, IDisposable
{
    public MixEngine Engine { get; } = new();
    public IReadOnlyList<BusVM> Buses { get; }
    public ObservableCollection<ChannelVM> Channels { get; } = new();
    public ObservableCollection<SourceOption> SourceOptions { get; } = new();
    public ObservableCollection<DeviceInfo> OutputDevices { get; } = new();
    public IReadOnlyList<SceneVM> Scenes { get; } = Enumerable.Range(0, 8).Select(i => new SceneVM(i)).ToList();
    public IReadOnlyList<string> Palette => ChannelVM.Palette;

    public static readonly DeviceInfo NoDevice = new("", "— nicht belegt —");
    public static readonly DeviceInfo DefaultDevice = new(Devices.DefaultId, "Windows-Standardausgabe");

    AppState state;
#if WPF
    readonly DispatcherTimer meterTimer, saveTimer;
#else
    // hosts without a WPF dispatcher (the 3D console) call Pump() once per frame instead of these timers
    readonly Stopwatch clock = Stopwatch.StartNew();
    long nextMeter, saveAt = -1, nextRoute;
    bool metersOn = true;
#endif
    readonly Process self = Process.GetCurrentProcess();
    TimeSpan lastCpu; DateTime lastCpuAt = DateTime.UtcNow;

    public MainVM()
    {
        Buses = Engine.Buses.Select(b => new BusVM(this, b)).ToList();
        Buses[0].IsMaster = true;
        RefreshSources();

        var loaded = AppState.Load();
        state = loaded ?? new AppState();
        MixEngine.SetLatencyMs(state.LatencyMs);
        if (loaded == null) BuildDefaults(); else ApplyState(state.Channels, state.Buses, true);
        foreach (var kv in state.Scenes) if (kv.Key is >= 0 and < 8) { Scenes[kv.Key].HasData = true; Scenes[kv.Key].Name = kv.Value.Name; }
        string[] defaultNames = { "Eingänge", "Layer B", "Layer C", "Layer D" };
        foreach (var p in Pages) p.Name = p.Index < state.PageNames.Count && !string.IsNullOrWhiteSpace(state.PageNames[p.Index]) ? state.PageNames[p.Index] : defaultNames[p.Index];
        ShowPage(0);
        Selected = Channels.FirstOrDefault();

#if WPF
        meterTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        meterTimer.Tick += (_, _) => Tick();
        meterTimer.Start();
        saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        AnyParamChanged += () => { saveTimer.Stop(); saveTimer.Start(); };
#else
        AnyParamChanged += () => saveAt = clock.ElapsedMilliseconds + 1500;
#endif

        // apps taken over by the console: (re)applied every few seconds so restarted apps follow too
        if (!ReadOnly)
        {
            redirected.UnionWith(state.RedirectedApps); // left over from a crash: restored unless still wanted
            routingReady = true;
            UpdateAppRouting();
#if WPF
            routeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            routeTimer.Tick += (_, _) => UpdateAppRouting();
            routeTimer.Start();
#else
            nextRoute = clock.ElapsedMilliseconds + 3000;
#endif
        }
    }

    // ---------- apps in the console ----------

    readonly HashSet<string> redirected = new(StringComparer.OrdinalIgnoreCase);
#if WPF
    DispatcherTimer? routeTimer;
#endif
    bool routingReady;
    string appSinkName = "";
    /// <summary>The silent playback device taken-over apps are sent to (shown on the setup page).</summary>
    public string AppSinkName { get => appSinkName; private set => SetQuiet(ref appSinkName, value); }

    /// <summary>
    /// Apps on a channel with "IM PULT" play to a silent device; MixDesk captures them per process and
    /// they are heard only through the console. All others are given back to the Windows default.
    /// </summary>
    public void UpdateAppRouting()
    {
        if (!routingReady || ReadOnly || !AppRouting.Supported) return;
        var want = Channels.Where(c => c.InDesk && c.Source?.Kind == SourceKind.App && !string.IsNullOrEmpty(c.Source.Id))
                           .Select(c => c.Source!.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        DeviceInfo? sink = null;
        if (want.Count > 0)
        {
            var used = Buses.Where(b => b.Device != null).Select(b => b.Device!.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            sink = AppRouting.FindSilentSink(id => used.Contains(id));
            AppSinkName = sink?.Name ?? "kein stummes Gerät gefunden (Voicemeeter oder Steam Streaming Speakers)";
        }
        else AppSinkName = "";
        foreach (var name in want)
            if (sink != null) { AppRouting.SetAppOutput(name, sink.Id); redirected.Add(name); }
        foreach (var name in redirected.Where(n => !want.Contains(n)).ToList())
        {
            AppRouting.SetAppOutput(name, null);
            redirected.Remove(name);
        }
        var list = redirected.OrderBy(n => n).ToList();
        if (!list.SequenceEqual(state.RedirectedApps)) { state.RedirectedApps = list; Save(); }
    }

    /// <summary>Gives every taken-over app back to the Windows default device (on exit).</summary>
    void ReleaseApps()
    {
        if (ReadOnly) return;
#if WPF
        routeTimer?.Stop();
#endif
        foreach (var name in redirected) AppRouting.SetAppOutput(name, null);
        redirected.Clear();
        state.RedirectedApps = new();
    }

    // ---------- sources & devices ----------

    public void RefreshSources()
    {
        var keep = Channels.Select(c => c.Source).Where(s => s != null).ToList();
        var list = new List<SourceOption> { new(SourceKind.None, "", "— kein Eingang —", "—") };
        list.Add(new(SourceKind.Capture, Devices.DefaultId, "Mikrofon: Windows-Standard", "Std-Mikro"));
        foreach (var d in Devices.List(DataFlow.Capture)) list.Add(new(SourceKind.Capture, d.Id, "Eingang: " + d.Name, Short(d.Name)));
        if (ProcessLoopback.Supported) list.Add(new(SourceKind.AllAppsExceptSelf, "", "PC-Sound: alle Apps außer MixDesk", "PC-Sound"));
        foreach (var a in AppSessions.List()) list.Add(new(SourceKind.App, a.ProcessName, "App: " + a.Title, a.Title.Length > 14 ? a.Title[..14] : a.Title));
        list.Add(new(SourceKind.Loopback, Devices.DefaultId, "Loopback: Windows-Standardausgabe", "Loopback"));
        foreach (var d in Devices.List(DataFlow.Render)) list.Add(new(SourceKind.Loopback, d.Id, "Loopback: " + d.Name, "LB " + Short(d.Name)));
        foreach (var k in keep) if (!list.Contains(k!)) list.Add(k!);
        Sync(SourceOptions, list);

        var outs = new List<DeviceInfo> { NoDevice, DefaultDevice };
        outs.AddRange(Devices.List(DataFlow.Render));
        foreach (var b in Buses) if (b.Device != null && !outs.Contains(b.Device)) outs.Add(b.Device);
        Sync(OutputDevices, outs);
    }

    static void Sync<T>(ObservableCollection<T> target, List<T> items)
    {
        for (int i = target.Count - 1; i >= 0; i--) if (!items.Contains(target[i])) target.RemoveAt(i);
        for (int i = 0; i < items.Count; i++)
        {
            int at = target.IndexOf(items[i]);
            if (at < 0) target.Insert(i, items[i]);
            else if (at != i) target.Move(at, i);
        }
    }

    static string Short(string name)
    {
        int p = name.IndexOf(" (", StringComparison.Ordinal);
        string inner = p > 0 && name.EndsWith(")") ? name[(p + 2)..^1] : name;
        string head = p > 0 ? name[..p] : name;
        // "Mikrofon (RØDE VideoMic GO II)" -> "RØDE VideoMic"
        string s = head is "Mikrofon" or "Microphone" or "Lautsprecher" or "Speakers" or "Kopfhörer" or "Headphones" or "Line" ? inner : head;
        return s.Length > 14 ? s[..14] : s;
    }

    public SourceOption FindOrAddSource(SourceKind kind, string id)
    {
        var s = SourceOptions.FirstOrDefault(o => o.Kind == kind && o.Id == id);
        if (s != null) return s;
        string disp = kind switch
        {
            SourceKind.App => "App: " + id + " (läuft gerade nicht)",
            SourceKind.Capture => "Eingang: (Gerät nicht verbunden)",
            SourceKind.Loopback => "Loopback: (Gerät nicht verbunden)",
            _ => "?",
        };
        s = new SourceOption(kind, id, disp, kind == SourceKind.App ? id : "offline");
        SourceOptions.Add(s);
        return s;
    }

    public DeviceInfo FindOrAddDevice(string id)
    {
        var d = OutputDevices.FirstOrDefault(o => o.Id == id);
        if (d != null) return d;
        d = new DeviceInfo(id, "(Gerät nicht verbunden)");
        OutputDevices.Add(d);
        return d;
    }

    // ---------- channels ----------

    public const int PageSize = 12, PageCount = 4;
    public IReadOnlyList<PageVM> Pages { get; } = Enumerable.Range(0, PageCount).Select(i => new PageVM(i)).ToList();
    public ObservableCollection<ChannelVM> VisibleChannels { get; } = new();
    public IReadOnlyList<SlotVM> Slots { get; } = Enumerable.Range(0, PageSize).Select(i => new SlotVM(i)).ToList();
    int currentPage;
    public int CurrentPage => currentPage;
    public string CurrentPageName => Pages[currentPage].Name;

    bool canAdd = true;
    public bool CanAddOnPage { get => canAdd; private set => SetQuiet(ref canAdd, value); }

    public void ShowPage(int p)
    {
        currentPage = Math.Clamp(p, 0, PageCount - 1);
        foreach (var pg in Pages) pg.IsCurrent = pg.Index == currentPage;
        Raise(nameof(CurrentPageName));
        RefreshVisible();
        if (Selected is ChannelVM c && c.Page != currentPage)
            Selected = VisibleChannels.FirstOrDefault() ?? (object)c;
    }

    bool IsFree(int page, int slot, ChannelVM? except = null) =>
        page is >= 0 and < PageCount && slot is >= 0 and < PageSize && !Channels.Any(c => c != except && c.Page == page && c.Slot == slot);

    /// <summary>First free strip position, starting on the preferred layer. (-1, -1) when the desk is full.</summary>
    (int page, int slot) FreePlace(int preferredPage, ChannelVM? except = null)
    {
        for (int k = 0; k < PageCount; k++)
        {
            int p = (preferredPage + k) % PageCount;
            for (int s = 0; s < PageSize; s++) if (IsFree(p, s, except)) return (p, s);
        }
        return (-1, -1);
    }

    /// <summary>
    /// Adds a channel. With <paramref name="atPage"/>/<paramref name="atSlot"/> it goes exactly there (an empty strip
    /// that was clicked); otherwise to the place stored in <paramref name="s"/> if free, else the first free strip.
    /// Returns null when every strip on every layer is used.
    /// </summary>
    public ChannelVM? AddChannel(ChannelState? s = null, int atPage = -1, int atSlot = -1)
    {
        int page, slot;
        if (IsFree(atPage, atSlot)) (page, slot) = (atPage, atSlot);
        else if (s != null && IsFree(s.Page, s.Slot)) (page, slot) = (s.Page, s.Slot);
        else (page, slot) = FreePlace(s?.Page ?? currentPage);
        if (page < 0) return null;
        var vm = new ChannelVM(this, Engine.AddChannel());
        Channels.Add(vm);
        vm.Apply(s ?? new ChannelState
        {
            Name = "Kanal " + (page * PageSize + slot + 1),
            Color = ChannelVM.Palette[(Channels.Count - 1) % ChannelVM.Palette.Length],
            Bands = DefaultBands(),
            Sends = Buses.Select(_ => new SendState()).ToList(),
        });
        vm.Page = page;
        vm.Slot = slot;
        Renumber();
        foreach (var b in Buses) b.RefreshSends();
        return vm;
    }

    public void RemoveChannel(ChannelVM c)
    {
        int i = Channels.IndexOf(c);
        Channels.Remove(c);
        Engine.RemoveChannel(c.Engine);
        Renumber();
        if (Selected == c) Selected = Channels.Count > 0 ? Channels[Math.Clamp(i, 0, Channels.Count - 1)] : Buses[0];
        if (SelectedChannel == c) SelectedChannel = Channels.FirstOrDefault();
        foreach (var b in Buses) b.RefreshSends();
        Save();
        UpdateAppRouting();
    }

    void Renumber()
    {
        // every channel keeps a fixed strip; channels from older settings (or clashes) get the first free one on their layer
        foreach (var c in Channels.ToList())
            if (!IsFree(c.Page, c.Slot, c))
            {
                var (p, s) = FreePlace(c.Page, c);
                if (p >= 0) { c.Page = p; c.Slot = s; }
            }
        // keep Channels ordered by layer and strip; the number is the strip's number (layer 2 starts at CH 13)
        var ordered = Channels.OrderBy(c => c.Page).ThenBy(c => c.Slot).ToList();
        for (int i = 0; i < ordered.Count; i++) if (Channels.IndexOf(ordered[i]) != i) Channels.Move(Channels.IndexOf(ordered[i]), i);
        foreach (var c in Channels) c.Number = c.Page * PageSize + c.Slot + 1;
        RefreshVisible();
    }

    void RefreshVisible()
    {
        Sync(VisibleChannels, Channels.Where(c => c.Page == currentPage).OrderBy(c => c.Slot).ToList());
        for (int i = 0; i < Slots.Count; i++)
        {
            Slots[i].Channel = VisibleChannels.FirstOrDefault(c => c.Slot == i);
            Slots[i].Number = currentPage * PageSize + i + 1;
        }
        foreach (var p in Pages) p.Count = Channels.Count(c => c.Page == p.Index);
        CanAddOnPage = VisibleChannels.Count < PageSize;
        RefreshCompact();
    }

    // ---------- compact view: 6 physical strips, each layer split into two banks ----------

    public const int CompactSize = 6;
    /// <summary>The compact window's strip positions (fader motor memory keys 100..105).</summary>
    public IReadOnlyList<SlotVM> CompactSlots { get; } = Enumerable.Range(0, CompactSize).Select(i => new SlotVM(100 + i)).ToList();
    int compactBank;
    /// <summary>0 = first half of the layer (CH 1–6), 1 = second half (CH 7–12).</summary>
    public int CompactBank
    {
        get => compactBank;
        set { compactBank = Math.Clamp(value, 0, PageSize / CompactSize - 1); RefreshCompact(); Raise(); }
    }
    public string BankRange0 => $"{currentPage * PageSize + 1}–{currentPage * PageSize + CompactSize}";
    public string BankRange1 => $"{currentPage * PageSize + CompactSize + 1}–{(currentPage + 1) * PageSize}";

    void RefreshCompact()
    {
        for (int i = 0; i < CompactSlots.Count; i++)
        {
            var src = Slots[compactBank * CompactSize + i];
            CompactSlots[i].Channel = src.Channel;
            CompactSlots[i].Number = src.Number;
        }
        Raise(nameof(BankRange0));
        Raise(nameof(BankRange1));
    }

    /// <summary>Switches the compact view to the layer and bank that hold the channel.</summary>
    public void ShowInCompact(ChannelVM c)
    {
        if (c.Page != currentPage) ShowPage(c.Page);
        if (c.Slot >= 0) CompactBank = c.Slot / CompactSize;
    }

    static List<BandState> DefaultBands() => new()
    {
        new() { Freq = 100, Q = 0.7f }, new() { Freq = 400, Q = 1 }, new() { Freq = 2500, Q = 1 }, new() { Freq = 8000, Q = 0.7f },
    };

    /// <summary>
    /// First-run profile: apps keep playing to their normal device (nothing is doubled);
    /// the processed microphone goes to B1 = VB-CABLE, which Discord/TeamSpeak/OBS use as their mic.
    /// The other channels are ready but not routed: one press on A1/A2 brings them to the speakers/headphones.
    /// </summary>
    void BuildDefaults()
    {
        string? mic = Devices.FindByName(DataFlow.Capture, "RØDE", "RODE", "Rode");
        string? phones = Devices.FindByName(DataFlow.Render, "Kopfhörer (RØDE", "Kopfhörer", "Headphones");
        string? cable = Devices.FindByName(DataFlow.Render, "CABLE Input");
        string? main = null;
        try
        {
            using var en = new MMDeviceEnumerator();
            using var d = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (!d.FriendlyName.Contains("CABLE", StringComparison.OrdinalIgnoreCase)) main = d.ID;
        }
        catch { }

        for (int i = 0; i < Buses.Count; i++) { Buses[i].Apply(new BusState { Name = MixEngine.DefaultBusNames[i] }, false); Buses[i].Device = NoDevice; }
        Buses[0].Device = main != null ? FindOrAddDevice(main) : DefaultDevice;
        if (phones != null && phones != main) Buses[1].Device = FindOrAddDevice(phones);
        if (cable != null) Buses[MixEngine.StreamBus].Device = FindOrAddDevice(cable);

        List<SendState> Sends(params int[] on) => Buses.Select(b => new SendState { On = on.Contains(b.Index) }).ToList();
        AddChannel(new ChannelState
        {
            Name = "Mikro", Color = "#E0463E", SourceKind = SourceKind.Capture, SourceId = mic ?? Devices.DefaultId,
            HpfOn = true, HpfFreq = 90, CompOn = true, CompThr = -20, CompRatio = 3, CompMakeup = 3, Bands = DefaultBands(), Sends = Sends(MixEngine.StreamBus),
        });
        AddChannel(new ChannelState
        {
            Name = "PC-Sound", Color = "#3FB8C9", SourceKind = ProcessLoopback.Supported ? SourceKind.AllAppsExceptSelf : SourceKind.None,
            Bands = DefaultBands(), Sends = Sends(), Fader = -6,
        });
        AddChannel(new ChannelState { Name = "Discord", Color = "#3D7BE0", SourceKind = SourceKind.App, SourceId = "Discord", Bands = DefaultBands(), Sends = Sends() });
        AddChannel(new ChannelState { Name = "TeamSpeak", Color = "#B05FD6", SourceKind = SourceKind.App, SourceId = "ts3client_win64", Bands = DefaultBands(), Sends = Sends() });
        AddChannel(new ChannelState { Name = "Spotify", Color = "#4FBF5A", SourceKind = SourceKind.App, SourceId = "Spotify", Bands = DefaultBands(), Sends = Sends(), Fader = -10 });
    }
    void ApplyState(List<ChannelState> chans, List<BusState> buses, bool withDevices)
    {
        for (int i = 0; i < Buses.Count && i < buses.Count; i++) Buses[i].Apply(buses[i], withDevices);
        if (withDevices) foreach (var b in Buses) if (b.Device == null) b.Device = NoDevice;
        // reuse existing channels where possible so running captures with the same source survive
        while (Channels.Count > chans.Count) { var c = Channels[^1]; Channels.Remove(c); Engine.RemoveChannel(c.Engine); }
        for (int i = 0; i < chans.Count; i++)
        {
            if (i < Channels.Count) { Channels[i].Apply(chans[i]); Channels[i].Page = chans[i].Page; Channels[i].Slot = chans[i].Slot; }
            else AddChannel(chans[i]);
        }
        Renumber();
        foreach (var b in Buses) b.RefreshSends();
    }

    // ---------- selection ----------

    string screenPage = "overview";
    /// <summary>Touchscreen page: overview, channel, sends, outputs, scenes, setup.</summary>
    public string ScreenPage
    {
        get => screenPage;
        set
        {
            SetQuiet(ref screenPage, value);
            if (value == "setup") Raise(nameof(CableStatus));
        }
    }
    public bool ShowOverview { get => screenPage == "overview"; set => ScreenPage = value ? "overview" : "channel"; }

    public string CableStatus => Devices.FindByName(DataFlow.Render, "CABLE Input") != null
        ? "VB-CABLE gefunden ✓ – auf dem Ausgang STR als Gerät gewählt, in Discord/OBS „CABLE Output“ als Mikrofon."
        : "VB-CABLE nicht installiert – kostenlos bei vb-audio.com, danach „Geräte neu einlesen“.";

    object? selected;
    public object? Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            if (selected is ChannelVM oc) oc.IsSelected = false;
            if (selected is BusVM ob) ob.IsSelected = false;
            selected = value;
            if (value is ChannelVM nc) { nc.IsSelected = true; SelectedChannel = nc; }
            if (value is BusVM nb) { nb.IsSelected = true; nb.RefreshSends(); }
            Raise();
        }
    }

    ChannelVM? selectedChannel;
    /// <summary>The channel the processing panel edits (stays put while a mix is open on the screen).</summary>
    public ChannelVM? SelectedChannel { get => selectedChannel; private set => SetQuiet(ref selectedChannel, value); }

    // ---------- scenes ----------

    bool storeArmed;
    public bool StoreArmed { get => storeArmed; set => SetQuiet(ref storeArmed, value); }

    public void SceneClicked(SceneVM s)
    {
        if (StoreArmed)
        {
            state.Scenes[s.Index] = new SceneState
            {
                Name = "Szene " + (s.Index + 1),
                Channels = Channels.Select(c => c.ToState()).ToList(),
                Buses = Buses.Select(b => b.ToState()).ToList(),
            };
            s.HasData = true; s.Name = state.Scenes[s.Index].Name;
            StoreArmed = false;
            foreach (var o in Scenes) o.IsCurrent = o == s;
            Save();
            return;
        }
        if (!state.Scenes.TryGetValue(s.Index, out var sc)) return;
        ApplyState(sc.Channels, sc.Buses, withDevices: false);
        foreach (var o in Scenes) o.IsCurrent = o == s;
        if (Selected is ChannelVM c && !Channels.Contains(c)) Selected = Channels.FirstOrDefault();
    }

    public void ClearScene(SceneVM s)
    {
        state.Scenes.Remove(s.Index);
        s.HasData = false; s.IsCurrent = false; s.Name = "";
        Save();
    }

    // ---------- options ----------

    public bool StartWithWindows
    {
        get { try { return Autostart.Enabled; } catch { return false; } }
        set { try { Autostart.Enabled = value; } catch { } Raise(); }
    }
    public bool CloseToTray { get => state.CloseToTray; set { state.CloseToTray = value; Raise(); Save(); } }
    public int LatencyMs
    {
        get => state.LatencyMs;
        set { state.LatencyMs = value; MixEngine.SetLatencyMs(value); Raise(); Save(); }
    }
    public AppState State => state;

    // ---------- meters / status ----------

    double cpu;
    public double Cpu { get => cpu; private set => SetQuiet(ref cpu, value); }
    int totalLatency;
    public int TotalLatency { get => totalLatency; private set => SetQuiet(ref totalLatency, value); }

    int tickCount;
    void Tick()
    {
        foreach (var c in Channels) c.Tick();
        foreach (var b in Buses) b.Tick();
        if (++tickCount % 30 == 0)
        {
            try
            {
                self.Refresh();
                var now = DateTime.UtcNow; var t = self.TotalProcessorTime;
                Cpu = Math.Round((t - lastCpu).TotalMilliseconds / (now - lastCpuAt).TotalMilliseconds / Environment.ProcessorCount * 100, 1);
                lastCpu = t; lastCpuAt = now;
            }
            catch { }
            // typical live path: microphone packet + jitter buffer + fastest running output
            double cap = Channels.Where(c => c.Source?.Kind == SourceKind.Capture && c.Engine.SourceRunning).Select(c => c.Engine.SourcePeriodMs).DefaultIfEmpty(10).Min();
            int render = Buses.Where(b => b.Running).Select(b => b.LatencyMs).DefaultIfEmpty(10).Min();
            TotalLatency = (int)Math.Round(cap + cap / 2 + MixEngine.MarginMs + render);
        }
    }

    // ---------- master section: mix select, sends on fader, rotary mode ----------

    BusVM? master;
    /// <summary>The mix the master fader controls (selected with the MIX keys).</summary>
    public BusVM Master
    {
        get => master ??= Buses[0];
        set
        {
            if (value == master) return;
            master = value;
            foreach (var b in Buses) b.IsMaster = b == value;
            Raise();
            if (sof) SetSof(true);
        }
    }

    bool sof;
    /// <summary>Sends on fader: the channel faders show their send level to the master mix.</summary>
    public bool SendsOnFader { get => sof; set => SetSof(value); }
    public int SofBus => sof ? Master.Index : -1;

    void SetSof(bool on)
    {
        sof = on;
        Raise(nameof(SendsOnFader));
        foreach (var c in Channels) c.RaiseStrip();
    }

    bool rotaryPan;
    public bool RotaryPan { get => rotaryPan; set { rotaryPan = value; Raise(); Raise(nameof(RotaryGain)); } }
    public bool RotaryGain { get => !rotaryPan; set { RotaryPan = !value; } }

    /// <summary>Meters only animate while the window is visible; audio keeps running.</summary>
#if WPF
    public bool UiVisible { set => meterTimer.IsEnabled = value; }
#else
    public bool UiVisible { set => metersOn = value; }

    /// <summary>Drives meters (30/s), the debounced autosave and app routing. Call once per frame from the host.</summary>
    public void Pump()
    {
        long t = clock.ElapsedMilliseconds;
        if (metersOn && t >= nextMeter) { nextMeter = t + 33; Tick(); }
        if (saveAt >= 0 && t >= saveAt) { saveAt = -1; Save(); }
        if (routingReady && !ReadOnly && t >= nextRoute) { nextRoute = t + 3000; UpdateAppRouting(); }
    }
#endif

    /// <summary>Set for throw-away instances (screenshot mode): never write settings.json, so the running app's state is never overwritten.</summary>
    public static bool ReadOnly;

    public void Save()
    {
        if (ReadOnly) return;
        state.Channels = Channels.Select(c => c.ToState()).ToList();
        state.Buses = Buses.Select(b => b.ToState()).ToList();
        state.PageNames = Pages.Select(p => p.Name).ToList();
        state.Save();
    }

    public void Dispose()
    {
#if WPF
        meterTimer.Stop();
#endif
        ReleaseApps();
        Save();
        Engine.Dispose();
    }
}
