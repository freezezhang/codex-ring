using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace CodexRing;

sealed partial class RingWindow
{
    Window? settings;
    int page, taps;
    StackPanel nav = new(), body = new(), group = new();
    TextBlock? planText, statusText, overlayText, updateText, costText;
    readonly string[] pages = ["general","appearance","ring","subscription","api","alerts","about"];
    readonly string[] glyphs = ["\uE713","\uE7F4","\uEA3A","\uE9D2","\uE774","\uEA8F","\uE946"];
    readonly string[] colors = ["687991","167BDF","009BC6","16A26A","9054D8","EA811E","536BE3"];
    static readonly ControlTemplate Rounded = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ButtonBase">
          <Border x:Name="Frame" Background="{TemplateBinding Background}" BorderBrush="Transparent" BorderThickness="2" CornerRadius="7" Padding="{TemplateBinding Padding}">
            <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsKeyboardFocused" Value="True">
              <Setter TargetName="Frame" Property="BorderBrush" Value="{DynamicResource {x:Static SystemColors.HighlightBrushKey}}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    Button Button(object content, Action click, bool primary = false)
    {
        var b = new Button { Content = content, Foreground = primary ? Contrast ? SystemColors.HighlightTextBrush : Brushes.White : Ink,
            Background = primary ? Contrast ? SystemColors.HighlightBrush : B("086EC8") : Line, Padding = new(10,5,10,5), FontSize = 14,
            Template = Rounded, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Center };
        b.Click += (_, _) => click();
        b.MouseEnter += (_, _) => b.Opacity = .75;
        b.MouseLeave += (_, _) => b.Opacity = 1;
        return b;
    }

    void Settings()
    {
        panel?.Close();
        if (settings == null)
        {
            settings = new Window { Width = 824, Height = Math.Min(756,SystemParameters.WorkArea.Height-32), MinWidth = 710, MinHeight = 480, Icon = Icon,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, UseLayoutRounding = true,
                FontFamily = new("Segoe UI, Microsoft YaHei UI"), FontSize = 14 };
            settings.Activated += (_, _) => { if (page is 0 or 5) BuildPage(); };
            settings.Closed += (_, _) => { settings = null; taps = 0; page = 0; };
            settings.KeyDown += (_, e) => { if (e.Key == Key.Escape) settings?.Close(); };
            BuildPage();
            settings.Show();
        }
        if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
        settings.Activate();
    }

    void Change(Action action)
    {
        action();
        Apply(true);
        BuildPage();
        BuildDebug();
    }

    void Section(string key)
    {
        var header = Text(L(key),14,Soft,true);
        header.Margin = new(2,18,0,8);
        body.Children.Add(header);
        group = new();
        var card = Box(group,Paper,12,0);
        card.Padding = new(16,3,16,3);
        card.BorderBrush = Line;
        card.BorderThickness = new(1);
        body.Children.Add(card);
    }

    void Row(string key, FrameworkElement element)
    {
        var label = Text(L(key));
        AutomationProperties.SetAutomationId(element,key);
        if (element is TextBox or PasswordBox or ComboBox) ThemeField((Control)element);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new(0,0,12,0);
        var pair = Pair(label,element);
        pair.MinHeight = 41;
        element.VerticalAlignment = VerticalAlignment.Center;
        pair.Margin = new(0,3,0,3);
        if (strings.TryGetValue(key+".help",out var tip) && !tip.Contains("Mac") && !tip.Contains("macOS"))
            pair.ToolTip = tip;
        if (element is not TextBlock && string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(element)))
            System.Windows.Automation.AutomationProperties.SetName(element,L(key));
        if (group.Children.Count > 0) group.Children.Add(new Border { Height = 1, Background = Line });
        group.Children.Add(pair);
    }

    void Switch(string key, bool value, Action<bool> set, bool enabled = true)
    {
        var knob = new Border { Width = 16, Height = 16, CornerRadius = new(8),
            Background = Contrast ? value ? SystemColors.HighlightTextBrush : Back : Brushes.White,
            HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        var track = Box(knob,Contrast ? value ? SystemColors.HighlightBrush : Ink : value ? B("087ADD") : B("8994A3"),12,3);
        track.Width = 41;
        track.Height = 22;
        var b = new ToggleButton { Content=track, Template=Rounded, IsChecked=value, IsEnabled=enabled,
            Cursor=Cursors.Hand, Background=Brushes.Transparent, Padding=new(2,4,2,4),
            Opacity=enabled || Contrast ? 1 : .4 };
        b.Click += (_,_) => Change(() => set(b.IsChecked==true));
        System.Windows.Automation.AutomationProperties.SetItemStatus(b,L(value ? "login.enabled" : "login.disabled"));
        Row(key,b);
    }

    void Pick(string key, string[] labels, int index, Action<int> set)
    {
        var b = Button(labels[Math.Max(0,index)]+"   ⌄", () => {});
        b.MinWidth = 140;
        var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth = 160, MaxHeight = 370 };
        for (int i = 0; i < labels.Length; i++)
        {
            int choice = i;
            var item = new MenuItem { Header = labels[i], IsChecked = i == index };
            ThemeMenu(menu,item);
            item.Click += (_, _) => Change(() => set(choice));
            menu.Items.Add(item);
        }
        b.Click += (_, _) => menu.IsOpen = true;
        Row(key,b);
    }

    void Options(string key, int[] values, int current, Action<int> set, string format = "")
        => Pick(key,values.Select(i => format == "" ? i.ToString() : L(format,i)).ToArray(),
            Array.IndexOf(values,current),i => set(values[i]));

    void UpdateStatus()
    {
        if (statusText != null) statusText.Text = State;
        if (costText != null) costText.Text = L(costStatus);
        if (updateText != null) updateText.Text = updateStatus;
        if (overlayText != null)
        {
            overlayText.Text = L(OverlayStatus);
            overlayText.ToolTip = L(overlayError ? "overlay.pressFailed" : "overlay.controlMissing");
        }
    }

    ScrollViewer? scroll;
    int previousPage = -1;
    void BuildPage()
    {
        if (settings == null) return;
        var focusId = settings.IsKeyboardFocusWithin && Keyboard.FocusedElement is Control control ?
            AutomationProperties.GetAutomationId(control) : "";
        double offset = previousPage == page ? scroll?.VerticalOffset ?? 0 : 0;
        previousPage = page;
        settings.Background = Back;
        settings.Title = L("settings.windowTitle");
        var root = new DockPanel { Background = Back };
        settings.Content = root;
        var sidebar = new DockPanel { Width = 196, Background = Paper, LastChildFill = true };
        root.Children.Add(sidebar);
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(18,22,0,24) };
        brand.Children.Add(new Image { Source = Icon, Width = 34, Height = 34 });
        brand.Children.Add(Text("  CodexRing",18,Ink,true));
        DockPanel.SetDock(brand,Dock.Top);
        sidebar.Children.Add(brand);
        var done = Button(L("common.done"),() => settings?.Close(),true);
        done.Margin = new(16);
        DockPanel.SetDock(done,Dock.Bottom);
        sidebar.Children.Add(done);
        nav = new() { Margin = new(10,0,10,0) };
        sidebar.Children.Add(nav);
        for (int i = 0; i < pages.Length; i++)
        {
            var idx = i;
            var link = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Text(glyphs[i],15,Brushes.White);
            icon.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");
            link.Children.Add(Box(icon,B(colors[i]),6,6));
            link.Children.Add(Text("   " + L("settings.page."+pages[i]),15,page == i ? Accent : Ink,page == i));
            var b = Button(link, () => { page = idx; taps = 0; BuildPage(); });
            AutomationProperties.SetName(b,L("settings.page."+pages[i]));
            AutomationProperties.SetAutomationId(b,"nav."+pages[i]);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Background = page == i ? Tint : Brushes.Transparent;
            b.Margin = new(0,2,0,2);
            nav.Children.Add(b);
        }
        body = new() { Margin = new(26,20,26,22) };
        scroll = new() { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(scroll);
        scroll.ScrollToVerticalOffset(offset);
        body.Children.Add(Text(L("settings.page."+pages[page]),25,Ink,true));
        planText = statusText = costText = overlayText = updateText = null;
        switch (page)
        {
            case 0:
                var summary = new StackPanel();
                var heading = Pair(Text(L("panel.subscription"),15,Ink,true), Text(Plan,14,Accent,true));
                summary.Children.Add(heading);
                foreach (var q in Live)
                {
                    summary.Children.Add(Pair(Text(Period(q)+"  ·  "+Metric+" "+Percent(q),14,Ink,true),
                        Text(q.Reset is {} d ? L("reset.at",Beijing(d)) : L("reset.timeMissing"),13,Soft),10));
                    summary.Children.Add(Meter(Value(q),q.Used!.Value));
                }
                if (Live.Length == 0) summary.Children.Add(Text(State,14,Soft));
                var overview = Box(summary,Paper,12,16);
                overview.Margin = new(0,16,0,0);
                body.Children.Add(overview);
                Section("settings.startup.section");
                string startup = smoke ? "login.disabled" : StartupState();
                p.Login = startup is "loginRegistered" or "loginBlocked";
                Switch("settings.startup.launchAtLogin",p.Login,Login);
                SystemRows(startup,"startupApps","startupapps");
                Pick("settings.language.picker",[L("settings.language.system"),"English","简体中文","繁體中文","日本語","한국어"],
                    Array.IndexOf(codes,p.Language),i => { p.Language = codes[i]; Translate(); });
                Section("settings.refresh.section");
                Options("settings.refresh.interval",[1,2,5],p.Minutes,n => { p.Minutes = n; next = Now.AddMinutes(n); },"unit.minutes");
                Row("settings.quota.status",statusText = Text(State,14,Accent));
                Pool();
                Row("panel.refresh",Button(L("menu.refreshNow"),ManualRefresh));
                break;
            case 1:
                Section("settings.page.appearance");
                Switch("settings.ring.show",p.Ring,v => p.Ring = v);
                Switch("tray",p.Tray,v => p.Tray = v);
                Switch("number",p.Number,v => p.Number = v,p.Tray);
                Pick("settings.metric.picker",[L("settings.metric.remaining"),L("settings.metric.used")],p.Used ? 1 : 0,i => p.Used = i == 1);
                Pick("settings.theme.picker",[L("theme.system"),L("theme.light"),L("theme.dark")],p.Theme,i => p.Theme = i);
                Row("position",Button(L("position"),() => Change(() => {
                    p.X = p.Y = p.FreeU = p.FreeV = null; p.DisplayId = ""; fullscreenPoint = null; p.FollowX = 1; p.FollowY = 0;
                })));
                break;
            case 2:
                Section("settings.ring.section");
                Switch("period.week.quota",!HasHours || p.Week,v => p.Week = v,HasHours && p.Hours);
                Switch("period.fiveHours.quota",HasHours && p.Hours,v => p.Hours = v,HasHours && p.Week);
                if (Selected.Length > 1)
                    Pick("settings.ring.center",[L("period.week.short"),L("period.fiveHours.short"),L("settings.ring.center.lower")],p.Center,i => p.Center = i);
                else
                    Row("settings.ring.center", Text(L("settings.ring.center.automatic",Period(Selected[0])),14,Soft));
                int[] sizes = [26,32,56,64,76];
                Pick("settings.ring.size",new[] { "avatar","tiny","small","compact","large" }
                    .Select(k => L("settings.ring.size."+k)).ToArray(), Array.IndexOf(sizes,p.Size), i => p.Size = sizes[i]);
                Switch("menu.pin",p.Locked || p.Overlay,v => p.Locked = v,!p.Overlay);
                Switch("settings.ring.autoHide",p.AutoHide,v => p.AutoHide = v,!p.Follow && !p.Overlay);
                Switch("settings.ring.animations",p.Motion,v => p.Motion = v);
                Section("Codex");
                Switch("settings.ring.follow",p.Follow,v => p.Follow = v,!p.Overlay);
                Switch("settings.ring.hideWithoutCodex",p.HideMissing,v => p.HideMissing = v,p.Follow && !p.Overlay);
                Switch("settings.ring.overlay",p.Overlay,v => p.Overlay = v);
                if (p.Overlay)
                {
                    overlayText = Text("",14,Soft);
                    overlayText.ToolTip = L("overlay.controlMissing");
                    Row("settings.ring.overlay.status",overlayText);
                    var retry = Button(L("retryOverlay"),RetryOverlay);
                    retry.HorizontalAlignment = HorizontalAlignment.Left;
                    retry.Margin = new(16,0,0,10);
                    group.Children.Add(retry);
                }
                break;
            case 3:
                Section("settings.panel.section");
                Pool();
                Switch("settings.panel.pace",p.Pace,v => p.Pace = v);
                Pick("settings.panel.workDays",[L("schedule.automatic"),..Enumerable.Range(4,4).Select(v => L("schedule.days",v))],
                    p.Days == 0 ? 0 : p.Days-3, i => p.Days = i == 0 ? 0 : i+3);
                Pick("settings.panel.ticks",[L("tick.hidden"),L("tick.subtle"),L("tick.highContrast")],p.Ticks,i => p.Ticks = i);
                Pick("settings.panel.resetStyle",[L("resetStyle.countdown"),L("resetStyle.dateTime")],p.Absolute ? 1 : 0,i => p.Absolute = i == 1);
                break;
            case 4: ApiPage(); break;
            case 5:
                Section("settings.alerts.section");
                Switch("settings.alerts.toggle",p.Alerts,v => p.Alerts = v);
                if (p.Alerts)
                {
                    var state = NotificationState();
                    SystemRows(state,"settings.alerts.notificationSettings","notifications");
                    var test = Button(L("testNotice"),() => {
                        if (!Balloon("CodexRing",L("noticeBody"))) MessageBox.Show(L("noticeFailed"));
                    });
                    test.IsEnabled = !smoke && state != "notificationsDisabled";
                    test.HorizontalAlignment = HorizontalAlignment.Left;
                    test.Margin = new(16,0,0,10);
                    group.Children.Add(test);
                }
                Switch("settings.alerts.low",p.Low,v => p.Low = v,p.Alerts);
                if (p.Alerts && p.Low) Row("settings.alerts.low.threshold",Text("10%   /   5%   /   1%",14,Soft));
                Switch("settings.alerts.prediction",p.Prediction,v => p.Prediction = v,p.Alerts);
                if (p.Alerts && p.Prediction) Options("settings.alerts.prediction.lead",[15,30,60,120],p.Lead,n => p.Lead = n,"unit.minutes");
                Switch("settings.alerts.restored",p.Restored,v => p.Restored = v,p.Alerts);
                Switch("alert.card.title",p.Expiry,v => p.Expiry = v,p.Alerts);
                if (p.Alerts && p.Expiry) Options("settings.alerts.prediction.lead",Enumerable.Range(1,30).ToArray(),p.CardLead,n => p.CardLead = n,"duration.days");
                Switch("settings.alerts.confetti",p.Confetti,v => { p.Confetti = v; if (!v) DismissCelebration(); });
                var preview = Button(L("settings.alerts.confetti.preview"),Celebrate);
                preview.IsEnabled = SystemParameters.ClientAreaAnimation && !debug;
                if (!preview.IsEnabled)
                {
                    preview.ToolTip = L(debug ? "status.debug" : "motionOff");
                    ToolTipService.SetShowOnDisabled(preview,true);
                }
                Row("settings.alerts.confetti.preview",preview);
                break;
            case 6:
                Section("about.windowTitle");
                var logo = Button(new Image { Source = Icon, Width = 56, Height = 56 }, () => {
                    if (++taps >= 5) { taps=0; ShowDebug(); }
                });
                logo.Background = Brushes.Transparent;
                logo.ToolTip = L("about.icon.a11y");
                System.Windows.Automation.AutomationProperties.SetName(logo,L("about.icon.a11y"));
                Row("CodexRing  ·  " + L("about.version",Version) + "  Windows",logo);
                Row("about.projectHome",Button("freezezhang/codex-ring  ↗",() => Browse("")));
                Section("updates.section");
                Switch("updates.automaticCheck",p.Updates,v => p.Updates = v);
                if (Updates.PublicKey != null)
                    Switch("updates.automaticInstall",p.Install,v => p.Install = v,p.Updates);
                updateText = Text(updateStatus);
                group.Children.Add(Pair(updateText,Button(L("updates.check"),() => _ = CheckUpdates(true)),8));
                break;
        }
        UpdateStatus();
        if (focusId.Length>0)
        {
            var replacement = Descendants<Control>(root).FirstOrDefault(c =>
                c.IsEnabled && AutomationProperties.GetAutomationId(c)==focusId);
            if (replacement!=null) replacement.Focus();
        }
    }

    void Pool()
    {
        var chosen = Snapshot.Normalize(p.Pool);
        if (data.Pools.Count <= 1 && chosen == "") return;
        string[] pools = ["",..data.Pools.Keys.Append(chosen).Where(k => k != "").Distinct().Order()];
        var labels = pools.Skip(1).Select(id => data.Labels.TryGetValue(id,out var text) ? text : id);
        Pick("settings.quota.pool",[L("settings.quota.pool.automatic"),..labels],Array.IndexOf(pools,chosen),
            i => { p.Pool = pools[i]; reminders.Reset(); });
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    void Login(bool on)
    {
        if (!WriteStartup(on,Environment.ProcessPath,command => {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (command != null) key.SetValue("CodexRing",command);
            else key.DeleteValue("CodexRing",false);
        },() => {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("CodexRing",null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        })) MessageBox.Show(L("loginFailed"));
    }

    static void Browse(string suffix) => Process.Start(new ProcessStartInfo("https://github.com/freezezhang/codex-ring"+suffix) { UseShellExecute = true });
}
