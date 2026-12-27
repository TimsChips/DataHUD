using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Color = System.Windows.Media.Color;
using Rectangle = System.Windows.Shapes.Rectangle;
using Point = System.Windows.Point;
using Path = System.Windows.Shapes.Path;

namespace DataHUD;

/// What moves behind the cards: the kind of movement, how solid the cards are, the sky from top to bottom, the large soft shapes and the tiny bright ones.
public sealed record Motion(string Kind, double Glass, Color[] Sky, Color[] Shapes, Color[] Sparks);

/// The moving picture behind the panel in the animated themes, and nothing at all in the others.
/// It only runs while it can be seen, and stands still during a full-screen game or when animations are off in Windows.
public sealed class Scene : Canvas
{
    /// Soft, slow shapes look the same with half the pictures, at about half the work.
    int Fps => _built?.Motion?.Kind switch { "ribbons" or "blobs" or "fireflies" or "stars" => 12, _ => 24 };
    static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew(); // so a rebuilt scene carries on where it was
    Random _r = new(7);
    Theme? _built; Size _size; bool _moves, _paused, _cute;

    public bool Moving { get; private set; }
    public Scene() { _tick.Tick += (_, _) => Step(); ClipToBounds = true; IsHitTestVisible = false; IsVisibleChanged += (_, _) => Refresh(); SizeChanged += (_, _) => Refresh(); }

    /// True while a game needs the graphics card more.
    public bool Paused { set { if (_paused != value) { _paused = value; Refresh(); } } }

    public void Refresh()
    {
        var t = IsVisible && ActualHeight > 20 && Theme.Now.Motion != null ? Theme.Now : null; bool moves = !_paused && SystemParameters.ClientAreaAnimation && t?.Group == 1; var size = RenderSize;
        if (Moving != (moves && t != null)) { Moving = moves && t != null; Memory.Draw(); }
        if (t == _built && moves == _moves && _cute == Theme.Cute && (t == null || (Math.Abs(size.Height - _size.Height) < 1 && Math.Abs(size.Width - _size.Width) < 1))) return;
        (_built, _moves, _size) = (t, moves, size); _cute = Theme.Cute; _tick.Stop(); _parts.Clear(); Children.Clear(); Background = null; Clip = null; _r = new(7);
        if (t?.Motion is not { } m) return;
        Clip = new RectangleGeometry(new Rect(size), 9, 9); Background = SkyOf(m);
        double w = size.Width, h = size.Height;
        switch (m.Kind)
        {
            case "bubbles": Bubbles(m, w, h); break;
            case "blobs": Blobs(m, w, h); break;
            case "ribbons": Ribbons(m, w, h); Sparks(m, w, h, 26, 1.2, false); break;
            case "fireflies": Blobs(m, w, h); Sparks(m, w, h, 34, 2.4, true); break;
            case "stars": Blobs(m, w, h); Sparks(m, w, h, 80, 1.3, false); break;
            case "confetti": Confetti(m, w, h); break;
            case "still": Blobs(m, w, h); break;
            case "lanterns": Lanterns(m, w, h); Sparks(m with { Sparks = new[] { Colors.White } }, w, h * 0.4, 22, 1.1, false); break;
            case "gem": if (_cute) Gem(m, w, h); break;
            case "chaos": Wheel(m, w, h); Blobs(m, w, h); Confetti(m, w, h); Rain(w, h); break;
        }
        if (_parts.Count > 0) { _tick.Interval = TimeSpan.FromSeconds(1.0 / Fps); _tick.Start(); }
    }

    public static Brush SkyOf(Motion m) { var b = new LinearGradientBrush(); b.StartPoint = new Point(0, 0); b.EndPoint = new Point(0.35, 1); for (int i = 0; i < m.Sky.Length; i++) b.GradientStops.Add(new GradientStop(m.Sky[i], i / Math.Max(1.0, m.Sky.Length - 1))); b.Freeze(); return b; }

    double R(double from, double to) => from + _r.NextDouble() * (to - from);
    static Color Fade(Color c, double f) => Color.FromArgb((byte)(c.A * f), c.R, c.G, c.B);
    static Brush Soft(Color c) { var b = new RadialGradientBrush { GradientStops = { new(c, 0), new(Fade(c, 0.75), 0.4), new(Fade(c, 0.25), 0.75), new(Fade(c, 0), 1) } }; b.Freeze(); return b; }
    static Brush Flat(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    sealed record Part(DependencyObject What, DependencyProperty P, double From, double To, double Seconds, bool Back, double At);
    readonly List<Part> _parts = new(); readonly System.Windows.Threading.DispatcherTimer _tick = new(System.Windows.Threading.DispatcherPriority.Render);
    static double Value(Part m)
    {
        double whole = m.Back ? m.Seconds * 2 : m.Seconds, f = (m.At + Clock.Elapsed.TotalSeconds) % whole / m.Seconds; if (f > 1) f = 2 - f;
        if (m.Back) f = (1 - Math.Cos(Math.PI * f)) / 2; return m.From + (m.To - m.From) * f;
    }
    /// One clock for everything: with a clock for each shape, the panel was drawn again for every one of them.
    void Step() { foreach (var m in _parts) m.What.SetValue(m.P, Value(m)); }

    /// Moves one value back and forth, or round and round. Standing still, it stays wherever it would have been.
    void Run(IAnimatable what, DependencyProperty p, double from, double to, double seconds, bool back, double at)
    {
        double whole = back ? seconds * 2 : seconds, now = (at * whole + (_built?.Group != 1 ? 0 : Clock.Elapsed.TotalSeconds)) % whole;
        if (!_moves) { double f = now / seconds; if (f > 1) f = 2 - f; ((DependencyObject)what).SetValue(p, from + (to - from) * f); return; }
        _parts.Add(new((DependencyObject)what, p, from, to, seconds, back, at * whole)); ((DependencyObject)what).SetValue(p, Value(_parts[^1]));
    }

    TranslateTransform Put(Shape s, double w, double h, double x = 0, double y = 0) { s.Width = w; s.Height = h; SetLeft(s, x); SetTop(s, y); var t = new TranslateTransform(); s.RenderTransform = t; if (_moves) s.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX * (Math.Max(w, h) > 90 ? 0.5 : 1)); Children.Add(s); return t; } // drawn once, then only moved

    void Bubbles(Motion m, double w, double h)
    {
        for (int i = 0; i < 30; i++)
        {
            double d = i % 5 == 0 ? R(46, 84) : R(9, 34), x = R(-10, w - d + 10); var c = m.Shapes[i % m.Shapes.Length];
            var skin = new RadialGradientBrush { GradientOrigin = new Point(0.32, 0.28), GradientStops = { new(Fade(c, 0.95), 0), new(Fade(c, 0.35), 0.35), new(Fade(c, 0.4), 0.8), new(c, 1) } }; skin.Freeze();
            var t = Put(new Ellipse { Fill = skin, Stroke = Flat(Fade(c, 0.9)), StrokeThickness = 1 }, d, d, x);
            Run(t, TranslateTransform.YProperty, h + 10, -d - 10, R(14, 26) * h / 900 + 260 / d, false, R(0, 1)); Run(t, TranslateTransform.XProperty, -R(4, 14), R(4, 14), R(2, 4), true, R(0, 1));
        }
    }

    void Blobs(Motion m, double w, double h)
    {
        for (int i = 0; i < 7; i++)
        {
            double d = R(0.55, 0.95) * w; var t = Put(new Ellipse { Fill = Soft(m.Shapes[i % m.Shapes.Length]) }, d, d * R(0.9, 1.3), R(-0.35, 0.8) * w - 0.1 * w);
            Run(t, TranslateTransform.YProperty, -0.3 * d, h - 0.7 * d, R(16, 30), true, R(0, 1)); Run(t, TranslateTransform.XProperty, -0.12 * w, 0.12 * w, R(7, 13), true, R(0, 1));
        }
    }

    void Ribbons(Motion m, double w, double h)
    {
        for (int i = 0; i < 9; i++)
        {
            double rw = R(1.1, 1.7) * w, rh = R(110, 220); var s = new Ellipse { Fill = Soft(m.Shapes[i % m.Shapes.Length]) }; var t = Put(s, rw, rh, -0.3 * w, (i + 0.1) * h / 9 - rh / 2);
            s.RenderTransformOrigin = new Point(0.5, 0.5); s.RenderTransform = new TransformGroup { Children = { new RotateTransform(R(-22, -8)), t } };
            Run(t, TranslateTransform.XProperty, -0.4 * w, 0.4 * w, R(8, 15), true, R(0, 1)); Run(t, TranslateTransform.YProperty, -30, 30, R(6, 10), true, R(0, 1)); Run(s, OpacityProperty, 0.35, 1, R(4, 8), true, R(0, 1));
        }
    }

    void Sparks(Motion m, double w, double h, int n, double size, bool wander)
    {
        for (int i = 0; i < n; i++)
        {
            var c = m.Sparks[i % m.Sparks.Length]; double d = size * R(0.8, 1.8) * (wander ? 4 : 1); var s = new Ellipse { Fill = wander ? Soft(c) : Flat(c) }; var t = Put(s, d, d, R(0, w), R(0, h));
            Run(s, OpacityProperty, wander ? 0.1 : 0.2, 1, R(1.4, 3.6), true, R(0, 1));
            if (!wander) continue;
            Run(t, TranslateTransform.XProperty, -R(15, 45), R(15, 45), R(5, 11), true, R(0, 1)); Run(t, TranslateTransform.YProperty, -R(15, 45), R(15, 45), R(5, 11), true, R(0, 1));
        }
    }

    void Confetti(Motion m, double w, double h)
    {
        for (int i = 0; i < 60; i++)
        {
            double a = R(6, 12); Shape s = i % 3 == 0 ? new Ellipse() : new Rectangle { RadiusX = 1.5, RadiusY = 1.5 }; s.Fill = Flat(m.Sparks[i % m.Sparks.Length]); s.RenderTransformOrigin = new Point(0.5, 0.5);
            var t = Put(s, a, i % 3 == 1 ? a * 0.5 : a, R(0, w)); var spin = new RotateTransform(R(0, 360)); s.RenderTransform = new TransformGroup { Children = { spin, t } };
            Run(t, TranslateTransform.YProperty, -20, h + 20, R(13, 24) * h / 900, false, R(0, 1)); Run(t, TranslateTransform.XProperty, -R(8, 22), R(8, 22), R(2, 4), true, R(0, 1));
            if (i % 3 != 0) Run(spin, RotateTransform.AngleProperty, 0, _r.Next(2) == 0 ? 360 : -360, R(4, 9), false, R(0, 1));
        }
    }

    /// A giant pinwheel that never stops. It turns slowly and nothing in this theme flashes.
    void Wheel(Motion m, double w, double h)
    {
        const int n = 24; double r = Math.Sqrt(w * w + h * h) / 2 + 10; var all = new DrawingGroup();
        for (int i = 0; i < n; i++)
        {
            Point At(double k) => new(r + r * 1.05 * Math.Cos(k * 2 * Math.PI / n), r + r * 1.05 * Math.Sin(k * 2 * Math.PI / n));
            var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(r, r), true, true); c.LineTo(At(i), false, false); c.LineTo(At(i + 1.02), false, false); }
            g.Freeze(); all.Children.Add(new GeometryDrawing(Flat(m.Sky[i % m.Sky.Length]), null, g));
        }
        all.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 2 * r, 2 * r)); all.Freeze(); var s = new Rectangle { Fill = new DrawingBrush(all), RenderTransformOrigin = new Point(0.5, 0.5) };
        Put(s, 2 * r, 2 * r, w / 2 - r, h / 2 - r); var spin = new RotateTransform(); s.RenderTransform = spin; Run(spin, RotateTransform.AngleProperty, 0, 360, 40, false, 0);
    }

    /// It is raining hamsters. And the others.
    void Rain(double w, double h)
    {
        for (int i = 0; i < 28; i++)
        {
            var pic = Sprites.Get(Sprites.Names[i % Sprites.Names.Length], i); double dot = i % 7 == 0 ? 7 : R(2, 5); var s = new Rectangle { Fill = new ImageBrush(pic), RenderTransformOrigin = new Point(0.5, 0.5) }; RenderOptions.SetBitmapScalingMode(s, BitmapScalingMode.NearestNeighbor);
            var t = Put(s, pic.PixelWidth * dot, pic.PixelHeight * dot, R(-10, w - 40)); var spin = new RotateTransform(R(0, 360)); s.RenderTransform = new TransformGroup { Children = { spin, t } };
            Run(t, TranslateTransform.YProperty, -90, h + 90, R(5, 13) * h / 900, false, R(0, 1)); Run(t, TranslateTransform.XProperty, -R(20, 60), R(20, 60), R(1, 3), true, R(0, 1)); Run(spin, RotateTransform.AngleProperty, 0, _r.Next(2) == 0 ? 360 : -360, R(1.5, 5), false, R(0, 1));
        }
    }

    void Lanterns(Motion m, double w, double h)
    {
        var haze = Soft(m.Shapes[0]); for (int i = 0; i < 4; i++) { double d = w * R(0.7, 1.1); var t = Put(new Ellipse { Fill = haze }, d, d, R(-0.3, 0.6) * w, h * (0.35 + i * 0.2) - d / 2); Run(t, TranslateTransform.XProperty, -20, 20, R(9, 14), true, R(0, 1)); }
        for (int i = 0; i < 22; i++)
        {
            double size = i % 4 == 0 ? R(26, 36) : R(9, 20), x = R(0, w - size); var c = m.Sparks[i % m.Sparks.Length]; double strong = size > 20 ? 0.75 : 0.55, life = R(26, 44) * h / 900 + 120 / size, at = R(0, 1), sway = R(6, 18), beat = R(4, 7), at2 = R(0, 1);
            void Rise(Shape s, double sw, double sh) { var t = Put(s, sw, sh, x - (sw - size) / 2); Run(t, TranslateTransform.YProperty, h + 60 - (sh - size * 1.25) / 2, -70 - (sh - size * 1.25) / 2, life, false, at); Run(t, TranslateTransform.XProperty, -sway, sway, beat, true, at2); }
            Rise(new Ellipse { Fill = Soft(Fade(c, 0.35)) }, size * 3, size * 3.2);
            var paper = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), GradientStops = { new(Fade(c, strong * 0.55), 0), new(Fade(c, strong), 0.7), new(Color.FromArgb((byte)(255 * strong), 255, 226, 150), 1) } }; paper.Freeze();
            Rise(new Rectangle { Fill = paper, RadiusX = size * 0.32, RadiusY = size * 0.36 }, size, size * 1.25);
        }
    }

    /// A few sparkles that stand still, where no words are: along the top, down the sides and at the bottom.
    void Gem(Motion m, double w, double h)
    {
        var paint = Flat(Fade(m.Sparks[0], 0.85)); var star = Geometry.Parse("M0-1Q.15-.15 1 0 .15.15 0 1-.15.15-1 0-.15-.15 0-1Z"); star.Freeze();
        void Star(double x, double y, double r) { var s = new Path { Data = star, Fill = paint, RenderTransform = new TransformGroup { Children = { new ScaleTransform(r, r), new TranslateTransform(x, y) } } }; Children.Add(s); }
        Star(w - 118, 13, 6); Star(w - 136, 25, 3); Star(w - 100, 27, 2.5); Star(w - 8, 74, 4); Star(8, 100, 3);
        for (double y = 260; y < h - 60; y += 230) { Star(w - 8, y, R(2.5, 4.5)); Star(8, y + 110, R(2.5, 4.5)); }
        Star(26, h - 9, 4); Star(w - 40, h - 8, 3);
    }
}
