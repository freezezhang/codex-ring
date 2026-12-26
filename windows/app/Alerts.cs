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
        if (!tray.Visible) { TrayIcon(FocusRow); tray.Visible = true; }
        tray.ShowBalloonTip(6000,title,text,Forms.ToolTipIcon.Info);
        if (!p.Tray) _ = HideLater();
        async Task HideLater()
        {
            await Task.Delay(10000);
            if (!stop.IsCancellationRequested && !p.Tray) tray.Visible = false;
        }
    }

    void Notify()
    {
        if (debug || smoke || !p.Alerts && !p.Confetti) return;
        var account = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data.Email+"|"+p.Pool)))[..16];
        bool restored = false;
        foreach (var q in Live)
        {
            if (q.Reset == null) continue;
            string id = account + "/" + q.Minutes;
            string window = q.Reset.Value.ToUnixTimeSeconds().ToString();
            double left = 100-q.Used!.Value;
            if (p.History.TryGetValue(id,out var old) && old != window && left > 0 &&
                p.History.TryGetValue(id+"used",out var past) && int.TryParse(past,out var used) && used > q.Used)
            {
                restored = true;
                if (p.Alerts && p.Restored) Balloon(L("alert.restored.title",Period(q)),L("alert.restored.body",left.ToString("0")));
            }
            p.History[id] = window;
            p.History[id+"used"] = Math.Round(q.Used.Value).ToString();
            if (!p.Alerts) continue;
            if (p.Low && left <= 10)
            {
                int level = left <= 1 ? 1 : left <= 5 ? 5 : 10;
                string key = id+"low"+level;
                if (!p.History.TryGetValue(key,out var seen) || seen != window)
                {
                    Balloon(L("alert.low.title",Period(q)),L("alert.low.body",left.ToString("0"),level));
                    foreach (int n in new[] { 1,5,10 }.Where(n => n >= level)) p.History[id+"low"+n] = window;
                }
            }
            else if (p.Prediction && Pace.Calculate(q,Now,p.Days)?.Exhaustion is {} due &&
                due > Now && due <= Now.AddMinutes(p.Lead) &&
                (!p.History.TryGetValue(id+"forecast",out var forecast) || forecast != window))
            {
                Balloon(L("alert.prediction.title",Period(q)),L("alert.prediction.body",Math.Ceiling((due-Now).TotalMinutes)));
                p.History[id+"forecast"] = window;
            }
        }
        if (p.Alerts && p.Expiry)
            foreach (var card in data.Cards.Where(t => t > Now && t <= Now.AddDays(p.CardLead)))
                if (p.History.TryAdd("card"+account+card.ToUnixTimeSeconds(),"1"))
                    Balloon(L("alert.card.title"),L("alert.card.body",Beijing(card)));
        if (restored && p.Confetti) Celebrate();
        p.Save();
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
