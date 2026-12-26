using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using D = System.Drawing;
using Microsoft.Win32;

namespace CodexRing;

sealed partial class RingWindow
{
    bool dark;
    static SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString("#" + hex));
    Brush Ink => B(dark ? "F2F5FB" : "182333");
    Brush Soft => B(dark ? "A7B3C7" : "556579");
    Brush Back => B(dark ? "171C25" : "F3F6FA");
    Brush Paper => B(dark ? "232B37" : "FFFFFF");
    Brush Line => B(dark ? "354050" : "E1E7EF");
    Brush Accent => B(dark ? "73C8FF" : "006AC6");
    Brush Tint => B(dark ? "233E59" : "DCEEFF");
    Brush Hue(double used) => B((used,dark) switch {
        (>=90,true) => "F2727D", (>=80,true) => "F4A24D", (>=70,true) => "F2CE58", (_,true) => "69B5F6",
        (>=90,false) => "C44252", (>=80,false) => "C56816", (>=70,false) => "A87900", _ => "2678B8" });
    void SetTheme()
    {
        dark = p.Theme == 2 || p.Theme == 0 && Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0;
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

    string iconKey = "";
    void TrayIcon(Quota? center)
    {
        string label = center == null ? "–" : $"{Value(center):0}";
        var key = p.Number ? $"{label}/{center?.Used}" : "icon";
        if (iconKey == key) return;
        iconKey = key;
        if (!p.Number)
        {
            using var stream = Application.GetResourceStream(new Uri("icon.png",UriKind.Relative)).Stream;
            using var source = new D.Bitmap(stream);
            using var scaled = new D.Bitmap(source,48,48);
            SetIcon(scaled);
            return;
        }
        using var bmp = new D.Bitmap(64,64);
        using var g = D.Graphics.FromImage(bmp);
        g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
        var color = ((SolidColorBrush)B(center?.Used switch {
            null => "A2AEBD", >=90 => "F2727D", >=80 => "F4A24D", >=70 => "F2CE58", _ => "69B5F6"
        })).Color;
        using var fill = new D.SolidBrush(D.Color.FromArgb(color.R, color.G, color.B));
        g.FillRoundedRectangle(fill, new D.Rectangle(0, 4, 64, 56), new D.Size(10,10));
        using var font = new D.Font("Segoe UI", label.Length == 3 ? 32 : 43, D.FontStyle.Bold, D.GraphicsUnit.Pixel);
        using var format = new D.StringFormat { Alignment = D.StringAlignment.Center,
            LineAlignment = D.StringAlignment.Center, FormatFlags = D.StringFormatFlags.NoWrap };
        g.DrawString(label, font, D.Brushes.Black, new D.PointF(32,30), format);
        SetIcon(bmp);
    }

    void SetIcon(D.Bitmap bmp)
    {
        var handle = bmp.GetHicon();
        try
        {
            var old = tray.Icon;
            tray.Icon = (D.Icon)D.Icon.FromHandle(handle).Clone();
            old?.Dispose();
        }
        finally { DestroyIcon(handle); }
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
            Point origin = new(38,38);
            dc.DrawEllipse(B(dark ? "242E3D" : "FAFCFF"), new Pen(Line, 1), origin, 37.5, 37.5);
            for (int i = 0; i < Math.Max(rows.Length,1); i++)
            {
                bool tiny = size <= 32, dual = rows.Length == 2;
                double stroke = tiny ? (dual ? 1.25 : 2) : dual ? 2 : Math.Max(2.6,size*.048);
                double r = (size/2 - (tiny ? 2.3 : 4.5) - (stroke + (tiny ? 1.1 : 2))*i)*76/size;
                stroke *= 76/size;
                dc.DrawEllipse(null, new Pen(B(dark ? "424F61" : "DAE5F1"), stroke), origin, r, r);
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
                        path.BeginFigure(new(38,38-r), false, false);
                        path.ArcTo(new(38+r*Math.Sin(angle),38-r*Math.Cos(angle)),new(r,r),0,part>.5,
                            p.Used ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,true,false);
                    }
                    dc.DrawGeometry(null, pen, arc);
                }
            }
        }
        var layout = new Grid { Width = 76, Height = 76 };
        layout.Children.Add(new Image { Source = new DrawingImage(visual.Drawing) });
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        string label = center == null ? (busy && last == default ? "…" : "—") : QuotaState.Percent(Value(center),size < 50);
        double font = size <= 32 ? (rows.Length == 2 ? Math.Max(8.5,size*(label.Length>2?.32:.4)) :
            Math.Max(10,size*(label.Length>2?.38:.48))) : size*(rows.Length == 2 ? .26 : label.Length>4 ? .245 : .29);
        var digits = Text(label,font*76/size,Ink,true);
        Typography.SetNumeralAlignment(digits,FontNumeralAlignment.Tabular);
        stack.Children.Add(new Viewbox { MaxWidth = rows.Length == 2 ? 52 : 59, StretchDirection = StretchDirection.DownOnly, Child = digits });
        if (size > 32)
        {
            var caption = debug ? L("debug.badge") : center == null ?
                L(network.Offline ? "caption.offline" : Stale || Selected.Any(x=>x.Reset<=Now) ? "caption.stale" :
                    busy ? "caption.loading" : status == "status.timeout" ? "caption.timeout" :
                    status == "status.missingCLI" ? "caption.notConnected" : "caption.unknown") :
                center.Minutes == 300 ? L("ring.caption.fiveHours",Metric) :
                rows.Length == 2 ? L("ring.caption.week",Metric) : Metric;
            var sub = Text(caption,10,Soft,true);
            sub.MaxWidth = 46;
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(sub);
        }
        digits.TextAlignment = TextAlignment.Center;
        layout.Children.Add(stack);
        face.Children.Add(new Viewbox { Child = layout });
        string tip = Invalid ? State : string.Join("\n", Slots.Select(q =>
            q.Used == null ? $"{Period(q)}  {SlotStatus(q)}" :
            $"{Period(q)}  {Metric} {Percent(q)}  ·  " + (q.Reset is {} d ? L("reset.at",Beijing(d)) : L("reset.timeMissing"))));
        face.ToolTip = tip;
        if (p.Tray || smoke) TrayIcon(center);
        var trayTip = !p.Number ? "CodexRing" : "CodexRing\n" + string.Join(" | ",rows.Select(q =>
            $"{Period(q)} {Metric} {Percent(q)}")) + (Invalid ? "\n" + State : "");
        System.Windows.Automation.AutomationProperties.SetName(face,tip +
            (rows.Length == 2 ? "\n"+L("settings.ring.center")+" "+Period(center ?? (p.Center == 1 ? rows[^1] : rows[0])) : ""));
        tray.Text = trayTip[..Math.Min(127,trayTip.Length)];
        tray.Visible = p.Tray && !smoke;

        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(Text("◉", 16, center == null ? Soft : Hue(center.Used!.Value), true));
        line.Children.Add(Text("  " + (debug ? L("debug.badge") : Metric) + "  ", 12, Soft));
        if (rows.Length == 0) line.Children.Add(Text("—",14,Ink,true));
        foreach (var q in rows)
        {
            if (q != rows[0]) line.Children.Add(Text("   │   ",12,Soft));
            line.Children.Add(Text(Period(q) + " ",12,Ink));
            line.Children.Add(Text(Percent(q),14,q.Used == null ? Soft : q.Used < 70 ? Accent : Hue(q.Used.Value),true));
        }
        var pill = Box(line,Paper,16,0);
        pill.Padding = new(12,5,12,5);
        pill.BorderBrush = Line;
        pill.BorderThickness = new(1);
        strip.Content = pill;
        strip.ToolTip = tip;
        if (!smoke) PlaceStrip();
    }
}
