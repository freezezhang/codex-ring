using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace CodexRing;

sealed partial class RingWindow
{
    DateTimeOffset updateDue;
    string updateStatus = "";
    bool checking;
    System.Version? staged;
    async Task CheckUpdates(bool manual = false)
    {
        if (checking || smoke) return;
        checking = true;
        updateDue = Now.AddHours(1);
        updateStatus = L("common.refreshing");
        UpdateStatus();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                "https://api.github.com/repos/freezezhang/codex-ring/releases/latest");
            request.Headers.UserAgent.ParseAdd("CodexRing/" + Version);
            using var response = await http.SendAsync(request,stop.Token);
            response.EnsureSuccessStatusCode();
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(stop.Token))!;
            var tag = json["tag_name"]!.ToString().TrimStart('v');
            updateStatus = L("current");
            if (System.Version.TryParse(tag,out var latest) && latest > new System.Version(Version)
                && json["assets"]!.AsArray().Any(a => a?["name"]?.ToString().Contains("windows",StringComparison.OrdinalIgnoreCase) == true))
            {
                updateStatus = L("about.version",tag);
                string file = $"CodexRing-{latest}-Windows-x64.exe";
                var names = json["assets"]!.AsArray().Select(a => a?["name"]?.ToString()).ToArray();
                if (manual) Browse("/releases/latest");
                else if (p.Updates && p.Install && Updates.PublicKey != null && staged != latest &&
                    names.Contains(file) && names.Contains(file + ".sig"))
                {
                    await Updates.Stage(latest,stop.Token);
                    staged = latest;
                    Balloon("CodexRing",updateStatus + " ✓");
                }
                else if (staged != latest) Balloon("CodexRing",updateStatus);
            }
        }
        catch (Exception) { updateStatus = L("status.connection"); }
        finally { checking = false; UpdateStatus(); }
    }

    void Balloon(string title, string text)
    {
        if (NotificationState() == "notificationsDisabled") return;
        var target = hoursTray.Visible && !tray.Visible ? hoursTray : tray;
        if (!target.Visible) { PaintTray(target,null); target.Visible = true; }
        target.ShowBalloonTip(6000,title,text,Forms.ToolTipIcon.Info);
        if (!p.Tray) _ = HideLater();
        async Task HideLater()
        {
            await Task.Delay(10000);
            if (!stop.IsCancellationRequested && !p.Tray) tray.Visible = false;
        }
    }

    readonly Reminders reminders = new();

    void Notify()
    {
        if (debug || smoke || Invalid) return;
        var context = identity.Email + "|" + data.Resolve(p.Pool);
        var account = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(context)))[..16];
        bool enabled = p.Alerts && NotificationState() != "notificationsDisabled";
        var result = reminders.Evaluate(p.History,account,Live,data.Cards,received,Now,
            new(enabled && p.Low,enabled && p.Prediction,enabled && p.Restored,enabled && p.Expiry,
                p.Lead,p.CardLead,p.Days));
        foreach (var notice in result.Notices)
        {
            string key = "alert."+notice.Kind;
            string amount = Math.Round(notice.Value,MidpointRounding.AwayFromZero).ToString("0");
            string body = notice.Date is {} date ? L(key+".body",Beijing(date)) :
                L(key+".body",amount,Reminders.Level(notice.Value) ?? 0);
            Balloon(L(key+".title",L(notice.Minutes == 300 ? "period.fiveHours.quota" : "period.week.quota")),body);
        }
        if (result.Recovered && p.Confetti) Celebrate();
        if (result.Changed) p.Save();
    }

    void Celebrate()
    {
        if (!SystemParameters.ClientAreaAnimation || smoke) return;
        var area = SystemParameters.WorkArea;
        var canvas = new Canvas { IsHitTestVisible = false };
        var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, ShowActivated = false, Topmost = true, ShowInTaskbar = false,
            Left = area.Left, Top = area.Top, Width = area.Width, Height = area.Height,
            Content = canvas, IsHitTestVisible = false, ResizeMode = ResizeMode.NoResize };
        w.Show();
        for (int i = 0; i < 100; i++)
        {
            var spin = new RotateTransform();
            var chip = Box(new Grid(),B(colors[i%colors.Length]),2,0);
            chip.Width = 6;
            chip.Height = 13;
            chip.RenderTransform = spin;
            double x = Random.Shared.NextDouble()*area.Width;
            var seconds = TimeSpan.FromSeconds(1.2+Random.Shared.NextDouble()*1.5);
            canvas.Children.Add(chip);
            chip.BeginAnimation(Canvas.LeftProperty,new DoubleAnimation(x,x+Random.Shared.Next(-160,160),seconds));
            chip.BeginAnimation(Canvas.TopProperty,new DoubleAnimation(-Random.Shared.Next(200),area.Height+30,seconds) { AccelerationRatio = .55 });
            spin.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(0,Random.Shared.Next(180,900),seconds));
        }
        var fade = new DoubleAnimation(1,0,TimeSpan.FromSeconds(3)) { AccelerationRatio = 1 };
        fade.Completed += (_, _) => w.Close();
        w.BeginAnimation(OpacityProperty,fade);
    }
}
