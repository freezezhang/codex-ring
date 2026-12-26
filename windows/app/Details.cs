using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace CodexRing;

sealed partial class RingWindow
{
    Window? panel;
    StackPanel? details;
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
    string ResetText(Quota q) => q.Reset is not { } end ? L("reset.timeMissing") : end <= Now ?
        L("reset.waiting") : p.Absolute ? L("reset.at", Beijing(end)) : L("reset.countdown", Duration(end-Now));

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
        double width = compact ? 266 : 342;
        panel = new Window {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            Title = L("panel.windowTitle"), Topmost = true, ShowInTaskbar = false, Icon = Icon
        };
        var work = WorkArea(source ?? this, source == null);
        panel.MaxHeight = work.Height - 12;
        details = new();
        var root = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        void ActionIcon(string icon, string name, Action run)
        {
            var b = Button(icon, run);
            if (name == "common.refresh") refreshButton = b;
            b.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");
            b.FontSize = 16;
            b.ToolTip = L(name);
            b.Margin = new(5,0,0,0);
            System.Windows.Automation.AutomationProperties.SetName(b,L(name));
            actions.Children.Add(b);
        }
        ActionIcon("\uE72C","common.refresh",ManualRefresh);
        ActionIcon("\uE713","common.settings",Settings);
        ActionIcon("\uE7E8","menu.quit",Quit);
        var footer = Pair(Text("  CodexRing",14,Soft,true),actions,10);
        DockPanel.SetDock(footer,Dock.Bottom);
        if (!compact) root.Children.Add(footer);
        var content = new ScrollViewer { Content = details, Focusable = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        System.Windows.Automation.AutomationProperties.SetName(content,L("panel.subscription"));
        root.Children.Add(content);
        var frame = Box(root,Back,compact ? 12 : 16,compact ? 0 : 12);
        frame.Width = width;
        frame.BorderThickness = new(1);
        frame.BorderBrush = Line;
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
        panel.Closed += (_, _) => { panel = null; details = null; anchor = null; refreshButton = null; clockUpdates.Clear(); ScheduleTuck(); };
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

    Grid Meter(double percentage, double used, int divisions = 0, Func<Pace?>? pace = null)
    {
        var g = new Grid { Height = 8, Margin = new(0,9,0,4), Background = Line, ClipToBounds = true };
        g.ColumnDefinitions.Add(new() { Width = new(percentage,GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = new(100-percentage,GridUnitType.Star) });
        g.Children.Add(new Border { Background = Hue(used), CornerRadius = new(4) });
        var marks = new Canvas();
        Grid.SetColumnSpan(marks,2);
        g.Children.Add(marks);
        var marker = new Rectangle { Width = 3, Height = 8, Visibility = Visibility.Collapsed };
        void MoveMarker()
        {
            if (pace?.Invoke() is not {} current || Math.Abs(current.Elapsed*100-used) <= 2)
            {
                marker.Visibility = Visibility.Collapsed;
                return;
            }
            marker.Visibility = Visibility.Visible;
            marker.ToolTip = g.ToolTip;
            marker.Fill = current.Elapsed*100 < used ? B("E14152") : B("00AD75");
            Canvas.SetLeft(marker,(p.Used ? current.Elapsed : 1-current.Elapsed)*marks.ActualWidth-1.5);
        }
        if (pace != null) clockUpdates.Add(MoveMarker);
        marks.SizeChanged += (_, _) => {
            marks.Children.Clear();
            void Mark(double part, Brush color, double width)
            {
                var rect = new Rectangle { Width = width, Height = 8, Fill = color };
                Canvas.SetLeft(rect,part*marks.ActualWidth-width/2);
                marks.Children.Add(rect);
            }
            if (p.Ticks != 0)
                for (int i = 1; i < divisions; i++)
                    Mark((double)i/divisions,B((p.Ticks == 1 ? "66" : "E6")+(dark ? "FFFFFF" : "172636")),p.Ticks);
            if (pace != null) { marks.Children.Add(marker); MoveMarker(); }
        };
        return g;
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
            var card = Box(s);
            if (details.Children.Count > 0) card.Margin = new(0,9,0,0);
            details.Children.Add(card);
        }
        if (!compact)
        {
            var account = new StackPanel();
            var email = Text(debug ? L("debug.badge") : identity.Email == "" ? L("panel.account.missing") : identity.Email,14,Ink,true);
            email.ToolTip = email.Text;
            account.Children.Add(Pair(email, Text("  " + Plan,13,Accent,true)));
            account.Children.Add(Text(last == default ? L("common.neverRefreshed") :
                L("menu.refreshedAt",last.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss")),12,Soft));
            Card(account);
        }
        var s = new StackPanel();
        if (!compact) s.Children.Add(Text(L("panel.subscription"),16,Ink,true));
        if (debug) s.Children.Add(Text(L("status.debug"),14,Accent,true));
        if (Live.Length == 0) s.Children.Add(Text(State,14,Soft));
        foreach (var q in Slots.Reverse().Where(_ => Live.Length > 0))
        {
            if (q.Used is not double used)
            {
                s.Children.Add(Pair(Text(Period(q)),Text(SlotStatus(q),13,Soft),12));
                continue;
            }
            var reset = Text("",12,Soft);
            var title = Text(Period(q) + "  " + Metric,14,Ink,true);
            if (compact)
            {
                s.Children.Add(Pair(title,Text(Percent(q),23,Ink,true),s.Children.Count == 0 ? 0 : 12));
                s.Children.Add(reset);
            }
            else
            {
                title.Text += " " + Percent(q);
                title.FontSize = 13;
                s.Children.Add(Pair(title,reset,13));
            }
            Pace? CurrentPace() => p.Pace ? Pace.Calculate(q,Now,p.Days) : null;
            var meter = Meter(Value(q),used,q.Minutes == 300 ? 5 : p.Days,CurrentPace);
            s.Children.Add(meter);
            var info = Text("",12,Soft);
            info.TextWrapping = TextWrapping.Wrap;
            info.ToolTip = L("pace.explanation",q.Minutes == 10080 && p.Days is >=4 and <=6 ?
                L("pace.basis.workDays",p.Days) : L("pace.basis.elapsed"));
            meter.ToolTip = info.ToolTip;
            s.Children.Add(info);
            void UpdateQuota()
            {
                reset.Text = ResetText(q);
                var pace = CurrentPace();
                info.Visibility = pace == null ? Visibility.Collapsed : Visibility.Visible;
                if (pace == null) return;
                double delta = used - 100*pace.Elapsed;
                var note = Math.Abs(delta) <= 2 ? L("pace.balanced") :
                    L(delta > 0 ? "pace.ahead" : "pace.behind",Math.Round(Math.Abs(delta),MidpointRounding.AwayFromZero));
                info.Text = note + " · " + (pace.Exhaustion is {} due ? Forecast(due-Now) : L("pace.lastsUntilReset"));
            }
            clockUpdates.Add(UpdateQuota);
        }
        if (data.Count > 0 && !Invalid && data.Select(p.Pool).Length != 0)
        {
            s.Children.Add(new Border { Background = Line, Height = 1, Margin = new(0,13,0,10) });
            var count = data.CountKnown ? L("cards.available",data.Count) : L("cards.countUnknown");
            s.Children.Add(Pair(Text(L("panel.resetCards"),13,Ink,true),Text(count,12,Soft)));
            foreach (var date in data.Cards)
            {
                var row = Text("",13,Soft);
                row.Margin = new(4,5,0,0);
                row.ToolTip = L("panel.card.help",Beijing(date));
                s.Children.Add(row);
                clockUpdates.Add(() => {
                    var left = date-Now;
                    row.Text = "◷   " + (left.TotalSeconds <= 0 ? L("cards.expired") :
                        left.TotalHours <= 24 ? Duration(left,true) : Beijing(date));
                    row.Foreground = left.TotalHours switch {
                        <=24 => Hue(95), <=72 => Hue(85), <=168 => Hue(72), _ => Soft };
                });
            }
            for (int i=0; i<data.MissingDates; i++) s.Children.Add(Text(L("cards.timeMissing"),13,Soft));
            if (data.Count > data.Cards.Length + data.MissingDates)
                s.Children.Add(Text(L("cards.partialTimeMissing"),13,Soft));
        }
        Card(s);
        if (!compact && p.Costs && hasKey) Card(CostCard());
        if (position>0) scroll?.ScrollToVerticalOffset(position);
        PanelTick();
    }
}
