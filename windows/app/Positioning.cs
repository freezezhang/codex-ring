using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CodexRing;

sealed partial class RingWindow
{
    readonly DispatcherTimer tracking = new();
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left, Top, Right, Bottom; }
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
    DateTimeOffset probe, discovery;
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
            p.FollowX = Math.Clamp((Left-r.Left)/Math.Max(1,r.Width-Width),0,1);
            p.FollowY = Math.Clamp((Top-r.Top)/Math.Max(1,r.Height-Height),0,1);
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
        EnumWindows((hwnd, _) => {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            GetWindowThreadProcessId(hwnd,out int pid);
            if (!codexIds.Contains(pid) || !GetWindowRect(hwnd,out var b) ||
                b.Right-b.Left < 300 || b.Bottom-b.Top < 240) return true;
            if (DwmGetWindowAttribute(hwnd,14,out int cloaked,4) == 0 && cloaked != 0) return true;
            if (found == IntPtr.Zero || hwnd == GetForegroundWindow()) found = hwnd;
            return hwnd != GetForegroundWindow();
        },IntPtr.Zero);
        return found;
    }

    void Position()
    {
        if (moving || smoke) return;
        var h = p.Ring && (p.Follow || p.Overlay) ? FindHost() : IntPtr.Zero;
        if (currentHost != h || !p.Overlay) { usageOffset = null; usage = null; probe = default; }
        currentHost = h;
        host = null;
        if (h != IntPtr.Zero && GetWindowRect(h,out var b))
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            host = new Rect(b.Left/dpi.DpiScaleX,b.Top/dpi.DpiScaleY,
                (b.Right-b.Left)/dpi.DpiScaleX,(b.Bottom-b.Top)/dpi.DpiScaleY);
            if (p.Overlay && !searching && Now >= probe) _ = Probe(h,b,dpi);
        }
        if (overlayActive != (usageOffset != null)) { overlayActive = usageOffset != null; Draw(); }
        if (!p.Ring || host == null && (p.Overlay || p.Follow && p.HideMissing)) { Hide(); return; }
        if (host is {} r)
        {
            Left = r.Left + (usageOffset?.X ?? (r.Width-Width)*p.FollowX);
            Top = r.Top + (usageOffset?.Y ?? (r.Height-Height)*p.FollowY);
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
            if (p.AutoHide && !IsMouseOver && panel == null)
            {
                if (x < a.Left+10) x = a.Left-Width+9;
                else if (x > a.Right-Width-10) x = a.Right-9;
                else if (y < a.Top+10) y = a.Top-Height+9;
                else if (y > a.Bottom-Height-10) y = a.Bottom-9;
            }
            Left = x; Top = y;
        }
        if (!IsVisible) Show();
    }

    async Task Probe(IntPtr hwnd, Bounds bounds, DpiScale dpi)
    {
        searching = true;
        try
        {
            var result = await Task.Run(() => {
                var root = AutomationElement.FromHandle(hwnd);
                var buttons = root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
                foreach (AutomationElement element in buttons)
                {
                    var rect = element.Current.BoundingRectangle;
                    if (rect.IsEmpty || rect.Width > 90*dpi.DpiScaleX || rect.Width < 12 ||
                        rect.Left > bounds.Left+420*dpi.DpiScaleX || rect.Bottom < bounds.Bottom-240*dpi.DpiScaleY ||
                        element.Current.IsOffscreen) continue;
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
            if (p.Overlay && currentHost == hwnd) (usage,usageOffset) = result;
        }
        catch (Exception) { usage = null; usageOffset = null; }
        finally { probe = Now.AddSeconds(3); searching = false; }
    }

    async void InvokeUsage()
    {
        var target = usage;
        if (target == null) return;
        try { await Task.Run(target.Invoke); }
        catch (Exception) { usageOffset = null; probe = default; }
    }
}
