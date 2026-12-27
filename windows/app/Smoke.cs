using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Net;
using System.Net.Http;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CodexRing;

sealed partial class RingWindow
{
    async void Smoke()
    {
        try
        {
            foreach (var language in codes)
            {
                p.Language = language;
                Translate();
                if (!strings.ContainsKey("settings.windowTitle")) throw new InvalidDataException(language);
            }
            var area = new Rect(-1920,0,1920,1040);
            var travel = Travel(area,64);
            if (travel.Top != 48 || travel.Left != -1908 || travel.Right != -76 || travel.Bottom != 964 ||
                NearestEdge(area,new Rect(-1913,2,64,64)) != 2 ||
                NearestEdge(area,new Rect(-1919,3,64,64)) != 0 ||
                NearestEdge(area,new Rect(-80,100,64,64)) != 1 ||
                NearestEdge(area,new Rect(-300,976,64,64)) != 3 ||
                NearestEdge(area,new Rect(-300,959,64,64)) != -1)
                throw new InvalidOperationException("Follow and docking bounds");
            var bounds = new Bounds { Left = 0, Top = 0, Right = 1200, Bottom = 900 };
            var dpi = new DpiScale(1,1);
            if (!EligibleControl(new Rect(302,842,30,30),bounds,dpi) ||
                EligibleControl(new Rect(200,840,12,12),bounds,dpi) ||
                EligibleControl(new Rect(200,890,36,36),bounds,dpi) ||
                EligibleControl(new Rect(301,740,32,32),bounds,dpi) ||
                EligibleControl(new Rect(480,845,32,32),bounds,dpi) ||
                EligibleControl(new Rect(340,832,32,32),bounds,dpi) ||
                EligibleControl(new Rect(720,810,30,30),bounds,dpi))
                throw new InvalidOperationException("Native control bounds");
            var prefs = Preferences.Decode("{}");
            if (prefs.Hours || !prefs.Week || prefs.Center != 0 || prefs.Minutes != 1 || prefs.Days != 7 ||
                prefs.Size != 64 || prefs.Day != 7 || !prefs.AutoHide) throw new InvalidOperationException("Defaults");
            var old = Preferences.Decode("""{"Size":76,"Theme":15,"Minutes":5,"Day":1,"Days":0,"Center":"old","Pool":"a/primary"}""");
            if (old.Size != 76 || old.Theme != 0 || old.Minutes != 5 || old.Day != 1 || old.Days != 0 ||
                old.Center != 0 || old.Pool != "a") throw new InvalidOperationException("Legacy settings");
            p.Language = "zh-Hans";
            p.Hours = true;
            p.Center = 2;
            Translate();
            data = new(new() { ["codex"] = [new(10080,38,Now.AddDays(4)), new(300,77,Now.AddHours(2))] },
                "demo@example.com","prolite",2,[Now.AddHours(18), Now.AddDays(3)]);
            identity = data;
            last = received = Now;
            status = "status.available";
            p.Costs = true;
            costStatus = "api.status.connected";
            spent = 32.5m;
            hasKey = true;
            costFetched = Now;
            billing = BillingPeriod.At(Now,p.Day,TimeZoneInfo.Local);
            Apply();
            Show();
            CheckQuotaPresentation();
            CheckWindowTransparency();
            SavePreview(this,"ring");
            CheckTray();
            CheckPanelPreview();
            await CheckQueries();
            CheckTime();
            CheckIdentity();
            CheckMeter();
            CheckPanels();
            CheckRings();
            CheckPositioning();
            await CheckRingActions();
            CheckMenuAppearance();
            Settings();
            CheckSettingsState();
            for (page = 0; page < pages.Length; page++)
            {
                p.Theme = page == 2 ? 2 : 1;
                SetTheme();
                BuildPage();
                SavePreview((FrameworkElement)settings!.Content,"settings"+page);
                if (page==2 && dark && !Contrast)
                {
                    var neutrals=new[]{Back,Paper,Line,Tint,Soft,Ink,PanelSurface,PanelInk,PanelSecondary,RingFill,hover.Background};
                    Check(neutrals.All(b=>b is SolidColorBrush brush && brush.Color.R==brush.Color.G &&
                        brush.Color.G==brush.Color.B && brush.Color.A==255),"Neutral dark palette");
                    Check(new[]{PanelSurface,RingFill,settings.Background}.All(b=>b.ToString()==Back.ToString()) &&
                        Paper.ToString()!=Back.ToString(),"Shared dark surfaces");
                    Draw();
                    SavePreview(face,"ring-dark",3);
                }
            }
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEXRING_PREVIEW")))
            {
                p.Theme=2;
                SetTheme();
                for (page=0; page<pages.Length; page++)
                {
                    BuildPage();
                    SavePreview((FrameworkElement)settings!.Content,"settings-dark-"+pages[page]);
                }
                if (SupportsInstall)
                {
                    var before=(p.Updates,p.Install);
                    p.Updates=p.Install=true;
                    page=6;
                    BuildPage();
                    SavePreview((FrameworkElement)settings!.Content,"settings-updates-on");
                    (p.Updates,p.Install)=before;
                }
                p.Theme=1;
                SetTheme();
                page=6;
                BuildPage();
            }
            page = 6;
            showWindowInfo = showDiagnostics = true;
            ShowDebug();
            Check(Descendants<Slider>(debugWindow!).Count()==2 && Descendants<System.Windows.Controls.Primitives.ToggleButton>(debugWindow!).Count()==5 &&
                Descendants<TextBox>(debugWindow!).Count()==3,"D03 debug controls");
            Check(debugWindow?.IsVisible == true && !DiagnosticText().Contains("example.com"),"D03 separate diagnostics");
            SavePreview((FrameworkElement)debugWindow!.Content,"debug");
            p.Theme=2;
            SetTheme();
            BuildDebug();
            SavePreview((FrameworkElement)debugWindow.Content,"debug-dark");
            debugWindow.Close();
            p.Theme=1;
            SetTheme();
            TogglePanel(null);
            if (panel == null || compact || accountHeader?.Child==null || details?.Children.Count != 2) throw new InvalidOperationException("Full panel");
            var quotaCard = details.Children[0];
            for (int i=0; i<60; i++) PanelTick();
            if (quotaCard != details.Children[0]) throw new InvalidOperationException("Rebuilt on tick");
            SavePreview((FrameworkElement)panel.Content,"panel",2);
            p.Theme=2;
            SetTheme();
            panel.Close();
            dismissed=default;
            TogglePanel(null);
            SavePreview((FrameworkElement)panel!.Content,"panel-dark",2);
            var viewer = Descendants<ScrollViewer>(panel).Single();
            Check(viewer.ViewportHeight<viewer.MaxHeight-1 || viewer.ScrollableHeight==0,"Dual quota and API fit without scroll");
            panel.MaxHeight=400;
            panel.UpdateLayout();
            viewer.ScrollToEnd();
            panel.UpdateLayout();
            Check(viewer.VerticalOffset>0 && accountHeader!.IsVisible,"Fixed header and scroll");
            SavePreview((FrameworkElement)panel.Content,"panel-scrolled",2);
            panel.Close();
            if (panel != null) throw new InvalidOperationException("Panel did not close");
            dismissed = default;
            TogglePanel(this);
            if (panel == null) throw new InvalidOperationException("Compact panel did not open");
            if (!compact || details?.Children.Count != 1) throw new InvalidOperationException("Compact contents");
            SavePreview((FrameworkElement)panel.Content,"compact",2);
            panel.Close();
            p.Theme=1;
            SetTheme();
            settings!.Close();
            Settings();
            if (!settings!.IsVisible) throw new InvalidOperationException("Settings did not reopen");
            await CheckCostDraft();
            if (nativeChecks)
            {
                await CheckNativeWindows();
                var output = Environment.GetEnvironmentVariable("CODEXRING_PREVIEW");
                if (!string.IsNullOrEmpty(output))
                    File.WriteAllLines(Path.Combine(output,"native-checks.txt"),new[] {
                        $"Windows {Environment.OSVersion.Version}, CodexRing {Version}",
                        $"Screens {System.Windows.Forms.Screen.AllScreens.Length}, WPF scale {VisualTreeHelper.GetDpi(this).DpiScaleX:P0}",
                        "Window selection, minimize, close, reopen, UI Automation Invoke and cache passed",
                        nativeProbeSummary,
                        SystemParameters.ClientAreaAnimation ? "Animation cleanup passed" : "Animation skipped by system preference"
                    });
            }
            Quit();
        }
        catch (Exception error)
        {
            File.WriteAllText("smoke-error.log",error.ToString());
            Application.Current.Shutdown(1);
        }
    }

    sealed class TestKeys : ICostKeyStore
    {
        public bool Stored, Fail;
        public bool Configured => Stored;
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Allow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? Read()
        {
            Started.TrySetResult();
            if (!Allow.Task.Wait(3000)) throw new TimeoutException();
            return Stored ? "fixture" : null;
        }
        public void Write(byte[] plain)
        {
            if (Fail) throw new IOException();
            Stored = plain.Length != 0;
        }
        public void Delete()
        {
            if (Fail) throw new IOException();
            Stored = false;
        }
    }

    sealed class TestCosts : HttpMessageHandler
    {
        public int Requests;
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Requests++;
            if (Requests == 1)
            {
                Started.SetResult();
                await Release.Task;
            }
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("""{"data":[{"results":[{"object":"organization.costs.result","amount":{"value":125,"currency":"usd"}}]}],"has_more":false}""")
            };
        }
    }

    async Task CheckCostRefresh()
    {
        var handler = new TestCosts();
        using var client = new HttpClient(handler);
        var late = FetchCosts(client);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await FetchCosts(client);
        if (handler.Requests != 1) throw new InvalidOperationException("Duplicate cost request");
        CancelCosts();
        handler.Release.SetResult();
        await late;
        if (spent != null) throw new InvalidOperationException("Cancelled costs accepted");
        await FetchCosts(client);
        if (spent != 125m || CostsNeeded || handler.Requests != 2) throw new InvalidOperationException("Fresh cost reuse");
        p.Used = true;
        var card = CostCard();
        string Ratio(StackPanel s) => ((Grid)s.Children[1]).Children.OfType<TextBlock>().Last().Text;
        if (!Ratio(card).Contains("125%")) throw new InvalidOperationException("Over budget");
        p.Used = false;
        if (!Ratio(CostCard()).EndsWith(" 0%")) throw new InvalidOperationException("Negative remaining");
        var savedPlan = identity;
        identity = identity with { Plan = "" };
        Check(!Descendants<TextBlock>(CostCard()).Any(t=>t.Text.Contains('%')) &&
            ((Grid)CostCard().Children[0]).Children.OfType<TextBlock>().Last().ToolTip?.ToString() == "proj_fixture","B09 project no budget");
        identity = savedPlan;
        costStatus="api.error.permission";
        Check(Descendants<Button>(CostCard()).Count()==2,"B09 recovery actions");
        costStatus="api.status.connected";
        costFetched = Now.AddMinutes(-16);
        Check(Descendants<Button>(CostCard()).Count()==2 && !Descendants<TextBlock>(CostCard()).Any(t=>t.Text.Contains('$')),
            "B09 expired cost");
        costFetched = Now.AddMinutes(-5);
        if (!CostsNeeded) throw new InvalidOperationException("5 minute cost threshold");
        SetOffline(true);
        await FetchCosts(client);
        if (costStatus != "status.offline" || spent != null || handler.Requests != 2)
            throw new InvalidOperationException("Offline costs");
        SetOffline(false);
    }

    async Task CheckCostDraft()
    {
        var fixture = new TestKeys();
        keys = fixture;
        hasKey = false;
        page = 4;
        BuildPage();
        draft!.Day = 28;
        draft.Project.Text = "proj_fixture";
        draft.Budget.Text = "80";
        var reader = CommitCosts(false);
        await fixture.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        if (!savingKey || reader.IsCompleted) throw new InvalidOperationException("Synchronous key read");
        fixture.Allow.SetResult();
        await reader;
        if (costStatus != "api.status.keyRequired" || p.Project != "" || p.Day != 7)
            throw new InvalidOperationException("Missing key accepted");
        draft.Password.Password = "local-fixture";
        page = 3;
        BuildPage();
        settings!.Close();
        Settings();
        page = 4;
        BuildPage();
        if (draft.Password.Password != "local-fixture" || draft.Day != 28 ||
            draft.Project.Text != "proj_fixture" || draft.Budget.Text != "80")
            throw new InvalidOperationException("Lost API draft");
        fixture.Fail = true;
        await CommitCosts(false);
        if (hasKey || costStatus != "keyError" || p.Budget != null || draft.Password.Password.Length == 0)
            throw new InvalidOperationException("Key write failure");
        fixture.Fail = false;
        await CommitCosts(false);
        if (!hasKey || !fixture.Stored || p.Day != 28 || p.Budget != 80m || Budget != 80m ||
            p.Project != "proj_fixture" || draft!.Password.Password.Length > 0)
            throw new InvalidOperationException("Key write retry");
        draft.Budget.Text = "";
        await CommitCosts(false);
        if (p.Budget != null || Budget != 100m || !hasKey || !fixture.Stored)
            throw new InvalidOperationException("Automatic plan budget");
        await CheckCostRefresh();
        fixture.Fail = true;
        await CommitCosts(true);
        if (!hasKey || costStatus != "keyError" || !p.Costs) throw new InvalidOperationException("Key delete failure");
        fixture.Fail = false;
        await CommitCosts(true);
        if (hasKey || fixture.Stored || p.Costs || draft != null || spent != null)
            throw new InvalidOperationException("Key deletion failed");
    }

    void CheckQuotaPresentation()
    {
        var original = data;
        var originalCenter = p.Center;
        var originalHours = p.Hours;
        p.Hours = true;
        p.Center = 1;
        data = new(new() { ["codex"] = [new(10080,38,Now.AddDays(3)),new(300,77,Now.AddSeconds(-1))] },
            "", "", 0, []);
        Apply();
        if (FocusRow != null || Selected.Length != 2 || !weekIcon || !hoursIcon ||
            !tray.Text.Contains("62%") || hoursTray.Text.Contains('%') || !hoursTray.Text.Contains(L("reset.waiting")))
            throw new InvalidOperationException("Expired 5-hour center was replaced");
        SavePreview(face,"expired-center");
        received = Now.AddSeconds(-301);
        Present();
        if (Live.Length != 0 || tray.Text.Contains('%') || hoursTray.Text.Contains('%') || State != L("status.stale"))
            throw new InvalidOperationException("Old quota is visible");
        SetOffline(true);
        if (State != L("status.offline") || !HasHours || tray.Text.Contains('%') || hoursTray.Text.Contains('%'))
            throw new InvalidOperationException("Offline presentation");
        SetOffline(false);
        data = original;
        last = received = Now;
        status = "status.available";
        p.Number = false;
        Draw();
        if (!weekIcon || hoursIcon || tray.Text != "CodexRing") throw new InvalidOperationException("Hidden tray numbers");
        p.Number = true;
        p.Center = originalCenter;
        p.Hours = originalHours;
        costStatus = "api.status.connected";
        spent = 32.5m;
        Apply();
    }

    void CheckIdentity()
    {
        var saved = data;
        var fetched = costFetched;
        var oldQuota = quota;
        ApplyIdentity(saved);
        data = Snapshot.Empty;
        if (Budget != 100m || Plan != "Pro 100") throw new InvalidOperationException("Quota failure cleared plan");
        foreach (var plan in new[] { "team", "business" })
        {
            ApplyIdentity(saved with { Plan = plan });
            if (Budget != null || Plan != "Business") throw new InvalidOperationException("Business seat count");
        }
        ApplyIdentity(saved with { Plan = "pro" });
        if (Plan != "Pro 200" || Budget != 200m) throw new InvalidOperationException("Standard Pro");
        data = saved;
        ApplyIdentity(saved with { Email = "second@example.com", Plan = "promax" });
        if (Live.Length != 0 || last != default || Budget != 500m || costFetched != fetched)
            throw new InvalidOperationException("Account switch retained old snapshot");
        ApplyIdentity(Snapshot.Empty);
        if (Budget != null || identity.Email.Length > 0) throw new InvalidOperationException("Sign out retained identity");
        identity = data = saved;
        quota = oldQuota;
        status = "status.available";
        last = received = Now;
        Apply();
    }

    void CheckTime()
    {
        if (Beijing(DateTimeOffset.Parse("2026-12-31T16:00:00Z")) != "2027.01.01 00:00" ||
            Duration(TimeSpan.FromMilliseconds(300)) != L("duration.seconds",1) ||
            Forecast(TimeSpan.FromSeconds(59)) != L("pace.forecast",L("pace.duration.underMinute")))
            throw new InvalidOperationException("Reset and forecast formatting");
        var saved = data;
        data = Snapshot.Empty;
        SetDebug(true);
        var deadline = All[1].Reset;
        if (deadline == null || deadline != All[1].Reset || (deadline-Now)?.TotalMinutes is not (> 59 and <= 60))
            throw new InvalidOperationException("Moving debug deadline");
        data = saved;
        if (All[1].Reset != data.Select("")[1].Reset) throw new InvalidOperationException("Real debug deadline");
        SetDebug(false);
        status = "status.available";
        Apply();
    }

    void CheckPanelPreview()
    {
        var saved=(data,identity,p.Used,p.Ticks,p.Costs,p.Theme,testTime,received,last);
        testTime = new DateTimeOffset(2026,12,26,14,27,32,TimeSpan.FromHours(8));
        received=last=Now;
        data = new(new() { ["codex"] = [new(10080,6,Now.AddDays(6).AddHours(18).AddMinutes(45).AddSeconds(39))] },
            "demouser@example.com","prolite",0,[]);
        identity=data;
        p.Used=true;
        p.Ticks=0;
        p.Costs=false;
        quota.Observe(data,p.Pool);
        foreach (int theme in new[] { 2,1 })
        {
            p.Theme=theme;
            SetTheme();
            dismissed=default;
            TogglePanel(null);
            panel!.UpdateLayout();
            Check(panel.Width==320 && accountHeader?.Child!=null && details!.Children.Count==1 &&
                !HasHours && Descendants<TextBlock>(details!).Any(t=>t.Text=="本周 已用 6%") &&
                Descendants<TextBlock>(accountHeader!).Any(t=>t.Text=="Pro 100"),"Popover layout");
            SavePreview((FrameworkElement)panel.Content,theme==2 ? "week-dark" : "week-light",2);
            if (theme==2)
            {
                identity = identity with { Email="this.is.a.very.long.email.address@example.com" };
                UpdatePanel();
                panel.UpdateLayout();
                var abbreviated=Descendants<TextBlock>(accountHeader!).Single(t=>t.ToolTip as string==identity.Email);
                Check(abbreviated.Text.Contains('…') && abbreviated.Text.EndsWith(".com"),"Popover long account");
                SavePreview((FrameworkElement)panel.Content,"week-long",2);
                var language=p.Language;
                foreach (var code in codes)
                {
                    p.Language=code;
                    Translate();
                    UpdatePanel();
                    panel.UpdateLayout();
                    Check(Descendants<TextBlock>(accountHeader!).Any(t=>t.Text==L("panel.account")) &&
                        Descendants<TextBlock>(details!).Any(t=>t.Text==L("reset.at",Beijing(Slots[0].Reset!.Value))),
                        "Popover localization "+code);
                    if (code=="en") SavePreview((FrameworkElement)panel.Content,"week-en",2);
                }
                p.Language=language;
                Translate();
            }
            panel.Close();
            identity=data;
        }
        CheckPanelResetTimes();
        (data,identity,p.Used,p.Ticks,p.Costs,p.Theme,testTime,received,last)=saved;
        dismissed=default;
        Apply();
    }

    void CheckTray()
    {
        if (Application.Current.Windows.Count != 1 || !weekIcon || !hoursIcon ||
            !tray.Text.Contains("62%") || !hoursTray.Text.Contains("23%"))
            throw new InvalidOperationException("Native tray quotas");
        var weekImage = tray.Icon;
        var hoursImage = hoursTray.Icon;
        var output = Environment.GetEnvironmentVariable("CODEXRING_PREVIEW");
        if (!string.IsNullOrEmpty(output))
        {
            using var weekBitmap = weekImage!.ToBitmap();
            using var hoursBitmap = hoursImage!.ToBitmap();
            weekBitmap.Save(Path.Combine(output,"week.png"),System.Drawing.Imaging.ImageFormat.Png);
            hoursBitmap.Save(Path.Combine(output,"hours.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        p.Center = 0;
        Draw();
        if (tray.Icon != weekImage || hoursTray.Icon != hoursImage)
            throw new InvalidOperationException("Ring center changed the tray");
        p.Center = 2;
        p.Week = false;
        Draw();
        if (weekIcon || !hoursIcon) throw new InvalidOperationException("5h only");
        p.Week = true;
        p.Hours = false;
        p.Used = true;
        Draw();
        if (!weekIcon || hoursIcon || !tray.Text.Contains("38%")) throw new InvalidOperationException("Week only");
        p.Tray = false;
        p.Hours = true;
        Draw();
        if (weekIcon || hoursIcon) throw new InvalidOperationException("Tray disabled");
        p.Hours = false;
        var wasDebug = debug;
        debug = false;
        PreviewBoth(true);
        Check(weekIcon && hoursIcon && Selected.Length==2 && hoursTray.Text.Contains(L("debug.badge")),
            "U01 dual preview");
        PreviewBoth(false);
        Check(!debug && !weekIcon && !hoursIcon && Selected.Length==1 && !p.Tray && !p.Hours,"U01 restore preferences");
        debug = wasDebug;
        status = "status.available";
        p.Hours = true;
        p.Tray = true;
        p.Used = false;
        Draw();
    }

    void CheckWindowTransparency()
    {
        // Render the window itself so its theme background cannot hide behind a passing face-only test.
        UpdateLayout();
        int w = (int)ActualWidth, h = (int)ActualHeight;
        var image = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        image.Render(this);
        var pixels = new byte[w*h*4];
        image.CopyPixels(pixels,w*4,0);
        byte Alpha(int x,int y) => pixels[(y*w+x)*4+3];
        Check(Alpha(0,0)==0 && Alpha(w-1,0)==0 && Alpha(0,h-1)==0 && Alpha(w-1,h-1)==0 &&
            Alpha(w/2,h/2)>0, $"Ring {w}x{h} {Visibility} face {face.RenderSize} alpha: corners {Alpha(0,0)}/{Alpha(w-1,0)}/{Alpha(0,h-1)}/{Alpha(w-1,h-1)}, center {Alpha(w/2,h/2)}");
    }

    void CheckMenuAppearance()
    {
        var saved=(p.Theme,p.Overlay,p.Locked,busy);
        try
        {
            foreach (bool night in new[]{true,false})
            {
                p.Theme=night ? 2 : 1;
                p.Overlay=night;
                p.Locked=false;
                busy=false;
                SetTheme();
                var menu=MakeMenu();
                menu.PlacementTarget=face;
                menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen=true;
                try
                {
                    menu.UpdateLayout();
                    var pin=(MenuItem)menu.Items[1];
                    Check(pin.IsChecked==night && pin.IsEnabled==!night,"U09 pin in overlay and manual modes");
                    Check(night ? ToolTipService.GetShowOnDisabled(pin) && pin.ToolTip is ToolTip hint &&
                        hint.Content.ToString()==L("menu.pin.overlay") : pin.ToolTip==null,"U09 overlay pin explanation");
                    Check(menu.Items.OfType<MenuItem>().All(i=>i.Icon is System.Windows.Shapes.Path { Data: not null }),
                        "U09 all ring actions have icons");
                    Check(Contrast || menu.Template==MenuFrame && pin.Template==MenuRow &&
                        ((Separator)menu.Items[4]).Template==MenuDivider,"U09 custom menu gutter");
                    SavePreview(menu,night ? "menu-dark" : "menu-light",2);
                }
                finally { menu.IsOpen=false; }
            }
        }
        finally
        {
            (p.Theme,p.Overlay,p.Locked,busy)=saved;
            SetTheme();
        }
    }

    static void SavePreview(FrameworkElement content,string name,int scale=1)
    {
        var output = Environment.GetEnvironmentVariable("CODEXRING_PREVIEW");
        if (string.IsNullOrEmpty(output)) return;
        content.Measure(new Size(900,900));
        content.Arrange(new Rect(new Point(),content.DesiredSize));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth*scale),
            (int)Math.Ceiling(content.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(output,name+".png"));
        encoder.Save(file);
    }
}
