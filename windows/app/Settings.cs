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
    Button? overlayRetry, checkUpdateButton;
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
            settings = new Window { Width = 824, Height = Math.Min(756,SystemParameters.WorkArea.Height-32), MinWidth = 710, MinHeight = 480, Icon = taskbarIcon,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, UseLayoutRounding = true,
                FontFamily = new("Segoe UI, Microsoft YaHei UI"), FontSize = 14 };
            settings.SourceInitialized += (sender,_) => ThemeWindow((Window)sender!);
            settings.Activated += (_, _) => { if (page is 0 or 5) BuildPage(); };
            settings.Closed += (_, _) => { settings = null; overlayText = null; overlayRetry = null; taps = 0; page = 0; };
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
        header.Margin = new(10,18,0,9);
        body.Children.Add(header);
        StartCard();
    }

    void StartCard(int gap = 0)
    {
        group = new();
        var card = Box(group,Paper,12,0);
        card.Margin = new(0,gap,0,0);
        card.Padding = new(10,0,10,0);
        card.BorderBrush = Line;
        card.BorderThickness = new(Contrast ? 1 : 0);
        body.Children.Add(card);
    }

    void Row(string key, FrameworkElement element,bool indent=false)
    {
        var label = Text(L(key));
        AutomationProperties.SetAutomationId(element,key);
        if (element is TextBox or PasswordBox or ComboBox) ThemeField((Control)element);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new(0,0,12,0);
        var pair = Pair(label,element);
        pair.MinHeight = 33;
        element.VerticalAlignment = VerticalAlignment.Center;
        pair.Margin = new(indent ? 16 : 0,3,0,3);
        if (strings.TryGetValue(key+".help",out var tip) && !tip.Contains("Mac") && !tip.Contains("macOS"))
        {
            pair.ToolTip = L(key+".help");
            AutomationProperties.SetHelpText(element,L(key+".help"));
        }
        if (strings.ContainsKey(key+".hint")) AutomationProperties.SetHelpText(element,L(key+".hint"));
        if (element is not TextBlock && string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(element)))
            System.Windows.Automation.AutomationProperties.SetName(element,L(key));
        if (group.Children.Count > 0) group.Children.Add(new Border { Height = 1, Background = Line });
        group.Children.Add(pair);
    }

    ToggleButton SwitchControl(string key,bool value,bool enabled)
    {
        var knob = new Border { Width = 16, Height = 16, CornerRadius = new(8),
            Background = Contrast ? value ? SystemColors.HighlightTextBrush : Back : Brushes.White,
            HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        var track = Box(knob,Contrast ? value ? SystemColors.HighlightBrush : Ink : value ? B("087ADD") : B(dark ? "787878" : "8994A3"),12,3);
        track.Width = 41;
        track.Height = 22;
        var b = new ToggleButton { Content=track, Template=Rounded, IsChecked=value, IsEnabled=enabled,
            Cursor=Cursors.Hand, Background=Brushes.Transparent, Padding=new(2,4,2,4),
            Opacity=enabled || Contrast ? 1 : .4 };
        AutomationProperties.SetItemStatus(b,L(value ? "login.enabled" : "login.disabled"));
        AutomationProperties.SetName(b,L(key));
        return b;
    }

    ToggleButton Switch(string key,bool value,Action<bool> set,bool enabled=true,bool indent=false)
    {
        var b=SwitchControl(key,value,enabled);
        b.Click+=(_,_)=>Change(()=>set(b.IsChecked==true));
        Row(key,b,indent);
        return b;
    }

    Button Pick(string key, string[] labels, int index, Action<int> set,bool indent=false,bool draftOnly=false)
    {
        var label=labels[Math.Max(0,index)];
        var content=new StackPanel { Orientation=Orientation.Horizontal };
        content.Children.Add(Text(label));
        var arrows=new System.Windows.Shapes.Path { Data=Geometry.Parse("M1,4 L4,1 L7,4 M1,7 L4,10 L7,7"),
            Stroke=Ink,StrokeThickness=1.3,StrokeLineJoin=PenLineJoin.Round,Width=8,Height=11 };
        var indicator=Box(arrows,Line,10,5);
        indicator.Margin=new(10,0,0,0);
        content.Children.Add(indicator);
        var b = Button(content, () => {});
        b.Background=Brushes.Transparent;
        b.Padding=new(4,2,0,2);
        AutomationProperties.SetName(b,L(key)+" "+label);
        var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth = 160, MaxHeight = 370 };
        for (int i = 0; i < labels.Length; i++)
        {
            int choice = i;
            var item = new MenuItem { Header = labels[i], IsChecked = i == index };
            item.Click += (_, _) => {
                if (draftOnly) { set(choice); BuildPage(); }
                else Change(() => set(choice));
            };
            menu.Items.Add(item);
        }
        ThemeMenu(menu);
        b.Click += (_, _) => menu.IsOpen = true;
        Row(key,b,indent);
        return b;
    }

    void Options(string key, int[] values, int current, Action<int> set, string format = "")
        => Pick(key,values.Select(i => format == "" ? i.ToString() : L(format,i)).ToArray(),
            Array.IndexOf(values,current),i => set(values[i]));

    void UpdateStatus()
    {
        if (statusText != null) statusText.Text = State;
        if (costText != null) costText.Text = L(costStatus);
        if (planText!=null) planText.Text=DisplayedPlan+"  ";
        if (planRefresh!=null) planRefresh.IsEnabled=identityQuery==null && !network.Offline && !debug;
        if (budgetHint!=null) budgetHint.Text=BudgetPrompt;
        if (updateText != null && checkUpdateButton != null)
        {
            updateText.Text = updateStatus;
            updateText.ToolTip = updateStatus;
            updateText.Visibility = updateStatus.Length==0 ? Visibility.Collapsed : Visibility.Visible;
            checkUpdateButton.Content = UpdateActionLabel;
            checkUpdateButton.IsEnabled = !checking;
        }
        if (overlayText != null && overlayRetry != null)
        {
            var status = OverlayStatus;
            bool enabled = status == "login.enabled";
            overlayText.Text = L(status);
            overlayText.ToolTip = enabled ? null : L(overlayError ? "overlay.pressFailed" : "overlay.controlMissing");
            overlayRetry.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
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
        ThemeWindow(settings);
        settings.Title = L("settings.windowTitle");
        var root = new DockPanel { Background = Back };
        settings.Content = root;
        var sidebar = new DockPanel { Width=184, Background=Paper };
        root.Children.Add(sidebar);
        root.Children.Add(new Border { Width=1,Background=Line });
        nav = new() { Margin=new(10,12,10,0) };
        sidebar.Children.Add(nav);
        for (int i = 0; i < pages.Length; i++)
        {
            var idx = i;
            var link = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Text(glyphs[i],15,Brushes.White);
            icon.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");
            var tile=Box(icon,B(dark && i==0 ? "767676" : colors[i]),6,0);
            tile.Width=tile.Height=26;
            icon.HorizontalAlignment=HorizontalAlignment.Center;
            link.Children.Add(tile);
            link.Children.Add(Text("   " + L("settings.page."+pages[i]),14,Ink,page == i));
            var b = Button(link, () => { page = idx; taps = 0; BuildPage(); });
            AutomationProperties.SetName(b,L("settings.page."+pages[i]));
            AutomationProperties.SetAutomationId(b,"nav."+pages[i]);
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Background = page == i ? Tint : Brushes.Transparent;
            b.Padding=new(5,4,5,4);
            b.Margin = new(0,2,0,2);
            nav.Children.Add(b);
        }
        var pane=new DockPanel();
        root.Children.Add(pane);
        var title=Text(L("settings.page."+pages[page]),22,Ink,true);
        title.Margin=new(24,22,24,12);
        DockPanel.SetDock(title,Dock.Top);
        pane.Children.Add(title);
        var done=Button(L("common.done"),()=>settings?.Close());
        done.IsDefault=true;
        done.HorizontalAlignment=HorizontalAlignment.Right;
        done.Margin=new(24,14,24,14);
        var footer=new Border { BorderBrush=Line,BorderThickness=new(0,1,0,0),Child=done };
        DockPanel.SetDock(footer,Dock.Bottom);
        pane.Children.Add(footer);
        body = new() { Margin = new(20,0,20,18) };
        scroll = new() { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ThemeScroll(scroll);
        pane.Children.Add(scroll);
        scroll.ScrollToVerticalOffset(offset);
        planText = statusText = costText = overlayText = updateText = null;
        overlayRetry = checkUpdateButton = planRefresh = null;
        budgetHint=null;
        switch (page)
        {
            case 0:
                Section("settings.startup.section");
                string startup = smoke ? "login.disabled" : StartupState();
                p.Login = startup is "loginRegistered" or "loginBlocked";
                Switch("settings.startup.launchAtLogin",p.Login,Login);
                SystemRows(startup,"startupApps","startupapps");
                Section("settings.language.section");
                Pick("settings.language.picker",[L("settings.language.system"),"English","简体中文","繁體中文","日本語","한국어"],
                    Array.IndexOf(codes,p.Language),i => { p.Language = codes[i]; Translate(); });
                Section("settings.refresh.section");
                Options("settings.refresh.interval",[1,2,5],p.Minutes,n => { p.Minutes = n; next = Now.AddMinutes(n); },"unit.minutes");
                QuotaStatusCard();
                break;
            case 1:
                Section("appearanceSection");
                Switch("settings.ring.show",p.Ring,v => p.Ring = v);
                Switch("tray",p.Tray,v => p.Tray = v);
                Switch("number",p.Number,v => p.Number = v);
                Segments("settings.metric.picker",[L("settings.metric.remaining"),L("settings.metric.used")],p.Used ? 1 : 0,i => p.Used = i == 1);
                Pick("settings.theme.picker",[L("theme.system"),L("theme.light"),L("theme.dark")],p.Theme,i => p.Theme = i);
                break;
            case 2:
                Section("settings.ring.section");
                Switch("period.week.quota",!HasHours || ShowWeek,v => ShowWeek = v,HasHours && ShowHours);
                Switch("period.fiveHours.quota",HasHours && ShowHours,v => ShowHours = v,HasHours && ShowWeek);
                if (Selected.Length > 1)
                    Segments("settings.ring.center",[L("period.week.short"),L("period.fiveHours.short"),L("settings.ring.center.lower")],p.Center,i => p.Center = i);
                else
                    Row("settings.ring.center", Text(L("settings.ring.center.automatic",L(Selected[0].Minutes==300 ? "period.fiveHours.quota":"period.week.quota")),14,Soft));
                int[] sizes = [26,32,56,64,76];
                Pick("settings.ring.size",new[] { "avatar","tiny","small","compact","large" }
                    .Select(k => L("settings.ring.size."+k)).ToArray(), Array.IndexOf(sizes,p.Size), i => p.Size = sizes[i]);
                Switch("settings.ring.autoHide",p.AutoHide,v => p.AutoHide = v);
                Switch("settings.ring.animations",p.Motion,v => p.Motion = v);
                Switch("settings.ring.follow",p.Follow,v => p.Follow = v,!p.Overlay);
                Switch("settings.ring.hideWithoutCodex",p.HideMissing,v => p.HideMissing = v,p.Follow || p.Overlay,indent:true);
                Switch("settings.ring.overlay",p.Overlay,v => p.Overlay = v);
                if (p.Overlay)
                {
                    overlayText = Text("",14,Soft);
                    Row("settings.ring.overlay.status",overlayText,indent:true);
                    overlayRetry = Button(L("retryOverlay"),RetryOverlay);
                    overlayRetry.HorizontalAlignment = HorizontalAlignment.Left;
                    overlayRetry.Margin = new(16,0,0,10);
                    group.Children.Add(overlayRetry);
                }
                break;
            case 3:
                Section("settings.panel.section");
                Switch("settings.panel.pace",p.Pace,v => p.Pace = v);
                Pick("settings.panel.workDays",[L("schedule.automatic"),..Enumerable.Range(4,4).Select(v => L("schedule.days",v))],
                    p.Days == 0 ? 0 : p.Days-3, i => p.Days = i == 0 ? 0 : i+3);
                Pick("settings.panel.ticks",[L("tick.hidden"),L("tick.subtle"),L("tick.highContrast")],p.Ticks,i => p.Ticks = i);
                QuotaStatusCard();
                break;
            case 4: ApiPage(); break;
            case 5:
                AlertSettings();
                break;
            case 6:
                AboutPage();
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

    void QuotaStatusCard()
    {
        bool showStatus=Invalid || Live.Length==0;
        if (!showStatus && data.Pools.Count<=1 && Snapshot.Normalize(p.Pool)=="") return;
        StartCard(12);
        if (showStatus) Row("settings.quota.status",statusText=Text(State,14,Soft));
        Pool();
    }

    void Segments(string key,string[] labels,int selected,Action<int> set)
    {
        var choices=new UniformGrid { Rows=1 };
        for (int i=0;i<labels.Length;i++)
        {
            int choice=i;
            bool active=i==selected;
            var option=new RadioButton {
                Content=labels[i],Template=Rounded,GroupName=key,IsChecked=active,Cursor=Cursors.Hand,
                MinWidth=60,Padding=new(8,3,8,3),HorizontalContentAlignment=HorizontalAlignment.Center,
                Background=active ? Contrast ? SystemColors.HighlightBrush : dark ? B("606060") : Paper : Brushes.Transparent,
                Foreground=active && Contrast ? SystemColors.HighlightTextBrush : Ink,
                FontWeight=active ? FontWeights.SemiBold : FontWeights.Normal };
            AutomationProperties.SetAutomationId(option,key+"."+i);
            AutomationProperties.SetName(option,labels[i]);
            option.Checked+=(_,_)=>{ if (choice!=selected) Change(()=>set(choice)); };
            choices.Children.Add(option);
        }
        var control=Box(choices,Line,7,1);
        Row(key,control);
    }

    void AlertSettings()
    {
        Section("settings.alerts.section");
        Switch("settings.alerts.toggle",p.Alerts,v=>p.Alerts=v);
        SystemRows(NotificationState(),"settings.alerts.notificationSettings","notifications");
        if (p.Alerts)
        {
            Switch("settings.alerts.low",p.Low,v=>p.Low=v);
            if (p.Low) Row("settings.alerts.low.threshold",Text("10% / 5% / 1%",14,Soft),true);
            Switch("settings.alerts.prediction",p.Prediction,v=>p.Prediction=v);
            if (p.Prediction)
            {
                int[] times=[15,30,60,120];
                Pick("settings.alerts.prediction.lead",times.Select(t=>t<60 ? L("unit.minutes",t) : L("unit.hours",t/60)).ToArray(),
                    Array.IndexOf(times,p.Lead),i=>p.Lead=times[i],true);
            }
            Switch("settings.alerts.restored",p.Restored,v=>p.Restored=v);
            Switch("alert.card.title",p.Expiry,v=>p.Expiry=v);
            if (p.Expiry)
            {
                var controls=new StackPanel { Orientation=Orientation.Horizontal };
                void Step(int delta,string text)
                {
                    var b=Button(text,()=>Change(()=>p.CardLead=Math.Clamp(p.CardLead+delta,1,30)));
                    b.IsEnabled=p.CardLead+delta is >=1 and <=30;
                    b.Opacity=b.IsEnabled || Contrast ? 1 : .4;
                    b.Margin=new(3,0,0,0);
                    b.Padding=new(8,2,8,2);
                    AutomationProperties.SetAutomationId(b,delta>0 ? "card.plus":"card.minus");
                    AutomationProperties.SetName(b,L("settings.alerts.card.days",Math.Clamp(p.CardLead+delta,1,30)));
                    controls.Children.Add(b);
                }
                Step(-1,"−");
                Step(1,"+");
                Row(L("settings.alerts.card.days",p.CardLead),controls,true);
            }
        }
        Switch("settings.alerts.confetti",p.Confetti,v=>{p.Confetti=v; if (!v) DismissCelebration();});
        if (!p.Confetti) return;
        var preview=Button(L("settings.alerts.confetti.preview"),Celebrate);
        preview.IsEnabled=SystemParameters.ClientAreaAnimation && !debug;
        if (!preview.IsEnabled)
        {
            preview.ToolTip=L(debug ? "status.debug" : "motionOff");
            ToolTipService.SetShowOnDisabled(preview,true);
        }
        preview.HorizontalAlignment=HorizontalAlignment.Left;
        preview.Margin=new(16,0,0,10);
        group.Children.Add(preview);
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
