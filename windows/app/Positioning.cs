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
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowStyle(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr insertAfter,
        int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder name,int count);

    [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)] out bool current);
    }
    IVirtualDesktopManager? desktops;
    long retryDesktop;
    bool? OnCurrentDesktop(IntPtr hwnd)
    {
        if (Environment.TickCount64 < retryDesktop) return null;
        try
        {
            desktops ??= (IVirtualDesktopManager)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A"),true)!)!;
            if (desktops.IsWindowOnCurrentVirtualDesktop(hwnd,out bool current)==0) return current;
        }
        catch (COMException) { }
        catch (InvalidCastException) { }
        catch (UnauthorizedAccessException) { }
        desktops = null;
        retryDesktop = Environment.TickCount64+5000;
        return null; // Explorer restarting or unavailable. Use the DWM cloaking flag.
    }

    static bool Cloaked(IntPtr hwnd) =>
        DwmGetWindowAttribute(hwnd,14,out int flags,4)==0 && flags!=0;
    static bool Unavailable(bool? current,bool cloaked) => current==false || cloaked;
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit callback, IntPtr state);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int id);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int length);
    delegate bool Visit(IntPtr hwnd, IntPtr state);

    bool overlayActive, searching, scanning, wasOverlay;
    Rect? host;
    IntPtr currentHost;
    AutomationElement? usage;
    bool overlayError, probeDenied;
    long fullScans, cacheHits, probeFailures;
    long lastProbeMs;
    bool hostMoving;
    Point? previousOrigin;

    void RetryOverlay()
    {
        ResetUsage();
        Position();
        UpdateStatus();
    }
    string OverlayStatus => currentHost==IntPtr.Zero ? (hiddenHost ? "hostHidden" : "hostAbsent") : overlayError ? "pressFailed" :
        probeDenied ? "accessMissing" : overlayActive ? "login.enabled" : "controlMissing";
    Forms.Screen? fullScreen;
    Point? fullscreenPoint;
    readonly System.Collections.Generic.HashSet<IntPtr> knownHosts = new();
    Point? usageOffset;
    Point frameOrigin;
    Size hostSize;
    double hostDpi;
    long probe, nextScan, lastScan;
    Point? lastCenter;
    AutomationElement? lastParent;
    int[]? footerId;
    long quickProbes;

    void ResetUsage()
    {
        hostGeneration++;
        usage=null;
        usageOffset=lastCenter=null;
        lastParent=null;
        footerId=null;
        probe=nextScan=lastScan=0;
        backoff=1;
        overlayError=probeDenied=false;
    }
    int backoff = 1;
    volatile int hostGeneration;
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

    bool CanTuck => edge >= 0 && p.AutoHide && host==null && !p.Overlay && !moving &&
        !menuOpen && panel == null && settings == null && debugWindow == null && !face.IsMouseOver && !face.IsKeyboardFocusWithin && IsVisible;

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
    // Input is in WPF logical units. The protected footer belongs to the full
    // Codex window, even when the visible area is clipped by a screen edge.
    static Point FollowOrigin(Rect area,Rect window,double size,double x,double y,bool fallback)
    {
        var travel=Travel(area,size);
        var saved=new Point(travel.Left+travel.Width*x,travel.Top+travel.Height*y);
        var footer=new Rect(window.Left,window.Bottom-64,500,64);
        return fallback && footer.IntersectsWith(new Rect(saved,new Size(size,size))) ?
            travel.TopRight : saved;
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

    void Remember()
    {
        if (host is {} r)
        {
            var travel = Travel(r,Width);
            p.FollowX = Math.Clamp((Left-travel.Left)/Math.Max(1,travel.Width),0,1);
            p.FollowY = Math.Clamp((Top-travel.Top)/Math.Max(1,travel.Height),0,1);
        }
        else if (fullScreen != null) { fullscreenPoint = new(Left,Top); return; }
        else
        {
            p.X = Left; p.Y = Top;
            var a = WorkArea(this);
            p.DisplayId = Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).DeviceName;
            p.FreeU = Math.Clamp((Left+Width/2-a.Left)/a.Width,0,1);
            p.FreeV = Math.Clamp((Top+Height/2-a.Top)/a.Height,0,1);
        }
        if (!smoke) p.Save();
    }

    static bool CoversScreen(Bounds b,System.Drawing.Rectangle screen) =>
        b.Right>b.Left && b.Bottom>b.Top && Math.Abs(b.Left-screen.Left)<=1 && Math.Abs(b.Right-screen.Right)<=1 &&
        Math.Abs(b.Top-screen.Top)<=1 && Math.Abs(b.Bottom-screen.Bottom)<=1;

    void ObserveFullScreen()
    {
        var foreground=GetForegroundWindow();
        if (foreground==IntPtr.Zero) return;
        GetWindowThreadProcessId(foreground,out int pid);
        if (pid==Environment.ProcessId) return;
        var screen=Forms.Screen.FromHandle(foreground);
        // Borderless windows span the display. Ignore ordinary maximized windows with captions.
        var name = new System.Text.StringBuilder(64);
        GetClassName(foreground,name,name.Capacity);
        bool covers=foreground!=GetShellWindow() && name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd") &&
            GetWindowRect(foreground,out var bounds) && CoversScreen(bounds,screen.Bounds) &&
            !(IsZoomed(foreground) && ((long)GetWindowStyle(foreground,-16)&0x00C00000)!=0) &&
            ((long)GetWindowStyle(foreground,-20)&0x80)==0;
        var next = covers ? screen : null;
        if (fullScreen?.DeviceName != next?.DeviceName) fullscreenPoint = null;
        fullScreen = next;
    }

    static Point FreeOrigin(Rect a,double size,Point preferred) =>
        new(Math.Clamp(preferred.X,a.Left,Math.Max(a.Left,a.Right-size)),
            Math.Clamp(preferred.Y,a.Top,Math.Max(a.Top,a.Bottom-size)));

    static Rect LogicalArea(System.Drawing.Rectangle bounds,DpiScale dpi) =>
        new(bounds.X/dpi.DpiScaleX,bounds.Y/dpi.DpiScaleY,bounds.Width/dpi.DpiScaleX,bounds.Height/dpi.DpiScaleY);

    Point FreeAnchor(Rect area, bool temporary)
    {
        var saved = p.FreeU is {} u && p.FreeV is {} v ?
            new Point(area.X+area.Width*u-Width/2,area.Y+area.Height*v-Height/2) :
            new Point(p.X ?? area.Right-108,p.Y ?? area.Top+100);
        return FreeOrigin(area,Width,temporary ? fullscreenPoint ?? saved : saved);
    }

    (Rect,Point) FreePlacement()
    {
        ObserveFullScreen();
        var saved = Forms.Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==p.DisplayId);
        var screen = fullScreen ?? saved ?? (p.DisplayId.Length>0 ? Forms.Screen.PrimaryScreen : null)
            ?? Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
        var bounds = fullScreen!=null ? screen.Bounds : screen.WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        // Use the window's current transform for the first move. WPF reports the new scale
        // on arrival. Recompute from the saved fractions without persisting the fallback.
        var a=LogicalArea(bounds,dpi);
        return (a,FreeAnchor(a,fullScreen!=null));
    }

    static bool IsContent(Bounds b,double scale,bool owned,bool tool) => !owned && !tool &&
        b.Right-b.Left>=320*scale && b.Bottom-b.Top>=300*scale;

    static bool HideForHost(bool overlay,bool follow,bool hideMissing,bool hidden) =>
        overlay || follow && (hidden || hideMissing);

    // Recent OpenAI.Codex packages use ChatGPT.exe for the desktop host.
    // Restrict that name to the registered Codex installation, including after updates.
    internal static bool PackagedHost(string? path, string[] roots) =>
        path!=null && roots.Any(root=>System.IO.Path.IsPathFullyQualified(root) &&
            string.Equals(path,System.IO.Path.Combine(root,"app","ChatGPT.exe"),StringComparison.OrdinalIgnoreCase));

    static int[] DesktopProcessIds()
    {
        var ids=new System.Collections.Generic.List<int>();
        foreach (var process in Process.GetProcessesByName("Codex"))
        {
            using (process) ids.Add(process.Id);
        }
        try
        {
            var roots=AppServer.DesktopRoots().ToArray();
            if (roots.Length==0) return ids.ToArray();
            foreach (var process in Process.GetProcessesByName("ChatGPT"))
            {
                using (process)
                {
                    try
                    {
                        if (PackagedHost(process.MainModule?.FileName,roots)) ids.Add(process.Id);
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { } // Process exited during discovery.
                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }
        catch (System.IO.IOException) { }
        return ids.ToArray();
    }

    IntPtr FindHost()
    {
        if (Now >= discovery)
        {
            codexIds = DesktopProcessIds();
            discovery = Now.AddSeconds(2);
        }
        IntPtr found = IntPtr.Zero;
        bool keepCurrent=false;
        hiddenHost = false;
        var foreground = GetForegroundWindow();
        var retained = new System.Collections.Generic.HashSet<IntPtr>();
        EnumWindows((hwnd, _) => {
            GetWindowThreadProcessId(hwnd,out int pid);
            if (!codexIds.Contains(pid) || !GetWindowRect(hwnd,out var b)) return true;
            var scale = Math.Max(1,GetDpiForWindow(hwnd)/96.0);
            bool known = knownHosts.Contains(hwnd);
            bool tool = ((long)GetWindowStyle(hwnd,-20)&0x80)!=0;
            if (GetWindow(hwnd,4)!=IntPtr.Zero || tool) return true;
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
            {
                if (known || IsIconic(hwnd) && knownHosts.Count==0) { hiddenHost=true; retained.Add(hwnd); }
                return true;
            }
            if (!IsContent(b,scale,false,false)) return true;
            retained.Add(hwnd);
            if (Unavailable(OnCurrentDesktop(hwnd),Cloaked(hwnd)))
            {
                hiddenHost = true;
                return true;
            }
            if (hwnd==currentHost) keepCurrent=true;
            if (found == IntPtr.Zero || hwnd == foreground) found = hwnd;
            return true;
        },IntPtr.Zero);
        knownHosts.Clear();
        knownHosts.UnionWith(retained);
        return keepCurrent && found!=foreground ? currentHost : found;
    }

    void Position()
    {
        if (moving || smoke) return;
        PositionOnHost(p.Ring && (p.Follow || p.Overlay) ? FindHost() : IntPtr.Zero);
        ReportTracking();
    }

    void PositionOnHost(IntPtr h)
    {
        if (currentHost != h || wasOverlay != p.Overlay)
        {
            previousOrigin = null;
            wasOverlay = p.Overlay;
            ResetUsage();
        }
        currentHost = h;
        host = null;
        bool fullScreenHost=false;
        if (h != IntPtr.Zero && GetWindowRect(h,out var b))
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            host = new Rect(b.Left/dpi.DpiScaleX,b.Top/dpi.DpiScaleY,
                (b.Right-b.Left)/dpi.DpiScaleX,(b.Bottom-b.Top)/dpi.DpiScaleY);
            frameOrigin = host.Value.TopLeft;
            hostMoving = previousOrigin.HasValue && previousOrigin.Value != frameOrigin;
            previousOrigin = frameOrigin;
            if (hostSize != host.Value.Size || hostDpi != dpi.DpiScaleX)
            {
                hostSize = host.Value.Size;
                hostDpi = dpi.DpiScaleX;
                ResetUsage();
            }
            var screen = Forms.Screen.FromHandle(h).Bounds;
            fullScreenHost=CoversScreen(b,screen) && !(IsZoomed(h) && ((long)GetWindowStyle(h,-16)&0x00C00000)!=0);
            var viewport = LogicalArea(screen,dpi);
            var visible = Rect.Intersect(host.Value,viewport);
            if (visible.IsEmpty || visible.Width < Width || visible.Height < Height)
            {
                hiddenHost = true;
                host = null;
                if (usage!=null || searching || scanning) ResetUsage();
            }
            else
            {
                host = visible;
                if (p.Overlay && !hostMoving && !searching && Environment.TickCount64 >= probe) _ = Probe(h,b,dpi);
            }
        }
        if (overlayActive != (usageOffset != null)) { overlayActive = usageOffset != null; Draw(); }
        if (!p.Ring || host == null && HideForHost(p.Overlay,p.Follow,p.HideMissing,hiddenHost)) {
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
            var origin=usageOffset is {} offset ? new Point(frameOrigin.X+offset.X,frameOrigin.Y+offset.Y) :
                FollowOrigin(r,new Rect(frameOrigin,hostSize),Width,p.FollowX,p.FollowY,p.Overlay);
            Left=origin.X;
            Top=origin.Y;
        }
        else
        {
            if (!IsVisible)
            {
                Left = p.X ?? SystemParameters.WorkArea.Right-108;
                Top = p.Y ?? SystemParameters.WorkArea.Top+100;
            }
            var (a,origin) = FreePlacement();
            double x = origin.X, y = origin.Y;
            int side = p.AutoHide ? NearestEdge(a,new Rect(x,y,Width,Height)) : -1;
            if (edge != side) { tuckTimer.Stop(); Slide(false); edge = side; }
            double gap = tucked ? 0 : 4;
            Left = side switch { 0 => a.Left+gap, 1 => a.Right-Width-gap, _ => x };
            Top = side switch { 2 => a.Top+gap, 3 => a.Bottom-Height-gap, _ => y };
        }
        // Keep a followed ring in Codex's z-order band. Free rings remain floating.
        bool floating=host==null || fullScreenHost || ((long)GetWindowStyle(h,-20)&8)!=0;
        if (Topmost!=floating) Topmost=floating;
        if (!IsVisible) Show();
        if (host!=null && !moving && !fullScreenHost) OrderAboveHost(h);
        ScheduleTuck();
    }

    void OrderAboveHost(IntPtr h)
    {
        const uint previousWindow=3, noSize=1, noMove=2, noActivate=16, noOwnerOrder=512;
        var ring=new WindowInteropHelper(this).Handle;
        var previous=GetWindow(h,previousWindow);
        if (previous==ring || !IsWindowVisible(h) || IsIconic(h)) return;
        // HWND_TOP keeps a normal window below the topmost band.
        if (!Topmost && previous!=IntPtr.Zero && ((long)GetWindowStyle(previous,-20)&8)!=0)
            previous=IntPtr.Zero;
        SetWindowPos(ring,previous,0,0,0,0,noSize|noMove|noActivate|noOwnerOrder);
    }

    // Optional startup diagnostics reflect the actual running ring. Never emit UI text.
    bool reportTracking;
    int trackingSamples;
    void ReportTracking()
    {
        if (!reportTracking || ++trackingSamples%5!=0) return;
        double error=-1;
        if (IsVisible && overlayActive && usageOffset is {} offset)
        {
            var dpi=VisualTreeHelper.GetDpi(this);
            var center=PointToScreen(new Point(Width/2,Height/2));
            error=(center-new Point((frameOrigin.X+offset.X+13)*dpi.DpiScaleX,
                (frameOrigin.Y+offset.Y+13)*dpi.DpiScaleY)).Length;
        }
        Console.Error.WriteLine($"overlay={OverlayStatus} visible={IsVisible} size={Width} centerErrorPx={error:0.##} cacheHits={cacheHits} failures={probeFailures}");
        if (trackingSamples>=60) reportTracking=false;
    }

    static bool UsageName(string name) => name.Trim().ToLowerInvariant() is
        "usage" or "rate limits" or "用量" or "额度" or "額度" or "使用量" or "사용량" or "사용 한도";

    static bool OwnedBy(AutomationElement element,IntPtr hwnd)
    {
        // The packaged Windows client nests its footer button 20 levels deep.
        // Bound the walk, but still require the exact native window.
        const int maxDepth=64;
        int depth = 0;
        for (AutomationElement? at=element; at!=null && depth++<maxDepth; at=TreeWalker.RawViewWalker.GetParent(at))
        {
            int handle=at.Current.NativeWindowHandle;
            if (handle==hwnd.ToInt64()) return true;
            if (handle!=0 && at.Current.ControlType==ControlType.Window) return false;
        }
        return false;
    }

    static (Action Press,Point Offset)? Validate(AutomationElement element,IntPtr window,Bounds b,DpiScale dpi)
    {
        var info = element.Current;
        if (info.ControlType!=ControlType.Button || !UsageName(info.Name) || !info.IsEnabled || info.IsOffscreen)
            return null;
        var rect = info.BoundingRectangle;
        if (!EligibleControl(rect,b,dpi) || !OwnedBy(element,window)) return null;
        // Chromium exposes popup buttons through ExpandCollapse alone on some builds.
        // Choose one action. A retry could immediately dismiss the native menu.
        Action press;
        if (element.TryGetCurrentPattern(InvokePattern.Pattern,out var pattern))
            press=((InvokePattern)pattern).Invoke;
        else if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var popup))
        {
            var menu=(ExpandCollapsePattern)popup;
            var state=menu.Current.ExpandCollapseState;
            if (state==ExpandCollapseState.LeafNode) return null;
            press=state==ExpandCollapseState.Expanded ? menu.Collapse : menu.Expand;
        }
        else return null;
        return (press,new Point((rect.Left+rect.Width/2-b.Left)/dpi.DpiScaleX-13,
            (rect.Top+rect.Height/2-b.Top)/dpi.DpiScaleY-13));
    }

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    static readonly PropertyCondition Buttons=new(AutomationElement.ControlTypeProperty,ControlType.Button);

    readonly record struct UsageMatch(AutomationElement Button,Point Offset,AutomationElement? Parent);

    static UsageMatch? MatchUsage(AutomationElement element,IntPtr hwnd,Bounds b,DpiScale dpi)
    {
        try
        {
            if (Validate(element,hwnd,b,dpi) is {} match)
                return new(element,match.Offset,TreeWalker.RawViewWalker.GetParent(element));
        }
        catch (ElementNotAvailableException) { }
        return null;
    }

    UsageMatch? CachedUsage(AutomationElement cached,IntPtr hwnd,Bounds b,DpiScale dpi)
    {
        var match=MatchUsage(cached,hwnd,b,dpi);
        if (match!=null) System.Threading.Interlocked.Increment(ref cacheHits);
        return match;
    }

    static AutomationElement? Hit(IntPtr hwnd,Bounds b,DpiScale dpi,Point relative)
    {
        var point=new Point(b.Left+relative.X*dpi.DpiScaleX,b.Top+relative.Y*dpi.DpiScaleY);
        if (point.X<b.Left || point.X>=b.Right || point.Y<b.Top || point.Y>=b.Bottom) return null;
        var hit=WindowFromPoint(new((int)point.X,(int)point.Y));
        if (hit!=hwnd && GetAncestor(hit,2)!=hwnd) return null;
        try { return AutomationElement.FromPoint(point); }
        catch (ElementNotAvailableException) { return null; }
    }

    static UsageMatch? FromHit(AutomationElement? item,IntPtr hwnd,Bounds b,DpiScale dpi)
    {
        try
        {
            for (int depth=0;item!=null && depth<12;depth++)
            {
                if (item.Current.ControlType==ControlType.Window) break;
                if (item.Current.ControlType==ControlType.Button)
                    return MatchUsage(item,hwnd,b,dpi);
                item=TreeWalker.RawViewWalker.GetParent(item);
            }
        }
        catch (ElementNotAvailableException) { }
        return null;
    }

    // A previous center only tells us where to ask UIA. During backoff also
    // check siblings and the footer, which may move without a window resize.
    static (UsageMatch? Match,int[]? Footer) QuickUsage(IntPtr hwnd,Bounds b,DpiScale dpi,
        Point? previous,AutomationElement? parent)
    {
        if (previous is {} point && FromHit(Hit(hwnd,b,dpi,point),hwnd,b,dpi) is {} found)
            return (found,null);
        if (parent!=null)
        {
            try
            {
                foreach (AutomationElement button in parent.FindAll(TreeScope.Children,Buttons))
                    if (MatchUsage(button,hwnd,b,dpi) is {} sibling) return (sibling,null);
            }
            catch (ElementNotAvailableException) { }
        }
        var footer=Hit(hwnd,b,dpi,new Point(28,(b.Bottom-b.Top)/dpi.DpiScaleY-28));
        if (footer==null) return (null,null);
        try { return (FromHit(footer,hwnd,b,dpi),footer.GetRuntimeId()); }
        catch (ElementNotAvailableException) { return (null,null); }
    }

    // On cold start there may only be an update button. Remember a container
    // to search, never an unverified button or a display/click coordinate.
    static (UsageMatch? Match,AutomationElement Parent) ScanUsage(IntPtr hwnd,Bounds b,DpiScale dpi)
    {
        var root=AutomationElement.FromHandle(hwnd);
        AutomationElement? footer=null;
        foreach (AutomationElement button in root.FindAll(TreeScope.Descendants,Buttons))
        {
            if (MatchUsage(button,hwnd,b,dpi) is {} match) return (match,root);
            try
            {
                if (footer!=null) continue;
                var rect=button.Current.BoundingRectangle;
                if (rect.Top>=b.Bottom-64*dpi.DpiScaleY && EligibleControl(rect,b,dpi))
                    footer=TreeWalker.RawViewWalker.GetParent(button);
            }
            catch (ElementNotAvailableException) { }
        }
        return (null,footer ?? root);
    }

    static int NextDelay(int delay,bool found) => found ? 1 : Math.Min(delay*2,15);

    bool StillCurrent(IntPtr hwnd,int generation,Bounds bounds) =>
        !stop.IsCancellationRequested && p.Overlay && p.Ring && currentHost==hwnd &&
        host!=null && !hostMoving && generation==hostGeneration && IsWindowVisible(hwnd) &&
        !IsIconic(hwnd) && !Cloaked(hwnd) && GetWindowRect(hwnd,out var latest) &&
        latest.Left==bounds.Left && latest.Top==bounds.Top && latest.Right==bounds.Right && latest.Bottom==bounds.Bottom;

    void AttachUsage(UsageMatch match)
    {
        bool reposition=usageOffset!=match.Offset;
        if (usage==null) hostGeneration++; // Invalidate an older in-flight scan.
        usage=match.Button;
        usageOffset=match.Offset;
        lastCenter=new Point(match.Offset.X+13,match.Offset.Y+13);
        lastParent=match.Parent;
        footerId=null;
        overlayError=probeDenied=false;
        backoff=1;
        nextScan=0;
        probe=Environment.TickCount64+260;
        if (reposition) PositionOnHost(currentHost);
    }

    void DropUsage()
    {
        hostGeneration++;
        usage=null;
        usageOffset=null;
        probe=nextScan=0;
        backoff=1;
    }

    void ProbeFailed(Exception error)
    {
        if (usage!=null) DropUsage();
        probeFailures++;
        probeDenied=error is UnauthorizedAccessException || error.HResult==unchecked((int)0x80070005);
        if (probeDenied) lastParent=null;
        probe=Environment.TickCount64+(probeDenied ? 1000 : 180);
    }

    // Full descendant enumeration may block in the provider. Keep at most one
    // such request outstanding and let the short probes run independently.
    async Task Scan(IntPtr hwnd,Bounds b,DpiScale dpi,int generation)
    {
        scanning=true;
        fullScans++;
        lastScan=Environment.TickCount64;
        nextScan=lastScan+backoff*1000;
        backoff=NextDelay(backoff,false);
        try
        {
            var result=await Task.Run(()=>ScanUsage(hwnd,b,dpi));
            if (!StillCurrent(hwnd,generation,b)) return;
            if (result.Match is {} match) AttachUsage(match);
            else lastParent=result.Parent;
        }
        catch (Exception ex)
        {
            if (StillCurrent(hwnd,generation,b)) ProbeFailed(ex);
        }
        finally { scanning=false; }
    }

    async Task Probe(IntPtr hwnd, Bounds bounds, DpiScale dpi)
    {
        searching=true;
        var generation=hostGeneration;
        var cached=usage;
        var started=Stopwatch.GetTimestamp();
        try
        {
            if (cached!=null)
            {
                var result=await Task.Run(()=>CachedUsage(cached,hwnd,bounds,dpi));
                if (!StillCurrent(hwnd,generation,bounds)) return;
                if (result is {} match) AttachUsage(match);
                else
                {
                    DropUsage();
                    PositionOnHost(hwnd); // Don't await a traversal before restoring the normal ring.
                }
                return;
            }

            quickProbes++;
            var previous=lastCenter;
            var parent=lastParent;
            var quick=await Task.Run(()=>QuickUsage(hwnd,bounds,dpi,previous,parent));
            if (!StillCurrent(hwnd,generation,bounds)) return;
            if (quick.Match is {} found) { AttachUsage(found); return; }
            if (quick.Footer is {} id && (footerId==null || !footerId.SequenceEqual(id)))
            {
                footerId=id;
                // Some providers recreate peers on every frame. Coalesce that churn.
                nextScan=Math.Min(nextScan,lastScan+450);
                backoff=1;
            }
            if (!scanning && Environment.TickCount64>=nextScan) _=Scan(hwnd,bounds,dpi,generation);
        }
        catch (Exception ex)
        {
            if (StillCurrent(hwnd,generation,bounds)) ProbeFailed(ex);
        }
        finally
        {
            lastProbeMs=(long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            searching=false;
        }
    }

    static bool EligibleControl(Rect rect, Bounds bounds, DpiScale dpi)
    {
        if (rect.IsEmpty || rect.Width < 26*dpi.DpiScaleX || rect.Height < 26*dpi.DpiScaleY ||
            rect.Width > 100*dpi.DpiScaleX || rect.Height > 64*dpi.DpiScaleY ||
            rect.Left < bounds.Left || rect.Top < bounds.Top || rect.Right > bounds.Right || rect.Bottom > bounds.Bottom)
            return false;
        return rect.Right <= bounds.Left+320*dpi.DpiScaleX && rect.Top >= bounds.Bottom-300*dpi.DpiScaleY
            || rect.Right <= bounds.Left+500*dpi.DpiScaleX && rect.Top >= bounds.Bottom-64*dpi.DpiScaleY;
    }

    async void InvokeUsage()
    {
        var target = usage;
        var h = currentHost;
        if (target==null || usageOffset is not {} offset || h==IntPtr.Zero) return;
        if (Unavailable(OnCurrentDesktop(h),Cloaked(h))) { Position(); return; }
        var generation=hostGeneration;
        var dpi=VisualTreeHelper.GetDpi(this);
        var screenCenter = PointToScreen(new Point(Width/2,Height/2));
        try
        {
            await Task.Run(() => {
                if (!GetWindowRect(h,out var b) || IsIconic(h) || !IsWindowVisible(h) ||
                    Cloaked(h) ||
                    Validate(target,h,b,dpi) is not {} match || (match.Offset-offset).Length>1 ||
                    Math.Abs(screenCenter.X-b.Left-(match.Offset.X+13)*dpi.DpiScaleX)>2 ||
                    Math.Abs(screenCenter.Y-b.Top-(match.Offset.Y+13)*dpi.DpiScaleY)>2)
                    throw new InvalidOperationException();
                if (!stop.IsCancellationRequested && generation==hostGeneration && p.Overlay) match.Press();
            });
        }
        catch (Exception)
        {
            if (generation!=hostGeneration) return;
            overlayError=true;
            DropUsage();
            Position();
        }
    }
}
