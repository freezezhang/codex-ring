using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CodexRing;

sealed partial class RingWindow
{
    Window? debugWindow;
    TextBox? diagnostics;
    bool showDiagnostics, showWindowInfo, previewBoth, previewStartedDebug;

    void PreviewBoth(bool value)
    {
        if (previewBoth == value) return;
        previewBoth = value;
        if (value && !debug)
        {
            previewStartedDebug = true;
            SetDebug(true);
        }
        else if (!value && previewStartedDebug) SetDebug(false);
        else Present();
    }

    void ShowDebug()
    {
        if (debugWindow == null)
        {
            debugWindow = new Window { Width=500,Height=Math.Min(706,SystemParameters.WorkArea.Height-32),
                MinWidth=470,MinHeight=380,Icon=Icon,WindowStartupLocation=WindowStartupLocation.CenterScreen,
                FontSize=14,FontFamily=new("Segoe UI, Microsoft YaHei UI") };
            debugWindow.SourceInitialized += (sender,_) => ThemeWindow((Window)sender!);
            debugWindow.Closed += (_,_) => { diagnostics=null; debugWindow=null; PreviewBoth(false); ScheduleTuck(); };
            debugWindow.KeyDown += (_,e) => { if (e.Key==Key.Escape) debugWindow?.Close(); };
            BuildDebug();
            debugWindow.Show();
        }
        if (debugWindow.WindowState==WindowState.Minimized) debugWindow.WindowState=WindowState.Normal;
        debugWindow.Activate();
    }

    string DiagnosticText()
    {
        var area = WorkArea(this);
        var dpi = VisualTreeHelper.GetDpi(this);
        string surface = L(host!=null ? "diagnostics.surface.follow" :
            fullScreen!=null ? "diagnostics.surface.fullscreen" : "diagnostics.surface.desktop");
        string Flag(bool value) => L(value ? "login.enabled" : "login.disabled");
        return $"{surface} · {Left:0},{Top:0} · {Width:0} × {Height:0}\n"+
            $"{area.X:0},{area.Y:0} · {area.Width:0} × {area.Height:0} · {dpi.DpiScaleX:P0}\n"+
            $"{L("settings.ring.show")}  {Flag(IsVisible)}\n"+
            $"{L("settings.ring.follow")}  {Flag(p.Follow || p.Overlay)}\n"+
            $"{L("settings.ring.overlay.status")}  {L(p.Overlay ? OverlayStatus : "login.disabled")}\n"+
            $"UIA  {L("probeStats")}  {fullScans}/{cacheHits}/{probeFailures} · {lastProbeMs} ms";
    }

    void UpdateDiagnostics()
    {
        if (diagnostics == null) return;
        var value=DiagnosticText();
        if (diagnostics.Text!=value) diagnostics.Text=value;
    }

    void BuildDebug()
    {
        if (debugWindow == null) return;
        debugWindow.Title = L("debug.windowTitle");
        ThemeWindow(debugWindow);
        var root = new StackPanel { Margin=new(22,16,22,20) };
        var viewer = new ScrollViewer { Content=root, Background=Back, MinWidth=458, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        ThemeScroll(viewer);
        var pane=new DockPanel { Background=Back };
        var done=Button(L("common.done"),()=>debugWindow?.Close());
        done.HorizontalAlignment=HorizontalAlignment.Right;
        done.Margin=new(22,12,22,12);
        var footer=new Border { Child=done,BorderBrush=Line,BorderThickness=new(0,1,0,0) };
        DockPanel.SetDock(footer,Dock.Bottom);
        pane.Children.Add(footer);
        pane.Children.Add(viewer);
        debugWindow.Content=pane;
        root.Children.Add(Text(L("debug.windowTitle"),22,Ink,true));
        void Header(string name)
        {
            var title=Text(L(name),15,Soft,true);
            title.Margin=new(0,18,0,6);
            root.Children.Add(title);
        }
        void Toggle(string key,bool value,Action<bool> set,bool enabled=true)
        {
            var toggle=SwitchControl(key,value,enabled);
            AutomationProperties.SetAutomationId(toggle,key);
            var row=Pair(Text(L(key)),toggle,6);
            if (strings.TryGetValue(key+".help",out var tip)) row.ToolTip=tip;
            toggle.Click+=(_,_)=>{ set(toggle.IsChecked==true); BuildDebug(); };
            root.Children.Add(row);
        }
        void Usage(string name,double initial,Action<double> write)
        {
            var input=new TextBox { Width=64,Text=initial.ToString("0.#"),TextAlignment=TextAlignment.Right,
                IsEnabled=debug,Padding=new(6,3,6,3) };
            ThemeField(input);
            var entry=new StackPanel { Orientation=Orientation.Horizontal };
            entry.Children.Add(input);
            entry.Children.Add(Text(" %"));
            root.Children.Add(Pair(Text(L(name)),entry,8));
            var slider=new Slider { Value=initial,Minimum=0,Maximum=100,TickFrequency=1,
                IsSnapToTickEnabled=true,IsEnabled=debug,Margin=new(0,5,0,2) };
            AutomationProperties.SetName(input,L("debug.percentage.a11y",L(name)));
            AutomationProperties.SetName(slider,L(name));
            root.Children.Add(slider);
            slider.ValueChanged += (_,_) => {
                input.Text=slider.Value.ToString("0.#");
                write(slider.Value);
                Draw();
                UpdatePanel();
                if (page==0) BuildPage();
            };
            void Accept()
            {
                if (double.TryParse(input.Text,NumberStyles.Number,CultureInfo.CurrentCulture,out var n) && double.IsFinite(n))
                    slider.Value=Math.Clamp(n,0,100);
                input.Text=slider.Value.ToString("0.#");
            }
            input.LostKeyboardFocus += (_,_) => Accept();
            input.KeyDown += (_,e) => { if (e.Key==Key.Enter) { Accept(); e.Handled=true; } };
        }
        Toggle("debug.enable",debug,SetDebug);
        Toggle("previewBoth",previewBoth,PreviewBoth);
        Header("debug.used.section");
        Usage("debug.used.week",week,v=>week=v);
        Usage("debug.used.fiveHours",hours,v=>hours=v);
        Header("debug.periods.section");
        Toggle("debug.periods.week",previewBoth || !HasHours || p.Week,v=>Change(()=>p.Week=v),debug && !previewBoth && p.Hours);
        Toggle("debug.periods.fiveHours",previewBoth || HasHours && p.Hours,v=>Change(()=>p.Hours=v),debug && !previewBoth && p.Week);
        var disclosure=Button((showWindowInfo ? "⌄  " : "›  ")+L("debug.window.section"),()=>{
            showWindowInfo=!showWindowInfo;
            BuildDebug();
        });
        disclosure.Background=Brushes.Transparent;
        disclosure.HorizontalAlignment=HorizontalAlignment.Left;
        disclosure.Margin=new(0,10,0,4);
        root.Children.Add(disclosure);
        diagnostics=null;
        if (!showWindowInfo) return;
        var focus = Button(L("focusRing"),() => {
            if (!IsVisible) return;
            Slide(false);
            Activate();
            Keyboard.Focus(face);
        });
        focus.IsEnabled = p.Ring;
        focus.HorizontalAlignment = HorizontalAlignment.Left;
        var actions=new WrapPanel();
        actions.Children.Add(focus);
        var reset=Button(L("position"),()=>Change(()=>{
            p.X=p.Y=p.FreeU=p.FreeV=null;
            p.DisplayId="";
            fullscreenPoint=null;
            p.FollowX=1;
            p.FollowY=0;
        }));
        reset.Margin=new(8,0,0,0);
        actions.Children.Add(reset);
        var test=Button(L("testNotice"),()=>{
            if (!Balloon("CodexRing",L("noticeBody"))) MessageBox.Show(L("noticeFailed"));
        });
        test.IsEnabled=!smoke && NotificationState()!="notificationsDisabled";
        test.Margin=new(8,0,0,0);
        actions.Children.Add(test);
        root.Children.Add(actions);
        Toggle("debug.window.diagnostics",showDiagnostics,v=>showDiagnostics=v);
        if (showDiagnostics)
        {
            diagnostics=new TextBox { IsReadOnly=true,FontFamily=new("Consolas, Microsoft YaHei UI"),FontSize=14,
                Padding=new(8),Margin=new(16,5,0,6),TextWrapping=TextWrapping.Wrap };
            ThemeField(diagnostics);
            UpdateDiagnostics();
            root.Children.Add(diagnostics);
            var copy=Button(L("copyDetails"),()=> {
                try { Clipboard.SetText(DiagnosticText()); }
                catch (System.Runtime.InteropServices.COMException) { MessageBox.Show(L("copyFailed")); }
            });
            copy.HorizontalAlignment=HorizontalAlignment.Right;
            root.Children.Add(copy);
        }
    }
}
