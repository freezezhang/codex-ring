using System;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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
    readonly Grid face = new();
    readonly Window strip = new();
    readonly bool smoke;
    bool busy, debug, moving;
    double week = 38, hours = 77;
    Snapshot data = Snapshot.Empty;
    string status = "status.loading";
    DateTimeOffset last, next, received, debugReset;
    readonly QuotaState quota = new();
    readonly Connectivity network = new();
    CancellationTokenSource? query;
    DateTimeOffset Now => DateTimeOffset.Now;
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
    Quota[] Selected => QuotaState.Visible(Slots,p.Week,p.Hours);
    Quota? FocusRow => QuotaState.Center(Selected,p.Center,p.Days,Now);
    string State => L(debug ? "status.debug" : network.Offline ? "status.offline" : Stale ? "status.stale" :
        busy ? "common.refreshing" : status != "status.available" ? status : Live.Length != 0 ? status :
        All.Any(q => q.Reset <= Now) ? "status.expired" : "status.noData");
    string SlotStatus(Quota q) => Invalid ? State : L(q.Reset <= Now ? "reset.waiting" : "status.noData");
    string Metric => L(p.Used ? "metric.used.short" : "metric.remaining.short");
    string Period(Quota q) => L(q.Minutes == 300 ? "period.fiveHours.short" : "period.week.short");
    double Value(Quota q) => p.Used ? q.Used!.Value : 100 - q.Used!.Value;
    string Percent(Quota q) => q.Used == null ? "—" : QuotaState.Percent(Value(q));
    string Plan => data.Plan switch {
        "pro" => "Pro 200", "prolite" => "Pro 100", "promax" => "Pro 500",
        "self_serve_business_prolite" => "Business Premium", "" => L("panel.plan.missing"),
        _ => char.ToUpperInvariant(data.Plan[0]) + data.Plan[1..]
    };
    static string Version => typeof(RingWindow).Assembly.GetName().Version!.ToString(3);

    [STAThread]
    static int Main(string[] args)
    {
        bool test = args.Contains("--smoke");
        using var mutex = new Mutex(true, test ? null : @"Local\CodexRing.Windows", out var first);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, test ? null : @"Local\CodexRing.Open");
        if (!first) { signal.Set(); return 0; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var ring = new RingWindow(test);
        app.MainWindow = ring;
        var listener = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
            ring.Dispatcher.BeginInvoke(ring.Settings), null, -1, false);
        app.Dispatcher.BeginInvoke(() => ring.Start(args.Contains("--settings")));
        int code = app.Run();
        listener.Unregister(null);
        GC.KeepAlive(mutex);
        return code;
    }

    RingWindow(bool test)
    {
        smoke = test;
        p = test ? new() { Language = "zh-Hans" } : Preferences.Load();
        Translate();
        Icon = new BitmapImage(new Uri("pack://application:,,,/icon.png"));
        foreach (var w in new[] { this, strip })
        {
            w.Title = w == this ? "CodexRing" : "CodexRing · " + L("strip");
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = w.ShowActivated = false;
            w.Topmost = w.AllowsTransparency = true;
            w.Background = Brushes.Transparent;
            w.Icon = Icon;
            w.Closing += (_, e) => {
                if (stop.IsCancellationRequested || Dispatcher.HasShutdownStarted || smoke) return;
                e.Cancel = true;
                Dispatcher.BeginInvoke(Quit);
            };
            w.UseLayoutRounding = true;
            w.MouseRightButtonUp += (_, _) => Menu(w);
            Point? down = null;
            w.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(w); };
            w.MouseMove += (_, e) => {
                if (down == null || e.LeftButton != MouseButtonState.Pressed || moving || p.Locked ||
                    (w == this && p.Overlay) || (down.Value - e.GetPosition(w)).Length < 4) return;
                down = null;
                moving = true;
                tuckTimer.Stop();
                try { w.DragMove(); Remember(w); }
                finally { moving = false; Position(); }
            };
            w.MouseLeftButtonUp += (_, _) => {
                if (down == null || moving) return;
                down = null;
                if (w == this && overlayActive) { InvokeUsage(); return; }
                TogglePanel(w);
            };
        }
        Background = null;
        face.RenderTransform = slide;
        Content = new Grid { ClipToBounds = true, Children = { face } };
        tuckTimer.Tick += (_, _) => { tuckTimer.Stop(); if (CanTuck) { Slide(true); Position(); } };
        face.MouseLeave += (_, _) => ScheduleTuck();
        ToolTipService.SetInitialShowDelay(face, 350);
        ToolTipService.SetShowDuration(face, 30000);
        strip.SizeToContent = SizeToContent.WidthAndHeight;
        tray.MouseClick += (_, e) => Dispatcher.BeginInvoke(() => {
            if (e.Button == Forms.MouseButtons.Left) TogglePanel(null);
            else if (e.Button == Forms.MouseButtons.Right) Menu(null);
        });
        tracking.Tick += (_, _) => Position();
        timer.Tick += (_, _) => Tick();
        MouseEnter += (_, _) => { if (p.AutoHide && !p.Follow && !p.Overlay) Position(); };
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
        tracking.IsEnabled = !smoke && (p.Follow || p.AutoHide || p.Overlay);
        UpdatePanel();
    }

    void Menu(Window? source)
    {
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        void Add(string key, Action action, bool check = false, bool enabled = true)
        {
            var item = new MenuItem { Header = L(key), IsChecked = check, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        panel?.Close();
        Add("menu.refreshNow",ManualRefresh,false,!busy && !debug && !network.Offline);
        Add("menu.pin",() => Change(() => p.Locked = !p.Locked),p.Overlay || p.Locked,!p.Overlay);
        Add(p.Ring ? "menu.hideRing" : "settings.ring.show",() => Change(() => p.Ring = !p.Ring));
        Add("common.settings",Settings);
        if (source != this)
        {
            menu.Items.Add(new Separator());
            Add("strip",() => Change(() => p.Strip = !p.Strip),p.Strip);
        }
        menu.Items.Add(new Separator());
        Add("menu.quit",Quit);
        menuOpen = true;
        ScheduleTuck();
        menu.Closed += (_, _) => { menuOpen = false; ScheduleTuck(); };
        menu.IsOpen = true;
    }

    void Quit()
    {
        timer.Stop();
        tracking.Stop();
        tuckTimer.Stop();
        NetworkChange.NetworkAvailabilityChanged -= AvailabilityChanged;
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
        if (offline)
        {
            status = "status.offline";
            costStatus = "status.offline";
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
        reminders.Reset();
        debug = value;
        debugReset = Now.AddHours(1);
        if (!value) _ = Refresh();
    }

    (bool stale, int mask, int? center) presented;
    (bool, int, int?) Signature => (Stale, Live.Sum(q => q.Minutes == 300 ? 1 : 2),FocusRow?.Minutes);
    void Present()
    {
        Draw();
        UpdateStatus();
        UpdatePanel();
        if (settings != null && page is 0 or 2 or 3) BuildPage();
    }

    void Tick()
    {
        if (Signature != presented) Present();
        if (!debug && !busy && !network.Offline && (quota.Due(Now) || Now >= next))
            _ = Refresh();
        if (p.Theme == 0 && Now.Second % 10 == 0)
        {
            bool previous = dark;
            SetTheme();
            if (previous != dark) { Apply(); if (page != 4) BuildPage(); }
        }
        if (p.Costs && Now >= costsDue) _ = FetchCosts();
        if (p.Updates && Now >= updateDue) _ = CheckUpdates();
        PanelTick();
        UpdateStatus();
    }

    void ManualRefresh() { _ = Refresh(); _ = FetchCosts(); }

    async Task Refresh()
    {
        if (busy || debug || smoke || network.Offline || stop.IsCancellationRequested) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(stop.Token,network.Token);
        query = source;
        busy = true;
        quota.Requested(Now);
        UpdateStatus();
        string failure = "status.unavailable";
        Snapshot? result = null;
        try { result = await Task.Run(() => AppServer.Fetch(source.Token)); }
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
        if (Live.Length != 0)
        {
            last = received;
            Notify();
        }
        Present();
    }
}
