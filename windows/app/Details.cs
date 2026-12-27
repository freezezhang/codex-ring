using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CodexRing;

sealed partial class RingWindow
{
    Window? panel;
    StackPanel? details;
    Decorator? accountHeader;
    bool compact;
    System.Drawing.Point? trayPoint;
    DateTimeOffset dismissed;
    Window? anchor, dismissedAnchor;
    readonly List<Action> clockUpdates = new();
    bool lastCostCurrent;
    Button? refreshButton;

    static string Beijing(DateTimeOffset date) => date.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy.MM.dd HH:mm");
    string Duration(TimeSpan t, bool card = false)
    {
        long seconds = Math.Max(0,(long)Math.Ceiling(t.TotalSeconds));
        var parts = new List<string>();
        if (!card && seconds >= 86400) parts.Add(L("duration.days",seconds/86400));
        if (card || seconds >= 3600) parts.Add(L("duration.hours",card ? seconds/3600 : seconds/3600%24));
        if (card || seconds >= 60) parts.Add(L("duration.minutes",seconds/60%60));
        parts.Add(L("duration.seconds",seconds%60));
        return string.Join(L("duration.separator"),parts);
    }
    string Forecast(TimeSpan delta)
    {
        int minutes = Math.Max(0,(int)delta.TotalMinutes);
        return L("pace.forecast",minutes switch {
            >= 1440 => L("pace.duration.daysHours",minutes/1440,minutes%1440/60),
            >= 60 => L("pace.duration.hoursMinutes",minutes/60,minutes%60),
            > 0 => L("unit.minutes",minutes), _ => L("pace.duration.underMinute")
        });
    }
    string ResetText(Quota q, bool trayPanel = false)
    {
        if (q.Reset is not { } end) return L("reset.timeMissing");
        var left = end - Now;
        if (left <= TimeSpan.Zero) return L("reset.waiting");
        return trayPanel && left >= TimeSpan.FromDays(1) ? L("reset.at",Beijing(end)) :
            L("reset.countdown",Duration(left,trayPanel));
    }

    Grid Pair(UIElement left, UIElement right, int top = 0)
    {
        var grid = new Grid { Margin = new(0,top,0,0) };
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(right,1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    void TogglePanel(Window? source)
    {
        if (panel != null)
        {
            bool same = anchor == source;
            panel.Close();
            if (same) return;
        }
        if ((Now-dismissed).TotalMilliseconds < 180 && dismissedAnchor == source) return;
        anchor = source;
        compact = source == this;
        trayPoint = compact ? null : System.Windows.Forms.Cursor.Position;
        ScheduleTuck();
        double width = compact ? 260 : 320;
        panel = new Window {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            FontFamily = new("Segoe UI, Microsoft YaHei UI"),
            Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            Title = L("panel.windowTitle"), Topmost = true, ShowInTaskbar = false, Icon = Icon
        };
        var work = WorkArea(source ?? this, source == null);
        panel.MaxHeight = work.Height - 12;
        // Keep a gap below the fixed header even when the first row scrolls out of view.
        double headerGap = compact ? 0 : 8;
        details = new() { Margin = compact ? new(0) : new(12,12-headerGap,12,12) };
        var root = new DockPanel();
        if (!compact)
        {
            accountHeader = new Decorator();
            DockPanel.SetDock(accountHeader,Dock.Top);
            root.Children.Add(accountHeader);
            var footer = PanelFooter();
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
        }
        var content = new ScrollViewer { Content = details, Focusable = true, MaxHeight=440-headerGap, Margin=new(0,headerGap,0,0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (!Contrast) { content.Background=Brushes.Transparent; content.Template=PanelScroll; content.Foreground=PanelSecondary; }
        System.Windows.Automation.AutomationProperties.SetName(content,L("panel.subscription"));
        root.Children.Add(content);
        var frame = Box(root,PanelSurface,compact ? 12 : 16,0);
        frame.Width = width;
        frame.BorderThickness = new(compact ? 0 : .5);
        frame.BorderBrush = Contrast ? Ink : dark ? Line : B("D5D5D6");
        panel.Content = frame;
        UpdatePanel();
        panel.KeyDown += (_, e) => { if (e.Key == Key.Escape) panel?.Close(); };
        panel.Deactivated += (sender, _) => {
            dismissedAnchor = source;
            dismissed = Now;
            Dispatcher.BeginInvoke(() => {
                if (panel == sender && panel is { IsVisible: true, IsActive: false }) panel.Close();
            });
        };
        panel.Closed += (_, _) => { panel = null; details = null; accountHeader = null; anchor = null; refreshButton = null; clockUpdates.Clear(); ScheduleTuck(); };
        panel.Loaded += (_, _) => { FitPanel(); if (compact) content.Focus(); };
        panel.SizeChanged += (_, _) => FitPanel();
        if (!smoke && p.Motion && SystemParameters.ClientAreaAnimation)
            panel.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(135)));
        panel.Left = work.Left;
        panel.Top = work.Top;
        panel.Show();
        panel?.Activate();
        if (!compact)
        {
            _ = RefreshIdentity();
            if (p.Costs && CostsNeeded) _ = FetchCosts();
        }
    }

    void FitPanel()
    {
        if (panel == null || !panel.IsLoaded) return;
        var area = WorkArea(anchor ?? panel);
        var dpi = VisualTreeHelper.GetDpi(panel);
        Rect? ring = anchor is {} w ? new Rect(w.Left,w.Top,w.ActualWidth,w.ActualHeight) : null;
        Point? pointer = trayPoint is {} t ? new Point(t.X/dpi.DpiScaleX,t.Y/dpi.DpiScaleY) : null;
        var point = PanelOrigin(area,ring,pointer,panel.Width,panel.ActualHeight);
        panel.Left = point.X;
        panel.Top = point.Y;
    }

    static Point PanelOrigin(Rect area,Rect? ring,Point? pointer,double width,double height)
    {
        double x = (pointer?.X ?? area.Right)-width/2;
        double y = pointer is {} pt && pt.Y < area.Top+area.Height/2 ? area.Top+8 : area.Bottom-height-8;
        if (ring is {} w)
        {
            x = w.Right+8;
            y = w.Top+(w.Height-height)/2;
            if (x+width > area.Right-8) x = w.Left-width-8;
            if (x < area.Left+8)
            {
                x = w.Left+(w.Width-width)/2;
                y = w.Top-height-8;
                if (y < area.Top+8) y = w.Bottom+8;
            }
        }
        return new(Math.Clamp(x,area.Left+8,Math.Max(area.Left+8,area.Right-width-8)),
            Math.Clamp(y,area.Top+8,Math.Max(area.Top+8,area.Bottom-height-8)));
    }

    void PanelTick()
    {
        if (panel == null) return;
        if (lastCostCurrent != CostCurrent) { UpdatePanel(); return; }
        if (refreshButton != null) refreshButton.IsEnabled = !busy && !network.Offline && !debug;
        foreach (var update in clockUpdates) update();
        FitPanel();
    }

    Grid Meter(double percentage, double used, int divisions = 0, Func<Pace?>? pace = null,bool popover=false)
    {
        double height = popover ? 7 : 8;
        var g = new Grid { Height = height, Margin = popover ? new(0,compact ? 8 : 10,0,0) : new(0,9,0,4),
            Background = popover && !Contrast ? B(dark ? "17FFFFFF" : "17000000") : Line, ClipToBounds = true };
        if (popover) g.SizeChanged += (_,_) =>
            g.Clip=new RectangleGeometry(new Rect(g.RenderSize),height/2,height/2);
        g.ColumnDefinitions.Add(new() { Width = new(percentage,GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = new(100-percentage,GridUnitType.Star) });
        g.Children.Add(new Border { Background = popover ? PanelHue(used) : Hue(used), CornerRadius = new(height/2) });
        var marks = new Canvas();
        Grid.SetColumnSpan(marks,2);
        g.Children.Add(marks);
        var marker = new Border { Width = 5, Height = height, Visibility = Visibility.Collapsed,
            BorderBrush = Contrast ? Back : B("CC000000"), BorderThickness = new(1.5,0,1.5,0) };
        void MoveMarker()
        {
            if (pace?.Invoke() is not {} current || Math.Abs(current.Elapsed*100-used) <= 2)
            {
                marker.Visibility = Visibility.Collapsed;
                return;
            }
            marker.Visibility = Visibility.Visible;
            marker.ToolTip = g.ToolTip;
            marker.Background = Contrast ? Ink : current.Elapsed*100 < used ? B("FF453A") : B("30D158");
            double x=(p.Used ? current.Elapsed : 1-current.Elapsed)*marks.ActualWidth;
            Canvas.SetLeft(marker,Math.Clamp(x-marker.Width/2,0,Math.Max(0,marks.ActualWidth-marker.Width)));
        }
        if (pace != null) clockUpdates.Add(MoveMarker);
        marks.SizeChanged += (_, _) => {
            marks.Children.Clear();
            void Mark(double part, Brush color, double width)
            {
                var rect = new Rectangle { Width = width, Height = height, Fill = color };
                Canvas.SetLeft(rect,part*marks.ActualWidth-width/2);
                marks.Children.Add(rect);
            }
            if (p.Ticks != 0)
                for (int i = 1; i < divisions; i++)
                    Mark((double)i/divisions,Contrast ? Ink : B((p.Ticks == 1 ? "66" : "E6")+(dark ? "FFFFFF" : "000000")),p.Ticks);
            if (pace != null) { marks.Children.Add(marker); MoveMarker(); }
        };
        return g;
    }

    StackPanel PanelNotice(string message,DateTimeOffset time,bool loading,bool offline=false)
    {
        var notice=new StackPanel();
        var symbol=PanelText(loading ? "…" : offline ? "\uEBE0" : "\uE946",14,PanelSecondary);
        if (!loading) symbol.FontFamily=new("Segoe Fluent Icons, Segoe MDL2 Assets");
        symbol.Margin=new(0,0,8,0);
        var title=PanelText(message,13,PanelInk);
        title.TextWrapping=TextWrapping.Wrap;
        var row=new DockPanel();
        row.Children.Add(symbol);
        row.Children.Add(title);
        notice.Children.Add(row);
        if (time!=default)
        {
            var previous=PanelText(L("panel.lastSuccessfulRefresh",Beijing(time)),11.5,PanelSecondary);
            previous.TextWrapping=TextWrapping.Wrap;
            previous.Margin=new(0,6,0,0);
            notice.Children.Add(previous);
        }
        return notice;
    }

    void UpdatePanel()
    {
        if (details == null) return;
        var scroll = LogicalTreeHelper.GetParent(details) as ScrollViewer;
        double position = scroll?.VerticalOffset ?? 0;
        clockUpdates.Clear();
        lastCostCurrent = CostCurrent;
        details.Children.Clear();
        void Card(StackPanel s)
        {
            var card = SectionCard(s);
            if (details.Children.Count > 0) card.Margin = new(0,12,0,0);
            details.Children.Add(card);
        }
        if (accountHeader != null) accountHeader.Child=AccountCard();
        var s = new StackPanel();
        if (!compact)
        {
            var heading = PanelText(L("panel.subscription"),15,PanelInk,true);
            heading.FontWeight=FontWeights.Bold;
            s.Children.Add(heading);
        }
        if (debug)
        {
            var badge=PanelText(L("status.debug"),12,Accent,true);
            badge.Margin=new(0,compact ? 0 : 8,0,0);
            s.Children.Add(badge);
        }
        if (Live.Length == 0)
        {
            bool loading=!network.Offline && (busy || status=="status.loading");
            var state=PanelNotice(loading ? L("status.loading") : State,last,loading,network.Offline);
            state.Margin=new(0,compact ? 0 : 14,0,0);
            s.Children.Add(state);
        }
        foreach (var q in Slots.Reverse().Where(_ => Live.Length > 0))
        {
            if (q.Used is not double used)
            {
                s.Children.Add(PanelRow(PanelText(Period(q),13,PanelInk,true),
                    RightValue(PanelText(SlotStatus(q),12,PanelSecondary)),8,s.Children.Count==0 ? 0 : 14));
                continue;
            }
            var reset = PanelText("",11.5,PanelSecondary);
            if (compact)
            {
                var title = new StackPanel { Orientation=Orientation.Horizontal };
                title.Children.Add(PanelText(Period(q),14,PanelInk,true));
                title.Children.Add(PanelText("  "+Metric,11.5,PanelSecondary));
                s.Children.Add(Pair(title,PanelText(Percent(q),24,PanelInk,true),s.Children.Count == 0 ? 0 : 12));
                reset.Margin=new(0,4,0,0);
                s.Children.Add(reset);
            }
            else
            {
                var title = PanelText(Period(q)+" "+Metric+" "+Percent(q),13,PanelInk,true);
                s.Children.Add(PanelRow(title,RightValue(reset),8,16));
            }
            Pace? CurrentPace() => p.Pace ? Pace.Calculate(q,Now,p.Days) : null;
            var meter = Meter(Value(q),used,q.Minutes == 300 ? 5 : p.Days,CurrentPace,true);
            s.Children.Add(meter);
            var info = PanelText("",11.5,PanelSecondary);
            info.Margin=new(0,compact ? 8 : 10,0,0);
            info.TextWrapping = TextWrapping.Wrap;
            info.ToolTip = L("pace.explanation",q.Minutes == 10080 && p.Days is >=4 and <=6 ?
                L("pace.basis.workDays",p.Days) : L("pace.basis.elapsed"));
            string quotaName=L("panel.bar.a11y",Period(q),Metric);
            AutomationProperties.SetName(meter,quotaName);
            s.Children.Add(info);
            void UpdateQuota()
            {
                reset.Text = ResetText(q,trayPanel: !compact);
                var pace = CurrentPace();
                info.Visibility = pace == null ? Visibility.Collapsed : Visibility.Visible;
                var hints=new List<string>();
                if (p.Ticks!=0 && (q.Minutes==300 || p.Days>0))
                    hints.Add(L(q.Minutes==300 ? "panel.ticks.fiveHours":"panel.ticks.week"));
                if (pace!=null && Math.Abs(used-100*pace.Elapsed)>2) hints.Add(L("panel.ticks.pace"));
                meter.ToolTip=hints.Count==0 ? quotaName : string.Join(L("punctuation.listSeparator"),hints)+L("punctuation.sentenceEnd");
                var value=Metric+" "+Percent(q);
                if (pace==null) { AutomationProperties.SetHelpText(meter,value); return; }
                double delta = used - 100*pace.Elapsed;
                var note = Math.Abs(delta) <= 2 ? L("pace.balanced") :
                    L(delta > 0 ? "pace.ahead" : "pace.behind",Math.Round(Math.Abs(delta),MidpointRounding.AwayFromZero));
                info.Text = note + " · " + (pace.Exhaustion is {} due ? Forecast(due-Now) : L("pace.lastsUntilReset"));
                AutomationProperties.SetHelpText(meter,L("panel.bar.value",value,info.Text));
                AutomationProperties.SetName(info,L("panel.pace.a11y",info.Text,info.ToolTip));
            }
            clockUpdates.Add(UpdateQuota);
        }
        if (data.Count > 0 && !Invalid && data.Select(p.Pool).Length != 0)
        {
            s.Children.Add(new Border { Background = PanelDivider, Height = .5, Margin = new(0,15,0,15) });
            var count = data.CountKnown ? L("cards.available",data.Count) : L("cards.countUnknown");
            s.Children.Add(Pair(PanelText(L("panel.resetCards"),12,compact ? PanelInk : PanelSecondary,true),PanelText(count,11.5,PanelSecondary)));
            foreach (var date in data.Cards)
            {
                var row = PanelText("",12,PanelSecondary);
                row.Margin = new(compact ? 4 : 16,compact ? 5 : 8,0,0);
                row.ToolTip = L("panel.card.help",Beijing(date));
                s.Children.Add(row);
                clockUpdates.Add(() => {
                    var left = date-Now;
                    row.Text = "◷   " + (left.TotalSeconds <= 0 ? L("cards.expired") :
                        left.TotalHours <= 24 ? Duration(left,true) : Beijing(date));
                    row.Foreground = left.TotalHours switch {
                        <=24 => PanelHue(95), <=72 => PanelHue(85), <=168 => PanelHue(72), _ => PanelSecondary };
                });
            }
            for (int i=0; i<data.MissingDates; i++) s.Children.Add(PanelText(L("cards.timeMissing"),12,PanelSecondary));
            if (data.Count > data.Cards.Length + data.MissingDates)
                s.Children.Add(PanelText(L("cards.partialTimeMissing"),12,PanelSecondary));
        }
        Card(s);
        if (!compact && p.Costs && hasKey) Card(CostCard());
        if (position>0) scroll?.ScrollToVerticalOffset(position);
        PanelTick();
    }
}
