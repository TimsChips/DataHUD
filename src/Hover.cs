using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;

namespace DataHUD;

/// Labels light up at once; the explanation slides out beside the panel, never over it, once the pointer rests.
public static class Hover
{
    const int Delay = 350; // ms the pointer must rest, so passing over things opens nothing
    static readonly Dictionary<string, FrameworkElement> Zones = new();

    /// The delay is not passed down from a window to what is inside it, so it is changed for every element.
    public static void Init()
    {
        ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(Delay));
        ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(0)); // the next label waits just as long
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.ToolTipOpeningEvent, new ToolTipEventHandler((s, e) =>
        {
            if (ReferenceEquals(s, e.OriginalSource) && s is FrameworkElement at && Window.GetWindow(at) is { } w) { if (w is Panel p) Beside(at, p); else if (w is Strip) Above(at, w); }
        }));
    }

    /// Puts the tip over the taskbar, clear of the numbers and their buttons. Windows turns it around where there is no room above.
    static void Above(FrameworkElement at, Window strip)
    {
        ToolTipService.SetPlacement(at, PlacementMode.Top);
        double top = strip.TranslatePoint(new System.Windows.Point(), at).Y; ToolTipService.SetPlacementRectangle(at, new Rect(0, top - 14, Math.Max(1, at.ActualWidth), strip.ActualHeight + 28));
    }

    /// Puts the tip to the left of the panel, level with what is being pointed at.
    static void Beside(FrameworkElement at, Window panel)
    {
        ToolTipService.SetPlacement(at, PlacementMode.Left);
        double left = panel.TranslatePoint(new System.Windows.Point(), at).X, right = panel.TranslatePoint(new System.Windows.Point(panel.ActualWidth, 0), at).X; // in the element's own scale
        ToolTipService.SetPlacementRectangle(at, new Rect(left, -6, right - left, at.ActualHeight + 12));
    }

    /// zone is the area that reacts, label the words that move. They are the same for headings, which only light up.
    public static void Add(FrameworkElement zone, TextBlock label, string? tip, string key = "")
    {
        if (tip == null) return;
        if (key != "") Zones[key] = zone;
        zone.ToolTip = tip;
        if (zone is System.Windows.Controls.Panel { Background: null } p) p.Background = System.Windows.Media.Brushes.Transparent;
        // The label borrows a brush of its own only while it changes color, so at rest it follows the theme.
        var rest = (SolidColorBrush)label.Foreground; SolidColorBrush? ink = null; bool over = false;
        var shift = new TranslateTransform(); if (zone != label) label.RenderTransform = shift;
        void To(Color c, double x, int ms)
        {
            var time = TimeSpan.FromMilliseconds(ms); var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (ink == null) label.Foreground = ink = new SolidColorBrush(rest.Color);
            var fade = new ColorAnimation(c, time) { EasingFunction = ease }; var mine = ink;
            if (!over) fade.Completed += (_, _) => { if (over || ink != mine) return; label.Foreground = rest; ink = null; };
            ink.BeginAnimation(SolidColorBrush.ColorProperty, fade);
            if (SystemParameters.ClientAreaAnimation) shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, time) { EasingFunction = ease });
        }
        zone.MouseEnter += (_, _) => { over = true; To(((SolidColorBrush)Theme.AccentSoft).Color, 4, 200); };
        zone.MouseLeave += (_, _) => { over = false; To(rest.Color, 0, 300); };
    }

    public static ResourceDictionary Style() => (ResourceDictionary)System.Windows.Markup.XamlReader.Parse("""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:d="clr-namespace:DataHUD;assembly=@here">
          <PopupAnimation x:Key="{x:Static SystemParameters.ToolTipPopupAnimationKey}">None</PopupAnimation>
          <Style TargetType="ToolTip">
            <Setter Property="OverridesDefaultStyle" Value="True"/><Setter Property="HasDropShadow" Value="False"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ToolTip">
              <Border x:Name="Card" Opacity="0" Margin="0,0,12,0" Background="{DynamicResource Tip}" BorderBrush="{DynamicResource Frame}" BorderThickness="1" CornerRadius="6" Padding="10,7,10,8" MaxWidth="250">
                <Border.RenderTransform><TranslateTransform x:Name="Slide" X="12"/></Border.RenderTransform>
                <Grid>
                  <TextBlock Text="{TemplateBinding Content, Converter={x:Static d:DegreeWords.It}}" TextWrapping="Wrap" Foreground="{DynamicResource Text}" FontSize="12" LineHeight="17" FontFamily="Segoe UI Variable Text, Segoe UI"/>
                  <TextBlock Text="{TemplateBinding Content, Converter={x:Static d:Asides.It}}" HorizontalAlignment="Right" VerticalAlignment="Bottom" TextAlignment="Right" Foreground="{DynamicResource Dim}" FontSize="12" LineHeight="17" FontFamily="Segoe UI Variable Text, Segoe UI"/>
                </Grid>
              </Border>
              <ControlTemplate.Triggers><EventTrigger RoutedEvent="FrameworkElement.Loaded"><BeginStoryboard><Storyboard>
                <DoubleAnimation Storyboard.TargetName="Card" Storyboard.TargetProperty="Opacity" To="1" Duration="0:0:0.22"/>
                <DoubleAnimation Storyboard.TargetName="Slide" Storyboard.TargetProperty="X" To="0" Duration="0:0:0.32"><DoubleAnimation.EasingFunction><CubicEase EasingMode="EaseOut"/></DoubleAnimation.EasingFunction></DoubleAnimation>
              </Storyboard></BeginStoryboard></EventTrigger></ControlTemplate.Triggers>
            </ControlTemplate></Setter.Value></Setter>
          </Style>
        </ResourceDictionary>
        """.Replace("@here", typeof(Hover).Assembly.GetName().Name));

    // ---- developer check ----

    /// Starts the built-in tooltip timer as a hover would (the real pointer stays put), times the tip and pictures it as it appears.
    public static void Test(Window win, string key, string file)
    {
        var log = new List<string>(); var zone = Zones[key];
        log.Add($"delay setting {ToolTipService.GetInitialShowDelay(zone)} ms");
        System.Windows.Controls.ToolTip? tip = null; var clock = new Stopwatch(); double opened = -1;
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ToolTip), System.Windows.Controls.ToolTip.OpenedEvent, new RoutedEventHandler((s, _) => { tip = (System.Windows.Controls.ToolTip)s; opened = clock.ElapsedMilliseconds; }));
        const System.Reflection.BindingFlags any = (System.Reflection.BindingFlags)0x3C; // public or not, static or not
        var service = typeof(FrameworkElement).GetProperty("PopupControlService", any)!.GetValue(null)!;
        var inspect = service.GetType().GetMethod("BeginShowToolTip", any)!;
        clock.Start();
        zone.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = UIElement.MouseEnterEvent });
        // Sweep: touch five labels for 120 ms each, then rest on the last.
        foreach (var z in Zones.Values.Where(z => z != zone && z.IsVisible).Take(5))
        {
            inspect.Invoke(service, new object[] { z, Enum.ToObject(inspect.GetParameters()[1].ParameterType, 0) }); Wait(120);
        }
        log.Add($"tips opened while sweeping past: {(opened < 0 ? "none" : "some")}"); opened = -1; tip = null; clock.Restart();
        inspect.Invoke(service, new object[] { zone, Enum.ToObject(inspect.GetParameters()[1].ParameterType, 0) });
        double last = 0;
        while (opened < 0 && clock.ElapsedMilliseconds < 3000)
        {
            Wait(5); double now = clock.ElapsedMilliseconds;
            if (now - last > 60) log.Add($"window busy from {last} to {now} ms"); last = now;
        }
        log.Add($"tip opened after {opened} ms");
        for (int i = 0; tip != null && i < 5; i++)
        {
            var card = (Border)VisualTreeHelper.GetChild(tip, 0);
            log.Add($"+{clock.ElapsedMilliseconds - opened} ms: opacity {card.Opacity:0.00}, slide {((TranslateTransform)card.RenderTransform).X:0.0}");
            Wait(90);
        }
        if (tip != null)
        {
            var card = (Border)VisualTreeHelper.GetChild(tip, 0); double k = VisualTreeHelper.GetDpi(win).DpiScaleX;
            var a = card.PointToScreen(new System.Windows.Point()); var b = win.PointToScreen(new System.Windows.Point()); var c = zone.PointToScreen(new System.Windows.Point());
            log.Add($"tip right edge is {(b.X - a.X) / k - card.ActualWidth:0} px left of the panel; tip top {(a.Y - b.Y) / k:0}, label top {(c.Y - b.Y) / k:0}");
        }
        log.Add($"Windows animation effects on: {SystemParameters.ClientAreaAnimation}; label moved {((zone as System.Windows.Controls.Panel)?.Children[0].RenderTransform as TranslateTransform)?.X:0.0}");
        Save(win, file + ".panel.png"); if (tip != null) Save(tip, file + ".tip.png");
        System.IO.File.WriteAllLines(file, log);
    }
    static void Wait(int ms)
    {
        var f = new DispatcherFrame(); var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
    }
    static void Save(FrameworkElement e, string file)
    {
        var bmp = new RenderTargetBitmap((int)(e.ActualWidth * 2), (int)(e.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32); bmp.Render(e);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = System.IO.File.Create(file); enc.Save(f);
    }
}
