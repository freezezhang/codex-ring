using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace CodexRing;

sealed partial class RingWindow
{
    // The stock WPF menu paints its own light icon gutter, even on a dark background.
    static readonly ControlTemplate MenuFrame = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ContextMenu">
          <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="1" CornerRadius="9" Padding="4" SnapsToDevicePixels="True">
            <ScrollViewer Template="{DynamicResource MenuScroll}" VerticalScrollBarVisibility="Auto"
                          HorizontalScrollBarVisibility="Disabled" Background="Transparent">
              <ItemsPresenter KeyboardNavigation.DirectionalNavigation="Cycle"/>
            </ScrollViewer>
          </Border>
        </ControlTemplate>
        """);

    static readonly ControlTemplate MenuRow = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="MenuItem">
          <Grid Background="Transparent" MinHeight="29">
            <Border x:Name="Highlight" CornerRadius="5" Background="{TemplateBinding Background}" Opacity="0"/>
            <ContentPresenter ContentSource="Icon" HorizontalAlignment="Left" VerticalAlignment="Center"
                              Margin="5,0,0,0"/>
            <Path x:Name="Check" Stroke="{TemplateBinding Foreground}" StrokeThickness="1.6"
                  StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"
                  HorizontalAlignment="Left" VerticalAlignment="Center" Margin="8,0,0,0"
                  Data="M1,5 L4,8 L10,1" Visibility="Hidden"/>
            <ContentPresenter ContentSource="Header" VerticalAlignment="Center" Margin="27,4,18,4"
                              RecognizesAccessKey="True"/>
          </Grid>
          <ControlTemplate.Triggers>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property="IsChecked" Value="True"/>
                <Condition Property="Icon" Value="{x:Null}"/>
              </MultiTrigger.Conditions>
              <Setter TargetName="Check" Property="Visibility" Value="Visible"/>
            </MultiTrigger>
            <Trigger Property="IsHighlighted" Value="True">
              <Setter TargetName="Highlight" Property="Opacity" Value="1"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False">
              <Setter Property="Opacity" Value="0.58"/>
              <Setter TargetName="Highlight" Property="Opacity" Value="0"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    static readonly ControlTemplate MenuDivider = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Separator">
          <Border Height="1" Margin="7,4" Background="{TemplateBinding Background}"/>
        </ControlTemplate>
        """);

    void SetMenuIcon(MenuItem item,string key)
    {
        var path=key switch
        {
            "menu.refreshNow" => "M13.5,6 A5.8,5.8 0 1 0 13.5,10 M13.5,2.5 V6 H10",
            "menu.pin" => "M5,2 H11 L10,3.5 V7 L12.4,9.5 H3.6 L6,7 V3.5 Z M8,9.5 V15",
            "menu.hideRing" => "M2,2 L14,14 M5.5,4 Q10.8,1.8 15,8 L12.6,10.6 M3.4,5.4 L1,8 Q5.2,14.2 10.5,12 M6,6 A2.8,2.8 0 0 0 10,10",
            "settings.ring.show" => "M1,8 Q8,-2 15,8 Q8,18 1,8 Z M10.4,8 A2.4,2.4 0 1 1 5.6,8 A2.4,2.4 0 1 1 10.4,8 Z",
            "common.settings" => "M6.7,1.2 H9.3 L9.8,3 11,3.6 12.8,3 14.2,5.3 12.9,6.8 V9.2 L14.2,10.7 12.8,13 11,12.4 9.8,13 9.3,14.8 H6.7 L6.2,13 5,12.4 3.2,13 1.8,10.7 3.1,9.2 V6.8 L1.8,5.3 3.2,3 5,3.6 6.2,3 Z M10.5,8 A2.5,2.5 0 1 1 5.5,8 A2.5,2.5 0 1 1 10.5,8 Z",
            "menu.quit" => "M8,1.5 V8 M4.6,3.5 A6,6 0 1 0 11.4,3.5",
            _ => null
        };
        if (path==null) return;
        bool pin=key=="menu.pin";
        item.Icon=new System.Windows.Shapes.Path {
            Width=16,Height=16,Data=Geometry.Parse(path),Stroke=Ink,StrokeThickness=1.35,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            Fill=pin && item.IsChecked ? Ink : null,
            RenderTransform=pin ? new RotateTransform(40,8,8) : Transform.Identity
        };
    }

    void ThemeMenu(ContextMenu menu)
    {
        if (Contrast) return;
        menu.Template=MenuFrame;
        menu.Resources["MenuScroll"]=PanelScroll;
        menu.Background=Paper;
        menu.BorderBrush=Line;
        menu.Foreground=Ink;
        menu.MinWidth=Math.Max(176,menu.MinWidth);
        menu.FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
        menu.FontSize=13;
        foreach (var child in menu.Items)
        {
            if (child is MenuItem item)
            {
                item.Template=MenuRow;
                item.Background=Tint;
                item.Foreground=Ink;
            }
            else if (child is Separator divider)
            {
                divider.Template=MenuDivider;
                divider.Background=Line;
            }
        }
    }
}
