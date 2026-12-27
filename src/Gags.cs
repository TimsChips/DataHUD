using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace DataHUD;

/// Shenanigans: things that happen over the panel for a few seconds. None of them can be clicked, and none hides a number for long.
public sealed partial class Critters
{
    sealed class Gag { public double T, Long; public readonly List<UIElement> Parts = new(); public required Action<Gag, double> Step; }
    readonly List<Gag> _gags = new();
    public static readonly string[] Gags = { "bounce", "ufo", "confetti", "disco", "weed", "eyes", "plane", "rocket", "quake" };
    static readonly uint[] Paint = { 0xFFFF6F91, 0xFFFFD84A, 0xFF6FCF97, 0xFF7FC8FF, 0xFFC9A2FF, 0xFFFF9A4A };
    static uint AnyPaint => Paint[Dice.Next(Paint.Length)];
    /// What shakes in an earthquake.
    public FrameworkElement? Earth;

    void Start(double seconds, Action<Gag, double> step, params UIElement[] parts)
    {
        var g = new Gag { Long = seconds, Step = step }; foreach (var p in parts) { p.IsHitTestVisible = false; g.Parts.Add(p); Children.Add(p); } _gags.Add(g); step(g, 0); Run(true);
    }
    static void Put(UIElement e, double x, double y) { SetLeft(e, x); SetTop(e, y); }
    /// Fades in and out at the ends.
    static double Edge(Gag g, double s = 0.4) => Math.Clamp(Math.Min(g.T, g.Long - g.T) / s, 0, 1);
    static double Ease(double p) { p = Math.Clamp(p, 0, 1); return p * p * (3 - 2 * p); }

    public void Play(string name, IReadOnlyList<string> who)
    {
        if (!IsVisible || ActualWidth < 200 || !SystemParameters.ClientAreaAnimation) return; double w = ActualWidth, h = ActualHeight; string friend = who.Count > 0 ? who[Dice.Next(who.Count)] : "Hamster";
        switch (name)
        {
            case "bounce": Bounce(w, h); break; case "ufo": Ufo(w); break; case "confetti": Confetti(w); break; case "disco": Disco(w, h); break; case "weed": Weed(w); break;
            case "eyes": Eyes(w); break; case "plane": Plane(w, h); break; case "rocket": Rocket(w, h, friend); break; default: Quake(); Start(1.6, (_, _) => { }); break;
        }
    }

    public void Party(IReadOnlyList<string> who) { if (Busy) return; Confetti(ActualWidth); Disco(ActualWidth, ActualHeight); int i = 0; foreach (var n in who) Send(n, i++ * 0.5); }

    /// The screen saver everyone waited for to hit the corner.
    void Bounce(double w, double h)
    {
        var word = new TextBlock { Text = "DataHUD", FontSize = 19, FontWeight = FontWeights.Black, FontStyle = FontStyles.Italic, Foreground = Ink(AnyPaint) }; word.Measure(new(400, 100)); double bw = word.DesiredSize.Width, bh = word.DesiredSize.Height, x = Dice.Next(20, (int)(w - bw)), y = Dice.Next(20, Math.Max(21, (int)(h - bh))), vx = 150, vy = 128;
        Start(15, (g, t) =>
        {
            x += vx * t; y += vy * t; bool a = x < 0 || x > w - bw, b = y < 0 || y > h - bh; if (a) { vx = x < 0 ? 150 : -150; x = Math.Clamp(x, 0, w - bw); } if (b) { vy = y < 0 ? 128 : -128; y = Math.Clamp(y, 0, h - bh); }
            if (a || b) word.Foreground = Ink(AnyPaint); if (a && (y < 14 || y > h - bh - 14) || b && (x < 14 || x > w - bw - 14)) { for (int i = 0; i < 26; i++) Paper(x + bw / 2, y + bh / 2, Dice.Next(-190, 190), Dice.Next(-260, 60)); }
            Put(word, x, y); word.Opacity = Edge(g);
        }, word);
    }

    void Paper(double x, double y, double vx, double vy) => Throw(new Rectangle { Width = Dice.Next(4, 8), Height = Dice.Next(6, 11), Fill = Ink(AnyPaint) }, x, y, vx, vy, 330, 2.2 + Dice.NextDouble(), Dice.Next(-500, 500));
    void Confetti(double w)
    {
        int left = 64; Start(1.4, (_, _) => { for (int i = 0; i < 3 && left > 0; i++, left--) { bool side = left % 2 == 0; Paper(side ? 4 : w - 8, Ground - 10, (side ? 1 : -1) * Dice.Next(40, 330), -Dice.Next(330, 680)); } });
    }

    void Ufo(double w)
    {
        var ship = Sprites.Picture("Ufo", 5); var cow = Sprites.Picture("Cow", 3); double sw = ship.Width, at = Dice.Next(60, (int)Math.Max(61, w - 160)), top = Ground * 0.45, foot = Ground - cow.Height; int blink = 0; bool said = false;
        var beam = new Polygon { Points = new() { new(sw * 0.35, 0), new(sw * 0.65, 0), new(sw + 14, Ground - top - ship.Height), new(-14, Ground - top - ship.Height) }, Fill = new LinearGradientBrush(Color.FromArgb(150, 255, 240, 150), Color.FromArgb(20, 255, 240, 150), 90), Opacity = 0 };
        cow.RenderTransformOrigin = new(0.5, 0.5); var turn = new RotateTransform(); cow.RenderTransform = turn;
        Start(8, (g, _) =>
        {
            double come = Ease(g.T / 1.6), leave = Ease((g.T - 6.6) / 1.2), x = -sw - 10 + (at + sw + 10) * come + (w + 30 - at) * leave, y = top - 60 * leave + Math.Sin(g.T * 3) * 4, lift = Ease((g.T - 2.6) / 3.4);
            Put(ship, x, y); Put(beam, x, y + ship.Height - 6); beam.Opacity = Math.Clamp(Math.Min(g.T - 1.8, 6.4 - g.T) * 2.5, 0, 0.8 + 0.1 * Math.Sin(g.T * 25));
            Put(cow, at + sw / 2 - cow.Width / 2 + (g.T < 1.8 ? (1.8 - g.T) * 14 : 0), foot + (top + ship.Height - 16 - foot) * lift); turn.Angle = lift * 300; cow.Opacity = 1 - Math.Clamp((lift - 0.85) / 0.15, 0, 1);
            int b = (int)(g.T * 6); if (b != blink) { blink = b; ship.Source = Sprites.Get("Ufo", b); if (g.T < 1.8) cow.Source = Sprites.Get("Cow", b); }
            if (!said && lift > 0.1) { said = true; Throw(new TextBlock { Text = "moo?", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Panel.Text }, at + sw / 2 + 30, foot - 14, 6, -16, 0, 1.8); }
        }, beam, cow, ship);
    }

    void Disco(double w, double h)
    {
        var spots = Enumerable.Range(0, 5).Select(i => { var c = Paint[i]; var col = Color.FromArgb(120, (byte)(c >> 16), (byte)(c >> 8), (byte)c); var e = new Ellipse { Width = 140, Height = 140, Fill = new RadialGradientBrush(col, Color.FromArgb(0, col.R, col.G, col.B)) }; e.Fill.Freeze(); return e; }).ToArray();
        var ball = new Ellipse { Width = 44, Height = 44, Stroke = Ink(0xFF8C93A8), StrokeThickness = 1, Fill = new DrawingBrush(new DrawingGroup { Children = { new GeometryDrawing(Ink(0xFFB9C2D6), null, new RectangleGeometry(new(0, 0, 8, 8))), new GeometryDrawing(Ink(0xFFF4F7FF), null, new RectangleGeometry(new(0, 0, 4, 4))), new GeometryDrawing(Ink(0xFF8C93A8), null, new RectangleGeometry(new(4, 4, 4, 4))) } }) { TileMode = TileMode.Tile, Viewport = new(0, 0, 11, 11), ViewportUnits = BrushMappingMode.Absolute } };
        var line = new Rectangle { Width = 1.5, Height = 60, Fill = Ink(0xFF8C93A8) }; double note = 0, lamp = 0;
        Start(9, (g, t) =>
        {
            double down = Ease(g.T / 0.9) * Ease((g.Long - g.T) / 0.9), y = -110 + 150 * down; Put(line, w / 2, y - 58); Put(ball, w / 2 - 22, y);
            if ((lamp -= t) <= 0) lamp = 0.07; else goto music; // soft lights this large cost the most to draw, and look the same at 14 pictures a second
            for (int i = 0; i < 5; i++) { Put(spots[i], w / 2 - 70 + Math.Sin(g.T * (0.9 + i * 0.13) + i * 1.05) * w * 0.45, h / 2 - 70 + Math.Cos(g.T * (0.7 + i * 0.17) + i * 2) * h * 0.4); spots[i].Opacity = Edge(g, 0.9) * (0.65 + 0.35 * Math.Sin(g.T * 8 + i)); }
            music: if ((note -= t) <= 0) { note = 0.35; Throw(new TextBlock { Text = Dice.Next(2) == 0 ? "♪" : "♫", FontSize = 18, Foreground = Ink(AnyPaint), FontFamily = new("Segoe UI Symbol") }, Dice.Next(20, (int)w - 30), Ground - 20, Dice.Next(-12, 12), -60, 0, 2); }
            foreach (var c in _here) if (c.Act == null && c.Way == Way.Round) Begin(c, Acts.Any[0]);
        }, spots.Cast<UIElement>().Append(line).Append(ball).ToArray());
    }

    void Weed(double w)
    {
        var p = Sprites.Picture("Weed", 3.4); p.RenderTransformOrigin = new(0.44, 0.45); var turn = new RotateTransform(); p.RenderTransform = turn;
        Start(6, (g, _) => { double q = g.T / g.Long; Put(p, -60 + (w + 120) * q, Ground - p.Height + 3 - Math.Abs(Math.Sin(q * Math.PI * 5)) * 46 * (1 - q * 0.4)); turn.Angle = q * 1300; }, p);
    }

    /// Someone peeks in from the top and follows the mouse. Comes the mouse too close, they are gone.
    void Eyes(double w)
    {
        Ellipse Ball() => new() { Width = 26, Height = 30, Fill = Brushes.White, Stroke = Ink(0xFF1B1412), StrokeThickness = 1.5 }; Ellipse Dot() => new() { Width = 10, Height = 12, Fill = Ink(0xFF1B1412) };
        var parts = new[] { Ball(), Ball(), Dot(), Dot() }; double x = Dice.Next(50, (int)w - 100), shown = 0; bool shy = false;
        Start(11, (g, t) =>
        {
            var m = System.Windows.Input.Mouse.GetPosition(this); if (g.T > 1 && Math.Abs(m.X - x - 26) < 70 && m.Y is > -40 and < 80) shy = true;
            shown += ((shy || g.T > g.Long - 1 ? 0 : 1) - shown) * Math.Min(1, t * (shy ? 14 : 5)); double y = -34 + 32 * shown; bool blink = g.T % 2.7 is > 2.5;
            for (int i = 0; i < 2; i++)
            {
                double cx = x + i * 27, dx = m.X - cx - 13, dy = m.Y - y - 15, far = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)); Put(parts[i], cx, y); Put(parts[i + 2], cx + 8 + dx / far * 6, y + 9 + dy / far * 7); parts[i + 2].Height = blink ? 2 : 12;
            }
        }, parts);
    }

    void Plane(double w, double h)
    {
        var p = new Polygon { Points = new() { new(0, 0), new(34, 11), new(0, 22), new(8, 11) }, Fill = Brushes.WhiteSmoke, Stroke = Ink(0xFF8C93A8), StrokeThickness = 1, RenderTransformOrigin = new(0.5, 0.5) }; var turn = new RotateTransform(); p.RenderTransform = turn; double lx = -40, ly = h * 0.5, dash = 0;
        Start(6.5, (g, t) =>
        {
            double q = g.T / g.Long, l = Math.Clamp((q - 0.35) / 0.3, 0, 1) * 2 * Math.PI, r = Math.Min(90, h * 0.14), x = -40 + (w + 90) * (q < 0.35 ? q : q < 0.65 ? 0.35 + (q - 0.35) * 0.6 : 0.53 + (q - 0.65) * 1.343) + r * Math.Sin(l), y = h * 0.5 - h * 0.18 * q + Math.Sin(q * 9) * 16 - r * (1 - Math.Cos(l));
            if (t > 0) turn.Angle = Math.Atan2(y - ly, x - lx) * 180 / Math.PI; (lx, ly) = (x, y); Put(p, x, y); if ((dash -= t) <= 0) { dash = 0.07; Throw(new Ellipse { Width = 3, Height = 3, Fill = Panel.Dim }, x + 12, y + 10, 0, 0, 0, 1.3); }
        }, p);
    }

    void Rocket(double w, double h, string friend)
    {
        var ship = Sprites.Picture("Rocket", 4.5); var rider = Sprites.Picture(friend, 2.6); double x = Dice.Next(30, (int)w - 100), smoke = 0; int f = 0;
        Start(4.6, (g, t) =>
        {
            double rise = Math.Pow(Math.Max(0, g.T - 1.3) / 3.3, 2.2), y = Ground - ship.Height - rise * (Ground + 160), jig = g.T < 1.9 ? Math.Sin(g.T * 70) * 1.6 : 0; Put(ship, x + jig, y); Put(rider, x + ship.Width / 2 - rider.Width / 2 + jig, y - rider.Height + 2);
            int b = (int)(g.T * 14); if (b != f) { f = b; ship.Source = Sprites.Get("Rocket", b); rider.Source = Sprites.Get(friend, b / 3); }
            if ((smoke -= t) <= 0) { smoke = 0.05; int s = Dice.Next(9, 20); Throw(new Ellipse { Width = s, Height = s, Fill = Ink(0x90C8CEDA) }, x + ship.Width / 2 - s / 2 + Dice.Next(-8, 9), Math.Min(y + ship.Height - 6, Ground - s), Dice.Next(-55, 56), g.T < 1.6 ? -8 : 30, 0, 1.1); }
        }, rider, ship);
    }

    /// Half a second of shaking. The numbers are back in place right after.
    void Quake()
    {
        if (_small || Earth is not { } e || !SystemParameters.ClientAreaAnimation) return; var move = new TranslateTransform(); e.RenderTransform = move;
        DoubleAnimationUsingKeyFrames Shake(double far) { var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.55), FillBehavior = FillBehavior.Stop }; for (int i = 0; i <= 11; i++) a.KeyFrames.Add(new LinearDoubleKeyFrame(i is 0 or 11 ? 0 : (i % 2 == 0 ? far : -far) * (1 - i / 12.0), KeyTime.FromPercent(i / 11.0))); return a; }
        var x = Shake(5); x.Completed += (_, _) => { if (e.RenderTransform == move) Settle(); }; move.BeginAnimation(TranslateTransform.XProperty, x); move.BeginAnimation(TranslateTransform.YProperty, Shake(-3));
        for (int i = 0; i < 14; i++) Throw(new Rectangle { Width = 5, Height = 5, Fill = Ink(0xFF8D7B68) }, Dice.Next(10, (int)Math.Max(11, ActualWidth - 10)), -6, 0, Dice.Next(20, 90), 420, 2.4, 0, true);
    }
    void Settle() { if (Earth != null) Earth.RenderTransform = Transform.Identity; }

    /// Developer check: everyone in the middle of every act, side by side.
    public void Gallery()
    {
        Clear(); double x = 6, floor = Ground - 20;
        foreach (var (name, acts) in Acts.Of) foreach (var a in acts.Concat(name is "Hamster" ? Acts.Any : Array.Empty<(string, double, string?)>()))
        {
            Send(name); var c = _here[^1]; if (x + c.Pic.Width > ActualWidth - 6) { x = 6; floor -= 95; } c.Left = false; c.X = x + c.Pic.Width / 2; c.Y = floor; Begin(c, a); c.Into = a.Item2 * 0.4; Place(c); x += Math.Max(c.Pic.Width, c.Words?.DesiredSize.Width ?? 0) + 14;
        }
        Run(false);
    }
}
