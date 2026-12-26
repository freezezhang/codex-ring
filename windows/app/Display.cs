using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
    static Brush Hue(double used) => B(used switch {
        >=90 => "FF595E", >=80 => "FF962D", >=70 => "FFCE36", _ => "26A9FC" });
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
        var key = $"{label}/{p.Number}/{center?.Used}";
        if (iconKey == key) return;
        iconKey = key;
        using var bmp = new D.Bitmap(64,64);
        using var g = D.Graphics.FromImage(bmp);
        g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
        var color = ((SolidColorBrush)(center == null ? B("A2AEBD") : Hue(center.Used!.Value))).Color;
        using var fill = new D.SolidBrush(D.Color.FromArgb(color.R, color.G, color.B));
        if (p.Number)
        {
            g.FillRoundedRectangle(fill, new D.Rectangle(0, 4, 64, 56), new D.Size(10,10));
            using var font = new D.Font("Segoe UI", label.Length == 3 ? 32 : 43, D.FontStyle.Bold, D.GraphicsUnit.Pixel);
            using var format = new D.StringFormat { Alignment = D.StringAlignment.Center,
                LineAlignment = D.StringAlignment.Center, FormatFlags = D.StringFormatFlags.NoWrap };
            g.DrawString(label, font, D.Brushes.Black, new D.PointF(32,30), format);
        }
        else
        {
            using var track = new D.Pen(D.Color.SlateGray, 11);
            using var pen = new D.Pen(fill, 11);
            g.DrawEllipse(track, 7,7,50,50);
            g.DrawArc(pen, 7,7,50,50,-90, (float)(center == null ? 260 : Value(center) * (p.Used ? 3.6 : -3.6)));
        }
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
                double r = 33 - 5 * i, stroke = rows.Length == 2 ? 3.6 : 5;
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
        stack.Children.Add(Text(label, label.Length >= 4 ? 16 : size < 50 ? 24 : 20, Ink, true));
        if (size >= 50 && center != null)
        {
            var sub = Text(debug ? L("debug.badge") : center.Minutes == 300 ? L("ring.caption.fiveHours",Metric) : rows.Length == 2 ? L("ring.caption.week",Metric) : Metric, 10, Soft, true);
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(sub);
        }
        foreach (TextBlock t in stack.Children) t.TextAlignment = TextAlignment.Center;
        layout.Children.Add(stack);
        face.Children.Add(new Viewbox { Child = layout });
        string tip = Invalid ? State : string.Join("\n", Slots.Select(q =>
            q.Used == null ? $"{Period(q)}  {SlotStatus(q)}" :
            $"{Period(q)}  {Metric} {Percent(q)}  ·  " + (q.Reset is {} d ? L("reset.at",Beijing(d)) : L("reset.timeMissing"))));
        face.ToolTip = tip;
        if (p.Tray || smoke) TrayIcon(center);
        var trayTip = "CodexRing\n" + tip;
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
