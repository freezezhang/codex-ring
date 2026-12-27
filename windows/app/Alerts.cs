using System;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Text;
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
    bool checking, quitAfterUpdate, restartAfterUpdate;
    Version? staged, notified;
    Updates.Release? offered;
    CancellationTokenSource? updateRequest;
    static bool SupportsInstall => Updates.PublicKey!=null && Updates.AppFilename(Environment.ProcessPath);

    void UpdatePreference(bool check,bool value)
    {
        if (check) p.Updates=value;
        else p.Install=value;
        if (!value) updateRequest?.Cancel();
        else updateDue=default;
    }

    string UpdateActionLabel => L(staged!=null ? "restartUpdate" :
        offered is {Signed:true} && SupportsInstall ? "installUpdate" : "updates.check");

    void UpdateAction()
    {
        if (checking || smoke) return;
        if (staged!=null)
        {
            restartAfterUpdate=true;
            Quit();
        }
        else _ = CheckUpdates(true,offered);
    }

    async Task CheckUpdates(bool manual = false, Updates.Release? confirmed = null,
        System.Net.Http.HttpClient? fixture = null)
    {
        if (checking || smoke && fixture==null || staged!=null) return;
        using var request=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        updateRequest=request;
        checking=true;
        offered=null;
        if (!manual) updateDue = Now.AddHours(1);
        updateStatus=L("common.refreshing");
        UpdateStatus();
        try
        {
            var release=confirmed ?? await Updates.Latest(fixture ?? http,new System.Version(Version),request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (release==null) { updateStatus=L("current"); return; }
            var latest=release.Version;
            updateStatus=L("about.version",latest);
            if (SupportsInstall && release.Signed && (confirmed!=null ||
                !manual && Updates.ShouldInstall(release,p.Updates,p.Install,SupportsInstall)))
            {
                updateStatus=L("installingUpdate",latest);
                UpdateStatus();
                await Updates.Stage(latest,request.Token,fixture);
                staged=latest;
                updateStatus=L("updateReady",latest);
                if (!quitAfterUpdate) Balloon("CodexRing",updateStatus);
                return;
            }
            if (SupportsInstall && release.Signed) offered=release;
            else if (manual) Browse("/releases/tag/v"+latest);
            if (!manual && notified!=latest && Balloon("CodexRing",updateStatus)) notified=latest;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { updateStatus=""; }
        catch (Exception e) when (e is CryptographicException or InvalidDataException or EndOfStreamException)
        { updateStatus=L("updateRejected"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { updateStatus=L("installFailed"); }
        catch (Exception) { updateStatus=L("status.connection"); }
        finally
        {
            updateRequest=null;
            checking=false;
            if (quitAfterUpdate) Quit();
            else UpdateStatus();
        }
    }

    // A regular icon can be hidden on any refresh. Keep temporary notification lifetime independent.
    Forms.NotifyIcon? temporaryIcon;
    readonly System.Windows.Threading.DispatcherTimer iconExpiry = new() { Interval = TimeSpan.FromSeconds(10) };

    void ReleaseTemporaryIcon()
    {
        iconExpiry.Stop();
        if (temporaryIcon == null) return;
        temporaryIcon.Visible = false;
        temporaryIcon.Icon?.Dispose();
        temporaryIcon.Dispose();
        temporaryIcon = null;
    }

    Forms.NotifyIcon NotificationIcon()
    {
        if (tray.Visible) return tray;
        if (hoursTray.Visible) return hoursTray;
        iconExpiry.Stop();
        if (temporaryIcon == null)
        {
            temporaryIcon = new();
            PaintTray(temporaryIcon,null);
            temporaryIcon.Visible = !smoke;
        }
        iconExpiry.Start();
        return temporaryIcon;
    }

    bool Balloon(string title, string text)
    {
        if (smoke || stop.IsCancellationRequested || NotificationState() == "notificationsDisabled") return false;
        try
        {
            NotificationIcon().ShowBalloonTip(6000,title,text,Forms.ToolTipIcon.Info);
            return true;
        }
        catch (Exception)
        {
            ReleaseTemporaryIcon();
            return false;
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

    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    static extern IntPtr SetWindowStyle(IntPtr hwnd,int index,IntPtr style);
    readonly System.Collections.Generic.List<Window> celebrations = new();

    void DismissCelebration()
    {
        foreach (var window in celebrations.ToArray()) window.Close();
    }

    static bool CanCelebrate(bool animation,bool simulate,bool test,int active) =>
        animation && !simulate && !test && active==0;

    void Celebrate()
    {
        if (!CanCelebrate(SystemParameters.ClientAreaAnimation,debug,smoke,celebrations.Count)) return;
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var b=screen.Bounds;
            var dpi=VisualTreeHelper.GetDpi(this);
            PlayCelebration(LogicalArea(b,dpi));
        }
    }

    void PlayCelebration(Rect area)
    {
        var canvas = new Canvas { IsHitTestVisible = false };
        var w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, ShowActivated = false, Topmost = true, ShowInTaskbar = false,
            Left = area.Left, Top = area.Top, Width = area.Width, Height = area.Height,
            Content = canvas, IsHitTestVisible = false, ResizeMode = ResizeMode.NoResize };
        w.SourceInitialized += (_,_) => {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            SetWindowStyle(hwnd,-20,new IntPtr((long)GetWindowStyle(hwnd,-20)|0x080000A0));
        };
        w.Closed += (_,_) => {
            w.BeginAnimation(OpacityProperty,null);
            canvas.Children.Clear();
            celebrations.Remove(w);
        };
        celebrations.Add(w);
        w.Show();
        int count=(int)Math.Clamp(area.Width*area.Height/3600,426,800);
        for (int i = 0; i < count; i++)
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
        fade.Completed += (_, _) => { if (w.IsVisible) w.Close(); };
        w.BeginAnimation(OpacityProperty,fade);
    }
}
