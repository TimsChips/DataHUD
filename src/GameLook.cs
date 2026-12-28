using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;

namespace DataHUD;

/// Hue from 0 to 360, the rest from 0 to 1.
public readonly record struct Hsv(double H, double S, double V)
{
    public static Hsv Of(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, top = Math.Max(r, Math.Max(g, b)), d = top - Math.Min(r, Math.Min(g, b));
        double h = d == 0 ? 0 : top == r ? (g - b) / d : top == g ? (b - r) / d + 2 : (r - g) / d + 4; return new((h * 60 + 360) % 360, top == 0 ? 0 : d / top, top);
    }
    public Color Rgb(byte solid = 255)
    {
        double h = H, s = S, v = V; byte F(int n) { double k = (n + h / 60) % 6; return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))))); } return Color.FromArgb(solid, F(5), F(3), F(1));
    }
}

/// A color wheel: around it the color, towards the middle paler.
public sealed class Wheel : FrameworkElement
{
    const int Px = 180; ImageSource? _disc; double _drawn = -1; Hsv _at;
    public event Action<Hsv>? Picked;
    public Hsv At { get => _at; set { _at = value; InvalidateVisual(); } }
    public Wheel() { Width = Height = Px; Cursor = System.Windows.Input.Cursors.Cross; System.Windows.Automation.AutomationProperties.SetName(this, "Color Wheel"); }
    /// The color at a point, seen from the middle, with 1 at the edge. Outside counts as the edge.
    public static Hsv Spot(double x, double y, double v) => new((Math.Atan2(y, x) * 180 / Math.PI + 360) % 360, Math.Min(1, Math.Sqrt(x * x + y * y)), v);
    static ImageSource Disc(double v)
    {
        const int n = Px * 2; var px = new int[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            double dx = (x + 0.5) * 2 / n - 1, dy = (y + 0.5) * 2 / n - 1, r = Math.Sqrt(dx * dx + dy * dy); double a = Math.Clamp((1 - r) * n / 2, 0, 1); if (a <= 0) continue;
            var c = Spot(dx, dy, v).Rgb(); px[y * n + x] = (int)(255 * a) << 24 | (int)(c.R * a) << 16 | (int)(c.G * a) << 8 | (int)(c.B * a);
        }
        var b = BitmapSource.Create(n, n, 192, 192, PixelFormats.Pbgra32, null, px, n * 4); b.Freeze(); return b;
    }
    protected override void OnRender(DrawingContext d)
    {
        double v = Math.Max(0.15, Math.Round(_at.V, 2)); if (_disc == null || v != _drawn) { _disc = Disc(v); _drawn = v; } // never quite black, or nothing would be left to click on
        d.DrawImage(_disc, new Rect(0, 0, Px, Px)); double a = _at.H * Math.PI / 180, r = _at.S * (Px / 2 - 1); var p = new Point(Px / 2 + Math.Cos(a) * r, Px / 2 + Math.Sin(a) * r);
        d.DrawEllipse(new SolidColorBrush(_at.Rgb()), new Pen(Brushes.Black, 3.5), p, 6.5, 6.5); d.DrawEllipse(null, new Pen(Brushes.White, 1.8), p, 6.5, 6.5);
    }
    void Pick(Point p) { At = Spot(p.X * 2 / Px - 1, p.Y * 2 / Px - 1, _at.V); Picked?.Invoke(_at); }
    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e) { CaptureMouse(); Pick(e.GetPosition(this)); }
    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e) { if (IsMouseCaptured) Pick(e.GetPosition(this)); }
    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e) => ReleaseMouseCapture();
}

/// Colors of the numbers' own over full-screen games: the text and what is behind it, each with how solid it is.
public sealed class GameLook : Window
{
    public static readonly Color Ink = Colors.White, Fill = Color.FromArgb(140, 24, 26, 30); // what people start from: the faint background
    public const int LeastInk = 40; // in percent; words fainter than this can't be read
    /// As kept in the settings, #AARRGGBB. Anything else gives what people start from.
    public static Color Read(string? s, Color usual) => s != null && System.Text.RegularExpressions.Regex.IsMatch(s, "^#[0-9A-Fa-f]{8}$") ? (Color)System.Windows.Media.ColorConverter.ConvertFromString(s) : usual;
    public static string Write(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    Color _ink, _fill; bool _back, _busy; readonly Wheel _wheel = new(); readonly Slider _bright, _solid; readonly TextBlock _brightSays = Say(), _solidSays = Say(); readonly System.Windows.Controls.TextBox _hex;
    readonly Button _text = Panel.SmallButton("Text"), _behind = Panel.SmallButton("Background");
    /// Every change, right away.
    public event Action<Color, Color>? Changed;
    static TextBlock Say() { var t = Panel.T("", 12, Panel.Dim); t.TextAlignment = TextAlignment.Right; return t; }

    public GameLook(Color ink, Color fill)
    {
        (_ink, _fill) = (ink, fill); Title = "Custom Look in Games"; Width = 330; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Topmost = true; ShowInTaskbar = false;
        Background = Panel.Back; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); UseLayoutRounding = true;
        SourceInitialized += (_, _) => { int dark = Theme.Now.Light ? 0 : 1; DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4); };
        var about = Panel.T("For full-screen games only. The numbers on your taskbar stay as they are.", 12, Panel.Dim); about.TextWrapping = TextWrapping.Wrap;
        _bright = Panel.Slide("Brightness", 0); _solid = Panel.Slide("Opacity", 0);
        _hex = new() { Width = 86, FontSize = 12, Padding = new Thickness(6, 3, 6, 4), Background = Panel.Raised, Foreground = Panel.Text, BorderThickness = new Thickness(0), CaretBrush = Panel.Text, MaxLength = 7 }; System.Windows.Automation.AutomationProperties.SetName(_hex, "Color Code");
        _text.Margin = new Thickness(0, 0, 6, 0); _behind.Margin = new Thickness(0); _text.Click += (_, _) => Turn(false); _behind.Click += (_, _) => Turn(true);
        var reset = Panel.SmallButton("Start Over"); reset.Margin = new Thickness(0); reset.Click += (_, _) => { (_ink, _fill) = (Ink, Fill); Turn(_back); Tell(); };
        var done = Panel.SmallButton("Done"); done.Background = Theme.Button; done.IsDefault = done.IsCancel = true; done.Click += (_, _) => Close();
        var which = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 12), Children = { _text, _behind } }; _wheel.HorizontalAlignment = HorizontalAlignment.Center;
        var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false }; DockPanel.SetDock(reset, Dock.Left); DockPanel.SetDock(done, Dock.Right); foot.Children.Add(reset); foot.Children.Add(done);
        var code = Row("Color Code", _hex, null); _hex.HorizontalAlignment = HorizontalAlignment.Left;
        Content = new Border { Background = Panel.Back, Padding = new Thickness(18, 14, 18, 16), Child = new StackPanel { Children = { about, which, _wheel, Row("Brightness", _bright, _brightSays), Row("Opacity", _solid, _solidSays), code, foot } } };
        _wheel.Picked += _ => Take(); _bright.ValueChanged += (_, _) => { if (_busy) return; _wheel.At = _wheel.At with { V = _bright.Value / 100 }; Take(); }; _solid.ValueChanged += (_, _) => { if (!_busy) Take(); };
        _hex.TextChanged += (_, _) => { if (_busy || !System.Text.RegularExpressions.Regex.IsMatch(_hex.Text, "^#?[0-9A-Fa-f]{6}$")) return; var c = Read("#FF" + _hex.Text.TrimStart('#'), Ink); Set(Color.FromArgb(Now.A, c.R, c.G, c.B)); Show(false); Tell(); };
        Turn(false);
    }
    static Grid Row(string name, FrameworkElement what, TextBlock? says)
    {
        var g = new Grid { Margin = new Thickness(0, 10, 0, 0) }; foreach (var w in new[] { new GridLength(82), new GridLength(1, GridUnitType.Star), new GridLength(42) }) g.ColumnDefinitions.Add(new() { Width = w });
        var t = Panel.T(name, 12.5, Panel.Text); t.VerticalAlignment = what.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(t); Grid.SetColumn(what, 1); g.Children.Add(what); if (says != null) { says.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(says, 2); g.Children.Add(says); } return g;
    }
    Color Now => _back ? _fill : _ink;
    void Set(Color c) { if (_back) _fill = c; else _ink = c; }
    /// To the text or the background.
    public void Turn(bool back) { _back = back; _text.Background = back ? Panel.Raised : Theme.Button; _behind.Background = back ? Theme.Button : Panel.Raised; Show(true); }
    void Show(bool code)
    {
        _busy = true; var c = Now; var h = Hsv.Of(c); if (h.S == 0 || h.V == 0) h = h with { H = _wheel.At.H }; _wheel.At = h; _solid.Minimum = _back ? 0 : LeastInk; _bright.Value = Math.Round(h.V * 100); _solid.Value = Math.Round(c.A / 2.55); Words(); if (code) _hex.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}"; _busy = false;
    }
    void Words() { _brightSays.Text = $"{_bright.Value:0}%"; _solidSays.Text = $"{_solid.Value:0}%"; }
    void Take() { Set(_wheel.At.Rgb((byte)Math.Round(_solid.Value * 2.55))); _busy = true; var c = Now; _hex.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}"; _busy = false; Words(); Tell(); }
    void Tell() => Changed?.Invoke(_ink, _fill);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
}
