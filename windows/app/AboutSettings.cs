using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace CodexRing;

sealed partial class RingWindow
{
    // Vector outline from assets/GitHubMark.pdf, converted to WPF path coordinates.
    static readonly Geometry GitHubMark = Geometry.Parse("""
        M41.44 71.68
        C28.81 70.15 19.91 61.06 19.91 49.29
        C19.91 44.5 21.63 39.33 24.5 35.89
        C23.26 32.73 23.45 26.03 24.88 23.26
        C28.71 22.78 33.88 24.79 36.94 27.56
        C40.58 26.41 44.41 25.84 49.1 25.84
        C53.79 25.84 57.61 26.41 61.06 27.47
        C64.03 24.79 69.29 22.78 73.12 23.26
        C74.46 25.84 74.65 32.54 73.4 35.79
        C76.47 39.43 78.09 44.31 78.09 49.29
        C78.09 61.06 69.19 69.96 56.37 71.59
        C59.62 73.69 61.82 78.29 61.82 83.55 L61.82 93.5
        C61.82 96.37 64.22 98 67.09 96.85
        C84.41 90.25 98 72.93 98 51.49
        C98 24.4 75.99 2.3 48.9 2.3
        C21.82 2.3 0 24.4 0 51.49
        C0 72.73 13.49 90.34 31.68 96.95
        C34.26 97.9 36.75 96.18 36.75 93.6 L36.75 85.94
        C35.41 86.52 33.69 86.9 32.16 86.9
        C25.84 86.9 22.11 83.45 19.43 77.04
        C18.38 74.46 17.23 72.93 15.03 72.64
        C13.88 72.54 13.49 72.06 13.49 71.49
        C13.49 70.34 15.41 69.48 17.32 69.48
        C20.1 69.48 22.49 71.2 24.98 74.74
        C26.89 77.52 28.9 78.76 31.29 78.76
        C33.69 78.76 35.22 77.9 37.42 75.7
        C39.05 74.07 40.29 72.64 41.44 71.68 Z
        """);

    void AboutPage()
    {
        StartCard(18);
        var identityRow = new StackPanel { Orientation=Orientation.Horizontal, Margin=new(0,17,0,17) };
        var image = new Image { Source=Icon, Width=72, Height=72 };
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        var logo = Button(image,() => {
            if (++taps >= 5) { taps=0; ShowDebug(); }
        });
        logo.Background=Brushes.Transparent;
        logo.Padding=new(0);
        logo.ToolTip=L("about.icon.a11y");
        AutomationProperties.SetName(logo,L("about.icon.a11y"));
        AutomationProperties.SetAutomationId(logo,"about.icon");
        identityRow.Children.Add(logo);
        var identity = new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new(12,0,0,0) };
        identity.Children.Add(Text("CodexRing",20,Ink,true));
        var version=Text(L("about.version",Version),14,Soft);
        version.Margin=new(0,4,0,0);
        identity.Children.Add(version);
        identityRow.Children.Add(identity);
        group.Children.Add(identityRow);
        group.Children.Add(new Border { Height=1, Background=Line });

        const string repository="freezezhang/codex-ring";
        var linkContent=new StackPanel { Orientation=Orientation.Horizontal };
        linkContent.Children.Add(new System.Windows.Shapes.Path {
            Data=GitHubMark, Fill=Ink, Stretch=Stretch.Uniform, Width=13, Height=13,
            VerticalAlignment=VerticalAlignment.Center, Margin=new(0,0,6,0)
        });
        linkContent.Children.Add(Text(repository,15,Accent,true));
        var home=Button(Pair(Text(L("about.projectHome")),linkContent),() => Browse(""));
        home.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        home.Background=Brushes.Transparent;
        home.Padding=new(0);
        home.MinHeight=39;
        home.ToolTip=L("about.projectHome.help");
        AutomationProperties.SetName(home,L("about.projectHome")+" "+repository);
        AutomationProperties.SetAutomationId(home,"about.projectHome");
        AutomationProperties.SetHelpText(home,L("about.projectHome.help"));
        group.Children.Add(home);

        StartCard(10);
        checkUpdateButton=Button(UpdateActionLabel,UpdateAction);
        checkUpdateButton.Padding=new(10,3,10,3);
        AutomationProperties.SetAutomationId(checkUpdateButton,"updates.check");
        updateText=Text(updateStatus,14,Soft);
        updateText.Margin=new(0,0,12,0);
        updateText.MaxWidth=170;
        updateText.TextWrapping=TextWrapping.Wrap;
        var controls=new StackPanel { Orientation=Orientation.Horizontal };
        controls.Children.Add(updateText);
        controls.Children.Add(checkUpdateButton);
        Row("updates.section",controls);
        Switch("updates.automaticCheck",p.Updates,v=>UpdatePreference(true,v));
        if (SupportsInstall)
            Switch("updates.automaticInstall",p.Install,v=>UpdatePreference(false,v),p.Updates);
    }
}
