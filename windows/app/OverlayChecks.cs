using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace CodexRing;

sealed partial class RingWindow
{
    // The fixture supplies the HWND only. Timing, UIA probes, backoff, hit testing
    // and routing use the same code as normal tracking. Never force a retry here.
    async Task CheckOverlayRecovery(Window fixture,Action leftClick,Action rightClick)
    {
        var hwnd=new WindowInteropHelper(fixture).Handle;
        var ring=new WindowInteropHelper(this).Handle;
        var saved=(p.Size,p.Follow,p.FollowX,p.FollowY,p.Overlay);
        var dpi=VisualTreeHelper.GetDpi(fixture);
        int presses=0,wrong=0;
        var surface=new Grid();
        fixture.Content=surface;
        var screenArea=new Rect(fixture.Left,fixture.Top,fixture.ActualWidth,fixture.ActualHeight);
        int windows=Application.Current.Windows.Count;
        void Track(object? sender,EventArgs args)=>PositionOnHost(hwnd);
        Button Put(string title,double x,bool valid,double bottom=5)
        {
            var button=new Button { Content=title,Width=36,Height=36,
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom,
                Margin=new(x,0,0,bottom) };
            button.Click+=(_,_)=>{ if (valid) presses++; else wrong++; };
            surface.Children.Clear();
            surface.Children.Add(button);
            fixture.UpdateLayout();
            return button;
        }
        Rect Physical(FrameworkElement control)=>new(control.PointToScreen(new Point()),
            control.PointToScreen(new Point(control.ActualWidth,control.ActualHeight)));
        Rect RingBounds()
        {
            Check(GetWindowRect(ring,out var b),"T01 ring HWND");
            return new Rect(b.Left,b.Top,b.Right-b.Left,b.Bottom-b.Top);
        }
        bool Centered(Button button)
        {
            if (!overlayActive || !IsVisible || Width!=26 || Height!=26 || usage==null) return false;
            var target=button.PointToScreen(new Point(button.ActualWidth/2,button.ActualHeight/2));
            var frame=RingBounds();
            return Math.Abs(frame.Width-26*dpi.DpiScaleX)<=1 &&
                (new Point(frame.Left+frame.Width/2,frame.Top+frame.Height/2)-target).Length<=2;
        }
        bool Normal()=>!overlayActive && usage==null && usageOffset==null && IsVisible &&
            Width==76 && Height==76 && Math.Abs(RingBounds().Width-76*dpi.DpiScaleX)<=1;
        void Quiet(string test)
        {
            Check(settings==null && temporaryIcon==null && wrong==0 && panel==null && !menuOpen &&
                Application.Current.Windows.Count==windows && p.Overlay && !p.Follow &&
                p.FollowX==.91 && p.FollowY==1 && p.Size==76,test+" silent fallback and preferences");
        }
        async Task<int> WithinSecond(long start,Func<bool> ready,string test)
        {
            while (!ready() && Stopwatch.GetElapsedTime(start).TotalMilliseconds<1000) await Task.Delay(10);
            double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            Check(ms<=1000 && ready(),$"{test} {ms:0}ms active={overlayActive} width={Width} scans={fullScans} quick={quickProbes} errors={probeFailures}");
            return (int)Math.Ceiling(ms);
        }
        async Task<int> Restore(string title,double x,string test)
        {
            long start=Stopwatch.GetTimestamp();
            var button=Put(title,x,true);
            int elapsed=await WithinSecond(start,()=>Centered(button),test);
            Quiet(test);
            return elapsed;
        }
        try
        {
            p.Size=76;
            p.Follow=false;
            p.FollowX=.91;
            p.FollowY=1;
            p.Overlay=true;
            Apply();
            tracking.Tick+=Track;
            tracking.Start();
            // Exercise a cold start with no previous center, including cooldown.
            p.Overlay=false;
            PositionOnHost(IntPtr.Zero);
            p.Overlay=true;
            Put("可更新",410,false);
            await Task.Delay(1750);
            Check(Normal() && lastCenter==null && nextScan>Environment.TickCount64,"T10 no prior usage cache");
            var cold=await Restore("Usage",410,"T10 cold");
            nativeProbeSummary+=$"\nT10 cold start with update button, recovery {cold} ms";
            Check(usage!=null && overlayActive && Width==26,"T01 normal attachment");
            long loss=Stopwatch.GetTimestamp();
            var update=Put("可更新",410,false);
            int detach=await WithinSecond(loss,Normal,"T02");
            var wouldCover=FollowOrigin(screenArea,screenArea,76,p.FollowX,p.FollowY,false);
            var wouldCoverPx=new Rect(wouldCover.X*dpi.DpiScaleX,wouldCover.Y*dpi.DpiScaleY,
                76*dpi.DpiScaleX,76*dpi.DpiScaleY);
            Check(wouldCoverPx.IntersectsWith(Physical(update)) && !RingBounds().IntersectsWith(Physical(update)) &&
                (new Point(Left,Top)-Travel(host!.Value,76).TopRight).Length<1,"T09 footer avoidance");
            Quiet("T02/T09");
            Check(face.ToolTip==null,"T02 no tooltip in fallback");
            leftClick();
            Check(panel is {IsVisible:true} && compact && wrong==0 && presses==0,"T04 local panel");
            leftClick();
            rightClick();
            Check(activeMenu?.IsOpen==true,"T04 menu");
            face.CloseMenu!.Invoke();
            // WPF raises Closed after the menu's exit animation completes.
            await WithinSecond(Stopwatch.GetTimestamp(),()=>!menuOpen,"T04 menu closed");
            long scans=fullScans,quick=quickProbes;
            while (Stopwatch.GetElapsedTime(loss).TotalSeconds<10.5)
            {
                await Task.Delay(100);
                Quiet("T03");
                Check(Normal() && !RingBounds().IntersectsWith(Physical(update)),"T03 unobstructed update");
            }
            var duration=Stopwatch.GetElapsedTime(loss);
            Check(fullScans-scans<=5 && quickProbes-quick>10 && nextScan>Environment.TickCount64,
                "T03 full scan backoff with live probes");
            nativeProbeSummary+=$"\nT01 normal attachment, T02 fallback {detach} ms, T03 silent {duration.TotalSeconds:0.00} s, {fullScans-scans} scans, {quickProbes-quick} fast probes, T04 local panel/menu, T09 saved anchor preserved";
            int afterUpdate=await Restore("用量",410,"T05/T10");
            leftClick();
            await WithinSecond(Stopwatch.GetTimestamp(),()=>presses==1,"T05 forwarded press");
            Check(wrong==0 && panel==null,"T05 native only");
            surface.Children.Clear();
            fixture.Content=null;
            fixture.UpdateLayout();
            await WithinSecond(Stopwatch.GetTimestamp(),Normal,"T06 collapsed");
            await Task.Delay(1700);
            surface=new Grid();
            fixture.Content=surface;
            int reopen=await Restore("使用量",12,"T06");
            var relocated=(Button)surface.Children[0];
            long change=Stopwatch.GetTimestamp();
            relocated.Width=44;
            relocated.Margin=new(310,0,0,8);
            fixture.UpdateLayout();
            int moved=await WithinSecond(change,()=>Centered(relocated),"T07");
            nativeProbeSummary+=$"\nT05/T10 after prolonged update {afterUpdate} ms, T06 rebuilt sidebar {reopen} ms, T07 relocated {moved} ms";
            int max=0;
            long before=fullScans;
            var removed=new System.Collections.Generic.List<WeakReference>();
            foreach (var name in new[]{"更新","设置","Usage settings","Update","可更新","Settings"})
            {
                var other=Put(name,310,false);
                removed.Add(new WeakReference(other));
                await WithinSecond(Stopwatch.GetTimestamp(),Normal,"T08 "+name);
                await Task.Delay(210);
                Check(Normal() && !RingBounds().IntersectsWith(Physical(other)),"T08 unrelated control");
                Quiet("T08");
                max=Math.Max(max,await Restore("Rate limits",310,"T11"));
            }
            await Task.Delay(200);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int retained=removed.Count(x=>x.IsAlive);
            Check(retained<removed.Count && wrong==0 && presses==1,"T11 old buttons released");
            nativeProbeSummary+=$"\nT08/T11 {removed.Count} cycles, max {max} ms, {fullScans-before} scans, retained buttons {retained}, extra windows {Application.Current.Windows.Count-windows}, wrong presses {wrong}";
            tracking.Stop();
            p.Overlay=false;
            PositionOnHost(IntPtr.Zero);
            Check(!p.Follow && Normal() && p.FollowX==.91 && p.FollowY==1,"T12 free preference");
            p.Follow=true;
            PositionOnHost(hwnd);
            Check(Normal() && (new Point(Left,Top)-wouldCover).Length<=1,"T12 restored position");
            nativeProbeSummary+="\nT12 size, free/follow preference and saved anchor restored";
        }
        finally
        {
            tracking.Stop();
            tracking.Tick-=Track;
            (p.Size,p.Follow,p.FollowX,p.FollowY,p.Overlay)=saved;
            Draw();
        }
    }
}
