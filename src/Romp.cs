using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;

namespace DataHUD;

/// The way around the panel: along the floor, up the right side, over the ceiling and down the left side, with round corners.
public static class Loop
{
    public const double Bend = 28, Arc = Math.PI * Bend / 2;
    public static double Length(double w, double h) => 2 * (w + h) - 8 * Bend + 4 * Arc;
    /// How long the floor is. It comes first.
    public static double Bottom(double w) => w - 2 * Bend;

    /// Where the feet are after s, and how far the walker is turned.
    public static (double X, double Y, double Turn) At(double s, double w, double h)
    {
        double all = Length(w, h), b = Bottom(w), side = h - 2 * Bend; s = (s % all + all) % all;
        for (int i = 0; ; i++)
        {
            double line = i % 2 == 0 ? b : side; bool bend = s >= line; double along = Math.Min(s, line), a = bend ? Math.Min((s - line) / Arc, 1) * Math.PI / 2 : 0;
            if (i == 3 || s < line + Arc)
            {
                double x = Bend - (i % 2 == 0 ? w : h) / 2 + along + Bend * Math.Sin(a), y = (i % 2 == 0 ? h : w) / 2 - Bend + Bend * Math.Cos(a); // seen from the middle, with this wall as the floor
                var (cx, cy) = i switch { 0 => (x, y), 1 => (y, -x), 2 => (-x, -y), _ => (-y, x) }; return (w / 2 + cx, h / 2 + cy, -90 * i - a * 180 / Math.PI);
            }
            s -= line + Arc;
        }
    }
}

/// Everything that lives over the panel. It only works while someone is there, and leaves nothing behind.
public sealed partial class Critters : Canvas
{
    const double Frame = 1 / 62.0, Stride = 0.11; // seconds: smooth enough for the eye, also on a 240 Hz screen, and a step of the feet
    static readonly Random Dice = new();
    enum Way { In, Round, Fall, Out, Away }
    sealed class One
    {
        public required string Name; public required Image Pic; public required double Speed; public double X, Y, S, Turned, Drop, Time, Next, Wait, Walked, Rest, Into, Long, Puff; public Way Way; public bool Left, Poked, Tripped; public int Foot; public string? Act; public Border? Words;
        public readonly ScaleTransform Size = new(); public readonly RotateTransform Turn = new(), Wall = new(); public readonly TranslateTransform Lift = new(), At = new();
    }
    readonly List<One> _here = new(); DateTime _next = DateTime.MaxValue; bool _running; TimeSpan _last; Visit? _visit; readonly bool _small;
    public Func<string, string>? Talk; public event Action<string>? Poked;
    /// Where the numbers on the taskbar are, in screen pixels, for someone who wants to have a look there.
    public Func<System.Drawing.Rectangle?>? Numbers;
    /// The floor's distance from the bottom: they walk on top of the view buttons.
    public double Floor = 40;
    double Ground => ActualHeight - Floor;
    public bool Busy => _here.Count > 0 || _gags.Count > 0;
    event Action? Empty;

    public Critters() : this(false) { }
    Critters(bool small)
    {
        _small = small; ClipToBounds = true; if (small) Floor = 1;
        IsVisibleChanged += (_, _) => { if (!IsVisible) Clear(); else Later(3, 7); };
    }

    void Later(double from, double to) => _next = DateTime.Now.AddSeconds((from + (to - from) * Dice.NextDouble()) * (Power.OnBattery ? 3 : 1));
    void Run(bool on) { if (on == _running) return; _running = on; _last = default; if (on) CompositionTarget.Rendering += Move; else CompositionTarget.Rendering -= Move; }
    public void Clear() { Run(false); _visit?.Close(); _visit = null; _here.Clear(); _bits.Clear(); _gags.Clear(); Children.Clear(); Settle(); }

    /// Called every second while the panel shows. Something happens every now and then.
    public void Look(IReadOnlyList<string> who, bool gags)
    {
        if (who.Count == 0 && !gags || Busy || DateTime.Now < _next) return;
        if (gags && (who.Count == 0 || Dice.Next(100) < 45)) { Play(Gags[Dice.Next(Gags.Length)], who); return; }
        if (who.Count > 1 && Dice.Next(3) == 0) { bool left = Dice.Next(2) == 0; int i = 0; foreach (var n in who.OrderBy(_ => Dice.Next()).Take(4)) Send(n, i++ * 0.75, false, left, 62); } // a parade
        else Send(who[Dice.Next(who.Count)]);
    }

    public void Stampede(IReadOnlyList<string> who) { if (Busy || who.Count == 0) return; for (int i = 0; i < 24; i++) Send(who[i % who.Count], i * 0.22 + Dice.NextDouble() * 0.3, true); }

    public void Send(string name, double wait = 0, bool wild = false, bool? left = null, double? pace = null)
    {
        if (!IsVisible || ActualWidth < 50 || !SystemParameters.ClientAreaAnimation) return; // Windows is set to show no animations
        double speed = pace ?? (wild && name == "Snail" ? 60 : Pace(name)); if (wild) speed = 90 + speed * 0.7 + Dice.Next(60); if (_small) speed = Math.Max(speed, 80);
        double dot = _small ? 2 : name == "T. Rex" ? 5 : wild ? Dice.Next(2, 5) : 3; var pic = Sprites.Picture(name, dot);
        var c = new One { Name = name, Pic = pic, Speed = speed, Left = left ?? Dice.Next(2) == 0, Wait = wait, Way = wild || _small ? Way.Out : Way.In, Time = 22 + Dice.Next(20), Next = _small ? ActualWidth / speed * (0.3 + 0.4 * Dice.NextDouble()) : 1.5 + 2 * Dice.NextDouble(), Tripped = wild || _small };
        c.X = c.Left ? ActualWidth + pic.Width / 2 + 4 : -pic.Width / 2 - 4; c.Y = Ground; if (wild) c.Next = 1e9;
        pic.RenderTransformOrigin = new(0.5, 1); c.Turn.CenterY = -pic.Height / 2; pic.RenderTransform = new TransformGroup { Children = { c.Size, c.Turn, c.Lift, c.Wall, c.At } };
        if (_small) pic.IsHitTestVisible = false; else { pic.Cursor = System.Windows.Input.Cursors.Hand; pic.MouseLeftButtonDown += (_, e) => { e.Handled = true; Poke(c); }; }
        Place(c); Children.Add(pic); _here.Add(c); Run(true);
    }

    /// Developer check: pokes whoever is there.
    public void PokeFirst() { if (_here.Count > 0) Poke(_here[0]); }

    /// Developer check: how many seconds and falls until someone has left a panel of this size, without showing anything. Stops at 300 seconds.
    public (double Seconds, int Falls) Stay(string name, bool left, double wide, double high)
    {
        Measure(new(wide, high)); Arrange(new(0, 0, wide, high)); double time = 0; int falls = 0; _mute = true;
        var c = new One { Name = name, Pic = Sprites.Picture(name, 3), Speed = Pace(name), Left = left, Way = Way.In, Time = 22 + Dice.Next(20), Next = 2, X = left ? wide + 30 : -30, Y = Ground };
        while (time < 300) { var was = c.Way; if (!Step(c, Frame)) break; time += Frame; if (c.Way == Way.Fall && was != Way.Fall) falls++; }
        Clear(); _mute = false; return (time, falls);
    }
    static double Pace(string name) => name switch { "Snail" => 24, "Hamster" => 120, "Cat" => 95, "T. Rex" => 75, _ => 70 };

    bool _mute;

    void Poke(One c)
    {
        if (c.Words != null || c.Way is Way.Fall or Way.Away) return;
        EndAct(c); c.Rest = 3; Say(c, Talk?.Invoke(c.Name) ?? "!"); for (int i = 0; i < 5; i++) Puff(c, "♥", 0xFFFF6F91);
        if (!c.Poked) { c.Poked = true; Poked?.Invoke(c.Name); }
    }

    void Say(One c, string words)
    {
        if (_small || _mute) return; if (c.Words != null) Hush(c);
        c.Words = new Border { Background = Theme.Raised, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 5, 9, 6), Child = Panel.T(words, 12.5, Panel.Text), MaxWidth = ActualWidth - 16, IsHitTestVisible = false };
        Children.Add(c.Words); c.Words.Measure(new(ActualWidth - 16, 200)); Place(c);
    }
    void Hush(One c) { Children.Remove(c.Words); c.Words = null; }

    void Begin(One c, (string act, double seconds, string? words) a) { (c.Act, c.Into, c.Long, c.Puff) = (a.act, 0, a.seconds, 0); if (a.words != null) Say(c, a.words); if (a.act == "roar") Quake(); }
    void EndAct(One c)
    {
        if (c.Act == null) return; string act = c.Act; c.Act = null; Hush(c); if (act != "egg") return;
        var e = new Ellipse { Width = 9, Height = 12, Fill = Brushes.AntiqueWhite }; Throw(e, c.X, c.Y, 0, 0, 500, 14, 0, true); // laid on the ceiling, it falls
    }

    // ---- small things that fly about: signs, crumbs, smoke, paper ----

    sealed class Bit { public required FrameworkElement What; public required TranslateTransform At; public required RotateTransform Turn; public double X, Y, VX, VY, Pull, Life, All, Spin; public bool Lands; }
    readonly List<Bit> _bits = new();
    void Throw(FrameworkElement what, double x, double y, double vx, double vy, double pull, double life, double spin = 0, bool lands = false)
    {
        if (_bits.Count >= 90) return; // never more than this at once
        var b = new Bit { What = what, At = new(x, y), Turn = new(), X = x, Y = y, VX = vx, VY = vy, Pull = pull, Life = life, All = life, Spin = spin, Lands = lands };
        what.IsHitTestVisible = false; what.RenderTransformOrigin = new(0.5, 0.5); what.RenderTransform = new TransformGroup { Children = { b.Turn, b.At } }; Children.Add(what); _bits.Add(b); Run(true);
    }
    static SolidColorBrush Ink(uint c) { var b = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
    void Puff(One c, string sign, uint ink)
    {
        var (x, y) = Head(c); double a = c.Wall.Angle * Math.PI / 180, ux = Math.Sin(a), uy = -Math.Cos(a), side = Dice.Next(-22, 23); // up is away from the wall
        Throw(new TextBlock { Text = sign, FontSize = _small ? 11 : Dice.Next(13, 19), FontWeight = FontWeights.Bold, Foreground = Ink(ink), FontFamily = new("Segoe UI Symbol") }, x - 5 + side * 0.4, y - 9, ux * 34 - uy * side, uy * 34 + ux * side, 0, 1.2);
    }
    /// The spot just over someone's head.
    (double x, double y) Head(One c) { double a = c.Wall.Angle * Math.PI / 180, up = c.Pic.Height + 4; return (c.X + Math.Sin(a) * up, c.Y - Math.Cos(a) * up); }

    /// Goes by the time that has passed, so a busy moment never slows anyone down.
    void Move(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime; if (_last == default) { _last = now; return; }
        double t = (now - _last).TotalSeconds; if (t < Frame * 0.8) return; _last = now; t = Math.Min(t, 0.1);
        for (int i = _here.Count - 1; i >= 0; i--) { var c = _here[i]; if (c.Wait > 0) c.Wait -= t; else if (Step(c, t)) Place(c); else { EndAct(c); Hush(c); Children.Remove(c.Pic); _here.RemoveAt(i); } }
        for (int i = _bits.Count - 1; i >= 0; i--)
        {
            var b = _bits[i]; b.Life -= t; if (b.Life <= 0) { Children.Remove(b.What); _bits.RemoveAt(i); continue; }
            b.VY += b.Pull * t; b.X += b.VX * t; b.Y += b.VY * t; b.Turn.Angle += b.Spin * t; double floor = Ground - 12; if (b.Lands && b.Y > floor) { b.Y = floor; b.VY = b.VY > 60 ? -b.VY * 0.35 : 0; b.VX *= 0.5; b.Spin = 0; }
            b.At.X = b.X; b.At.Y = b.Y; b.What.Opacity = Math.Min(1, b.Life / Math.Min(0.5, b.All));
        }
        for (int i = _gags.Count - 1; i >= 0; i--) { var g = _gags[i]; g.T += t; if (g.T < g.Long) g.Step(g, t); else { foreach (var x in g.Parts) Children.Remove(x); _gags.RemoveAt(i); } }
        if (Busy || _bits.Count > 0) return;
        Run(false); Later(8, 28); Empty?.Invoke();
    }

    /// One moment in a life. False when it has left for good.
    bool Step(One c, double t)
    {
        if (c.Way == Way.Away) return true;
        double pace = 1, half = c.Pic.Width / 2, w = ActualWidth; int way = c.Left ? -1 : 1; if (c.Rest > 0) { if ((c.Rest -= t) <= 0) Hush(c); return true; }
        if (c.Way == Way.Fall)
        {
            c.Drop += 900 * t; c.Y += c.Drop * t; c.Turned -= c.Turned * Math.Min(1, t * 6); if (c.Y < Ground) return true;
            c.Y = Ground; c.Turned = 0; c.X = Math.Clamp(c.X, Loop.Bend, Math.Max(Loop.Bend, w - Loop.Bend)); c.S = c.X - Loop.Bend; c.Way = c.Time <= 0 ? Way.Out : Way.Round; /* time to go: up the same wall again would only end in the next fall */ Begin(c, ("trip", 1.8, Dice.Next(2) == 0 ? "ow" : "I meant to do that")); return true;
        }
        c.Time -= t; c.Next -= t;
        if (c.Act == null && c.Next <= 0) { var all = Acts.Of[c.Name]; int n = Dice.Next(all.Length + Acts.Any.Length); Begin(c, n < all.Length ? all[n] : Acts.Any[n - all.Length]); c.Next = _small ? 1e9 : c.Long + 1.5 + 4 * Dice.NextDouble(); }
        if (c.Act != null)
        {
            c.Into += t; if (Acts.Sign(c.Act) is { } sign && (c.Puff -= t) <= 0) { c.Puff = 0.3; Puff(c, sign.sign, sign.ink); }
            if (c.Into >= c.Long) EndAct(c); else pace = Acts.At(c.Act, c.Into / c.Long).Pace;
        }
        double go = way * c.Speed * pace * t; if (pace != 0) c.Walked += t; int foot = (int)(c.Walked / Stride); if (foot != c.Foot) { c.Foot = foot; c.Pic.Source = Sprites.Get(c.Name, foot); }
        if (c.Way == Way.Round)
        {
            c.S += go; double all = Loop.Length(w, Ground), s = (c.S % all + all) % all; bool floor = s <= Loop.Bottom(w); var at = Loop.At(s, w, Ground); (c.X, c.Y, c.Turned) = (at.X, at.Y, at.Turn);
            if (c.Act != null) return true;
            if (floor && c.Time <= 0) c.Way = Way.Out;
            else if (!floor && c.Name != "Ghost" && (c.Time <= 0 || at.Turn is < -100 && Dice.NextDouble() < t * 0.12)) { c.Way = Way.Fall; c.Drop = 0; c.Turned = at.Turn < -180 ? at.Turn + 360 : at.Turn; Say(c, "!"); c.X = Math.Clamp(c.X, half, Math.Max(half, w - half)); }
            else if (c.Time < -20) return false;
            return true;
        }
        c.X += c.Way == Way.Out && c.Name == "Snail" && !_small ? go * 9 : go; c.Y = Ground; c.Turned = 0;
        if (c.Way == Way.In) { if (c.Left ? c.X <= w - Loop.Bend - 8 : c.X >= Loop.Bend + 8) { c.Way = Way.Round; c.S = c.X - Loop.Bend; } return true; }
        if (c.Left ? c.X > -half - 4 : c.X < w + half + 4) return true;
        if (c.Tripped) return false;
        c.Tripped = true; if (_visit != null || Numbers?.Invoke() is not { } spot) return false;
        c.Way = Way.Away; EndAct(c); _visit = new Visit(spot, c.Name, c.Left, () => { _visit = null; if (!_here.Contains(c)) return; c.Left = !c.Left; c.Way = Way.In; c.Time = 10; c.Next = 1.5; }); return true; // back the way it went
    }

    /// Only the picture is moved: the panel isn't laid out again. On the floor it stays on whole screen pixels, or the drawing shimmers.
    void Place(One c)
    {
        var pose = c.Act is { } act ? Acts.At(act, Math.Min(1, c.Into / c.Long)) : Acts.Pose.Walk; double way = c.Left ? -1 : 1;
        c.Size.ScaleX = way * pose.W; c.Size.ScaleY = pose.H; c.Turn.Angle = way * pose.Turn; c.Wall.Angle = c.Turned; c.Pic.Opacity = pose.Solid * (c.Name == "Ghost" ? 0.85 : 1);
        c.Lift.Y = -pose.Up - (c.Name == "Ghost" && !_small ? 8 + Math.Sin(c.Walked * 3) * 5 : 0);
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX; c.At.X = Math.Round((c.X - c.Pic.Width / 2) * k) / k; c.At.Y = Math.Round((c.Y - c.Pic.Height) * k) / k;
        if (c.Words is not { } w) return;
        var (x, y) = Head(c); double a = c.Turned * Math.PI / 180, tall = w.DesiredSize.Height, wide = w.DesiredSize.Width;
        SetLeft(w, Math.Clamp(x + Math.Sin(a) * (wide / 2 + 4) - wide / 2, 8, Math.Max(8, ActualWidth - wide - 8))); SetTop(w, Math.Clamp(y - Math.Cos(a) * (tall / 2 + 4) - tall / 2, 8, Math.Max(8, Ground - tall)));
    }

    /// A clear window right over the numbers on the taskbar, for one run across them. It is there for a few seconds and lets every click through.
    sealed class Visit : Window
    {
        readonly Action _back; bool _over;
        public Visit(System.Drawing.Rectangle spot, string name, bool left, Action back)
        {
            _back = back; var floor = new Critters(true); Title = "DataHUD visitor"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false; Topmost = true; Content = floor;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -9000; Width = Height = 10; var h = new WindowInteropHelper(this).EnsureHandle(); Panel.PassThrough(h); floor.Empty += Close; Closed += (_, _) => { if (_over) return; _over = true; _back(); };
            Show(); Panel.PutOver(h, spot); UpdateLayout(); floor.Send(name, 0, false, left); if (!floor.Busy) Dispatcher.BeginInvoke(Close);
        }
    }
}
