using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;

namespace CodexRing;

// Exercises the production dispatcher and controls with a fixed clock and no live I/O.
sealed partial class RingWindow
{
    static void Check(bool success,string name)
    {
        if (!success) throw new InvalidOperationException(name);
    }

    // Match the Windows desktop client's nested popup button without invoking a live app.
    sealed class UsageGroup : ContentControl
    {
        protected override AutomationPeer OnCreateAutomationPeer()=>new FrameworkElementAutomationPeer(this);
    }

    sealed class UsagePopup : Button
    {
        public int Opens, Closes;
        protected override AutomationPeer OnCreateAutomationPeer()=>new PopupPeer(this);

        sealed class PopupPeer(UsagePopup owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
        {
            public override object? GetPattern(PatternInterface patternInterface) => patternInterface switch
            {
                PatternInterface.Invoke => null,
                PatternInterface.ExpandCollapse => this,
                _ => base.GetPattern(patternInterface)
            };
            public ExpandCollapseState ExpandCollapseState => owner.Opens>owner.Closes ?
                ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
            public void Expand()=>owner.Opens++;
            public void Collapse()=>owner.Closes++;
        }
    }

    string nativeProbeSummary = "";
    async Task CheckNativeWindows()
    {
        settings?.Close();
        int invoked=0;
        var usageButton = new Button { Content="Usage", Width=32,Height=32,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,
            Margin=new(12,0,0,64) };
        usageButton.Click += (_,_)=>invoked++;
        Window Fixture(double width,double height,object? content=null)
        {
            var w = new Window { ShowActivated=false, ShowInTaskbar=true, WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize, Width=width,Height=height,Content=content,
                Title="CodexRing · Test", WindowStartupLocation=WindowStartupLocation.CenterScreen };
            w.Show();
            w.UpdateLayout();
            return w;
        }
        var first=Fixture(520,420,usageButton);
        var second=Fixture(550,430);
        var helper=Fixture(275,205);
        try
        {
            var h = new WindowInteropHelper(first).Handle;
            var other = new WindowInteropHelper(second).Handle;
            discovery=Now.AddHours(1);
            codexIds=[Environment.ProcessId];
            // Explorer associates new windows with a virtual desktop asynchronously.
            var selected=FindHost();
            for (int i=0; selected==IntPtr.Zero && i<20; i++)
            {
                await Task.Delay(50);
                selected=FindHost();
            }
            Check(selected==other || selected==h,"W04 main window");
            second.WindowState=WindowState.Minimized;
            await Task.Delay(150);
            Check(FindHost()==h,"W04 minimized and helper");
            Check(GetWindowRect(h,out var b),"W08 target bounds");
            var dpi = VisualTreeHelper.GetDpi(first);
            var button = await Task.Run(()=>AutomationElement.FromHandle(h).FindFirst(
                TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)));
            Check(button!=null,"W08 native button");
            await Task.Run(()=> {
                Check(Validate(button!,other,b,dpi)==null,"W08 wrong parent");
                var valid=Validate(button!,h,b,dpi);
                Check(valid.HasValue,"W08 native validation");
                valid!.Value.Press();
            });
            await Task.Delay(150);
            Check(invoked==1,"W08 real invoke");
            var cached = await Task.Run(()=>CachedUsage(button!,h,b,dpi));
            Check(cached?.Button==button && fullScans==0 && cacheHits==1,"W09 cached probe");
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i=1; i<=8; i++)
            {
                first.Left+=2;
                first.UpdateLayout();
                Check(GetWindowRect(h,out b),"W10 move");
                cached = await Task.Run(()=>CachedUsage(button!,h,b,dpi));
                Check(cached?.Button==button && fullScans==0,"W10 cached movement");
            }
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            nativeProbeSummary = $"8 moves, {cacheHits-1} cached lookups, {fullScans} full scans, {elapsed.TotalMilliseconds:0} ms";
            usageButton.Content="用量";
            usageButton.UpdateLayout();
            await Task.Delay(100);
            Check(await Task.Run(()=>Validate(button!,h,b,dpi)!=null),"W08 localized control");
            p.Ring=p.Follow=true;
            p.HideMissing=p.Overlay=false;
            p.FollowX=1;
            p.FollowY=0;
            Draw();
            PositionOnHost(FindHost());
            UpdateLayout();
            var ringHandle=new WindowInteropHelper(this).Handle;
            Check(GetWindowRect(ringHandle,out var before) && IsVisible && currentHost==h,"W04 visible ring");
            Check(!Topmost && GetWindow(h,3)==ringHandle,"W05 normal ring directly above host");
            first.Left-=28;
            first.Top+=14;
            first.UpdateLayout();
            PositionOnHost(FindHost());
            UpdateLayout();
            Check(GetWindowRect(h,out var moved),"W05 host moved");
            Check(GetWindowRect(ringHandle,out var after),"W05 ring moved");
            int dx=moved.Left-b.Left, dy=moved.Top-b.Top;
            Check(dx!=0 && dy!=0 && Math.Abs(after.Left-before.Left-dx)<=1 &&
                Math.Abs(after.Top-before.Top-dy)<=1,"W05 physical follow");
            nativeProbeSummary+=$"\nHost delta ({dx},{dy}) px, ring delta ({after.Left-before.Left},{after.Top-before.Top}) px";

            async Task RefreshOverlay()
            {
                probe=nextScan=0;
                PositionOnHost(h);
                for (int i=0; (searching || scanning) && i<100; i++) await Task.Delay(25);
                Check(!searching && !scanning,"W08 probe timeout");
                PositionOnHost(h);
                UpdateLayout();
            }
            p.Overlay=true;
            await RefreshOverlay();
            Check(overlayActive && Width==26 && Height==26,"W08 overlay size");
            var center=usageButton.PointToScreen(new Point(usageButton.ActualWidth/2,usageButton.ActualHeight/2));
            Check(GetWindowRect(ringHandle,out var covered),"W08 overlay bounds");
            var error=new Point((covered.Left+covered.Right)/2.0,(covered.Top+covered.Bottom)/2.0)-center;
            Check(error.Length<=2,"W08 overlay center");
            // Route mouse events inside the fixture without moving the user's pointer.
            void MouseEvent(RoutedEvent kind,MouseButton which) =>
                RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,which) { RoutedEvent=kind });
            void LeftClick()
            {
                MouseEvent(MouseLeftButtonDownEvent,MouseButton.Left);
                MouseEvent(MouseLeftButtonUpEvent,MouseButton.Left);
            }
            LeftClick();
            for (int i=0; invoked==1 && i<100 && !overlayError; i++) await Task.Delay(25);
            await Task.Delay(100);
            Check(invoked==2 && !overlayError && panel==null,"W08 ring invokes once, no local panel");
            nativeProbeSummary+=$"\nOverlay {covered.Right-covered.Left}x{covered.Bottom-covered.Top} px, center error {error.Length:0.##} px, ring press invoked once";
            MouseEvent(MouseRightButtonUpEvent,MouseButton.Right);
            Check(activeMenu?.IsOpen==true && invoked==2,"W08 right-click menu");
            face.CloseMenu!.Invoke();
            for (int i=0; menuOpen && i<20; i++) await Task.Delay(50);
            Check(!menuOpen,"W08 close menu");
            usageButton.Visibility=Visibility.Collapsed;
            first.UpdateLayout();
            b=moved;
            Check(await Task.Run(()=>Validate(button!,h,b,dpi)==null),"W08 collapsed sidebar");
            await RefreshOverlay();
            Check(!overlayActive && Width==p.Size && usage==null,"W08 release overlay");
            usageButton.Visibility=Visibility.Visible;
            usageButton.Width=44;
            first.UpdateLayout();
            Check(await Task.Run(()=>Validate(button!,h,b,dpi)!=null),"W08 restored control");
            await RefreshOverlay();
            Check(overlayActive && Width==26,"W08 reattach overlay");
            usageButton.IsEnabled=false;
            Check(await Task.Run(()=>Validate(button!,h,b,dpi)==null),"W08 disabled control");
            // Same live peer and rectangle, now an actionable update button.
            usageButton.Content="可更新";
            usageButton.IsEnabled=true;
            first.UpdateLayout();
            Check(await Task.Run(()=>Validate(button!,h,b,dpi)==null),"W08 replaced control");
            LeftClick();
            for (int i=0; !overlayError && i<100; i++) await Task.Delay(25);
            Check(overlayError && invoked==2 && usage==null,"W08 refuse stale click");
            nativeProbeSummary+="\nRight-click menu, detach, reattach and stale click rejection passed";
            var popup=new UsagePopup { Content="用量", Width=36,Height=36,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,
                Margin=new(12,0,0,64) };
            FrameworkElement nested=popup;
            for (int i=0;i<20;i++)
                nested=new UsageGroup { Content=nested,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    VerticalContentAlignment=VerticalAlignment.Stretch };
            first.Content=nested;
            first.UpdateLayout();
            await RefreshOverlay();
            Check(overlayActive && usage!=null && Width==26,"W08 nested popup overlay");
            var target=usage!;
            await Task.Run(()=>{
                int depth=0;
                for (var at=target;at!=null && at.Current.NativeWindowHandle!=h.ToInt64() && depth<64;
                    at=TreeWalker.RawViewWalker.GetParent(at)) depth++;
                Check(depth>=16 && depth<64 && !target.TryGetCurrentPattern(InvokePattern.Pattern,out _) &&
                    target.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out _),"W08 popup fixture depth and pattern");
                Check(Validate(target,other,b,dpi)==null,"W08 popup wrong owner");
            });
            LeftClick();
            for (int i=0; popup.Opens==0 && i<100 && !overlayError; i++) await Task.Delay(25);
            Check(popup.Opens==1 && popup.Closes==0 && !overlayError && panel==null,"W08 expand popup once");
            LeftClick();
            for (int i=0; popup.Closes==0 && i<100 && !overlayError; i++) await Task.Delay(25);
            Check(popup.Opens==1 && popup.Closes==1 && !overlayError,"W08 collapse popup once");
            nativeProbeSummary+="\nDeep expand-only popup: owner, overlay, expand and collapse passed";
            await CheckOverlayRecovery(first,LeftClick,()=>MouseEvent(MouseRightButtonUpEvent,MouseButton.Right));
            p.Overlay=false;
            first.WindowState=WindowState.Minimized;
            await Task.Delay(150);
            Check(FindHost()==IntPtr.Zero && hiddenHost,"W06 minimized");
            PositionOnHost(FindHost());
            Check(!IsVisible,"W06 hide on minimize");
            first.WindowState=WindowState.Normal;
            await Task.Delay(150);
            PositionOnHost(FindHost());
            Check(IsVisible && currentHost==h && Width==p.Size,"W06 restore after minimize");
            first.Close();
            second.Close();
            Check(FindHost()==IntPtr.Zero && !hiddenHost,"W06 closed");
            var restarted=Fixture(540,440);
            try
            {
                for (int i=0; FindHost()==IntPtr.Zero && i<20; i++) await Task.Delay(50);
                Check(FindHost()==new WindowInteropHelper(restarted).Handle,"W04 replacement window");
            }
            finally { restarted.Close(); }
            Check(CanCelebrate(true,false,false,0) && !CanCelebrate(false,false,false,0) &&
                !CanCelebrate(true,true,false,0) && !CanCelebrate(true,false,false,1),"N07 motion and duplicates");
            if (SystemParameters.ClientAreaAnimation)
            {
                PlayCelebration(new Rect(first.Left,first.Top,128,96));
                var window=celebrations.Single();
                var styles=(long)GetWindowStyle(new WindowInteropHelper(window).Handle,-20);
                Check((styles&0x08000020)==0x08000020 && !window.IsHitTestVisible,"N07 nonactivating click-through");
                await Task.Delay(3250);
                for (int i=0; celebrations.Count!=0 && i<20; i++) await Task.Delay(50);
                Check(celebrations.Count==0 && !window.IsVisible && ((Canvas)window.Content).Children.Count==0,"N07 animation release");
                PlayCelebration(new Rect(first.Left,first.Top,128,96));
                DismissCelebration();
                Check(celebrations.Count==0,"N07 early dismissal");
            }
        }
        finally
        {
            if (first.IsVisible) first.Close();
            if (second.IsVisible) second.Close();
            helper.Close();
            discovery=default;
            codexIds=[];
        }
    }

    void CheckPositioning()
    {
        string[] roots=[@"C:\fixture\OpenAI.Codex_1",@"D:\fixture\OpenAI.Codex_2"];
        Check(PackagedHost(@"D:\fixture\OpenAI.Codex_2\app\CHATGPT.exe",roots) &&
            !PackagedHost(@"D:\fixture\OpenAI.ChatGPT_2\app\ChatGPT.exe",roots) &&
            !PackagedHost(@"C:\fixture\OpenAI.Codex_1\app\resources\ChatGPT.exe",roots) &&
            !PackagedHost(null,roots),"W04 registered Codex desktop host");
        var display = new System.Drawing.Rectangle(-1920,0,1920,1080);
        var b = new Bounds {Left=-1920,Right=0,Top=0,Bottom=1080};
        Check(CoversScreen(b,display),"W03 fullscreen");
        var saved = (p.FreeU,p.FreeV,Width);
        (p.FreeU,p.FreeV,Width) = (.25,.75,64);
        var left = LogicalArea(display,new DpiScale(1.5,1.5));
        var primary = LogicalArea(new(0,0,1920,1040),new DpiScale(1,1));
        Check(FreeAnchor(left,false)==new Point(-992,508),"W03 negative 150%");
        fullscreenPoint = new(-600,420);
        Check(FreeAnchor(left,true)==fullscreenPoint && FreeAnchor(primary,false)==new Point(448,748) &&
            FreeAnchor(left,false)==new Point(-992,508),"W03 fullscreen, unplug and restore 100/150%");
        fullscreenPoint=null;
        (p.FreeU,p.FreeV,Width) = saved;
        Check(Unavailable(false,false) && Unavailable(true,true) && Unavailable(null,true) &&
            !Unavailable(null,false) && !Unavailable(true,false),"W06 desktop and DWM fallback");
        b.Bottom=1040;
        Check(!CoversScreen(b,display) && IsContent(b,1.5,false,false) && !IsContent(b,1,true,false) &&
            !IsContent(b,1,false,true),"W03/W04 maximized and helper");
        Check(!IsContent(new Bounds{Right=470,Bottom=460},1.5,false,false),"W04 scale");
        Check(HideForHost(false,true,false,true) && !HideForHost(false,true,false,false) &&
            HideForHost(false,true,true,false) && HideForHost(true,false,false,false),"W06 hidden and closed");
        Check(UsageName("  Rate Limits ") && UsageName("用量") && UsageName("使用量") && UsageName("사용량") &&
            !UsageName("Usage settings") && !UsageName("额度明细"),"W08 exact button name");
        // Same footer and non-primary display cases as macos/Tests/QuotaCoreTests/UsageOverlayTests.swift.
        foreach (double scale in new[] { 1, 1.5, 2 })
        foreach (var (x,y) in new[] { (0,0), (2560,-400), (-1920,200) })
        {
            var frame = new Bounds { Left=(int)(x*scale), Top=(int)(y*scale),
                Right=(int)((x+2304)*scale), Bottom=(int)((y+1296)*scale) };
            var dpi = new DpiScale(scale,scale);
            var footer = new Rect(frame.Left+318*scale,frame.Bottom-41*scale,37*scale,36*scale);
            Check(EligibleControl(footer,frame,dpi),"R05 valid footer control");
            var followArea=new Rect(frame.Left/scale,frame.Top/scale,800,532);
            Check(FollowOrigin(followArea,followArea,76,.55,1,true)==Travel(followArea,76).TopRight,"T09 safe default");
            foreach (var safe in new[]{(.9,1.0),(.55,.5)})
                Check(FollowOrigin(followArea,followArea,76,safe.Item1,safe.Item2,true)==
                    FollowOrigin(followArea,followArea,76,safe.Item1,safe.Item2,false),"T09 safe position unchanged");
            footer.Offset(37*scale,-80*scale);
            Check(!EligibleControl(footer,frame,dpi),"R05 chat outside footer");
        }
        int back=1;
        foreach(int nextDelay in new[]{2,4,8,15,15}) { back=NextDelay(back,false); Check(back==nextDelay,"W09 retry"); }
        Check(NextDelay(back,true)==1,"W09 recovery");
        Check(FreeOrigin(new Rect(-1920,0,1920,1040),64,new Point(1280,-5))==new Point(-64,0),"W03 clamping");
        var old=(Left,Top,p.X,p.Y,p.FollowX,p.FollowY,p.Motion);
        p.X=120; p.Y=230;
        host=new Rect(-800,20,600,500);
        var area=Travel(host.Value,Width);
        Left=area.Left+area.Width*.5;
        Top=area.Bottom;
        Remember();
        Check(p.X==120 && p.Y==230 && Math.Abs(p.FollowX-.5)<.01 && p.FollowY==1,"W05 anchor isolation");
        host=null;
        p.Motion=false;
        foreach(int size in new[]{26,32,56,64,76})
        foreach(int side in new[]{0,1,2,3})
        {
            p.Size=size;
            edge=side;
            Slide(true);
            Check(size-Math.Abs(slide.X)-Math.Abs(slide.Y)==(size<=32 ? 8:14) &&
                slide.X*(side==0 ? -1:1)>=0 && slide.Y*(side==2 ? -1:1)>=0,"W01 tucked handle");
            menuOpen=true;
            ScheduleTuck();
            Check(!tucked && !tuckTimer.IsEnabled && slide.X==0 && slide.Y==0,"W02 menu reveal");
            menuOpen=false;
        }
        Check(tuckTimer.Interval.TotalMilliseconds==850,"W02 delay");
        p.Size=64;
        edge=-1;
        (Left,Top,p.X,p.Y,p.FollowX,p.FollowY,p.Motion)=old;
        p.Overlay=true;
        overlayActive=true;
        Draw();
        Check(Width==26 && !p.Locked && !p.Follow,"W07 overlay size");
        overlayActive=p.Overlay=false;
        Draw();
        Check(Width==64 && !p.Locked && !p.Follow,"W07 restore");
    }

    void CheckRings()
    {
        var original = data;
        var hoursSetting = p.Hours;
        var theme = p.Theme;
        foreach (var mode in new[] {1,2})
        {
            p.Theme=mode;
            SetTheme();
            var colors = new[]{69.99,70,79.99,80,89.99,90,100}.Select(v=>Hue(v).ToString()).ToArray();
            Check(colors.Distinct().Count()==4 && colors[1]==colors[2] && colors[3]==colors[4] && colors[5]==colors[6],"U07 thresholds");
            foreach (int size in new[]{26,32,56,64,76})
            foreach (bool dual in new[]{false,true})
            {
                p.Size=size;
                p.Week=dual;
                p.Hours=true;
                data=new(new(){["codex"]=[new(10080,100,null),new(300,0,null)]},"","",0,[]);
                Draw();
                var layout=(Grid)face.Children[0];
                var drawing=(DrawingGroup)((DrawingImage)((Image)layout.Children[0]).Source).Drawing;
                var paths = drawing.Children.OfType<GeometryDrawing>().Where(d=>d.Pen != null).ToArray();
                Check(paths.Length==(dual ? 4 : 3) && layout.Width==size && Math.Abs(paths[1].Pen.Thickness -
                    (size<=32 ? dual ? 1.25:2 : dual ? 2:Math.Max(2.6,size*.048)))<.01,"U06 ring widths");
                var text = Descendants<TextBlock>(layout).Select(t=>t.Text).ToArray();
                Check(text[0]==(dual ? "0" : "100")+(size>32 ? "%" : "") &&
                    (size<=32 ? text.Length==1 : text[1]==L(dual ? "ring.caption.week" : "ring.caption.fiveHours",Metric)),
                    "U06 captions");
            }
        }
        p.Week=true;
        p.Hours=hoursSetting;
        data=original;
        p.Theme=theme;
        p.Size=64;
        SetTheme();
        foreach (bool used in new[]{true,false})
        {
            p.Used=used;
            var centerSetting=p.Center;
            foreach (var (week,hours,center,prefix) in new[] {
                (true,false,0,""), (false,true,1,"5h"), (true,true,0,"周"),
                (true,true,1,"5h"), (true,true,2,"5h") })
            {
                p.Week=week;
                p.Hours=hours;
                p.Center=center;
                Draw();
                if (center==2) Check(FocusRow is {} focus && HoverText().Contains(L("ring.hover.center",Period(focus))),
                    "U08 automatic center tooltip");
                Check(Descendants<TextBlock>(face).Last().Text==prefix+(used ? "已用" : "剩余"),"U06 period caption");
            }
            p.Week=true;
            p.Hours=hoursSetting;
            p.Center=centerSetting;
            Draw();
            if (used) SavePreview(this,"ring-used");
            var drawing=(DrawingGroup)((DrawingImage)((Image)((Grid)face.Children[0]).Children[0]).Source).Drawing;
            var arcs=drawing.Children.OfType<GeometryDrawing>().Where(d=>d.Geometry is StreamGeometry).ToArray();
            Check(arcs.Length==2 && arcs[0].Pen.Brush.ToString()==Hue(38).ToString() &&
                arcs[1].Pen.Brush.ToString()==Hue(77).ToString(),"U07 independent arcs");
            for (int i=0;i<arcs.Length;i++)
            {
                var arc = arcs[i];
                double r = 27.5-4*i;
                Point Sample(double sign) => new(32+sign*r*Math.Sin(.3),32-r*Math.Cos(.3));
                Check(arc.Geometry.StrokeContains(arc.Pen,Sample(used ? 1:-1)) &&
                    !arc.Geometry.StrokeContains(arc.Pen,Sample(used ? -1:1)),"U07 sweep");
            }
            string description = System.Windows.Automation.AutomationProperties.GetName(face);
            Check(description.Contains(L(used ? "a11y.clockwise" : "a11y.counterclockwise")) &&
                description.Contains(Beijing(data.Cards[0])) && ToolTipService.GetInitialShowDelay(face)==350,"U08 description");
        }
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(face);
        Check(peer?.GetAutomationControlType()==System.Windows.Automation.Peers.AutomationControlType.Button &&
            peer is System.Windows.Automation.Provider.IInvokeProvider && peer is System.Windows.Automation.Provider.IExpandCollapseProvider,
            "U08 button actions");
    }

    async Task CheckRingActions()
    {
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(face);
        var actions = (System.Windows.Automation.Provider.IExpandCollapseProvider)peer;
        dismissed=default;
        ((System.Windows.Automation.Provider.IInvokeProvider)peer).Invoke();
        await Dispatcher.InvokeAsync(()=>{}, System.Windows.Threading.DispatcherPriority.Background);
        Check(panel!=null && compact,"U08 invoke panel");
        actions.Expand();
        await Dispatcher.InvokeAsync(()=>{}, System.Windows.Threading.DispatcherPriority.Background);
        Check(panel==null && activeMenu?.PlacementTarget==face &&
            actions.ExpandCollapseState==ExpandCollapseState.Expanded,"U08 anchored menu");
        actions.Collapse();
        await Dispatcher.InvokeAsync(()=>{}, System.Windows.Threading.DispatcherPriority.Background);
        for (int i=0; menuOpen && i<20; i++) await Task.Delay(50);
        Check(!menuOpen && actions.ExpandCollapseState==ExpandCollapseState.Collapsed,"U08 collapse");
        dismissed=default;
    }

    void CheckPanelResetTimes()
    {
        var original = testTime;
        Check(Preferences.Decode("""{"Absolute":true,"Size":56}""").Size==56,"Ignore old reset option");
        p.Theme=2;
        SetTheme();
        var end=Slots.Single().Reset!.Value;
        foreach (var source in new Window?[]{null,this})
        {
            testTime=original;
            string hint=L("reset.countdown",Duration(end-Now));
            Check(HoverText().Contains(hint) && RingDescription(Slots,FocusRow).Contains(hint),
                "Always count down in ring tooltip and description");
            dismissed=default;
            TogglePanel(source);
            var expected = source==null ? L("reset.at",Beijing(end)) : L("reset.countdown",Duration(end-Now));
            var text=Descendants<TextBlock>(details!).Single(t=>t.Text==expected);
            var color=text.Foreground;
            Check(color.ToString()==PanelSecondary.ToString(),"Natural reset neutral color");
            if (compact) SavePreview((FrameworkElement)panel!.Content,"ring-countdown",2);
            void At(TimeSpan left,string value)
            {
                testTime=end-left;
                PanelTick();
                Check(text.Text==value && text.Foreground==color,"Natural reset "+source?.Title+" "+left);
            }
            var day=TimeSpan.FromDays(1);
            At(day,compact ? L("reset.countdown",Duration(day)) : L("reset.at",Beijing(end)));
            var shortTime=day-TimeSpan.FromSeconds(1);
            At(shortTime,L("reset.countdown",Duration(shortTime,true)));
            if (!compact) SavePreview((FrameworkElement)panel!.Content,"tray-countdown",2);
            At(TimeSpan.FromSeconds(30),L("reset.countdown",Duration(TimeSpan.FromSeconds(30),!compact)));
            At(TimeSpan.Zero,L("reset.waiting"));
            panel!.Close();
        }
        testTime=original;
        dismissed=default;
    }

    void CheckPanels()
    {
        string[] Lines() => Descendants<TextBlock>(details!).Select(t=>t.Text).ToArray();
        var old = data;
        testTime = Now;
        data = new(new() { ["codex"] = [new(10080,38,Now.AddDays(3)),new(300,77,null)] },
            "","",5,[Now.AddHours(168),Now.AddHours(72),Now.AddHours(24),Now,Now.AddHours(169)]);
        SetDebug(true);
        var baseline = Now;
        foreach (var source in new Window?[] {null,this})
        {
            testTime = baseline;
            dismissed = default;
            TogglePanel(source);
            Check(compact == (source != null) && Lines().Contains(L("status.debug")),"D02 badge");
            var cards = Descendants<TextBlock>(details!).Where(t=>t.Text.StartsWith("◷")).ToArray();
            Check(cards.Length == 5 && cards[2].Text.Contains(Duration(TimeSpan.FromHours(24),true)) &&
                cards[3].Text.Contains(L("cards.expired")) &&
                cards.Select(t=>t.Foreground.ToString()).SequenceEqual(
                    new[]{PanelHue(72),PanelHue(85),PanelHue(95),PanelHue(95),PanelSecondary}.Select(b=>b.ToString())),"T07 rolling boundaries");
            var end = All[1].Reset;
            string FiveHourLabel() => L("reset.countdown",Duration(end!.Value-Now,!compact));
            var before = FiveHourLabel();
            Check(HoverText().Contains(ResetText(All[1])),"D01 initial tooltip");
            var first = details!.Children[0];
            panel!.MaxHeight=210;
            panel.UpdateLayout();
            var viewer=Descendants<ScrollViewer>((FrameworkElement)panel.Content).First();
            viewer.ScrollToEnd();
            panel.UpdateLayout();
            double offset = viewer.VerticalOffset;
            Check(offset>0,"U10 scroll fixture");
            Check(Lines().Contains(before),"D01 initial");
            for (int i=0;i<60;i++) { testTime = Now.AddSeconds(1); PanelTick(); }
            panel.UpdateLayout();
            Check(Math.Abs(offset-viewer.VerticalOffset)<1,"U10 retained scroll");
            Check(All[1].Reset == end && !Lines().Contains(before) && Lines().Contains(FiveHourLabel()) &&
                HoverText().Contains(ResetText(All[1])) && first == details.Children[0],"D01/U10 +60s");
        }
        TogglePanel(this);
        Check(panel==null && clockUpdates.Count==0,"U04 same anchor closes");
        dismissed=default;
        SetDebug(false);
        data=old;
        testTime=null;
        status="status.available";
        received=Now.AddSeconds(-301);
        TogglePanel(null);
        Check(!Lines().Any(s=>s.StartsWith("◷")),"T07 stale");
        panel!.Close();
        received=Now;
        dismissed=default;
        var work = new Rect(-1920,-250,1920,1080);
        foreach (int x in new[]{-1920,-64})
        foreach (int y in new[]{-250,766})
        {
            var ring = new Rect(x,y,64,64);
            var frame = new Rect(PanelOrigin(work,ring,null,266,348),new Size(266,348));
            Check(work.Contains(frame) && !ring.IntersectsWith(frame),"U04 panel bounds");
        }
        var entries = MakeMenu().Items.OfType<MenuItem>().ToArray();
        Check(entries.Select(i=>i.Header).SequenceEqual(new[]{L("menu.refreshNow"),L("menu.pin"),L("menu.hideRing"),
            L("common.settings"),L("menu.quit")}),"U09 order");
        busy=true;
        p.Overlay=true;
        var disabled = MakeMenu().Items.OfType<MenuItem>().ToArray();
        Check(!disabled[0].IsEnabled && !disabled[1].IsEnabled && disabled[1].IsChecked,"U09/W07 disabled");
        busy=p.Overlay=false;
        Apply();
    }

    void CheckMeter()
    {
        foreach (bool isUsed in new[]{false,true})
        foreach (int ticks in new[]{0,1,2})
        {
            p.Used=isUsed;
            p.Ticks=ticks;
            var bar = Meter(isUsed ? 80 : 20,80,5,()=>new(.3,null),true);
            bar.Measure(new Size(200,8));
            bar.Arrange(new Rect(0,0,200,8));
            bar.UpdateLayout();
            var marks = (Canvas)bar.Children[1];
            var marker = (FrameworkElement)marks.Children[marks.Children.Count-1];
            Check(marks.Children.Count == (ticks==0 ? 1 : 5) && marker.Visibility == Visibility.Visible &&
                Math.Abs(Canvas.GetLeft(marker)+marker.Width/2-(isUsed ? 60:140)) < .01 &&
                bar.ColumnDefinitions[0].Width.Value == (isUsed ? 80 : 20),"T04 mirrored meter");
            clockUpdates.Clear();
        }
        p.Used=false;
        p.Ticks=1;
    }

    void CheckSettingsState()
    {
        foreach (var language in codes)
        {
            p.Language=language;
            Translate();
            for (page=0;page<pages.Length;page++)
            {
                BuildPage();
                settings!.UpdateLayout();
                Check(!Descendants<TextBlock>(body).Any(t=>t.Text.Contains("macOS") ||
                    t.Text==L("settings.ring.overlay.accessibilitySettings") ||
                    t.Text==L("settings.ring.overlay.permission") ||
                    t.Text.StartsWith("settings.",StringComparison.Ordinal)),"S05 Windows UI "+language+" "+page);
            }
            page=5;
            BuildPage();
            Check(settings!.Title==L("settings.windowTitle") &&
                MakeMenu().Items.OfType<MenuItem>().First().Header.ToString()==L("menu.refreshNow") &&
                !L("a11y.ring.presentation","1","2","3","4","5").Contains('@') &&
                !Duration(TimeSpan.FromMinutes(5)).Contains('@'),"S05 language "+language);
        }
        p.Language="zh-Hans";
        Translate();
        Check(Preferences.Legacy(1,-700,20) is {Used:true,X:-700,Y:20},"S04 legacy");
        var corrupted = Preferences.Decode("""{"Language":"bad","Theme":12,"Size":-1,"X":-1050.5,"Hours":true,"CardLead":60}""");
        Check(corrupted.Language=="" && corrupted.Theme==0 && corrupted.Size==64 && corrupted.X==-1050.5 &&
            corrupted.Hours && corrupted.CardLead==30 && Preferences.Decode("{bad").Week,"S04 recovery");
        const string exe = @"C:\My Files\CodexRing.exe";
        Check(Startup(null,exe,null)=="login.disabled" && Startup("\""+exe+"\"",exe,[2])=="loginRegistered" &&
            Startup(exe,exe,[3])=="loginBlocked" && Startup(exe,exe,[99])=="login.unknown" &&
            Startup("missing",exe,null)=="loginMoved","S03 registration");
        string? entry = null;
        Check(WriteStartup(true,exe,v=>entry=v,()=>entry) && entry=="\""+exe+"\"" &&
            Startup(entry,exe+".moved",null)=="loginMoved","S03 quoted path and relocation");
        Check(!WriteStartup(false,exe,_=>throw new UnauthorizedAccessException(),()=>entry) &&
            !WriteStartup(false,exe,_=>{},()=>entry) && entry!=null,"S03 denied and ignored unregister");
        Check(WriteStartup(false,exe,v=>entry=v,()=>entry) && entry==null &&
            !WriteStartup(true,null,v=>entry=v,()=>entry) &&
            !WriteStartup(true,exe,_=>throw new UnauthorizedAccessException(),()=>entry),"S03 unregister and denied register");
        var temporary = NotificationIcon();
        Draw();
        Check(temporary!=tray && temporary!=hoursTray && NotificationIcon()==temporary &&
            iconExpiry.IsEnabled && !tray.Visible && !hoursTray.Visible,"N06 overlapping temporary notifications");
        ReleaseTemporaryIcon();
        Check(!iconExpiry.IsEnabled && temporaryIcon==null,"N06 temporary cleanup");
        Check(Notifications(0,5)=="notificationsDisabled" && Notifications(1,5)=="notificationsReady" &&
            Notifications(null,6)=="notificationsQuiet" && Notifications(null,0)=="login.unknown","N06 status");
        page = 2;
        var savedOverlay=(p.Overlay,currentHost,overlayActive,overlayError,probeDenied);
        (p.Overlay,currentHost,overlayActive,overlayError,probeDenied)=(true,new IntPtr(1),true,false,false);
        BuildPage();
        Check(overlayText?.Text==L("login.enabled") && overlayText.ToolTip==null &&
            overlayRetry?.Visibility==Visibility.Collapsed,"W08 hide retry on successful overlay");
        overlayActive=false;
        UpdateStatus();
        Check(overlayRetry?.Visibility==Visibility.Visible,"W08 show retry after loss");
        overlayActive=true;
        UpdateStatus();
        Check(overlayRetry?.Visibility==Visibility.Collapsed,"W08 hide retry after recovery");
        (p.Overlay,currentHost,overlayActive,overlayError,probeDenied)=savedOverlay;
        System.Windows.Controls.Primitives.ButtonBase Control(string key) => Descendants<System.Windows.Controls.Primitives.ButtonBase>(body).Single(b =>
            System.Windows.Automation.AutomationProperties.GetName(b)==L(key));
        p.Week = false;
        BuildPage();
        Check(!Control("period.fiveHours.quota").IsEnabled && Control("period.week.quota").IsEnabled &&
            Descendants<TextBlock>(body).Any(t=>t.Text==L("settings.ring.center.automatic",L("period.fiveHours.quota"))),"S02 hours");
        p.Week = true;
        p.Hours = false;
        BuildPage();
        Check(!Control("period.week.quota").IsEnabled && Control("period.fiveHours.quota").IsEnabled,"S02 week");
        p.Hours = true;
        BuildPage();
        Check(Descendants<RadioButton>(body).Count()==3 && Descendants<RadioButton>(body).Count(b=>b.IsChecked==true)==1,"S02 both");
        var toggle = Control("period.week.quota");
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(toggle);
        Check(peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle) is
            System.Windows.Automation.Provider.IToggleProvider { ToggleState: ToggleState.On } &&
            toggle.Focusable && AutomationProperties.GetAutomationId(toggle)=="period.week.quota","S06 toggle pattern");
        Check(Descendants<Button>(nav).All(b => AutomationProperties.GetName(b).Length>0),"S06 nav labels");
        var savedUpdates=(p.Updates,checking,updateStatus);
        page=6;
        p.Updates=false;
        BuildPage();
        var actions=Descendants<Button>(body).Select(b=>AutomationProperties.GetAutomationId(b)).ToArray();
        Check(actions.SequenceEqual(new[]{"about.icon","about.projectHome","updates.check"}) &&
            Descendants<TextBlock>(body).Any(t=>t.Text==L("about.version",Version)) &&
            !Descendants<TextBlock>(body).Any(t=>t.Text==L("about.windowTitle")),"S09 about content");
        bool HasInstall()=>Descendants<System.Windows.Controls.Primitives.ToggleButton>(body)
            .Any(b=>AutomationProperties.GetAutomationId(b)=="updates.automaticInstall");
        Check(HasInstall()==SupportsInstall && (!HasInstall() || !Control("updates.automaticInstall").IsEnabled),
            "S09 automatic install depends on checking");
        p.Updates=true;
        BuildPage();
        Check(HasInstall()==SupportsInstall && (!HasInstall() || Control("updates.automaticInstall").IsEnabled),
            "S09 signed updates only");
        offered=new Updates.Release(new Version(1,2,4),true);
        UpdateStatus();
        Check(UpdateActionLabel==L(SupportsInstall ? "installUpdate":"updates.check"),"S09 manual installation");
        offered=null;
        staged=new Version(1,2,4);
        UpdateStatus();
        Check(checkUpdateButton?.Content?.ToString()==L("restartUpdate"),"S09 restart after verified upgrade");
        staged=null;
        checking=true;
        updateStatus=L("common.refreshing");
        UpdateStatus();
        Check(checkUpdateButton?.IsEnabled==false && updateText?.Text==updateStatus,"S09 checking");
        (p.Updates,checking,updateStatus)=savedUpdates;
        page = 5;
        var alertPrefs=(p.Prediction,p.Expiry,p.Lead,p.CardLead,p.Confetti);
        p.Alerts=p.Confetti=false;
        BuildPage();
        Check(!Descendants<Button>(body).Any(b=>AutomationProperties.GetAutomationId(b)=="card.plus" ||
            b.Content?.ToString()==L("settings.alerts.confetti.preview")),"N06 hidden options");
        p.Alerts=p.Prediction=p.Expiry=p.Confetti=true;
        p.Lead=60;
        p.CardLead=1;
        BuildPage();
        Button Step(string id)=>Descendants<Button>(body).Single(b=>AutomationProperties.GetAutomationId(b)==id);
        Check(!Step("card.minus").IsEnabled && Step("card.plus").IsEnabled &&
            Descendants<TextBlock>(body).Any(t=>t.Text==L("unit.hours",1)),"N06 lead units and lower limit");
        p.CardLead=30;
        BuildPage();
        Check(Step("card.minus").IsEnabled && !Step("card.plus").IsEnabled,"N06 upper limit");
        (p.Prediction,p.Expiry,p.Lead,p.CardLead,p.Confetti)=alertPrefs;
        BuildPage();
        Check(Descendants<Button>(body).Any(b=>b.Content?.ToString()==L("settings.alerts.notificationSettings")),"N06 settings");
        highContrast = true;
        BuildPage();
        Draw();
        Check(Back==SystemColors.WindowBrush && Ink==SystemColors.WindowTextBrush &&
            Hue(99)==Ink && ((Border)((ContentControl)Control("settings.alerts.toggle")).Content).Background==
            SystemColors.HighlightBrush,"S06 contrast");
        SetTheme();
        Draw();
        p.Alerts = false;
        page = 0;
        BuildPage();
    }

    static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject
    {
        foreach (var item in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (item is T found) yield return found;
            foreach (var nested in Descendants<T>(item)) yield return nested;
        }
    }

    async Task CheckQueries()
    {
        var saved = data;
        testTime = Now;
        last = default;
        async Task Fails(Exception error,string key)
        {
            var previous = last;
            testFetch = _ => Task.FromException<Snapshot>(error);
            await Refresh();
            Check(last == previous && State == L(key) && Live.Length == 0,"F04 "+key);
        }
        await Fails(new FileNotFoundException(),"status.missingCLI");
        testFetch = _ => Task.FromResult(saved);
        await Refresh();
        Check(last == Now,"F04 success");
        testTime = Now.AddSeconds(5);
        await Fails(new UnauthorizedAccessException(),"signedOut");
        await Fails(new IOException(),"status.connection");
        await Fails(new InvalidDataException(),"status.protocolError");
        await Fails(new OperationCanceledException(),"status.timeout");
        testFetch = _ => Task.FromResult(Snapshot.Empty);
        await Refresh();
        Check(State == L("status.noData"),"F04 empty");
        testFetch = _ => Task.FromResult(new Snapshot(new(){["codex"]=[new(300,77,Now)]},"","",0,[]));
        await Refresh();
        Check(State == L("status.expired"),"F04 expiry");
        testFetch = _ => Task.FromResult(saved);
        await Refresh();
        int requests = 0;
        CancellationToken captured = default;
        var held = new TaskCompletionSource<Snapshot>();
        testFetch = token => { requests++; captured=token; return held.Task; };
        var pending = Refresh();
        ManualRefresh();
        ManualRefresh();
        Check(requests == 1,"F07 concurrent refresh");
        SetDebug(true);
        held.SetResult(Snapshot.Empty);
        await pending;
        Check(captured.IsCancellationRequested && data == saved && State == L("status.debug") &&
            data.Cards.Length == 2,"D02 debug isolation");
        testFetch = _ => { requests++; return Task.FromResult(saved); };
        SetDebug(false);
        Check(!debug && requests == 2 && Live.Length == 2,"D02 resume");
        testFetch = null;
        testTime = null;
        Apply();
    }
}
