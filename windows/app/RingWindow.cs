using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CodexRing;

sealed class RingWindow : Window
{
    const string Settings = @"Software\CodexRing";
    readonly CancellationTokenSource stop = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMinutes(5) };
    readonly Forms.NotifyIcon tray = new();
    readonly Grid face = new();
    readonly bool smoke;
    Quota[] rows = [];
    bool used, busy;
    string state = "";

    [STAThread]
    static int Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\CodexRing.Windows", out var first);
        if (!first) return 2;
        return new Application().Run(new RingWindow(args.Contains("--smoke")));
    }

    static string T(string zh, string en) =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? zh : en;

    RingWindow(bool smoke)
    {
        this.smoke = smoke;
        Title = "CodexRing";
        Width = Height = 76;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = AllowsTransparency = true;
        Background = Brushes.Transparent;
        Content = face;
        ShowActivated = false;

        using var prefs = Registry.CurrentUser.OpenSubKey(Settings);
        used = prefs?.GetValue("Used") is 1;
        Left = prefs?.GetValue("Left") as int? ?? (SystemParameters.WorkArea.Right - 108);
        Top = prefs?.GetValue("Top") as int? ?? 100;
        if (Left < SystemParameters.VirtualScreenLeft || Top < SystemParameters.VirtualScreenTop ||
            Left + Width > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth ||
            Top + Height > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
        {
            Left = SystemParameters.WorkArea.Right - 108;
            Top = SystemParameters.WorkArea.Top + 100;
        }
        MouseLeftButtonDown += (_, _) => { DragMove(); Save(); };
        ToolTipService.SetInitialShowDelay(face, 350);
        ToolTipService.SetShowDuration(face, 30000);

        var menu = new ContextMenu();
        void Add(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(T("立即刷新", "Refresh"), () => _ = Refresh());
        var mode = new MenuItem { Header = T("显示已用", "Show used"), IsCheckable = true, IsChecked = used };
        mode.Click += (_, _) => { used = mode.IsChecked; Save(); Draw(); };
        menu.Items.Add(mode);
        Add(T("显示或隐藏圆环", "Show or hide ring"), Toggle);
        Add(T("退出", "Quit"), Close);
        ContextMenu = menu;

        var source = new BitmapImage(new Uri("pack://application:,,,/icon.png"));
        Icon = source;
        var stream = Application.GetResourceStream(new Uri("icon.png", UriKind.Relative)).Stream;
        using (stream)
        using (var bitmap = new System.Drawing.Bitmap(stream))
        using (var small = new System.Drawing.Bitmap(bitmap, 32, 32))
        {
            var handle = small.GetHicon();
            try { tray.Icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }
        tray.MouseClick += (_, e) => {
            if (e.Button == Forms.MouseButtons.Left) Toggle();
            if (e.Button == Forms.MouseButtons.Right)
            {
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                menu.IsOpen = true;
            }
        };
        tray.Visible = true;
        Closed += (_, _) => {
            timer.Stop();
            stop.Cancel();
            tray.Visible = false;
            tray.Icon?.Dispose();
            tray.Dispose();
        };
        timer.Tick += (_, _) => _ = Refresh();
        Loaded += (_, _) => {
            if (smoke)
            {
                rows = [new(10080, 0, null), new(300, 72, null)];
                Draw();
                Dispatcher.InvokeAsync(Close, DispatcherPriority.ApplicationIdle);
                return;
            }
            timer.Start();
            _ = Refresh();
        };
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);

    void Toggle()
    {
        if (IsVisible) Hide(); else Show();
    }

    void Save()
    {
        if (smoke) return;
        using var prefs = Registry.CurrentUser.CreateSubKey(Settings);
        prefs.SetValue("Left", (int)Left);
        prefs.SetValue("Top", (int)Top);
        prefs.SetValue("Used", used ? 1 : 0);
    }

    async Task Refresh()
    {
        if (busy || smoke) return;
        busy = true;
        state = T("正在刷新", "Refreshing");
        Draw();
        try
        {
            rows = await Task.Run(() => AppServer.Fetch(stop.Token));
            state = rows.Length == 0 ? T("暂无额度数据", "No quota data") : "";
        }
        catch (FileNotFoundException) { state = T("找不到 Codex", "Codex not found"); }
        catch (OperationCanceledException) { state = T("读取超时", "Timed out"); }
        catch (Exception) { state = T("读取失败，请检查 Codex 登录状态", "Check Codex sign-in"); }
        finally
        {
            busy = false;
            if (state.Length > 0) rows = [];
            if (!stop.IsCancellationRequested) Draw();
        }
    }

    double Value(Quota q) => used ? q.Used : 100 - q.Used;
    static string Period(Quota q) => q.Minutes == 300 ? T("5 小时", "5 hours") : T("本周", "Week");

    void Draw()
    {
        face.Children.Clear();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            Point center = new(38, 38);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(238, 17, 27, 43)), null, center, 38, 38);
            for (int i = 0; i < Math.Max(1, rows.Length); i++)
            {
                double radius = 34 - 6 * i;
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(53, 68, 87)), 4), center, radius, radius);
                if (i >= rows.Length || Value(rows[i]) <= 0) continue;
                var q = rows[i];
                var color = q.Used switch {
                    >= 90 => Colors.Tomato, >= 80 => Colors.DarkOrange,
                    >= 70 => Colors.Gold, _ => Color.FromRgb(102, 205, 255)
                };
                var pen = new Pen(new SolidColorBrush(color), 4) {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
                };
                double fraction = Value(q) / 100;
                if (fraction == 1) dc.DrawEllipse(null, pen, center, radius, radius);
                else
                {
                    double angle = fraction * Math.Tau * (used ? 1 : -1);
                    var arc = new StreamGeometry();
                    using (var path = arc.Open())
                    {
                        path.BeginFigure(new(38, 38 - radius), false, false);
                        path.ArcTo(new(38 + radius * Math.Sin(angle), 38 - radius * Math.Cos(angle)),
                            new(radius, radius), 0, fraction > .5,
                            used ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
                    }
                    dc.DrawGeometry(null, pen, arc);
                }
            }
        }
        face.Children.Add(new Image { Source = new DrawingImage(visual.Drawing) });
        var label = rows.Length == 0 ? (busy ? "…" : "—") : $"{Value(rows[0]):0}%";
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 16,
            FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center });
        if (rows.Length > 0)
            stack.Children.Add(new TextBlock { Text = Period(rows[0]), Foreground = Brushes.LightBlue,
                FontSize = 10, TextAlignment = TextAlignment.Center });
        face.Children.Add(stack);

        var metric = used ? T("已用", "used") : T("剩余", "left");
        var details = rows.Select(q => $"{Period(q)}  {metric} {Value(q):0.#}%" +
            (q.Reset is { } time ? $"  ·  {T("重置", "resets")} {time.LocalDateTime:MM/dd HH:mm}" : ""));
        face.ToolTip = string.Join("\n", details.Append(state)).Trim();
        tray.Text = rows.Length == 0 ? $"CodexRing · {state}" : $"CodexRing · {Period(rows[0])} {metric} {label}";
    }
}
