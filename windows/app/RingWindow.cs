using System;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CodexRing;

sealed partial class RingWindow : Window
{
    readonly CancellationTokenSource stop = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Forms.NotifyIcon tray = new();
    readonly BitmapSource taskbarIcon;
    readonly RingSurface face = new() { Focusable = true };
    readonly ToolTip hover = new();
    readonly bool smoke;
    bool nativeChecks;
    bool busy, debug, moving;
    double week, hours;
    Snapshot data = Snapshot.Empty;
    string status = "status.loading";
    DateTimeOffset last, next, received, debugReset;
    QuotaState quota = new();
    Snapshot identity = Snapshot.Empty;
    DateTimeOffset identityDue;
    Task? identityRead;
    bool identityKnown;
    readonly Connectivity network = new();
    CancellationTokenSource? query;
    DateTimeOffset? testTime;
    DateTimeOffset Now => testTime ?? DateTimeOffset.Now;
    Func<CancellationToken,Task<Snapshot>>? testFetch;
    CancellationTokenSource? identityQuery;
    bool HasHours => debug || quota.HasHours(data,p.Pool);
    bool Stale => !debug && QuotaState.Stale(received,Now);
    bool Invalid => !debug && (network.Offline || Stale || status != "status.available");
    Quota[] All
    {
        get
        {
            var rows = data.Select(p.Pool);
            if (!debug) return rows;
            return [new(10080,week,rows.FirstOrDefault(x => x.Minutes == 10080)?.Reset),
                    new(300,hours,rows.FirstOrDefault(x => x.Minutes == 300)?.Reset ?? debugReset)];
        }
    }
    Quota[] Slots => QuotaState.Slots(All,HasHours,Invalid,debug ? DateTimeOffset.MinValue : Now);
    Quota[] Live => Slots.Where(q => q.Used != null).ToArray();
    // Period changes during a debug session must not overwrite the user's preferences.
    bool debugWeek, debugHours;
    bool ShowWeek
    {
        get => debug ? debugWeek : p.Week;
        set { if (debug) debugWeek=value; else p.Week=value; }
    }
    bool ShowHours
    {
        get => debug ? debugHours : p.Hours;
        set { if (debug) debugHours=value; else p.Hours=value; }
    }
    Quota[] Selected => QuotaState.Visible(Slots,ShowWeek,ShowHours);
    Quota? FocusRow => QuotaState.Center(Selected,p.Center,p.Days,Now);
    string State => L(debug ? "status.debug" : network.Offline ? "status.offline" : Stale ? "status.stale" :
        busy ? "common.refreshing" : status != "status.available" ? status : Live.Length != 0 ? status :
        All.Any(q => q.Reset <= Now) ? "status.expired" : "status.noData");
    string SlotStatus(Quota q) => Invalid ? State : L(q.Reset <= Now ? "reset.waiting" : "status.noData");
    string Metric => L(p.Used ? "metric.used.short" : "metric.remaining.short");
    string Period(Quota q) => L(q.Minutes == 300 ? "period.fiveHours.short" : "period.week.short");
    double Value(Quota q) => p.Used ? q.Used!.Value : 100 - q.Used!.Value;
    string Percent(Quota q) => q.Used == null ? "—" : QuotaState.Percent(Value(q));
    string Plan => identity.Plan switch {
        "pro" => "Pro 200", "prolite" => "Pro 100", "promax" => "Pro 500",
        "team" or "business" => "Business",
        "self_serve_business_prolite" => "Business Premium", "" => L("panel.plan.missing"),
        _ => char.ToUpperInvariant(identity.Plan[0]) + identity.Plan[1..]
    };
    static string Version => typeof(RingWindow).Assembly.GetName().Version!.ToString(3);

    [STAThread]
    static int Main(string[] args)
    {
        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        if (args is ["--check-package", ..])
        {
            if (args.Length is <2 or >3 || args[1]!=Version ||
                args.Length==3 && args[2]!=Updates.KeyId(Updates.PublicKey)) return 2;
            var check = new Application();
            var instance = new RingWindow(true);
            instance.Apply();
            instance.Quit();
            return 0;
        }
#if UPDATE_FIXTURE
        if (args is ["--exercise-auto",var desired]) return ExerciseAutomaticUpdate(new System.Version(desired));
        if (args is ["--exercise-upgrade" or "--exercise-rollback",var version])
        {
            var target=new System.Version(version);
            var filename=Updates.Asset(target);
            var root=Path.GetDirectoryName(Environment.ProcessPath!)!;
            using var candidate=File.OpenRead(Path.Combine(root,filename));
            try
            {
                Updates.Install(Environment.ProcessPath!,target,File.ReadAllBytes(Path.Combine(root,filename+".sig")),
                    candidate,CancellationToken.None,args[0]=="--exercise-rollback").GetAwaiter().GetResult();
                return 0;
            }
            catch (System.Security.Cryptography.CryptographicException) { return 12; }
            catch (InvalidDataException) { return 13; }
            catch (Exception error) { File.WriteAllText(Path.Combine(root,"upgrade-error.log"),error.ToString()); return 14; }
        }
        if (args is ["--verify-upgrade",var targetVersion])
        {
            var prefs=Preferences.Decode(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"preferences.json")));
            return Version==targetVersion && prefs.Size==56 && prefs.Language=="zh-Hant" && prefs.X==-500 ? 0:15;
        }
#endif
        bool test = args.Contains("--smoke");
        if (test)
        {
            AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable",true);
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }
        using var mutex = new Mutex(true, test ? null : @"Local\CodexRing.Windows", out var first);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, test ? null : @"Local\CodexRing.Open");
        if (!first) { signal.Set(); return 0; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var ring = new RingWindow(test) { nativeChecks = test && args.Contains("--native-checks") };
        int initialPage=Array.FindIndex(ring.pages,name=>args.Contains("--settings-"+name));
        if (initialPage>=0) ring.page=initialPage;
        ring.reportTracking=args.Contains("--tracking-diagnostics");
        app.MainWindow = ring;
        var listener = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
            ring.Dispatcher.BeginInvoke(ring.Settings), null, -1, false);
        app.Dispatcher.BeginInvoke(() => ring.Start(args.Contains("--settings") || initialPage>=0));
        int code = app.Run();
        listener.Unregister(null);
        if (ring.restartAfterUpdate)
        {
            mutex.ReleaseMutex();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--settings-about") {
                UseShellExecute=false, WorkingDirectory=AppContext.BaseDirectory
            });
        }
        GC.KeepAlive(mutex);
        return code;
    }

    RingWindow(bool test)
    {
        smoke = test;
        p = test ? new() { Language = "zh-Hans" } : Preferences.Load();
        Translate();
        var artwork = new BitmapImage(new Uri("pack://application:,,,/icon.png"));
        Icon = artwork;
        // Match the 1.25x layer in assets/AppIcon.icon.json for taskbar windows.
        int pad = artwork.PixelWidth/10;
        taskbarIcon = new CroppedBitmap(artwork,new Int32Rect(pad,pad,
            artwork.PixelWidth-2*pad,artwork.PixelHeight-2*pad));
        taskbarIcon.Freeze();
        Title = "CodexRing";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = false;
        Topmost = AllowsTransparency = true;
        Background = Brushes.Transparent;
        Closing += (_, e) => {
            if (stop.IsCancellationRequested || Dispatcher.HasShutdownStarted || smoke) return;
            e.Cancel = true;
            Dispatcher.BeginInvoke(Quit);
        };
        UseLayoutRounding = true;
        MouseRightButtonUp += (_, _) => Menu();
        Point? down = null;
        MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); };
        MouseMove += (_, e) => {
            if (down == null || e.LeftButton != MouseButtonState.Pressed || moving || p.Locked ||
                p.Overlay || (down.Value - e.GetPosition(this)).Length < 4) return;
            down = null;
            moving = true;
            hover.IsOpen = false;
            tuckTimer.Stop();
            try { DragMove(); Remember(); }
            finally { moving = false; Position(); }
        };
        MouseLeftButtonUp += (_, _) => {
            if (down == null || moving) return;
            down = null;
            face.Press?.Invoke();
        };
        face.Press = () => {
            hover.IsOpen = false;
            if (overlayActive && usage!=null && p.Overlay) InvokeUsage();
            else TogglePanel(this);
        };
        face.OpenMenu = () => Menu(true);
        face.GotKeyboardFocus += (_,_) => ScheduleTuck();
        face.LostKeyboardFocus += (_,_) => ScheduleTuck();
        face.MenuOpen = () => menuOpen;
        face.CloseMenu = () => { if (activeMenu != null) activeMenu.IsOpen = false; };
        face.ToolTip = hover;
        face.ToolTipOpening += (_,e) => {
            if (moving || menuOpen || panel != null) e.Handled = true;
            else hover.Content = HoverText();
        };
        face.RenderTransform = slide;
        Content = new Grid { ClipToBounds = true, Children = { face } };
        tuckTimer.Tick += (_, _) => { tuckTimer.Stop(); if (CanTuck) { Slide(true); Position(); } };
        face.MouseLeave += (_, _) => { hover.IsOpen = false; ScheduleTuck(); };
        ToolTipService.SetInitialShowDelay(face, 350);
        ToolTipService.SetShowDuration(face, 30000);
        tray.MouseClick += TrayMouseClick;
        iconExpiry.Tick += (_,_) => ReleaseTemporaryIcon();
        tracking.Tick += (_, _) => Position();
        timer.Tick += (_, _) => Tick();
        MouseEnter += (_, _) => { if (p.AutoHide && host==null && !p.Overlay) Position(); };
    }

    void TrayMouseClick(object? sender, Forms.MouseEventArgs e)
    {
        if (e.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
            Dispatcher.BeginInvoke(() => TogglePanel(null));
    }

    void Start(bool open)
    {
        if (smoke) { Dispatcher.BeginInvoke(Smoke); return; }
        NetworkChange.NetworkAvailabilityChanged += AvailabilityChanged;
        network.SetOffline(!NetworkInterface.GetIsNetworkAvailable());
        Apply();
        if (open) Settings();
        timer.Start();
        _ = Refresh();
        _ = FetchCosts();
    }

    void Apply(bool save = false)
    {
        if (!p.Week && !p.Hours) p.Week = true;
        if (save && !smoke) p.Save();
        quota.Observe(data,p.Pool);
        SetTheme();
        Draw();
        Position();
        tracking.Interval = TimeSpan.FromMilliseconds(p.Follow || p.Overlay ? 180 : 350);
        tracking.IsEnabled = !smoke && p.Ring;
        UpdatePanel();
    }

    ContextMenu? activeMenu;
    ContextMenu MakeMenu()
    {
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        void Add(string key, Action action, bool check = false, bool enabled = true)
        {
            var item = new MenuItem { Header = L(key), IsChecked = check, IsEnabled = enabled };
            SetMenuIcon(item,key);
            if (key=="menu.pin")
            {
                System.Windows.Automation.AutomationProperties.SetItemStatus(item,L(check ? "menu.pin.locked" : "menu.pin.unlocked"));
                if (!enabled)
                {
                    var tip=new ToolTip { Content=L("menu.pin.overlay") };
                    ThemeTip(tip);
                    item.ToolTip=tip;
                    ToolTipService.SetShowOnDisabled(item,true);
                }
            }
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("menu.refreshNow",ManualRefresh,false,!busy && !debug && !network.Offline);
        Add("menu.pin",() => Change(() => p.Locked = !p.Locked),p.Overlay || p.Locked,!p.Overlay);
        Add(p.Ring ? "menu.hideRing" : "settings.ring.show",() => Change(() => p.Ring = !p.Ring));
        Add("common.settings",Settings);
        menu.Items.Add(new Separator());
        Add("menu.quit",Quit);
        ThemeMenu(menu);
        return menu;
    }

    void Menu(bool atRing = false)
    {
        if (menuOpen) return;
        hover.IsOpen = false;
        panel?.Close();
        var menu = activeMenu = MakeMenu();
        if (atRing)
        {
            menu.PlacementTarget = face;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        }
        menuOpen = true;
        ScheduleTuck();
        menu.Closed += (_, _) => { activeMenu = null; menuOpen = false; ScheduleTuck(); };
        menu.IsOpen = true;
    }

    void Quit()
    {
        // Finish replacement or rollback before the dispatcher goes away.
        if (checking)
        {
            quitAfterUpdate=true;
            updateRequest?.Cancel();
            return;
        }
        timer.Stop();
        tracking.Stop();
        ReleaseTemporaryIcon();
        tuckTimer.Stop();
        NetworkChange.NetworkAvailabilityChanged -= AvailabilityChanged;
        DismissCelebration();
        stop.Cancel();
        network.Dispose();
        tray.Visible = false;
        tray.Icon?.Dispose();
        tray.Dispose();
        Application.Current.Shutdown();
    }

    void AvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) =>
        Dispatcher.BeginInvoke(() => SetOffline(!e.IsAvailable));

    void SetOffline(bool offline)
    {
        if (stop.IsCancellationRequested || !network.SetOffline(offline)) return;
        CancelQuota();
        reminders.Reset();
        CancelCosts();
        identityRead = null;
        if (offline)
        {
            status = "status.offline";
            costStatus = hasKey ? "status.offline" : "api.status.notConfigured";
            received = default;
            data = Snapshot.Empty;
            Present();
        }
        else
        {
            status = "status.loading";
            ManualRefresh();
        }
    }

    void CancelQuota()
    {
        query?.Cancel();
        query = null;
        busy = false;
    }

    void SetDebug(bool value)
    {
        if (debug == value) return;
        CancelQuota();
        identityQuery?.Cancel();
        identityRead = null;
        reminders.Reset();
        debug = value;
        if (debug)
        {
            debugWeek=debugHours=true;
            DismissCelebration();
        }
        debugReset = Now.AddHours(1);
        if (!value)
        {
            status = network.Offline ? "status.offline" : "status.loading";
            if (!network.Offline) _ = Refresh();
        }
        Present();
    }

    (bool stale, int mask, int? center) presented;
    (bool, int, int?) Signature => (Stale, Live.Sum(q => q.Minutes == 300 ? 1 : 2),FocusRow?.Minutes);
    void Present()
    {
        Draw();
        UpdateStatus();
        UpdatePanel();
        if (settings != null && page is 0 or 2 or 3 or 5) BuildPage();
    }

    void Tick()
    {
        UpdateDiagnostics();
        if (hover.IsOpen) hover.Content = HoverText();
        if (face.IsKeyboardFocusWithin) AutomationProperties.SetName(face,RingDescription(Selected,FocusRow));
        if (Signature != presented) Present();
        if (!debug && !busy && !network.Offline && (quota.Due(Now) || Now >= next))
            _ = Refresh();
        if (Contrast != SystemParameters.HighContrast || p.Theme == 0 && Now.Second % 10 == 0)
        {
            var previous = (dark,Contrast);
            SetTheme();
            if (previous != (dark,Contrast)) { Apply(); BuildPage(); BuildDebug(); }
        }
        if (!debug && Now >= identityDue) _ = RefreshIdentity();
        if (p.Costs && Now >= costsDue) _ = FetchCosts();
        if (p.Updates && staged==null && !network.Offline && Now >= updateDue) _ = CheckUpdates();
        PanelTick();
        UpdateStatus();
    }

    void ManualRefresh()
    {
        if (!busy) _ = RefreshIdentity(true);
        _ = Refresh();
        _ = FetchCosts();
    }

    Task RefreshIdentity(bool force = false)
    {
        if (smoke || debug || network.Offline || stop.IsCancellationRequested) return Task.CompletedTask;
        if (identityRead is { IsCompleted:false }) return identityRead;
        if (!force && Now < identityDue) return Task.CompletedTask;
        return identityRead = ReadIdentity();
    }

    async Task ReadIdentity()
    {
        using var scope = CancellationTokenSource.CreateLinkedTokenSource(stop.Token,network.Token);
        identityQuery = scope;
        Snapshot result;
        try { result = await Task.Run(() => AppServer.FetchAccount(scope.Token)); }
        catch (Exception)
        {
            if (!scope.IsCancellationRequested)
            {
                identityDue = Now.AddMinutes(5);
                if (identityQuery==scope) identityQuery=null;
                UpdateStatus();
                if (accountHeader!=null) UpdatePanel();
            }
            return; // A transport failure is not a sign-out.
        }
        finally { if (identityQuery == scope) identityQuery = null; }
        if (scope.IsCancellationRequested || debug) return;
        identityDue = Now.AddMinutes(5);
        ApplyIdentity(result);
    }

    void ApplyIdentity(Snapshot result)
    {
        bool switched = identityKnown && result.Email != identity.Email;
        identity = result;
        identityKnown = true;
        if (switched)
        {
            CancelQuota();
            quota = new();
            data = Snapshot.Empty;
            last = received = default;
            reminders.Reset();
            status = "status.loading";
            _ = Refresh();
        }
        Present();
    }

    async Task Refresh()
    {
        if (busy || debug || (smoke && testFetch == null) || network.Offline || stop.IsCancellationRequested) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(stop.Token,network.Token);
        var account = RefreshIdentity();
        query = source;
        busy = true;
        quota.Requested(Now);
        UpdateStatus();
        string failure = "status.unavailable";
        Snapshot? result = null;
        try { result = testFetch == null ? await Task.Run(() => AppServer.Fetch(source.Token)) : await testFetch(source.Token); }
        catch (UnauthorizedAccessException) { failure = "signedOut"; }
        catch (FileNotFoundException) { failure = "status.missingCLI"; }
        catch (OperationCanceledException) { failure = "status.timeout"; }
        catch (System.Text.Json.JsonException) { failure = "status.protocolError"; }
        catch (InvalidDataException) { failure = "status.protocolError"; }
        catch (IOException) { failure = "status.connection"; }
        catch (Exception) { failure = "status.unavailable"; }

        if (query != source || source.IsCancellationRequested) return;
        busy = false;
        query = null;
        received = result == null ? default : Now;
        next = Now.AddMinutes(p.Minutes);
        status = result == null ? failure : "status.available";
        data = result ?? Snapshot.Empty;
        quota.Observe(data,p.Pool);
        if (Live.Length != 0) last = received;
        Present();
        // Only alerts need account-scoped deduplication. Never delay drawing the quota.
        var pool = p.Pool;
        await account;
        if (!source.IsCancellationRequested && ReferenceEquals(result,data) && p.Pool == pool &&
            Live.Length != 0) Notify();
    }
}
