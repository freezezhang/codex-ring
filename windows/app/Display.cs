using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Documents;
using D = System.Drawing;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CodexRing;

sealed partial class RingWindow
{
    bool dark;
    static SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString("#" + hex));
    bool highContrast;
    bool Contrast => highContrast;
    // Dark settings, menus, panels and the ring share opaque neutral surfaces.
    const int DarkSurface = 0x252525;
    Brush Ink => Contrast ? SystemColors.WindowTextBrush : B(dark ? "F4F4F4" : "182333");
    Brush Soft => Contrast ? SystemColors.WindowTextBrush : B(dark ? "BFBFBF" : "556579");
    Brush Back => Contrast ? SystemColors.WindowBrush : B(dark ? DarkSurface.ToString("X6") : "F3F6FA");
    Brush Paper => Contrast ? SystemColors.WindowBrush : B(dark ? "303030" : "FFFFFF");
    Brush Line => Contrast ? SystemColors.ControlBrush : B(dark ? "444444" : "E1E7EF");
    Brush Accent => Contrast ? SystemColors.HotTrackBrush : B(dark ? "73C8FF" : "006AC6");
    Brush Tint => Contrast ? SystemColors.ControlBrush : B(dark ? "494949" : "DCEEFF");
    Brush RingFill => dark || Contrast ? Back : B("FAF7F7F7");
    Brush Hue(double used) => Contrast ? Ink : B((used,dark) switch {
        (>=90,true) => "F2727D", (>=80,true) => "F4A24D", (>=70,true) => "F2CE58", (_,true) => "69B5F6",
        (>=90,false) => "C44252", (>=80,false) => "C56816", (>=70,false) => "A87900", _ => "2678B8" });
    void ThemeField(Control field)
    {
        field.Foreground=Ink;
        field.Background=Paper;
        field.BorderBrush=Soft;
        if (field is ComboBox combo)
        {
            combo.Resources[SystemColors.WindowBrushKey]=Paper;
            combo.Resources[SystemColors.WindowTextBrushKey]=Ink;
            combo.Resources[SystemColors.ControlBrushKey]=Paper;
            combo.ItemContainerStyle=new Style(typeof(ComboBoxItem)) {
                Setters = { new Setter(ForegroundProperty,Ink),new Setter(BackgroundProperty,Paper) } };
        }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    void ThemeWindow(Window window)
    {
        window.Background=Back;
        var handle=new WindowInteropHelper(window).Handle;
        if (handle==IntPtr.Zero) return;
        const int immersiveDarkMode=20, captionColor=35;
        int useDark=dark && !Contrast ? 1 : 0;
        int caption=useDark==1 ? DarkSurface : -1; // Restore the system default outside dark mode.
        DwmSetWindowAttribute(handle,immersiveDarkMode,ref useDark,sizeof(int));
        DwmSetWindowAttribute(handle,captionColor,ref caption,sizeof(int));
    }

    void ThemeScroll(ScrollViewer viewer)
    {
        if (!dark || Contrast) return;
        viewer.Background=Back;
        viewer.Template=PanelScroll;
        viewer.Foreground=Soft;
    }

    void SetTheme()
    {
        highContrast = SystemParameters.HighContrast;
        dark = p.Theme == 2 || p.Theme == 0 && Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0;
        ThemeTip(hover);
    }

    void ThemeTip(ToolTip tip)
    {
        if (dark && !Contrast)
        {
            tip.Background=Paper;
            tip.Foreground=Ink;
            tip.BorderBrush=Line;
        }
        else
        {
            tip.ClearValue(BackgroundProperty);
            tip.ClearValue(ForegroundProperty);
            tip.ClearValue(BorderBrushProperty);
        }
    }

    TextBlock Text(string value, double size = 14, Brush? color = null, bool bold = false)
        => new() { Text = value, FontSize = size, Foreground = color ?? Ink, FontWeight = bold ?
            FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis };

    Border Box(UIElement child, Brush? color = null, double radius = 12, double pad = 14)
        => new() { Background = color ?? Paper, CornerRadius = new(radius),
            Padding = new(pad), Child = child, SnapsToDevicePixels = true };

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);

    // Keep each period on its own native notification icon even when the ring center changes.
    bool weekIcon, hoursIcon;
    void UpdateTray(Quota[] rows)
    {
        var weekRow = rows.FirstOrDefault(q => q.Minutes == 10080);
        var hoursRow = rows.FirstOrDefault(q => q.Minutes == 300);
        bool show = previewBoth || p.Tray, numbers = previewBoth || p.Number;
        weekIcon = show && (!numbers || weekRow != null);
        hoursIcon = show && numbers && hoursRow != null;
        if (weekIcon) PaintTray(tray,numbers ? weekRow : null);
        if (hoursIcon) PaintTray(hoursTray,hoursRow);
        tray.Visible = weekIcon && !smoke;
        hoursTray.Visible = hoursIcon && !smoke;
    }

    void PaintTray(Forms.NotifyIcon target, Quota? row)
    {
        string tip = "CodexRing";
        if (row != null)
        {
            if (debug) tip += " · " + L("debug.badge");
            tip += " · " + Period(row) + "\n";
            tip += row.Used == null ? SlotStatus(row) : Metric + " " + Percent(row) + "\n" +
                (row.Reset is {} d ? L("reset.at",Beijing(d)) : L("reset.timeMissing"));
        }
        target.Text = tip[..Math.Min(127,tip.Length)];
        string label = row?.Used == null ? "–" : QuotaState.Percent(Value(row),true);
        var key = row == null ? "icon" : $"{label}/{row.Used}";
        if (key.Equals(target.Tag)) return;
        if (row == null)
        {
            using var stream = Application.GetResourceStream(new Uri("icon.png",UriKind.Relative)).Stream;
            using var source = new D.Bitmap(stream);
            using var scaled = new D.Bitmap(source,48,48);
            SetIcon(target,scaled);
        }
        else
        {
            using var bmp = new D.Bitmap(64,64);
            using var g = D.Graphics.FromImage(bmp);
            g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
            bool shortWindow = row.Minutes == 300;
            var color = row.Used switch {
                null => 0xA2AEBD, >=90 => 0xFF878E, >=80 => 0xFFB362, >=70 => 0xF9D564,
                _ => shortWindow ? 0x69DBBF : 0x80C5FF
            };
            using var fill = new D.SolidBrush(D.Color.FromArgb(unchecked((int)0xff000000) | color));
            if (shortWindow) g.FillEllipse(fill,0,0,64,64);
            else g.FillRoundedRectangle(fill,new D.Rectangle(0,3,64,58),new D.Size(12,12));
            using var font = new D.Font("Segoe UI",46,D.FontStyle.Bold,D.GraphicsUnit.Pixel);
            using var format = new D.StringFormat { Alignment = D.StringAlignment.Center,
                LineAlignment = D.StringAlignment.Center, FormatFlags = D.StringFormatFlags.NoWrap };
            g.TranslateTransform(32,30);
            if (label.Length == 3) g.ScaleTransform(shortWindow ? .61f : .68f,.9f);
            else if (shortWindow && label.Length == 2) g.ScaleTransform(.91f,1f);
            g.DrawString(label,font,D.Brushes.Black,D.PointF.Empty,format);
            SetIcon(target,bmp);
        }
        target.Tag = key;
    }

    static void SetIcon(Forms.NotifyIcon target,D.Bitmap bmp)
    {
        var handle = bmp.GetHicon();
        try
        {
            var old = target.Icon;
            target.Icon = (D.Icon)D.Icon.FromHandle(handle).Clone();
            old?.Dispose();
        }
        finally { DestroyIcon(handle); }
    }

    string OverlayHint => !p.Overlay || currentHost==IntPtr.Zero ? "" : OverlayStatus switch
    {
        "controlMissing" => "\n"+L("overlay.controlMissing"),
        "pressFailed" => "\n"+L("overlay.pressFailed"),
        "accessMissing" => "\n"+L("accessMissing"),
        _ => ""
    };

    string HoverText()
    {
        string text=(debug ? L("a11y.debugPrefix") : "") + (Invalid ? State :
            string.Join("\n",Slots.Select(q=>L("hover.periodStatus",Period(q),q.Used==null ? SlotStatus(q) :
                Metric+" "+Percent(q)+" · "+ResetText(q)))));
        if (p.Center==2 && Selected.Length==2 && FocusRow is {} focus)
            text+="\n"+L("ring.hover.center",Period(focus));
        return text+OverlayHint;
    }

    string RingDescription(Quota[] rows,Quota? center)
    {
        string Part(Quota q,string label) => L(label,Period(q),q.Used == null ? SlotStatus(q) :
            Metric+" "+Percent(q)+" "+ResetText(q));
        string text = (debug ? L("a11y.debugPrefix") : "") +
            Part(rows[0],rows.Length==1 ? "a11y.ring.single" : "a11y.ring.outer");
        if (rows.Length == 2)
            text += Part(rows[1],"a11y.ring.inner") + L("a11y.ring.center",Period(center ?? rows[p.Center==1 ? 1:0]));
        text += " "+L(p.Used ? "a11y.clockwise" : "a11y.counterclockwise")+" "+State;
        if (!Invalid && data.Count>0 && data.Select(p.Pool).Length>0)
            text += " "+L("panel.card.a11y",data.CountKnown ? L("cards.available",data.Count) : L("cards.countUnknown"))+
                " "+string.Join(", ",data.Cards.Select(Beijing));
        return text+OverlayHint;
    }

    void Draw()
    {
        presented = Signature;
        var rows = Selected;
        var center = FocusRow;
        double size = overlayActive ? 26 : p.Size;
        Width = Height = size;
        face.Children.Clear();
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double mid = size/2;
            Point origin = new(mid,mid);
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,size,size));
            dc.DrawEllipse(RingFill,new Pen(B(dark ? "24FFFFFF" : "1F000000"),.7),
                origin,mid-.7,mid-.7);
            for (int i = 0; i < Math.Max(rows.Length,1); i++)
            {
                bool tiny = size <= 32, dual = rows.Length == 2;
                double stroke = tiny ? (dual ? 1.25 : 2) : dual ? 2 : Math.Max(2.6,size*.048);
                double r = mid - (tiny ? 2.3 : 4.5) - (stroke + (tiny ? 1.1 : 2))*i;
                dc.DrawEllipse(null, new Pen(Contrast ? SystemColors.GrayTextBrush : B(dark ? "1AFFFFFF" : "1A000000"), stroke), origin, r, r);
                if (i >= rows.Length || rows[i].Used == null || Value(rows[i]) <= 0) continue;
                var pen = new Pen(Hue(rows[i].Used!.Value), stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                double part = Value(rows[i]) / 100;
                if (part >= 1) dc.DrawEllipse(null, pen, origin, r, r);
                else
                {
                    double angle = part * Math.Tau * (p.Used ? 1 : -1);
                    var arc = new StreamGeometry();
                    using (var path = arc.Open())
                    {
                        path.BeginFigure(new(mid,mid-r), false, false);
                        path.ArcTo(new(mid+r*Math.Sin(angle),mid-r*Math.Cos(angle)),new(r,r),0,part>.5,
                            p.Used ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,true,false);
                    }
                    dc.DrawGeometry(null, pen, arc);
                }
            }
        }
        var layout = new Grid { Width = size, Height = size };
        layout.Children.Add(new Image { Source = new DrawingImage(visual.Drawing) });
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        string label = center == null ? (busy && last == default ? "…" : "—") : QuotaState.Percent(Value(center),size < 50);
        double font = size <= 32 ? (rows.Length == 2 ? Math.Max(8.5,size*(label.Length>2?.32:.4)) :
            Math.Max(10,size*(label.Length>2?.38:.48))) : size*(rows.Length == 2 ? .26 : label.Length>4 ? .245 : .29);
        var digits = Text(label,font,Contrast ? Ink : dark ? Brushes.White : B("1F2936"),true);
        Typography.SetNumeralAlignment(digits,FontNumeralAlignment.Tabular);
        stack.Children.Add(new Viewbox { MaxWidth = size*(rows.Length == 2 ? .69 : .78), StretchDirection = StretchDirection.DownOnly, Child = digits });
        if (size > 32)
        {
            var caption = debug ? L("debug.badge") : center == null ?
                L(network.Offline ? "caption.offline" : Stale || Selected.Any(x=>x.Reset<=Now) ? "caption.stale" :
                    busy ? "caption.loading" : status == "status.timeout" ? "caption.timeout" :
                    status == "status.missingCLI" ? "caption.notConnected" : "caption.unknown") :
                center.Minutes == 300 ? L("ring.caption.fiveHours",Metric) :
                rows.Length == 2 ? L("ring.caption.week",Metric) : Metric;
            var sub = Text(caption,Math.Max(8,size*.13),Soft,true);
            sub.MaxWidth = size*.68;
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(sub);
        }
        digits.TextAlignment = TextAlignment.Center;
        layout.Children.Add(stack);
        face.Children.Add(layout);
        hover.Content = HoverText();
        UpdateTray(rows);
        System.Windows.Automation.AutomationProperties.SetName(face,RingDescription(rows,center));
        var help=overlayActive ? L("ring.help.overlay") : L("ring.help.quotaPanel")+" "+
            L(p.Overlay ? "ring.help.overlayLocked" : p.Locked ? "ring.help.locked" :
                host!=null ? "ring.help.follow" : "ring.help.free");
        System.Windows.Automation.AutomationProperties.SetHelpText(face,help);
    }
}
