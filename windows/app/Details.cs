using System;
using System.Linq;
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
    DateTimeOffset dismissed;
    static string Beijing(DateTimeOffset date) => date.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy.MM.dd HH:mm");
    string Duration(TimeSpan t)
        => (t.Days > 0 ? L("duration.days", t.Days) + " " : "") + t.ToString(@"hh\:mm\:ss");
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
        if (panel != null) { panel.Close(); return; }
        if ((Now - dismissed).TotalMilliseconds < 180) return;
        compact = source == this;
        panel = new Window {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Width = 378, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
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
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var frame = Box(root,Back,18,12);
        frame.Width = 378;
        frame.BorderThickness = new(1);
        frame.BorderBrush = Line;
        panel.Content = frame;
        UpdatePanel();
        panel.KeyDown += (_, e) => { if (e.Key == Key.Escape) panel?.Close(); };
        panel.Deactivated += (sender, _) => {
            dismissed = Now;
            Dispatcher.BeginInvoke(() => {
                if (panel == sender && panel is { IsVisible: true, IsActive: false }) panel.Close();
            });
        };
        panel.Closed += (_, _) => { panel = null; details = null; };
        panel.Loaded += (_, _) => {
            if (panel == null) return;
            var height = panel.ActualHeight;
            double left = source == null ? work.Right-390 : source.Left - 388;
            if (left < work.Left && source != null) left = source.Left + source.ActualWidth + 10;
            panel.Left = Math.Clamp(left,work.Left,Math.Max(work.Left,work.Right-378));
            panel.Top = Math.Clamp(source?.Top ?? work.Bottom-height-10,work.Top,Math.Max(work.Top,work.Bottom-height-6));
        };
        if (!smoke && p.Motion && SystemParameters.ClientAreaAnimation)
            panel.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(135)));
        panel.Left = work.Left;
        panel.Top = work.Top;
        panel.Show();
        panel?.Activate();
        if (!compact && !smoke && p.Costs && CostsNeeded) _ = FetchCosts();
    }

    Grid Meter(double percentage, double used, int divisions = 0, double? elapsed = null)
    {
        var g = new Grid { Height = 8, Margin = new(0,9,0,4), Background = Line, ClipToBounds = true };
        g.ColumnDefinitions.Add(new() { Width = new(percentage,GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = new(100-percentage,GridUnitType.Star) });
        g.Children.Add(new Border { Background = Hue(used), CornerRadius = new(4) });
        var marks = new Canvas();
        Grid.SetColumnSpan(marks,2);
        g.Children.Add(marks);
        marks.SizeChanged += (_, _) => {
            marks.Children.Clear();
            void Mark(double part, Brush color, double width)
            {
                var rect = new Rectangle { Width = width, Height = 8, Fill = color };
                Canvas.SetLeft(rect,part*marks.ActualWidth-width/2);
                marks.Children.Add(rect);
            }
            if (p.Ticks != 0)
                for (int i = 1; i < divisions; i++) Mark((double)i/divisions, Brushes.White,p.Ticks);
            if (elapsed != null && Math.Abs(used - elapsed.Value * 100) > 2)
                Mark(p.Used ? elapsed.Value : 1-elapsed.Value, used > elapsed*100 ? B("E14152") : B("00AD75"), 3);
        };
        return g;
    }

    void UpdatePanel()
    {
        if (details == null) return;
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
            var email = Text(debug ? L("debug.badge") : data.Email == "" ? L("panel.account.missing") : data.Email,14,Ink,true);
            email.ToolTip = email.Text;
            account.Children.Add(Pair(email, Text("  " + Plan,13,Accent,true)));
            account.Children.Add(Text(last == default ? L("common.neverRefreshed") :
                L("menu.refreshedAt",last.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss")),12,Soft));
            Card(account);
        }
        var s = new StackPanel();
        s.Children.Add(Pair(Text(L("panel.subscription"),16,Ink,true),Text(Metric,13,Accent,true)));
        if (Live.Length == 0) s.Children.Add(Text(State,14,Soft));
        foreach (var q in Slots.Reverse().Where(_ => Live.Length > 0))
        {
            if (q.Used is not double used)
            {
                s.Children.Add(Pair(Text(Period(q)),Text(SlotStatus(q),13,Soft),12));
                continue;
            }
            var pace = p.Pace ? Pace.Calculate(q,Now,p.Days) : null;
            s.Children.Add(Pair(Text($"{Period(q)}   {Percent(q)}",15,Ink,true),Text(ResetText(q),12,Soft),15));
            s.Children.Add(Meter(Value(q),used,q.Minutes == 300 ? 5 : p.Days,pace?.Elapsed));
            if (pace == null || q.Used >= 100) continue;
            double delta = used - 100*pace.Elapsed;
            var info = Math.Abs(delta) <= 2 ? L("pace.balanced") :
                L(delta > 0 ? "pace.ahead" : "pace.behind",Math.Abs(delta).ToString("0"));
            if (pace.Exhaustion is {} due && due > Now) info += "  ·  " + L("pace.forecast",Duration(due-Now));
            else if (pace.Elapsed > .01) info += "  ·  " + L("pace.lastsUntilReset");
            s.Children.Add(Text(info,12,Soft));
        }
        if (data.Count > 0 && !Invalid && data.Select(p.Pool).Length != 0)
        {
            s.Children.Add(Pair(Text(L("panel.resetCards"),14,Ink,true), Text(L("cards.available",data.Count),13,Soft),16));
            foreach (var date in data.Cards)
            {
                var left = date - Now;
                s.Children.Add(Text("◷   " + (left.TotalSeconds <= 0 ? L("cards.expired") :
                    left.TotalDays < 1 ? Duration(left) : Beijing(date)),14,left.TotalDays switch {
                        <=1 => Hue(95), <=3 => Hue(85), <=7 => Hue(72), _ => Soft }));
            }
        }
        Card(s);
        if (!compact && p.Costs && hasKey) Card(CostCard());
    }
}
