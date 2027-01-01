using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Path = System.Windows.Shapes.Path;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// The live readout. It sits on the taskbar next to the clock, unless the user puts it somewhere else on the taskbar or the screen.
/// Windows 11 has no supported way to add things to the taskbar, so this is a small window kept on top of it.
public sealed partial class Strip : Window
{
    static readonly Brush Clear = Frozen(Color.FromArgb(1, 128, 128, 128)); static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; } // invisible, but still clickable
    readonly Border _box; readonly StackPanel _all = new();
    readonly Sign _dot = new() { Width = 7, Height = 7, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    const double Pitch = 32;
    readonly Dictionary<string, (StackPanel box, Num value, TextBlock label)> _items = new();
    Dictionary<string, string> _added = new(); // the user's own readings and their names
    bool _hidden;
    readonly Grid _stats = new() { Background = Clear };
    readonly Ellipse _oval = new() { Height = 32, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    // An arrow like the one Windows has by the clock: right to tuck the numbers away, left to bring them back.
    readonly Path _mark = new() { Width = 5, Height = 9, Stretch = Stretch.Fill, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _toggle = new() { Width = 20, Margin = new Thickness(-2, 6, 2, 6), CornerRadius = new CornerRadius(4), Background = Clear };
    bool _light; // the taskbar is light, so the text has to be dark
    Color? _own; // the user's own text color
    DateTime _looked, _changed = DateTime.Now; // the taskbar can take a while to get its new color, so just after a change it is looked at often
    IntPtr _hwnd;
    readonly WinEventProc _onForeground; // held so it is not garbage collected
    public bool Wanted = true; public bool? OverGames;
    public event Action? Clicked, RightClicked, ToggleClicked, FixClicked;

    public readonly IntPtr Bar;
    readonly bool _main;

    public Strip(IntPtr bar, bool main, bool sample = false)
    {
        Bar = bar; _main = main; _sample = _over = sample;
        Title = sample ? "DataHUD preview" : main ? "DataHUD strip" : "DataHUD strip, other monitor"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false;
        SizeToContent = SizeToContent.Width; Height = 40; Left = -9999; Top = -9999;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        _light = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;
        foreach (var (id, _, _) in Layout.StripItems) Add(id);
        System.Windows.Documents.Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular);
        Content = _box = new Border { Background = Clear, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(7, 0, 0, 0) };
        Arrange(new()); _toggle.Child = _mark;
        _oval.Fill = _glow; Recolor(); _stats.Children.Add(_oval); _stats.Children.Add(_row);
        _all.Orientation = Orientation.Horizontal; foreach (var part in new UIElement[] { _dot, _stats, _more, _toggle }) _all.Children.Add(part); _box.Child = _all;
        SolidColorBrush Lit() => new(Light ? Color.FromArgb(28, 0, 0, 0) : Color.FromArgb(24, 255, 255, 255));
        MouseEnter += (_, _) => { if (!_plate) _box.Background = Lit(); Mark(); };
        MouseLeave += (_, _) => { if (!_plate) _box.Background = Clear; Mark(); };
        _stats.SizeChanged += (_, _) => Glow();
        _stats.MouseEnter += (_, _) => Veil(); _stats.MouseLeave += (_, _) => Veil(); // hovering the toggle does not reveal anything
        _toggle.MouseEnter += (_, _) => { _toggle.Background = Lit(); Mark(); }; _toggle.MouseLeave += (_, _) => { _toggle.Background = Clear; Mark(); };
        SetHidden(false);

        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        int shell = RegisterWindowMessage("SHELLHOOK"); RegisterShellHookWindow(_hwnd);
        HwndSource.FromHwnd(_hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            // Deferred, so the click has finished before a window or menu opens.
            if (msg == 0x201) { _grab = MouseAt(l); _from = Pixels; SetCapture(_hwnd); }
            else if (msg == 0x200 && _grab is { } g && ((long)w & 1) != 0) Drag(g, MouseAt(l));
            else if (msg == 0x215 || (msg == 0x202 && _moving)) LetGo();
            else if (msg == 0x202) { _grab = null; ReleaseCapture(); bool toggle = OnToggle(l), fix = !toggle && OnFix(l); Pressed = toggle || fix ? null : NumberAt(l);
                Dispatcher.BeginInvoke(() => { if (fix) SetForegroundWindow(_hwnd); (toggle ? ToggleClicked : fix ? FixClicked : Clicked)?.Invoke(); }); } // in front, or Windows' question about permission would only blink on the taskbar
            else if (msg == shell && (long)w is 1 or 2) Strips.Crowded(); // a window opened or closed
            else if (msg == 0x205) Dispatcher.BeginInvoke(() => { DarkMenu.Front(); RightClicked?.Invoke(); });
            return IntPtr.Zero;
        });
        // Never take focus and stay out of Alt+Tab.
        SetWindowLongPtr(_hwnd, -20, GetWindowLongPtr(_hwnd, -20) | 0x08000000 | 0x80);
        int soon = 0; var follow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; follow.Tick += (_, _) => { if (--soon <= 0) follow.Stop(); Place(); }; // the taskbar can move a moment after Start opens
        _onForeground = (_, _, _, _, _, _, _) => { Place(); soon = 4; follow.Start(); };
        var hook = SetWinEventHook(3, 3, IntPtr.Zero, _onForeground, 0, 0, 0); // the taskbar rises above us when clicked
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; timer.Start();
        timer.Tick += (_, _) => { Place(); int ms = Environment.TickCount64 - _tuckedAt < 60_000 ? 120 : 500; if (timer.Interval.TotalMilliseconds != ms) timer.Interval = TimeSpan.FromMilliseconds(ms); }; // quicker while the taskbar hides itself
        Microsoft.Win32.UserPreferenceChangedEventHandler theme = (_, _) => _changed = DateTime.Now;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += theme;
        Closed += (_, _) => { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= theme; timer.Stop(); follow.Stop(); UnhookWinEvent(hook); DeregisterShellHookWindow(_hwnd); };
    }

    // ---- moving it ----

    public event Action<Spot>? Moved;
    Spot _spot = Spot.Clock;
    public Spot Spot { get => _spot; set { _spot = value; if (IsVisible) Place(); } }
    /// Over full-screen games the numbers can have a spot and a background of their own. Null is the usual spot.
    Spot? _gameSpot; public Spot? GameSpot { set { _gameSpot = value; if (IsVisible) Place(); } }
    string _back = ""; public string GameBack { set { _back = value; Recolor(); } }
    Color _gameInk = GameLook.Ink, _gameFill = GameLook.Fill; public void Paint(Color ink, Color fill) { (_gameInk, _gameFill) = (ink, fill); if (Custom) Recolor(); }
    bool Custom => _over && _back == "Custom"; Color? Mine => Custom ? _gameInk : _own;
    /// Behind a menu that is open.
    public void Under(IntPtr menu) { foreach (var h in new[] { _hwnd, _says?.Child is { } c && PresentationSource.FromVisual(c) is HwndSource p ? p.Handle : IntPtr.Zero }) if (h != IntPtr.Zero && menu != IntPtr.Zero) SetWindowPos(h, menu, 0, 0, 0, 0, 0x13); }
    /// A copy that shows how they look over a game, with a line that says so. The numbers people know stay where they are, or it looks as if those were being changed.
    /// Over a game on the faint background, or on none. A red word can't be read there when the game is bright, so the ping stays in the numbers' own color, which has a dark edge. Its words, such as Offline or PING LOSS, say what is wrong.
    bool Faint => _over && _back is ("" or "None");
    /// For the checks: the ping has a warning color.
    internal bool PingColored => _items["PING"].value.Colored;
    readonly bool _sample; public bool InGame => _over; System.Windows.Controls.Primitives.Popup? _says;
    public void Say(string what)
    {
        var words = new TextBlock { Text = what, FontSize = 12, Foreground = Theme.Text, FontFamily = FontFamily };
        _says = new() { AllowsTransparency = true, PlacementTarget = _box, Placement = _gameSpot is { OnBar: false, Y: < 0.5 } ? System.Windows.Controls.Primitives.PlacementMode.Bottom : System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = _gameSpot is { OnBar: false, Y: < 0.5 } ? 6 : -6, StaysOpen = true, IsHitTestVisible = false,
            Child = new Border { Background = Theme.Raised, BorderBrush = Theme.Frame, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5, 10, 6), Child = words } };
        _says.IsOpen = true; Closed += (_, _) => { if (_says != null) _says.IsOpen = false; };
    }
    public event Action<Spot>? GameMoved;
    bool OwnSpot => _over && _gameSpot != null;
    Spot Place_ { get => OwnSpot ? _gameSpot!.Value : _spot; set { if (OwnSpot) _gameSpot = value; else _spot = value; } }
    /// While dragging: the taskbar of the monitor it is over. Zero when the drag is over.
    public event Action<IntPtr>? Onto;
    /// Dropped on another monitor.
    public event Action<IntPtr, Spot>? Crossed;
    IntPtr _onto; bool _aside;
    /// Out of the way while the numbers of another monitor are dragged over this one, so they are never there twice.
    public bool Aside { set { if (value == _aside) return; _aside = value; if (value) Hide(); else Place(); } }
    POINT? _grab; System.Drawing.Rectangle _from; bool _moving, _plate; long _dragged;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
    /// Whether the main mouse button is down, also for people who swapped the two.
    static bool Held => GetAsyncKeyState(GetSystemMetrics(23) != 0 ? 2 : 1) < 0;

    public System.Drawing.Rectangle Pixels => GetWindowRect(_hwnd, out var r) ? new(r.L, r.T, r.R - r.L, r.B - r.T) : default;
    POINT MouseAt(IntPtr l) { var p = new POINT { X = (short)(l.ToInt64() & 0xFFFF), Y = (short)(l.ToInt64() >> 16 & 0xFFFF) }; ClientToScreen(_hwnd, ref p); return p; }

    (int, int, int, int) _barAt;
    long _tuckedAt = -100_000; // when the taskbar was last seen hidden by itself
    static bool IsTall(RECT b) => Logic.Tall(b.R - b.L, b.B - b.T);

    /// The stretch of taskbar the strip can sit on, for its left edge, or its top edge on a taskbar at the side.
    (double From, double To) Along(RECT b, double k, double size, IntPtr bar)
    {
        bool main = bar == Bar ? _main : Strips.IsMain(bar), tall = IsTall(b); double from = tall ? b.T : b.L, end = tall ? b.B : b.R, middle = (from + end) / 2;
        double right = main && GetWindowRect(FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null), out var t) && (tall ? t.T : t.L) is var tray && tray > from && tray < end ? tray
            : !main && Strips.Edge(bar) is { } e && e > middle && e <= end ? e
            : end - (int)((main ? 230 : 110) * k);
        if (main) Strips.Clock(bar, right); var weather = Strips.Weather(bar); right = main ? Logic.End(right, middle, weather) : Logic.EndBeside(right, middle, weather);
        return (from + 8 * k, right - 6 * k - size);
    }

    /// The part of the screen it can sit on, for its top left corner.
    (double L, double T, double R, double B) Across(double k, double w, double h, IntPtr bar)
    {
        var s = Strips.ScreenOf(bar); System.Drawing.Rectangle a = s.Bounds, u = s.WorkingArea; return Logic.Reach(OwnSpot, (a.Left, a.Top, a.Right, a.Bottom), (u.Left, u.Top, u.Right, u.Bottom), k, w, h);
    }

    void Drag(POINT from, POINT to)
    {
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX; int dx = to.X - from.X, dy = to.Y - from.Y;
        if (!_moving && Math.Max(Math.Abs(dx), Math.Abs(dy)) < 8 * k) return; // still a click
        // Start can close while the mouse is down, and then the game is back. So what lies over the taskbar is asked again on every move.
        if (!GetWindowRect(Bar, out var own)) return; if (!_moving) _before = _spot; bool game = Cover(own, out bool behind) != IntPtr.Zero; if (game && !_over) _spot = _before; Over(game || behind);
        if (_over) _gameSpot ??= _spot; // a place over games is kept apart from the usual one
        if (!_over && Strips.Lifted(Bar)) { Slide(own, from, to, k); return; }
        if (!OwnSpot && Strips.BarAt(to.X, to.Y) is var there && there != IntPtr.Zero && there != _onto) { _onto = there; Onto?.Invoke(there); }
        if (_onto == IntPtr.Zero) _onto = Bar;
        if (!GetWindowRect(_onto, out var b)) return;
        bool tall = IsTall(b), on = Logic.DropsOnBar(_over, (b.L, b.T, b.R, b.B), to.X, to.Y); Shape(on && tall, on ? Thick(b, k) : 48);
        _moving = true; _dragged = Environment.TickCount64; Cursor = System.Windows.Input.Cursors.SizeAll; var now = Pixels; // another monitor can have another scale, which makes it bigger or smaller on the way
        double w = now.Width, h = now.Height, x = to.X - (from.X - _from.X) * w / Math.Max(1, _from.Width), y = to.Y - (from.Y - _from.Y) * h / Math.Max(1, _from.Height);
        if (_over && !Logic.Loose(IsTall(own) ? _shift.X : _shift.Y, IsTall(own) ? dx : dy, 20 * k)) { if (IsTall(own)) x -= _shift.X; else y -= _shift.Y; } // slid along the taskbar that is up, they keep their place across it
        if (on)
        {
            var (lo, hi) = Along(b, k, tall ? h : w, _onto); double at = Math.Max(lo, Math.Min(hi, tall ? y : x)); Plate(Darker);
            Place_ = new(true, Logic.Share(at, lo, hi, 20 * k, false), 0); if (tall) Move((b.L + b.R - w) / 2.0, at, k); else Move(at, (b.T + b.B - h) / 2.0, k);
        }
        else
        {
            var a = Across(k, w, h, _onto); Plate(true);
            if (_over)
            {
                var s = Strips.ScreenOf(_onto).Bounds; int bar = tall || Logic.Tucked(System.Drawing.Rectangle.FromLTRB(b.L, b.T, b.R, b.B), s) ? 0 : b.T + b.B > s.Top + s.Bottom ? 1 : -1; // one that hides, or stands at the side, doesn't pull
                (Place_, x, y) = Logic.Snap(x, y, a, 8 * k, bar, bar == 0 ? null : Along(b, k, w, _onto).To, bar != 0 && to.Y >= b.T && to.Y <= b.B, 20 * k); if (behind) (x, y) = Logic.Clear((b.L, b.T, b.R, b.B), (s.Left, s.Top, s.Right, s.Bottom), x, y, w, h, 8 * k); Move(x, y, k); return;
            }
            x = Math.Max(a.L, Math.Min(a.R, x)); y = Math.Max(a.T, Math.Min(a.B, y));
            Place_ = new(false, Logic.Share(x, a.L, a.R, 20 * k, true), Logic.Share(y, a.T, a.B, 20 * k, false)); Move(x, y, k);
        }
    }

    Spot _before; // the usual place, as it was when this drag began
    /// While Start holds the taskbar in a layer above everything else, the numbers can only slide along it. That is their usual place on it, nothing else is kept.
    void Slide(RECT b, POINT from, POINT to, double k)
    {
        bool tall = IsTall(b); _moving = true; _dragged = Environment.TickCount64; Cursor = System.Windows.Input.Cursors.SizeAll; _onto = Bar; Shape(tall, Thick(b, k)); Plate(true); double w = ActualWidth * k, h = ActualHeight * k;
        var (lo, hi) = Along(b, k, tall ? h : w, Bar); double at = Math.Max(lo, Math.Min(hi, tall ? _from.Y + to.Y - from.Y : _from.X + to.X - from.X)); _spot = new(true, Logic.Share(at, lo, hi, 20 * k, false), 0);
        var s = Strips.ScreenOf(Bar).Bounds; var (x, y) = Logic.OffBar((b.L, b.T, b.R, b.B), (s.Left, s.Top, s.Right, s.Bottom), tall ? 0 : at, tall ? at : 0, w, h, 8 * k); Move(x, y, k);
    }

    static double Thick(RECT b, double k) => (IsTall(b) ? b.R - b.L : b.B - b.T) / k;

    void LetGo()
    {
        bool moved = _moving; var to = _onto; _moving = false; _grab = null; _onto = IntPtr.Zero; ReleaseCapture(); if (!moved) return;
        Cursor = null; if (OwnSpot) { var own = Place_; Place(); Dispatcher.BeginInvoke(() => { GameMoved?.Invoke(own); Onto?.Invoke(IntPtr.Zero); }); return; }
        var at = _spot; if (to != IntPtr.Zero && to != Bar) Hide(); else { to = Bar; Place(); }
        Dispatcher.BeginInvoke(() => { if (to != Bar) Crossed?.Invoke(to, at); else Moved?.Invoke(at); Onto?.Invoke(IntPtr.Zero); });
    }

    void Move(double x, double y, double k)
    {
        if (!(Math.Abs(x - Left * k) <= 0.4)) Left = x / k; // in real pixels
        if (!(Math.Abs(y - Top * k) <= 0.4)) Top = y / k;
    }

    /// Away from the taskbar the numbers get a background of their own, so they can be read over anything.
    void Plate(bool on)
    {
        if (on == _plate) return;
        _plate = on; Recolor();
    }

    /// A dark background during a game, also on the taskbar. Hidden numbers do without, or an empty box would be left.
    bool _dark; public bool Dark { set { if (value == _dark) return; _dark = value; _looked = default; Recolor(); if (IsVisible) Place(); } }

    /// Whether what is under the numbers is light.
    bool Darker => _dark && !_hidden;
    bool Light => Darker ? false : _plate ? OwnIsDark : _light;
    bool OwnIsDark => Mine is { } c && (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 < 0.4;

    Color InkColor => Darker && OwnIsDark ? System.Windows.Media.Colors.White : Mine ?? (Light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : System.Windows.Media.Colors.White);
    Brush Ink => new SolidColorBrush(InkColor);

    /// "" follows the taskbar.
    public string TextColor { set { _own = value == "" ? null : (Color)System.Windows.Media.ColorConverter.ConvertFromString(value); Recolor(); } }

    void Recolor()
    {
        var c = InkColor; var ink = Ink; var quiet = new SolidColorBrush(Color.FromArgb((byte)(200 * c.A / 255), c.R, c.G, c.B));
        foreach (var (_, value, label) in _items.Values) { value.Paint(ink, quiet); label.Foreground = ink; label.Opacity = Light ? 0.8 : 0.65; }
        bool light = _over && (Custom ? _gameFill.A < 200 : _back != "Dark"); byte solid = !light ? (byte)242 : _back == "None" ? (byte)1 : (byte)140; // 1 can't be seen, and still can be clicked and dragged
        _box.Background = !_plate ? Clear : new SolidColorBrush(Custom ? Color.FromArgb(Math.Max((byte)1, _gameFill.A), _gameFill.R, _gameFill.G, _gameFill.B) : Light ? Color.FromArgb(solid, 246, 247, 249) : Color.FromArgb(solid, 24, 26, 30));
        System.Windows.Media.Effects.Effect? Edge(bool on, double wide) => on ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = wide, ShadowDepth = 0, Color = Light ? System.Windows.Media.Colors.White : System.Windows.Media.Colors.Black } : null;
        bool bare = _plate && light && (_back == "None" || Custom && _gameFill.A < 50); _row.Effect = Edge(bare, 2); _all.Effect = Edge(_plate && light, 3); _box.Effect = Edge(bare, 5); // one edge around the other, so they read over snow and night alike
        if (bare) foreach (var (_, _, label) in _items.Values) label.Opacity = 1;
        _box.BorderBrush = new SolidColorBrush(!_plate || light ? System.Windows.Media.Colors.Transparent : Light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255));
        _mark.Stroke = ink; _more.Foreground = ink; _shown = -1; Paint();
    }

    /// Looks at the taskbar's real color, which also covers accent colors and see-through taskbars.
    void Look(RECT b)
    {
        if (DateTime.Now - _looked < TimeSpan.FromSeconds(DateTime.Now - _changed < TimeSpan.FromSeconds(40) ? 2 : 20)) return;
        _looked = DateTime.Now; double k = VisualTreeHelper.GetDpi(this).DpiScaleX; int x = (int)(Left * k), w = (int)(ActualWidth * k);
        if ((_tall ? Behind(b.R - 5, (int)(Top * k), (int)(ActualHeight * k), true) : Behind(x, b.B - 3, w)) is not { } l) return;
        bool light = _light ? l > 0.42 : l > 0.50; // a gap between the two, so it does not flip back and forth
        if (light != _light) { _light = light; Recolor(); }
    }

    /// Brightness from 0 to 1 of a one pixel line of the screen, just under the strip.
    static double? Behind(int x, int y, int w, bool down = false)
    {
        if (w < 8) return null;
        try
        {
            using var bmp = down ? new System.Drawing.Bitmap(1, w) : new System.Drawing.Bitmap(w, 1); using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
            return Enumerable.Range(0, 16).Select(i => bmp.GetPixel(down ? 0 : i * (w - 1) / 15, down ? i * (w - 1) / 15 : 0)).Select(c => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255).Order().ElementAt(8);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ExternalException or ArgumentException) { return null; } // the screen is locked or changing
    }

    /// Developer check: the strip on taskbars of several colors, and the brightness read from the real ones.
    public static void Samples(string file, double big = 1)
    {
        var bars = new[] { "#1C1C1C", "#EEEEEE", "#0067C0", "#8E1B2B", "#F2C94C", "#7A9E7E", "#FFFFFF" }; var all = new StackPanel(); var log = new List<string>();
        foreach (var hex in bars)
            foreach (var (level, heat, hidden, own) in new[] { (Level.Good, 0.0, false, ""), (Level.Hot, 3.0, false, ""), (Level.Warn, 1.0, true, ""), (Level.Good, 0.0, false, "#FF8AD8"), (Level.Hot, 3.0, false, "dark"), (Level.Good, 0.0, true, "dark"), (Level.Good, 0.0, false, "dark #101010"), (Level.Hot, 3.0, false, "game None"), (Level.Good, 0.0, false, "game"), (Level.Hot, 3.0, false, "game"), (Level.Hot, 3.0, false, "game Dark") })
            {
                if (own != "" && own[0] != 'g' && hex != (own[0] == 'd' ? "#0067C0" : "#1C1C1C")) continue;
                var c = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex); var s = new Strip(IntPtr.Zero, false) { Wanted = false };
                s._light = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 > 0.50; s.TextColor = own.StartsWith("game", StringComparison.Ordinal) ? "" : own.Replace("dark", "").Trim(); s._dark = own.StartsWith("dark", StringComparison.Ordinal); s._over = own.StartsWith("game", StringComparison.Ordinal); s._back = own.StartsWith("game ", StringComparison.Ordinal) ? own[5..] : ""; s._plate = (s._dark || s._over) && !hidden; s.Recolor();
                s.Update(new Sample { CpuTemp = level == Level.Hot ? 95 : 62, CpuLoad = 41, GpuTemp = 55, GpuLoad = 87, Fps = 144, RamUsed = 23, RamTotal = 32, Ping = 7, GamePing = level == Level.Hot ? null : 38, Server = "game.example.com", ServerOf = "Sample Game", Played = true, InGame = true, PingOn = true, HwinfoOk = true, GameHealth = bars.ToList().IndexOf(hex) % 2 == 1 ? new("Drops", 3, 0, 30, 38) : bars.ToList().IndexOf(hex) == 2 ? new("Spikes", 0, 4, 30, 38) : null, NetHealth = bars.ToList().IndexOf(hex) == 1 ? new("Spikes", 0, 4, 30, 7) : bars.ToList().IndexOf(hex) == 2 ? new("Down", 3, 0, 30, 7) : null }, new Verdict(level, "", "") { Heat = heat }, new List<Raw>());
                for (int i = 0; i < 40; i++) s.Paint();
                foreach (var g in s._glow.GradientStops) { var at = (Color)g.GetAnimationBaseValue(GradientStop.ColorProperty); g.BeginAnimation(GradientStop.ColorProperty, null); g.Color = s.GlowColor(heat, Fade[s._glow.GradientStops.IndexOf(g)]); }
                s.SetHidden(hidden); s.Big = big; s.Content = null;
                all.Children.Add(new Border { Background = new SolidColorBrush(c), Height = 48, Padding = new Thickness(10, 4, 10, 4), Child = s._box });
            }
        System.Windows.Documents.TextElement.SetFontFamily(all, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        all.Measure(new System.Windows.Size(400, 9999)); all.Arrange(new Rect(all.DesiredSize)); all.UpdateLayout();
        var pic = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(all.ActualWidth * 2), (int)(all.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32); pic.Render(all);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pic)); using (var f = System.IO.File.Create(file)) enc.Save(f);
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            if (FindWindowEx(IntPtr.Zero, IntPtr.Zero, cls, null) is var h && h != IntPtr.Zero && GetWindowRect(h, out var r)) { var clock = System.Diagnostics.Stopwatch.StartNew(); log.Add($"{cls} {r.L},{r.T}: brightness {Behind((r.L + r.R) / 2 + 600, r.B - 3, 400):0.00} in {clock.ElapsedMilliseconds} ms"); }
        System.IO.File.WriteAllLines(file + ".txt", log);
    }

    /// All columns are equally wide and centered, so the spacing is even whatever the numbers are.
    void Add(string id)
    {
        var n = new Num(12, Ink) { TextAlignment = TextAlignment.Center };
        var t = new TextBlock { FontSize = 9.5, Foreground = Ink, Opacity = 0.65, TextAlignment = TextAlignment.Center };
        _items[id] = (new StackPanel { Background = Clear, Width = Pitch, Children = { n, t } }, n, t); Fit(id, _items[id].box, t);
    }

    /// Shows the chosen numbers in the chosen order.
    public void Arrange(Layout l)
    {
        _row.Children.Clear(); _added = StripText.Added(l);
        bool more = false; foreach (var id in _added.Keys) if (!_items.ContainsKey(id)) { Add(id); more = true; }
        if (more) Recolor();
        foreach (var (id, name) in StripText.Order(l, _added)) { var (box, _, label) = _items[id]; label.Text = name; _row.Children.Add(box); }
        Dress();
        if (IsVisible) { UpdateLayout(); Place(); }
    }

    /// 1, or more for bigger numbers.
    public double Big { set { _big = value; _thick = 0; if (IsVisible) { Place(); } else Shape(false, 48); } }
    double _big = 1, _thick; bool _tall;
    double _glowHigh = 32;

    /// Side by side on a taskbar at the top or bottom, below each other on one at the side. thick is how much room the taskbar has across.
    void Shape(bool tall, double thick)
    {
        if (tall == _tall && Math.Abs(thick - _thick) < 0.5) return;
        bool turned = tall != _tall; _tall = tall; _thick = thick;
        double big = Math.Min(_big, tall ? thick / 38 : Math.Max(0.75, thick / 31)); _box.LayoutTransform = Math.Abs(big - 1) < 0.01 ? Transform.Identity : new ScaleTransform(big, big);
        _glowHigh = tall ? 32 : Math.Min(32, thick / big - 2); if (!tall) _oval.Height = _glowHigh; // never taller than the taskbar, or the numbers get cut
        if (tall) { SizeToContent = SizeToContent.Height; Width = thick; } else { SizeToContent = SizeToContent.Width; Height = Math.Min(40, thick); }
        if (turned)
        {
            if (tall) Height = double.NaN; else Width = double.NaN;
            _all.Orientation = _row.Orientation = tall ? Orientation.Vertical : Orientation.Horizontal; _box.Padding = tall ? new Thickness(0, 7, 0, 0) : new Thickness(7, 0, 0, 0);
            _row.HorizontalAlignment = _dot.HorizontalAlignment = _more.HorizontalAlignment = tall ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;
            _dot.Margin = tall ? new Thickness(0, 0, 0, 5) : new Thickness(0, 0, 4, 0); _more.Margin = tall ? new Thickness(0, 0, 0, 2) : new Thickness(3, 0, 1, 0);
            _toggle.Width = tall ? double.NaN : 20; _toggle.Height = tall ? 20 : double.NaN; _toggle.Margin = tall ? new Thickness(6, 2, 6, 2) : new Thickness(-2, 6, 2, 6);
            _oval.Height = tall ? double.NaN : _glowHigh; _oval.Width = tall ? 32 : double.NaN; _oval.VerticalAlignment = tall ? VerticalAlignment.Stretch : VerticalAlignment.Center; _oval.HorizontalAlignment = tall ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Stretch;
            foreach (var (id, item) in _items) Fit(id, item.box, item.label);
            Dress();
            Glow(); Arrow(); Label();
        }
        UpdateLayout();
    }

    /// Below each other, every number gets some air under it, and long names of the user's own are cut off at the taskbar's edge.
    void Fit(string id, StackPanel box, TextBlock label)
    {
        box.Margin = new Thickness(0, 0, 0, _tall ? 5 : 0); label.MaxWidth = _tall ? 40 : double.PositiveInfinity; label.TextTrimming = _tall ? TextTrimming.CharacterEllipsis : TextTrimming.None;
    }
    void Glow() => _oval.Margin = _tall ? new Thickness(0, _stats.ActualHeight * 0.12, 0, _stats.ActualHeight * 0.12) : new Thickness(_stats.ActualWidth * 0.12, 0, _stats.ActualWidth * 0.12, 0);
    void Arrow()
    {
        (_mark.Width, _mark.Height) = _tall ? (9, 5) : (5, 9);
        _mark.Data = Geometry.Parse(_tall ? _hidden ? "M 0,5 L 4.5,0 L 9,5" : "M 0,0 L 4.5,5 L 9,0" : _hidden ? "M 5,0 L 0,4.5 L 5,9" : "M 0,0 L 5,4.5 L 0,9");
    }

    readonly TextBlock _more = new() { FontSize = 9.5, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 1, 0), Visibility = Visibility.Collapsed };
    HashSet<string> _tucked = new(); bool _bare; /* not even room for the "+6" */ bool _pingOn = true; int _noFps = 99;
    /// Has nothing to say right now.
    bool Idle(string id) => StripText.Idle(id, _pingOn, _noFps);
    void ShowBox(string id) => _items[id].box.Visibility = _tucked.Contains(id) || Idle(id) ? Visibility.Collapsed : Visibility.Visible;
    /// By the clock, the strip grows toward the app buttons. When it would cover them, the least important numbers step aside.
    void FitIn(double lo, double right, double k)
    {
        var shown = _row.Children.Cast<StackPanel>().Where(b => !Idle(_items.First(i => i.Value.box == b).Key)).Select(b => (_items.First(i => i.Value.box == b).Key, W: _tall ? Math.Max(30, b.DesiredSize.Height) : Math.Max(b.MinWidth, double.IsNaN(b.Width) ? b.DesiredSize.Width : b.Width))).ToList();
        double big = _box.LayoutTransform.Value.M11 * k, rest = _box.Padding.Left + _box.Padding.Top + 13 + 24; HashSet<string> now = new(); bool bare = false;
        if (Strips.Taken(Bar) is { } taken)
        {
            double room = (Logic.Room(lo, right, taken) - 6 * k) / big - rest, all = shown.Sum(s => s.W); if (_tucked.Count > 0) room -= 6; // so one that just fits doesn't come and go
            if (room < all * 3) Strips.Tight[Bar] = true; else Strips.Tight.TryRemove(Bar, out _);
            now = Logic.Tuck(shown, room, 18); bare = now.Count > 0 && now.Count == shown.Count && room < 18;
        }
        if (now.SetEquals(_tucked) && bare == _bare) return;
        _tucked = now; _bare = bare; foreach (var id in _items.Keys) ShowBox(id); Dress();
        _more.Visibility = now.Count > 0 && !bare ? Visibility.Visible : Visibility.Collapsed; _more.Text = "+" + now.Count;
        _more.ToolTip = now.Count == 0 ? null : "No room on the taskbar for: " + string.Join(", ", shown.Where(s => now.Contains(s.Key)).Select(s => _added.TryGetValue(s.Key, out var own) ? own : Layout.StripItems.First(i => i.id == s.Key).name)) + ".\nThey are still in the panel.";
        UpdateLayout();
    }

    const string Broken = "CLICK TO RESTART HWINFO64", ShortBroken = "CLICK TO RESTART"; // the short one fits a taskbar at the side
    bool _fixing; public bool Fixing { set { _fixing = value; if (_gone > 0) Label(); } }
    bool _switching; public bool Switching { set { _switching = value; Label(); } }
    object? _cpuTip; // what hovering says while all is well
    /// Whether restarting HWiNFO64 would help: only when the last CPU temperature was its own, and when it wasn't removed. Another answer only in tests.
    internal static Func<bool> HwinfoHere = () => Hwinfo.Running || Hwinfo.Find() != null; bool _restarts, _ownHeat;
    bool _hadHeat; int _gone; // seconds without HWiNFO64 after it had worked
    /// Dashes alone don't say what to do, so the label under the CPU does. After a few seconds, so a short gap doesn't flash it, and only if the numbers were there before.
    void Hint(Sample s)
    {
        _hadHeat |= s.HwinfoOk && s.CpuTemp != null; _gone = s.HwinfoOk ? 0 : _gone + 1; if (s.HwinfoOk && s.CpuTemp != null) _ownHeat = s.OwnHeat; if (_gone % 10 == 4) _restarts = !(_ownHeat && SensorSetup.Here) && HwinfoHere(); /* again now and then: either can be removed meanwhile */ Label();
    }

    void Label()
    {
        bool fix = _switching || _hadHeat && _gone >= 4 && _restarts;
        var (box, _, label) = _items["CPU"]; string word = !fix ? "CPU" : _switching ? _tall ? "WAIT…" : "SWITCHING…" : _fixing ? _tall ? "WAIT…" : "RESTARTING HWINFO64…" : _tall ? ShortBroken : Broken; if (label.Text == word) return;
        if (label.Text == "CPU") _cpuTip = box.ToolTip;
        box.ToolTip = !fix ? _cpuTip : _switching ? "Switching to DataHUD Lite. This takes a few seconds." : _fixing ? "HWiNFO64 is starting. This takes a few seconds." : "HWiNFO64 stopped. Click to start it again.\nWindows may ask for permission.\nRight-click for Settings.";
        label.Text = word; label.TextWrapping = _tall && fix ? TextWrapping.Wrap : TextWrapping.NoWrap; if (_tall && fix) label.MaxWidth = 46; else Fit("CPU", box, label); Dress();
    }

    bool _colors = true;
    Level _level = Level.Good;
    double _heat, _target, _shown = -1;

    /// Off keeps the dot and the glow white whatever happens.
    public bool Colors { set { _colors = value; Paint(); } }

    long _warmAt = Environment.TickCount64;
    double _strength = 1;

    void Rest(bool warm)
    {
        if (warm) _warmAt = Environment.TickCount64;
        double to = Logic.Glow((Environment.TickCount64 - _warmAt) / 60000.0); if (to == _strength) return;
        _strength = to; _oval.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromSeconds(to < 1 ? 4 : 0.5)));
    }

    void Paint()
    {
        _dot.Fill = !_colors ? Ink : (Light ? Theme.OnLight : Theme.OnDark)[_level]; _dot.Level = _level; ShowDot();
        // Follows the heat a little at a time, so the color drifts instead of jumping.
        _heat = _colors ? _heat + (_target - _heat) * 0.2 : 0;
        if (Math.Abs(_heat - _shown) < 0.03 && _shown >= 0) return;
        bool first = _glow.GradientStops.Count == 0; _shown = _heat;
        for (int k = 0; k < Fade.Length; k++)
        {
            var c = GlowColor(_heat, Fade[k]);
            if (first) _glow.GradientStops.Add(new GradientStop(c, k / (Fade.Length - 1.0)));
            else if (_oval.Visibility == Visibility.Visible) { var a = new System.Windows.Media.Animation.ColorAnimation(c, TimeSpan.FromSeconds(1.2)); System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(a, 15); _glow.GradientStops[k].BeginAnimation(GradientStop.ColorProperty, a); }
            else { _glow.GradientStops[k].BeginAnimation(GradientStop.ColorProperty, null); _glow.GradientStops[k].Color = c; } // nobody sees it behind the numbers, and an animation would redraw the strip 60 times a second
        }
    }

    /// One soft glow stands in for the hidden numbers: brightest in the middle, gone at the edges.
    static readonly double[] Fade = { 1, 0.9, 0.66, 0.37, 0.13, 0 };
    readonly RadialGradientBrush _glow = new();

    /// Other warning colors were chosen.
    public void TakeColors() { _shown = -1; Paint(); }

    /// White when cool, then the colors of warm, hot and too hot as the heat goes from 1 to 3.
    Color GlowColor(double heat, double fade)
    {
        var ink = InkColor;
        var steps = Light ? new[] { Color.FromArgb(44, ink.R, ink.G, ink.B), Color.FromArgb(120, 214, 150, 0), Color.FromArgb(120, 226, 98, 0), Color.FromArgb(120, 214, 40, 40) } : new[] { Color.FromArgb(50, ink.R, ink.G, ink.B), Color.FromArgb(56, 255, 214, 90), Color.FromArgb(64, 255, 150, 70), Color.FromArgb(74, 255, 84, 84) };
        if (!WarnColors.Standard) for (int k = 1; k < 4; k++) { var c = (Light ? Theme.OnLight : Theme.OnDark)[Level.Info + k].Color; steps[k] = Color.FromArgb((byte)(Light ? 120 : 74), c.R, c.G, c.B); }
        int i = Math.Clamp((int)heat, 0, 2); double f = Math.Clamp(heat - i, 0, 1); var (a, b) = (steps[i], steps[i + 1]);
        byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * f);
        return Color.FromArgb((byte)(Mix(a.A, b.A) * fade), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
    }

    public void SetHidden(bool on)
    {
        _hidden = on;
        Arrow(); Mark();
        ToggleTip();
        Veil(); if (_dark) { Plate(!Place_.OnBar || _over || Darker); Recolor(); }
    }

    /// Quiet until the mouse is on the strip.
    void Mark() => _mark.Opacity = _toggle.IsMouseOver ? 1 : IsMouseOver ? 0.8 : 0.5;

    void ShowDot() => _dot.Opacity = _hidden && !_stats.IsMouseOver && !(_colors && WarnColors.KeepSign(_level)) ? 0 : 1;

    void Veil()
    {
        bool hide = _hidden && !_stats.IsMouseOver;
        _row.Opacity = hide ? 0 : 1; ShowDot(); _more.Opacity = hide ? 0 : 0.65;
        _oval.Visibility = hide ? Visibility.Visible : Visibility.Hidden;
    }

    /// How far along the strip the mouse is, and where a part of it starts and ends.
    double At(IntPtr l) => (short)(_tall ? l.ToInt64() >> 16 & 0xFFFF : l.ToInt64() & 0xFFFF) / VisualTreeHelper.GetDpi(this).DpiScaleX;
    (double From, double To) Span(FrameworkElement e)
    {
        var a = e.TranslatePoint(new System.Windows.Point(0, 0), this); var b = e.TranslatePoint(new System.Windows.Point(e.ActualWidth, e.ActualHeight), this); return _tall ? (a.Y, b.Y) : (a.X, b.X);
    }
    bool OnToggle(IntPtr l) => At(l) >= Span(_toggle).From;
    /// The number that was clicked last, by its id. Null between two of them.
    public string? Pressed { get; private set; }
    string? NumberAt(IntPtr l) { double x = At(l); foreach (var (id, it) in _items) if (it.box.IsVisible && Span(it.box) is var (from, to) && x >= from && x < to) return id; return null; }

    bool OnFix(IntPtr l)
    {
        var (box, _, label) = _items["CPU"]; if (label.Text is not (Broken or ShortBroken) || !box.IsVisible) return false;
        var (from, to) = Span(box); return At(l) is var x && x >= from && x < to;
    }

    public void Update(Sample s, Verdict v, IReadOnlyList<Raw> raw)
    {
        _level = v.Level; _target = v.Heat; Paint(); Rest(v.Heat > 0);
        foreach (var (id, says) in Logic.StripTips(s)) if (_items.TryGetValue(id, out var it) && (id != "CPU" || it.label.Text == "CPU") && Told(says) is var told && !Equals(it.box.ToolTip, told)) it.box.ToolTip = told; // not while the CPU's place asks to restart HWiNFO64
        Hint(s); foreach (var (id, (text, unit)) in StripText.Values(s, raw, _added.Keys)) if (id != "PING") _items[id].value.Set(text, unit);
        var (_, whose) = Logic.StripFps(s); whose = Told(whose + Device.Refresh()); foreach (var id in new[] { "FPS", "LOW" }) if (!Equals(_items[id].box.ToolTip, whose)) _items[id].box.ToolTip = whose; var (ping, word, tip, bad) = Logic.StripPing(s); tip = Told(tip); _items["PING"].value.Set(ping, "", bad && _colors && !Faint ? (Light ? Theme.OnLight : Theme.OnDark)[ping == Logic.Offline ? Level.Hot : Level.Warn] : null); _items["PING"].label.Text = word; if (!Equals(_items["PING"].box.ToolTip, tip)) _items["PING"].box.ToolTip = tip; foreach (var (box, _, _) in _items.Values) if (!_sample) box.ToolTip ??= Told(""); // the rest, such as readings people added, have nothing else to say
        _pingOn = s.PingOn; ShowBox("PING"); _noFps = Logic.ShowsFps(s.Fps, s.InGame, s.Drawing) ? 0 : _noFps + 1; ShowBox("FPS"); ShowBox("LOW"); Dress(); // a loading screen of a few seconds changes nothing
    }

    public void Place()
    {
        if (_moving) { if (Logic.DragOver(Environment.TickCount64 - _dragged, Held)) LetGo(); return; }
        if (_aside) return;
        var cover = IntPtr.Zero; bool behind = false; _shift = default;
        if (!GetWindowRect(Bar, out var b)) { if (IsVisible) Hide(); return; }
        bool away = Logic.Tucked(System.Drawing.Rectangle.FromLTRB(b.L, b.T, b.R, b.B), Strips.ScreenOf(Bar).Bounds); if (away) _tuckedAt = Environment.TickCount64;
        else if (Environment.TickCount64 - _tuckedAt > 1000 && (b.L, b.T, b.R, b.B) is var lies && lies != _barAt) { bool first = _barAt == default; _barAt = lies; if (!first) Strips.Changed(Bar); }
        if (Wanted && !_sample) cover = Cover(b, out behind); Over(_sample || cover != IntPtr.Zero || behind); var spot = Place_; bool lifted = Wanted && !_sample && cover == IntPtr.Zero && spot.OnBar && !away && Strips.Lifted(Bar);
        if (!Wanted || away && spot.OnBar || cover != IntPtr.Zero && !Logic.StaysOver(OverGames, System.Windows.Forms.Screen.AllScreens.Length, OfGame(cover), _hidden)) { if (IsVisible) Hide(); return; }
        if (!IsVisible) Show();
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX; bool tall = spot.OnBar && IsTall(b); Shape(tall, spot.OnBar ? Thick(b, k) : 48); if (!spot.OnBar && _tucked.Count > 0) FitIn(0, 1e9, k); double w = ActualWidth * k, h = ActualHeight * k; Plate(!spot.OnBar || _over || lifted || Darker); // over a game they need a background of their own, and the game's colors are never looked at
        var (dx, dy) = Logic.Drift(Environment.TickCount64 / 60000); if (spot.OnBar && !tall && h > b.B - b.T - 6) dy = 0; // no room for it on a small taskbar
        if (spot.OnBar)
        {
            double size = tall ? h : w; var (lo, hi) = Along(b, k, size, Bar); if (spot.X == 1) { FitIn(lo, hi + size, k); hi += size - (tall ? ActualHeight : ActualWidth) * k; } else if (_tucked.Count > 0) FitIn(0, 1e9, k);
            double x = lo + spot.X * (hi - lo);
            if (spot.X == 0) x = Strips.Taken(Bar) is { } taken ? Logic.Gap(lo, hi + size, size, taken) ?? hi : lo; // next to what is already there
            x += x >= hi ? -dx : dx; var (px, py) = tall ? ((b.L + b.R - w) / 2.0, x) : (x, (b.T + b.B - h) / 2.0 + dy); if (lifted) { var s = Strips.ScreenOf(Bar).Bounds; (px, py) = Logic.OffBar((b.L, b.T, b.R, b.B), (s.Left, s.Top, s.Right, s.Bottom), px, py, w, h, 8 * k, Strips.OpenInFront()); } Move(px, py, k);
        }
        else
        {
            // Measured from what Windows really shows, and moved by the same amount both ways, so the space to every edge is equal.
            var real = Pixels; if (Math.Abs(real.Width - w) < 2 && Math.Abs(real.Height - h) < 2) (w, h) = (real.Width, real.Height); dx = dy = Math.Max(dx, dy); var a = Across(k, w, h, Bar); double px = Logic.Side(spot.X, a.L, a.R, 8 * k) + (spot.X >= 1 ? -dx : dx), py = Logic.Side(spot.Y, a.T, a.B, 8 * k) + (spot.Y >= 1 ? -dy : dy);
            if (behind && !away) { var s = Strips.ScreenOf(Bar).Bounds; var (cx, cy) = Logic.Clear((b.L, b.T, b.R, b.B), (s.Left, s.Top, s.Right, s.Bottom), px, py, w, h, 8 * k, Strips.OpenInFront()); _shift = (cx - px, cy - py); (px, py) = (cx, cy); }
            Move(px, py, k);
        }
        if (!_plate) Look(b);
        // A game that comes back, for example when Start closes, can change what lies on top for a moment. So for a few looks the numbers go on top whatever the list says.
        if (cover != _covered) { _covered = cover; _rise = cover == IntPtr.Zero ? 0 : 6; }
        if (_rise > 0) { _rise--; SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
        else for (var up = GetWindow(_hwnd, 3); up != IntPtr.Zero; up = GetWindow(up, 3)) // is the taskbar or the game above us?
            if (up == Bar || up == cover) { SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); break; }
    }

    IntPtr _covered; int _rise; bool _over; IntPtr _known; bool _knownGame;
    void Over(bool on) { if (on == _over) return; _over = on; ToggleTip(); Recolor(); }
    void ToggleTip() => _toggle.ToolTip = _hidden ? "Show Numbers" : _over ? "Hide Numbers\nThe same arrow on your taskbar brings them back." : "Hide Numbers";

    /// Whether this window belongs to a game, and not to a browser or video player that is full screen.
    bool OfGame(IntPtr h)
    {
        if (h == _known) return _knownGame;
        _known = h; GetWindowThreadProcessId(h, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); _knownGame = SessionLog.IsGame(p.ProcessName); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { _knownGame = false; }
        return _knownGame;
    }

    IntPtr _game; (double X, double Y) _shift; // the game under a taskbar that is up, and how far the numbers were moved to be clear of that taskbar
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    /// The same as Covered. behind: no game lies over the taskbar, but only because Start or another part of Windows has brought it up over one. The numbers then stay with their place over the game.
    /// Numbers that have no such place and are on the taskbar anyway need none of this.
    IntPtr Cover(RECT b, out bool behind)
    {
        var cover = Covered(b); var front = GetForegroundWindow(); GetWindowThreadProcessId(front, out uint pid); var c = new StringBuilder(64); if (front != IntPtr.Zero) GetClassName(front, c, 64);
        _game = Logic.Behind(_game, cover, pid == Environment.ProcessId || Logic.IsShell(c.ToString()), IsWindowVisible(_game) && Fills(_game, Strips.ScreenOf(Bar).Bounds));
        behind = cover == IntPtr.Zero && _game != IntPtr.Zero && (_gameSpot != null || !_spot.OnBar) && Logic.StaysOver(OverGames, System.Windows.Forms.Screen.AllScreens.Length, OfGame(_game), _hidden);
        return cover;
    }

    /// The full screen window on this taskbar's monitor: in front, or lying over the taskbar while another monitor is in use. Zero when there is none.
    IntPtr Covered(RECT b)
    {
        var s = Strips.ScreenOf(Bar).Bounds;
        var front = GetForegroundWindow(); if (Fills(front, s)) return front;
        var over = At((b.L + 4, (b.T + b.B) / 2), IsTall(b) ? ((b.L + b.R) / 2, b.B - 4) : (b.R - 4, (b.T + b.B) / 2), ((b.L + b.R) / 2, (b.T + b.B) / 2)); return Fills(over, s) ? over : IntPtr.Zero;
    }

    /// The window at the first of these points where nothing of DataHUD lies: the numbers can be right at the edge.
    static IntPtr At(params (int X, int Y)[] points)
    {
        foreach (var (x, y) in points) { var h = GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2); GetWindowThreadProcessId(h, out uint pid); if (pid != Environment.ProcessId) return h; }
        return IntPtr.Zero;
    }

    /// Is anything full screen on the primary monitor or any other?
    public static bool GameInFront() => GetForegroundWindow() is var f && System.Windows.Forms.Screen.AllScreens.Any(s => Fills(f, s.Bounds));

    /// A window that covers a whole monitor, also while another monitor is in use. Zero when there is none.
    public static IntPtr Filling()
    {
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
            if (At((s.Bounds.Left + s.Bounds.Width / 2, s.Bounds.Top + 4), (s.Bounds.Left + 4, s.Bounds.Top + s.Bounds.Height / 2), (s.Bounds.Right - 4, s.Bounds.Top + s.Bounds.Height / 2)) is var h && Fills(h, s.Bounds)) return h;
        return IntPtr.Zero;
    }

    static bool Fills(IntPtr f, System.Drawing.Rectangle s)
    {
        if (f == IntPtr.Zero || !GetWindowRect(f, out var r)) return false;
        var c = new StringBuilder(64); GetClassName(f, c, 64);
        if (c.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") return false;
        if (!(r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom)) return false;
        // With a taskbar that hides itself, every maximized window is as large as the monitor. One with a title bar is still no full-screen one.
        return !Logic.JustMaximized(IsZoomed(f), GetWindowLongPtr(f, -16));
    }

    struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint kind);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);
    struct RECT { public int L, T, R, B; }
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc f, uint pid, uint tid, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string? n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern long GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] static extern long SetWindowLongPtr(IntPtr h, int i, long v);
}
