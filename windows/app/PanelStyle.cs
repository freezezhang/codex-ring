using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;

namespace CodexRing;

sealed partial class RingWindow
{
    // Only light mode needs distinct popover colors.
    Brush PanelInk => dark || Contrast ? Ink : B("202022");
    Brush PanelSecondary => Contrast ? Ink : dark ? Soft : B("5E5E63");
    Brush PanelDivider => Contrast ? Ink : B(dark ? "30FFFFFF" : "22000000");
    Brush PanelSurface => dark || Contrast ? Back : B("FAF2F2F4");

    Brush PanelHue(double used) => Contrast ? Ink : B((used,dark) switch {
        (>=90,true) => "FF6961", (>=80,true) => "FF9F0A", (>=70,true) => "FFDA33", (_,true) => "139BFF",
        (>=90,false) => "C5342C", (>=80,false) => "BE5900", (>=70,false) => "A76A00", _ => "007AFF" });

    TextBlock PanelText(string value,double size=13,Brush? color=null,bool bold=false)
    {
        var text = Text(value,size,color ?? PanelInk,bold);
        text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
        text.LineHeight=Math.Ceiling(size*1.25);
        Typography.SetNumeralAlignment(text,FontNumeralAlignment.Tabular);
        return text;
    }

    Border SectionCard(UIElement content)
    {
        var card = Box(content,dark || Contrast ? Paper : B("CFFFFFFF"),12,11.5);
        card.BorderThickness = new(.5);
        card.BorderBrush = Contrast ? Ink : B(dark ? "12FFFFFF" : "12000000");
        return card;
    }

    // Keep the label at its natural size and let the trailing value use the remaining width.
    static Grid PanelRow(FrameworkElement label,FrameworkElement value,double gap=8, double top=0)
    {
        var row = new Grid { Margin = new(0,top,0,0) };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new());
        label.Margin = new(0,0,gap,0);
        row.Children.Add(label);
        Grid.SetColumn(value,1);
        row.Children.Add(value);
        return row;
    }

    static Viewbox RightValue(TextBlock value) => new() {
        Child = value, HorizontalAlignment=HorizontalAlignment.Right,
        VerticalAlignment=VerticalAlignment.Center, StretchDirection=StretchDirection.DownOnly };

    static void FitEmail(TextBlock label,string email)
    {
        label.ToolTip = email;
        label.TextAlignment = TextAlignment.Right;
        label.SizeChanged += (_,_) => {
            if (label.ActualWidth<=0) return;
            var typeface = new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch);
            bool Fits(string s) => new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                typeface,label.FontSize,label.Foreground,VisualTreeHelper.GetDpi(label).PixelsPerDip).Width <= label.ActualWidth-1;
            if (Fits(email)) { label.Text = email; return; }
            var chars = new StringInfo(email);
            int lo=0, hi=chars.LengthInTextElements;
            string Abbreviate(int count)
            {
                int head = (count+1)/2, tail = count/2;
                return (head>0 ? chars.SubstringByTextElements(0,head) : "")+"…"+
                    (tail>0 ? chars.SubstringByTextElements(chars.LengthInTextElements-tail) : "");
            }
            while (lo<hi)
            {
                int mid=(lo+hi+1)/2;
                if (Fits(Abbreviate(mid))) lo=mid;
                else hi=mid-1;
            }
            label.Text=Abbreviate(lo);
        };
    }

    Border AccountCard()
    {
        var account = new StackPanel();
        var title = PanelText(L("panel.account"),15,PanelInk,true);
        title.FontWeight = FontWeights.Bold;
        var address = debug ? L("debug.badge") : identity.Email.Length>0 ? identity.Email :
            L(identityQuery!=null ? "panel.account.loading":"panel.account.missing");
        var email = PanelText(address,15);
        email.FontWeight=FontWeights.Medium;
        FitEmail(email,address);
        AutomationProperties.SetName(email,L("panel.account.a11y",address));
        account.Children.Add(PanelRow(title,email,12));
        var updated = PanelText("",11.5,PanelSecondary);
        var plan = PanelText(Plan,12,PanelSecondary);
        plan.FontWeight=FontWeights.Medium;
        AutomationProperties.SetName(plan,L("panel.plan.a11y",Plan));
        account.Children.Add(PanelRow(updated,RightValue(plan),12,8));
        string timestamp = last==default ? L("common.neverRefreshed") :
            L("menu.refreshedAt",last.ToOffset(TimeSpan.FromHours(8)).ToString("HH:mm:ss"));
        clockUpdates.Add(() => updated.Text = Live.Length==0 ? "" : busy ? L("common.refreshing") : timestamp);
        var card = SectionCard(account);
        card.Margin = new(12,12,12,0);
        return card;
    }

    // Overlay the scrollbar in the gutter so long lists do not narrow the cards.
    static readonly ControlTemplate PanelScroll = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollViewer">
          <Grid Background="{TemplateBinding Background}">
            <ScrollContentPresenter x:Name="PART_ScrollContentPresenter" Content="{TemplateBinding Content}"/>
            <ScrollBar x:Name="PART_VerticalScrollBar" Orientation="Vertical" Width="10"
                HorizontalAlignment="Right" Margin="0,8,1,8" Foreground="{TemplateBinding Foreground}"
                Minimum="0" Maximum="{TemplateBinding ScrollableHeight}" ViewportSize="{TemplateBinding ViewportHeight}"
                Value="{Binding VerticalOffset, Mode=OneWay, RelativeSource={RelativeSource TemplatedParent}}"
                Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}">
              <ScrollBar.Template>
                <ControlTemplate TargetType="ScrollBar">
                  <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="Vertical">
                    <Track.DecreaseRepeatButton>
                      <RepeatButton Command="ScrollBar.PageUpCommand" Opacity="0" Focusable="False"/>
                    </Track.DecreaseRepeatButton>
                    <Track.Thumb>
                      <Thumb Foreground="{TemplateBinding Foreground}" MinHeight="20" MinWidth="0" Width="10">
                        <Thumb.Template>
                          <ControlTemplate TargetType="Thumb">
                            <Border Background="Transparent">
                              <Border Width="4" HorizontalAlignment="Center" CornerRadius="2" Background="{TemplateBinding Foreground}" Opacity=".55"/>
                            </Border>
                          </ControlTemplate>
                        </Thumb.Template>
                      </Thumb>
                    </Track.Thumb>
                    <Track.IncreaseRepeatButton>
                      <RepeatButton Command="ScrollBar.PageDownCommand" Opacity="0" Focusable="False"/>
                    </Track.IncreaseRepeatButton>
                  </Track>
                </ControlTemplate>
              </ScrollBar.Template>
            </ScrollBar>
          </Grid>
        </ControlTemplate>
        """);

    Border PanelFooter()
    {
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        void ActionIcon(string icon,string name,Action run)
        {
            var b = Button(icon,run);
            if (name=="panel.refresh") refreshButton=b;
            b.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");
            b.FontSize=15;
            b.Width=b.Height=28;
            b.Padding=new(0);
            b.Foreground=PanelSecondary;
            b.Background=Brushes.Transparent;
            b.ToolTip=L(name);
            b.Margin=new(12,0,0,0);
            b.MouseEnter += (_,_) => {
                b.Opacity=1;
                b.Background=Contrast ? SystemColors.HighlightBrush : B(dark ? "19FFFFFF" : "10000000");
                b.Foreground=Contrast ? SystemColors.HighlightTextBrush : PanelInk;
            };
            b.MouseLeave += (_,_) => { b.Background=Brushes.Transparent; b.Foreground=PanelSecondary; };
            b.IsEnabledChanged += (_,_) => b.Opacity=b.IsEnabled ? 1 : .45;
            AutomationProperties.SetName(b,L(name));
            actions.Children.Add(b);
        }
        ActionIcon("\uE72C","panel.refresh",ManualRefresh);
        ActionIcon("\uE713","common.settings",Settings);
        ActionIcon("\uE7E8","menu.quit",Quit);
        var brand=PanelText("CodexRing",15,PanelSecondary);
        brand.FontWeight=FontWeights.Medium;
        return new Border { Child=Pair(brand,actions), Padding=new(20,10,20,10),
            BorderThickness=new(0,.5,0,0), BorderBrush=PanelDivider };
    }
}
