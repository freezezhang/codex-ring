using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CodexRing;

sealed partial class RingWindow
{
    readonly DispatcherTimer tracking = new();
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit callback, IntPtr state);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int id);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int length);
    delegate bool Visit(IntPtr hwnd, IntPtr state);

    bool overlayActive, searching;
    Rect? host;
    IntPtr currentHost;
    InvokePattern? usage;
    Point? usageOffset;
    Point frameOrigin;
    Size hostSize;
    long probe;
    int backoff = 1;
    int hostGeneration;
    DateTimeOffset discovery;
    bool hiddenHost, menuOpen;
    readonly TranslateTransform slide = new();
    readonly DispatcherTimer tuckTimer = new() { Interval = TimeSpan.FromMilliseconds(850) };
    bool tucked;
    int edge = -1;

    static int NearestEdge(Rect area, Rect frame)
    {
        double[] gaps = [Math.Abs(frame.Left-area.Left), Math.Abs(area.Right-frame.Right),
            Math.Abs(frame.Top-area.Top), Math.Abs(area.Bottom-frame.Bottom)];
        return gaps.Min() <= 16 ? Array.IndexOf(gaps,gaps.Min()) : -1;
    }

    void Slide(bool hide)
    {
        double amount = p.Size-(p.Size <= 32 ? 8 : 14);
        double x = hide ? edge switch { 0 => -amount, 1 => amount, _ => 0 } : 0;
        double y = hide ? edge switch { 2 => -amount, 3 => amount, _ => 0 } : 0;
        if (tucked == hide && slide.X == x && slide.Y == y) return;
        tucked = hide;
        void Move(DependencyProperty prop,double value)
        {
            double start = (double)slide.GetValue(prop);
            slide.BeginAnimation(prop,null);
            slide.SetValue(prop,value);
            if (!moving && p.Motion && SystemParameters.ClientAreaAnimation)
                slide.BeginAnimation(prop,new DoubleAnimation(start,value,TimeSpan.FromMilliseconds(160))
                    { FillBehavior = FillBehavior.Stop });
        }
        Move(TranslateTransform.XProperty,x);
        Move(TranslateTransform.YProperty,y);
    }

    bool CanTuck => edge >= 0 && p.AutoHide && !p.Follow && !p.Overlay && !moving &&
        !menuOpen && panel == null && settings == null && !face.IsMouseOver && IsVisible;

    void ScheduleTuck()
    {
        if (!CanTuck) { tuckTimer.Stop(); Slide(false); }
        else if (!tucked && !tuckTimer.IsEnabled) tuckTimer.Start();
    }

    static Rect Travel(Rect area,double size)
    {
        double margin = Math.Min(12,Math.Max(0,(Math.Min(area.Width,area.Height)-size)/2));
        double top = Math.Clamp(area.Height-size-margin,0,48);
        return new Rect(area.Left+margin,area.Top+top,Math.Max(0,area.Width-size-2*margin),
            Math.Max(0,area.Height-size-top-margin));
    }
    int[] codexIds = [];
    static Rect WorkArea(Window w, bool cursor = false)
    {
        var screen = cursor ? Forms.Screen.FromPoint(Forms.Cursor.Position) :
            Forms.Screen.FromHandle(new WindowInteropHelper(w).Handle);
        var a = screen.WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(w);
        return new(a.Left/dpi.DpiScaleX,a.Top/dpi.DpiScaleY,a.Width/dpi.DpiScaleX,a.Height/dpi.DpiScaleY);
    }

    void PlaceStrip()
    {
        if (!p.Strip) { strip.Hide(); return; }
        if (!strip.IsVisible)
        {
            strip.Left = p.StripX ?? SystemParameters.WorkArea.Right - 200;
            strip.Top = p.StripY ?? SystemParameters.WorkArea.Bottom - 50;
            strip.Show();
        }
        strip.UpdateLayout();
        var a = WorkArea(strip);
        strip.Left = Math.Clamp(p.StripX ?? a.Right-strip.ActualWidth-16,a.Left,Math.Max(a.Left,a.Right-strip.ActualWidth));
        strip.Top = Math.Clamp(p.StripY ?? a.Bottom-strip.ActualHeight-12,a.Top,Math.Max(a.Top,a.Bottom-strip.ActualHeight));
    }

    void Remember(Window w)
    {
        if (w == strip) { p.StripX = w.Left; p.StripY = w.Top; }
        else if (host is {} r)
        {
            var travel = Travel(r,Width);
            p.FollowX = Math.Clamp((Left-travel.Left)/Math.Max(1,travel.Width),0,1);
            p.FollowY = Math.Clamp((Top-travel.Top)/Math.Max(1,travel.Height),0,1);
        }
        else { p.X = Left; p.Y = Top; }
        if (!smoke) p.Save();
    }

    IntPtr FindHost()
    {
        if (Now >= discovery)
        {
            var processes = Process.GetProcessesByName("Codex");
            codexIds = processes.Select(x => x.Id).ToArray();
            foreach (var process in processes) process.Dispose();
            discovery = Now.AddSeconds(2);
        }
        IntPtr found = IntPtr.Zero;
        hiddenHost = false;
        var foreground = GetForegroundWindow();
        EnumWindows((hwnd, _) => {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd,out int pid);
            if (!codexIds.Contains(pid) || !GetWindowRect(hwnd,out var b)) return true;
            if (IsIconic(hwnd)) { hiddenHost = true; return true; }
            var scale = Math.Max(1,GetDpiForWindow(hwnd)/96.0);
            if (b.Right-b.Left < 320*scale || b.Bottom-b.Top < 300*scale) return true;
            if (DwmGetWindowAttribute(hwnd,14,out int cloaked,4) == 0 && cloaked != 0)
            {
                hiddenHost = true;
                return true;
            }
            if (found == IntPtr.Zero || hwnd == foreground) found = hwnd;
            return hwnd != foreground;
        },IntPtr.Zero);
        return found;
    }

    void Position()
    {
        if (moving || smoke) return;
        var h = p.Ring && (p.Follow || p.Overlay) ? FindHost() : IntPtr.Zero;
        if (currentHost != h || !p.Overlay && (usage != null || searching))
        {
            hostGeneration++;
            usageOffset = null; usage = null; probe = 0; backoff = 1;
        }
        currentHost = h;
        host = null;
        if (h != IntPtr.Zero && GetWindowRect(h,out var b))
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            host = new Rect(b.Left/dpi.DpiScaleX,b.Top/dpi.DpiScaleY,
                (b.Right-b.Left)/dpi.DpiScaleX,(b.Bottom-b.Top)/dpi.DpiScaleY);
            frameOrigin = host.Value.TopLeft;
            if (hostSize != host.Value.Size)
            {
                hostSize = host.Value.Size;
                usageOffset = null;
                usage = null;
                hostGeneration++;
                backoff = 1;
                probe = 0;
            }
            var screen = Forms.Screen.FromHandle(h).Bounds;
            var viewport = new Rect(screen.X/dpi.DpiScaleX,screen.Y/dpi.DpiScaleY,screen.Width/dpi.DpiScaleX,screen.Height/dpi.DpiScaleY);
            var visible = Rect.Intersect(host.Value,viewport);
            if (visible.IsEmpty || visible.Width < Width || visible.Height < Height)
            {
                hiddenHost = true;
                host = null;
            }
            else
            {
                host = visible;
                if (p.Overlay && !searching && Environment.TickCount64 >= probe) _ = Probe(h,b,dpi);
            }
        }
        if (overlayActive != (usageOffset != null)) { overlayActive = usageOffset != null; Draw(); }
        if (!p.Ring || host == null && (p.Overlay || p.Follow && (p.HideMissing || hiddenHost))) {
            if (compact) panel?.Close();
            Hide();
            tuckTimer.Stop();
            Slide(false);
            return;
        }
        if (host is {} r)
        {
            edge = -1;
            Slide(false);
            var travel = Travel(r,Width);
            Left = usageOffset is {} u ? frameOrigin.X + u.X : travel.Left + travel.Width*p.FollowX;
            Top = usageOffset is {} v ? frameOrigin.Y + v.Y : travel.Top + travel.Height*p.FollowY;
        }
        else
        {
            if (!IsVisible)
            {
                Left = p.X ?? SystemParameters.WorkArea.Right-108;
                Top = p.Y ?? SystemParameters.WorkArea.Top+100;
            }
            var a = WorkArea(this);
            double x = Math.Clamp(p.X ?? a.Right-108,a.Left,a.Right-Width);
            double y = Math.Clamp(p.Y ?? a.Top+100,a.Top,a.Bottom-Height);
            int side = p.AutoHide ? NearestEdge(a,new Rect(x,y,Width,Height)) : -1;
            if (edge != side) { tuckTimer.Stop(); Slide(false); edge = side; }
            double gap = tucked ? 0 : 4;
            Left = side switch { 0 => a.Left+gap, 1 => a.Right-Width-gap, _ => x };
            Top = side switch { 2 => a.Top+gap, 3 => a.Bottom-Height-gap, _ => y };
        }
        if (!IsVisible) Show();
        ScheduleTuck();
    }

    async Task Probe(IntPtr hwnd, Bounds bounds, DpiScale dpi)
    {
        searching = true;
        var generationAtStart = hostGeneration;
        try
        {
            var result = await Task.Run(() => {
                var root = AutomationElement.FromHandle(hwnd);
                var buttons = root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
                foreach (AutomationElement element in buttons)
                {
                    var rect = element.Current.BoundingRectangle;
                    if (!EligibleControl(rect,bounds,dpi) || element.Current.IsOffscreen || !element.Current.IsEnabled) continue;
                    var name = element.Current.Name.Trim().ToLowerInvariant();
                    if (!(name.StartsWith("usage") || name.StartsWith("rate limits") ||
                        name.StartsWith("用量") || name.StartsWith("额度") || name.StartsWith("使用量") ||
                        name.StartsWith("사용량") || name.StartsWith("額度"))) continue;
                    if (element.TryGetCurrentPattern(InvokePattern.Pattern,out var invoker))
                        return ((InvokePattern?)invoker,(Point?)new Point(
                            (rect.Left+rect.Width/2-bounds.Left)/dpi.DpiScaleX-13,
                            (rect.Top+rect.Height/2-bounds.Top)/dpi.DpiScaleY-13));
                }
                return (null,null);
            });
            if (p.Overlay && currentHost == hwnd && generationAtStart == hostGeneration)
                (usage,usageOffset) = result;
        }
        catch (Exception) { usage = null; usageOffset = null; }
        finally
        {
            if (generationAtStart == hostGeneration)
            {
                probe = Environment.TickCount64 + (usage == null ? backoff*1000 : 500);
                backoff = usage == null ? Math.Min(backoff*2,15) : 1;
            }
            searching = false;
        }
    }

    static bool EligibleControl(Rect rect, Bounds bounds, DpiScale dpi)
    {
        if (rect.IsEmpty || rect.Width < 26*dpi.DpiScaleX || rect.Height < 26*dpi.DpiScaleY ||
            rect.Width > 100*dpi.DpiScaleX || rect.Height > 64*dpi.DpiScaleY ||
            rect.Left < bounds.Left || rect.Top < bounds.Top || rect.Right > bounds.Right || rect.Bottom > bounds.Bottom)
            return false;
        return rect.Left <= bounds.Left+320*dpi.DpiScaleX && rect.Bottom >= bounds.Bottom-300*dpi.DpiScaleY
            || rect.Left <= bounds.Left+540*dpi.DpiScaleX && rect.Bottom >= bounds.Bottom-90*dpi.DpiScaleY;
    }

    async void InvokeUsage()
    {
        var target = usage;
        if (target == null) return;
        try { await Task.Run(target.Invoke); }
        catch (Exception) { usageOffset = null; probe = default; }
    }
}
