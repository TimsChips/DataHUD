using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Color = System.Windows.Media.Color;
using Pointer = System.Windows.Forms.Cursor;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace DataHUD;

/// A small window with one or a few readings. Its shape draws it, without any controls in it, and shares the history the panel's charts use. It is drawn again only when something in it changed.
public sealed class Widget : Window
{
    WidgetSpec _spec; IReadOnlyList<Sample> _h = Array.Empty<Sample>(); List<Strand> _rows = new(); int _drawn, _version;
    SolidColorBrush _back = null!; readonly SolidColorBrush _disc = new() { Opacity = 0 }, _cross = new() { Opacity = 0 }; bool _shut;
    /// It moved, or was set differently. Shut is the X.
    public event Action? Kept, Shut, RightClicked;

    public Widget(WidgetSpec spec)
    {
        _spec = spec; Title = "DataHUD widget"; Template = null; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -9000; Fit(); Cursor = System.Windows.Input.Cursors.SizeAll;
        ToolTip = " "; ToolTipOpening += (_, _) => ToolTip = _overShut ? "Close" : _rows.Count == 0 ? " " : _rows[Math.Min(_over, _rows.Count - 1)].Gauge.Tip(_h) + "\n\nDrag to move, drag an edge to resize, right-click for options.";
        Skin(); Theme.Changed.On(this, () => { Skin(); InvalidateVisual(); }); Degrees.Changed.On(this, () => Take(_h, _game));
        SizeChanged += (_, _) => Place(); DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        // Like the numbers on the taskbar: it never takes the keyboard from a game, and stays out of Alt+Tab.
        var h = Handle; SetWindowLongPtr(h, -20, GetWindowLongPtr(h, -20) | 0x08000000 | 0x80);
        HwndSource.FromHwnd(h).AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) => { if (msg != 0x21) return IntPtr.Zero; handled = true; return new IntPtr(3); }); // a click doesn't make it the active window
    }
    /// How solid the ground is, of 255. With less, a number in a warning color can't be read well over a white window, or a black one in a light theme.
    public const byte Solid = 240;
    void Skin() { var c = Theme.Now["Card"]; _back = new(Color.FromArgb(Solid, c.R, c.G, c.B)); _back.Freeze(); Ink(); }

    public WidgetSpec Spec { get => _spec; set { if (value == _spec) return; _spec = value; _version++; Fit(); Take(_h, _game); Place(); Kept?.Invoke(); } }
    IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();
    public Rectangle Pixels { get { GetWindowRect(Handle, out var r); return Rectangle.FromLTRB(r.L, r.T, r.R, r.B); } }
    /// Where it goes and how large it is there, in screen pixels, also while the checks keep it out of sight.
    public Rectangle Spot { get { var p = Pixels; if (!Panel.OutOfSight) return p; return new(_spec.X - p.Width / 2, _spec.Y - p.Height / 2, p.Width, p.Height); } }
    void Fit() { var a = _spec.Figure.Area(_spec); Width = a.Width * _spec.Scale; Height = a.Height * _spec.Scale; }
    /// Closed, but not yet cleared from memory: the theme and the units can still tell it that they changed.
    bool _gone; protected override void OnClosed(EventArgs e) { _gone = true; base.OnClosed(e); }
    /// Someone holds it with the mouse.
    public bool Held => _pressed;
    public void Open() { Show(); Place(); }

    // ---- what it shows ----

    bool _game;
    /// Once a second, with all readings since the start. game: one is in front.
    public void Take(IReadOnlyList<Sample> h, bool game)
    {
        if (_gone) return; _h = h; _game = game; Fade(); Place(); // Windows can move windows by itself, for example when a monitor is switched off and on, and doesn't put them back
        var hash = new HashCode(); hash.Add(_version); hash.Add(Reach.Seconds); int n = 0;
        foreach (var row in _spec.Here)
        {
            var g = row.Gauge.As(h); if (n == _rows.Count) _rows.Add(new() { Row = row, Gauge = g }); var r = _rows[n++]; (r.Row, r.Gauge) = (row, g);
            r.Shown = Shown.Of(g, _spec.Figure.Needs(_spec, row), h, r.Line); hash.Add(r.Shown); hash.Add(g.Short); foreach (var v in r.Line) hash.Add(v);
        }
        _rows.RemoveRange(n, _rows.Count - n); int now = hash.ToHashCode(); if (now == _drawn) return; _drawn = now; Drawn++; InvalidateVisual();
    }
    /// For the checks: how often it had something new to draw.
    public int Drawn { get; private set; }
    public void PressShut() => Shut?.Invoke();

    protected override void OnRender(DrawingContext d)
    {
        if (_rows.Count == 0 || ActualWidth < 1) return; var figure = _spec.Figure; var area = figure.Area(_spec); var x = figure.Cross(area); double k = ActualWidth / area.Width; d.PushTransform(new ScaleTransform(k, k));
        figure.Draw(d, _spec, _rows, _back, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        d.DrawEllipse(_disc, null, x, CrossR, CrossR); var pen = new Pen(_cross, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; const double a = 3.6; d.DrawLine(pen, x + new Vector(-a, -a), x + new Vector(a, a)); d.DrawLine(pen, x + new Vector(a, -a), x + new Vector(-a, a));
        d.Pop();
    }

    // ---- the X ----

    const double CrossR = 11;
    /// A point of the window as the shape measures it.
    Point Within(System.Windows.Input.MouseEventArgs e) { var p = e.GetPosition(this); double k = _spec.Scale; return new(p.X / k, p.Y / k); }
    bool OnShut(Point p) => (p - _spec.Figure.Cross(_spec.Figure.Area(_spec))).Length <= CrossR + 3;
    /// Quiet in the colors of the theme, and red with the mouse on it.
    internal static (Color Disc, Color Cross) Inks(bool over) => over ? (Color.FromRgb(0xD9, 0x2D, 0x2D), Colors.White) : (Theme.Now["Raised"], Theme.Now["Text"]);
    void Ink() => (_disc.Color, _cross.Color) = Inks(_overShut);
    internal void OverShut(bool on) { if (on == _overShut) return; _overShut = on; Ink(); }
    bool _overShut; int _over; public bool ShutShows => _shut;
    /// It shows only while the mouse is on the widget, and in a game only until the mouse has rested there for a while.
    public static bool Shows(bool over, bool game, long restedMs) => over && !(game && restedMs >= 4000);
    System.Drawing.Point _last; long _rests;
    void Fade() { if (Pointer.Position is var p && p != _last) { _last = p; _rests = Environment.TickCount64; } ShowShut(_pressed || Shows(IsMouseOver, _game, Environment.TickCount64 - _rests)); }
    /// A little around it counts too.
    public static bool Near(Rectangle w, System.Drawing.Point mouse) { int by = Math.Min(w.Width, w.Height) / 6; w.Inflate(by, by); return w.Contains(mouse); }
    internal void ShowShut(bool on)
    {
        if (on == _shut) return; _shut = on; double to = on ? 1 : 0;
        foreach (var b in new[] { _disc, _cross })
        {
            double from = b.Opacity; b.Opacity = to; if (SystemParameters.ClientAreaAnimation) b.BeginAnimation(System.Windows.Media.Brush.OpacityProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(on ? 120 : 600)) { FillBehavior = FillBehavior.Stop }); // ends by itself, so nothing keeps running
        }
    }
    protected override void OnMouseEnter(System.Windows.Input.MouseEventArgs e) => Fade();
    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { Fade(); OverShut(false); }

    // ---- moving and resizing it ----

    bool _pressed, _moving, _onShut; System.Drawing.Point _from; Rectangle _start; (int X, int Y) _side; WidgetSpec _was = null!;
    /// Less than this is a hand that isn't still, as Windows sees it too.
    public static bool Slip(int dx, int dy, double scale) => Math.Max(Math.Abs(dx), Math.Abs(dy)) < 4 * scale;
    /// How much of the edge resizes, in screen pixels: less on a small one, so its middle still moves it.
    public static double Grip(System.Drawing.Size size, double scale) => Math.Max(12, Math.Min(12 * scale, Math.Min(size.Width, size.Height) / 4.0));
    /// The edge or corner at a point: where the shape ends close by, whatever shape it is. (0, 0) is the middle.
    public static (int X, int Y) Side(Func<Point, bool> inside, Point p, double grip)
    {
        double x = 0, y = 0; for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; if (inside(new(p.X + Math.Cos(a) * grip, p.Y + Math.Sin(a) * grip))) continue; x += Math.Cos(a); y += Math.Sin(a); }
        double far = Math.Sqrt(x * x + y * y); int One(double v) => far < 0.5 || Math.Abs(v) < 0.383 * far ? 0 : Math.Sign(v); return (One(x), One(y)); // eight directions, 45 degrees each
    }
    internal (int X, int Y) SideAt(Point p) { double k = VisualTreeHelper.GetDpi(this).DpiScaleX; return Side(q => VisualTreeHelper.HitTest(this, q) != null, p, Grip(Pixels.Size, k) / k); }
    /// The size after its edge was dragged by so much. The other side stays, and it stays on this part of the screen. With others it lines up with them and with the screen.
    public static double Resized(Rectangle start, double scale, (int X, int Y) side, System.Drawing.Point by, Rectangle area, IReadOnlyList<Rectangle>? others = null, int near = 16, int gap = 6)
    {
        double w = start.Width, h = start.Height, sx = side.X == 0 ? 0 : w, sy = side.Y == 0 ? 0 : h, f = 1 + (side.X * by.X * sx + side.Y * by.Y * sy) / Math.Max(1, sx * sx + sy * sy);
        if (others != null)
        {
            double best = near + 0.5, to = f; void Try(double edge, double size, double at) { double off = Math.Abs(size * f - (at - edge)); if (off < best) (best, to) = (off, (at - edge) / size); }
            void Line(int way, double low, double high, double size, int first, int last, IEnumerable<(int Low, int High)> all)
            {
                if (way == 0) return; double fixedAt = way > 0 ? low : -high; Try(fixedAt, size, way > 0 ? last : -first); foreach (var (a, b) in all) { Try(fixedAt, size, way > 0 ? a - gap : -(b + gap)); Try(fixedAt, size, way > 0 ? b : -a); }
            }
            Line(side.X, start.Left, start.Right, w, area.Left, area.Right, others.Where(o => o.Top < start.Bottom + near && start.Top < o.Bottom + near).Select(o => (o.Left, o.Right))); Line(side.Y, start.Top, start.Bottom, h, area.Top, area.Bottom, others.Where(o => o.Left < start.Right + near && start.Left < o.Right + near).Select(o => (o.Top, o.Bottom))); f = to;
        }
        double Room(int way, int low, int high, int first, int last) => way > 0 ? last - low : way < 0 ? high - first : last - first;
        f = Math.Min(f, Math.Min(Room(side.X, start.Left, start.Right, area.Left, area.Right) / w, Room(side.Y, start.Top, start.Bottom, area.Top, area.Bottom) / h)); return Math.Clamp(scale * f, WidgetSpec.Smallest, WidgetSpec.Largest);
    }
    /// The top left corner while the other side stays where it was.
    public static (int X, int Y) Stays(Rectangle start, (int X, int Y) side, System.Drawing.Size now)
    {
        int One(int way, int low, int high, int size) => way > 0 ? low : way < 0 ? high - size : (low + high - size) / 2; return (One(side.X, start.Left, start.Right, now.Width), One(side.Y, start.Top, start.Bottom, now.Height));
    }
    /// Where it is with its new size: the other side stays, and all of it is on this part of the screen. At an edge it grows away from that edge.
    public static (int X, int Y) Grown(Rectangle start, (int X, int Y) side, System.Drawing.Size now, Rectangle area) { var (x, y) = Stays(Inside(start, area), side, now); return Keep(x + now.Width / 2, y + now.Height / 2, now, area); }
    /// The same window, all of it on this part of the screen.
    public static Rectangle Inside(Rectangle r, Rectangle area) { var (x, y) = Keep(r.X + r.Width / 2, r.Y + r.Height / 2, r.Size, area); return new(x, y, r.Width, r.Height); }
    /// The part of the screen it is on, without the taskbar. Hidden windows of the checks are on none, so they have room all around.
    internal static Func<Rectangle, Rectangle> Usable = r => Panel.OutOfSight ? new(-30000, -30000, 60000, 60000) : Screen.FromRectangle(r).WorkingArea;
    /// Shown at once, saved when it is let go.
    void Resize(System.Drawing.Point to, bool last)
    {
        var area = Usable(_start); var next = _spec.Sized(Resized(Inside(_start, area), _was.Scale, _side, new(to.X - _from.X, to.Y - _from.Y), area, last ? Widgets.Windows(this) : null)); if (next.Size != _spec.Size) { _spec = next; _version++; Fit(); Take(_h, _game); }
        var now = Pixels.Size; var (x, y) = Grown(_start, _side, now, area); Put(x, y); if (!last) return; next = _spec with { X = x + now.Width / 2, Y = y + now.Height / 2 }; _spec = _was; Spec = next; Place();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Press(e.GetPosition(this), Pointer.Position); _pressed = CaptureMouse(); e.Handled = true; }
    /// at is where on the widget, mouse where on the screen.
    internal void Press(Point at, System.Drawing.Point mouse) { double k = _spec.Scale; _from = mouse; _start = Pixels; _was = _spec; _onShut = OnShut(new(at.X / k, at.Y / k)); _side = _onShut ? default : SideAt(at); _pressed = true; _moving = false; }
    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        Fade(); var at = Within(e); OverShut(OnShut(at)); _over = _spec.Figure.RowAt(_spec, at);
        if (!_pressed) { var side = _overShut ? default : SideAt(e.GetPosition(this)); Cursor = _overShut ? System.Windows.Input.Cursors.Hand : side switch { (0, 0) => System.Windows.Input.Cursors.SizeAll, (0, _) => System.Windows.Input.Cursors.SizeNS, (_, 0) => System.Windows.Input.Cursors.SizeWE, var (x, y) => x == y ? System.Windows.Input.Cursors.SizeNWSE : System.Windows.Input.Cursors.SizeNESW }; return; }
        if (e.LeftButton != MouseButtonState.Pressed) { LetGo(false); return; } // a game can keep the release to itself
        Drag(Pointer.Position);
    }
    internal void Drag(System.Drawing.Point to)
    {
        if (!_moving && Slip(to.X - _from.X, to.Y - _from.Y, VisualTreeHelper.GetDpi(this).DpiScaleX)) return;
        _moving = true; if (_side != default) { Resize(to, false); return; } var now = Pixels; Put(to.X - (_from.X - _start.X) * now.Width / Math.Max(1, _start.Width), to.Y - (_from.Y - _start.Y) * now.Height / Math.Max(1, _start.Height)); // another monitor can have another scale
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!_pressed) return; e.Handled = true; LetGo(_onShut && OnShut(Within(e))); }
    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e) { if (_pressed) LetGo(false); }
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { e.Handled = true; Dispatcher.BeginInvoke(() => RightClicked?.Invoke()); }

    /// A plain click does nothing, except on the X.
    internal void LetGo(bool shut, System.Drawing.Point? at = null)
    {
        bool moved = _moving; _pressed = false; if (moved && _side != default) Resize(at ?? Pointer.Position, true); _moving = false; ReleaseMouseCapture();
        if (moved && _side == default) Settle(); else if (!moved && shut) Dispatcher.BeginInvoke(() => Shut?.Invoke()); // later, so the click has ended before it closes
    }
    /// Lines up with the edge of the screen or another window when it was let go close to one.
    void Settle()
    {
        var p = Pixels; var others = Widgets.Windows(this); var (x, y) = Logic.Snap(p, others, Screen.FromRectangle(p).WorkingArea); Spec = _spec with { X = x + p.Width / 2, Y = y + p.Height / 2 }; Place();
    }
    void Put(int x, int y) => SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x15); // not resized, not raised, not activated

    /// Where a widget goes: around its spot, and all of it on that part of the screen.
    public static (int X, int Y) Keep(int middleX, int middleY, System.Drawing.Size size, Rectangle area) => (
        Math.Clamp(middleX - size.Width / 2, area.Left, Math.Max(area.Left, area.Right - size.Width)), Math.Clamp(middleY - size.Height / 2, area.Top, Math.Max(area.Top, area.Bottom - size.Height)));
    /// With its monitor unplugged it goes to the closest one, but its own spot is not forgotten.
    public void Place()
    {
        if (_moving || !IsVisible) return; var p = Pixels; var (x, y) = Panel.OutOfSight ? (-9000, -9000) : Keep(_spec.X, _spec.Y, p.Size, Screen.FromPoint(new(_spec.X, _spec.Y)).WorkingArea); if (x != p.X || y != p.Y) Put(x, y);
    }
    /// In front again, for a game that puts itself there when it starts.
    public void Rise() => SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);

    struct Box4 { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box4 r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll")] static extern long GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] static extern long SetWindowLongPtr(IntPtr h, int i, long v);
}
