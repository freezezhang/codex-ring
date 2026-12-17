using System;
using System.IO;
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
            p.Language = "zh-Hans";
            Translate();
            data = new(new() { ["codex"] = [new(10080,38,Now.AddDays(4)), new(300,77,Now.AddHours(2))] },
                "demo@example.com","prolite",2,[Now.AddHours(18), Now.AddDays(3)]);
            last = Now;
            status = "status.available";
            p.Costs = true;
            costStatus = "api.status.connected";
            spent = 32.5m;
            cycle = DateTime.Today.AddDays(-10);
            end = cycle.AddMonths(1);
            Apply();
            Show();
            SavePreview(face,"ring");
            SavePreview((FrameworkElement)strip.Content,"strip");
            Settings();
            for (page = 0; page <= 7; page++)
            {
                p.Theme = page == 2 ? 2 : 1;
                SetTheme();
                BuildPage();
                SavePreview((FrameworkElement)settings!.Content,"settings"+page);
            }
            TogglePanel(null);
            SavePreview((FrameworkElement)panel!.Content,"panel");
            panel.Close();
            if (panel != null) throw new InvalidOperationException("Panel did not close");
            dismissed = default;
            TogglePanel(this);
            if (panel == null) throw new InvalidOperationException("Compact panel did not open");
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
