using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CodexRing;

sealed partial class RingWindow
{
    void Smoke()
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
            SavePreview(face,"ring");
            CheckTray();
            CheckTime();
            CheckIdentity();
            Settings();
            for (page = 0; page <= 7; page++)
            {
                p.Theme = page == 2 ? 2 : 1;
                SetTheme();
                BuildPage();
                SavePreview((FrameworkElement)settings!.Content,"settings"+page);
            }
            TogglePanel(null);
            if (panel == null || compact || details?.Children.Count != 3) throw new InvalidOperationException("Full panel");
            var quotaCard = details.Children[1];
            for (int i=0; i<60; i++) PanelTick();
            if (quotaCard != details.Children[1]) throw new InvalidOperationException("Rebuilt on tick");
            SavePreview((FrameworkElement)panel.Content,"panel");
            panel.Close();
            if (panel != null) throw new InvalidOperationException("Panel did not close");
            dismissed = default;
            TogglePanel(this);
            if (panel == null) throw new InvalidOperationException("Compact panel did not open");
            if (!compact || details?.Children.Count != 1) throw new InvalidOperationException("Compact contents");
            SavePreview((FrameworkElement)panel.Content,"compact");
            panel.Close();
            settings!.Close();
            Settings();
            if (!settings!.IsVisible) throw new InvalidOperationException("Settings did not reopen");
            Quit();
        }
        catch (Exception error)
        {
            File.WriteAllText("smoke-error.log",error.ToString());
            Application.Current.Shutdown(1);
        }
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
        p.Tray = true;
        p.Used = false;
        Draw();
    }

    static void SavePreview(FrameworkElement content,string name)
    {
        var output = Environment.GetEnvironmentVariable("CODEXRING_PREVIEW");
        if (string.IsNullOrEmpty(output)) return;
        content.Measure(new Size(900,900));
        content.Arrange(new Rect(new Point(),content.DesiredSize));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth),
            (int)Math.Ceiling(content.ActualHeight),96,96,PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(output,name+".png"));
        encoder.Save(file);
    }
}
