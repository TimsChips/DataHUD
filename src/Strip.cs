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
public sealed class Strip : Window
{
    static readonly Brush Clear = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)); // invisible, but still clickable
    readonly Border _box;
    readonly Ellipse _dot = new() { Width = 7, Height = 7, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    const double Pitch = 32;
    readonly Dictionary<string, (StackPanel box, Num value, TextBlock label)> _items = new();
    Dictionary<string, string> _added = new(); // the user's own readings and their names
    bool _hidden;
    readonly Grid _stats = new() { Background = Clear };
    readonly Ellipse _oval = new() { Height = 32, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    // An arrow like the one Windows has by the clock: right to tuck the numbers away, left to bring them back.
    readonly Path _mark = new() { Width = 5, Height = 9, Stretch = Stretch.Fill, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _toggle = new() { Width = 20, Margin = new Thickness(2, 6, 2, 6), CornerRadius = new CornerRadius(4), Background = Clear };
    bool _light; // the taskbar is light, so the text has to be dark
    Color? _own; // the user's own text color
    DateTime _looked;
    IntPtr _hwnd;
    readonly WinEventProc _onForeground; // held so it is not garbage collected
    public bool Wanted = true; public bool? OverGames;
    public event Action? Clicked, RightClicked, ToggleClicked, FixClicked;

    public readonly IntPtr Bar;
    readonly bool _main;

    public Strip(IntPtr bar, bool main)
    {
        Bar = bar; _main = main;
        Title = main ? "DataHUD strip" : "DataHUD strip, other monitor"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false;
        SizeToContent = SizeToContent.Width; Height = 40; Left = -9999; Top = -9999;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        _light = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;
        foreach (var (id, _, _) in Layout.StripItems) Add(id);
        System.Windows.Documents.Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular);
        Content = _box = new Border { Background = Clear, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Padding = new Thickness(7, 0, 0, 0) };
        Arrange(new()); _toggle.Child = _mark;
        _oval.Fill = _glow; Recolor(); _stats.Children.Add(_oval); _stats.Children.Add(_row);
        _box.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, _stats, _more, _toggle } };
        SolidColorBrush Lit() => new(Light ? Color.FromArgb(28, 0, 0, 0) : Color.FromArgb(24, 255, 255, 255));
        MouseEnter += (_, _) => { if (!_plate) _box.Background = Lit(); Mark(); };
        MouseLeave += (_, _) => { if (!_plate) _box.Background = Clear; Mark(); };
        _stats.SizeChanged += (_, _) => _oval.Margin = new Thickness(_stats.ActualWidth * 0.12, 0, _stats.ActualWidth * 0.12, 0);
        _stats.MouseEnter += (_, _) => Veil(); _stats.MouseLeave += (_, _) => Veil(); // hovering the toggle does not reveal anything
        _toggle.MouseEnter += (_, _) => { _toggle.Background = Lit(); Mark(); }; _toggle.MouseLeave += (_, _) => { _toggle.Background = Clear; Mark(); };
        SetHidden(false);

        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(_hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            // Deferred, so the click has finished before a window or menu opens.
            if (msg == 0x201) { _grab = MouseAt(l); _from = Pixels; SetCapture(_hwnd); }
            else if (msg == 0x200 && _grab is { } g && ((long)w & 1) != 0) Drag(g, MouseAt(l));
            else if (msg == 0x215 || (msg == 0x202 && _moving)) LetGo();
            else if (msg == 0x202) { _grab = null; ReleaseCapture(); bool toggle = OnToggle(l), fix = !toggle && OnFix(l);
                Dispatcher.BeginInvoke(() => { if (fix) SetForegroundWindow(_hwnd); (toggle ? ToggleClicked : fix ? FixClicked : Clicked)?.Invoke(); }); } // in front, or Windows' question about permission would only blink on the taskbar
            else if (msg == 0x205) Dispatcher.BeginInvoke(() => { SetForegroundWindow(_hwnd); RightClicked?.Invoke(); });
            return IntPtr.Zero;
        });
        // Never take focus and stay out of Alt+Tab.
        SetWindowLongPtr(_hwnd, -20, GetWindowLongPtr(_hwnd, -20) | 0x08000000 | 0x80);
        _onForeground = (_, _, _, _, _, _, _) => Place();
        var hook = SetWinEventHook(3, 3, IntPtr.Zero, _onForeground, 0, 0, 0); // the taskbar rises above us when clicked
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Normal, (_, _) => Place(), Dispatcher); timer.Start();
        Microsoft.Win32.UserPreferenceChangedEventHandler theme = (_, _) => _looked = DateTime.Now.AddSeconds(-18); // look again once the taskbar has changed
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += theme;
        Closed += (_, _) => { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= theme; timer.Stop(); UnhookWinEvent(hook); };
    }

    // ---- moving it ----

    public event Action<Spot>? Moved;
    Spot _spot = Spot.Clock;
    public Spot Spot { get => _spot; set { _spot = value; if (IsVisible) Place(); } }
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

    /// The stretch of taskbar the strip can sit on, for its left edge.
    (double From, double To) Along(RECT b, double k, double w, IntPtr bar)
    {
        bool main = bar == Bar ? _main : Strips.IsMain(bar);
        double right = main && GetWindowRect(FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null), out var t) && t.L > b.L ? t.L
            : !main && Strips.Edge(bar) is { } e && e > (b.L + b.R) / 2 && e <= b.R ? e
            : b.R - (int)((main ? 230 : 110) * k);
        right = Logic.End(right, Strips.Taken(bar) ?? new(), Strips.Weather(bar));
        return (b.L + 8 * k, right - 6 * k - w);
    }

    /// The part of the screen it can sit on, for its top left corner.
    (double L, double T, double R, double B) Across(double k, double w, double h, IntPtr bar)
    {
        var a = System.Windows.Forms.Screen.FromHandle(bar).WorkingArea; return (a.Left + 8 * k, a.Top + 8 * k, a.Right - 8 * k - w, a.Bottom - 8 * k - h);
    }

    void Drag(POINT from, POINT to)
    {
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX; int dx = to.X - from.X, dy = to.Y - from.Y;
        if (!_moving && Math.Max(Math.Abs(dx), Math.Abs(dy)) < 8 * k) return; // still a click
        if (Strips.BarAt(to.X, to.Y) is var there && there != IntPtr.Zero && there != _onto) { _onto = there; Onto?.Invoke(there); }
        if (_onto == IntPtr.Zero) _onto = Bar;
        if (!GetWindowRect(_onto, out var b)) return;
        _moving = true; _dragged = Environment.TickCount64; Cursor = System.Windows.Input.Cursors.SizeAll; var now = Pixels; // another monitor can have another scale, which makes it bigger or smaller on the way
        double w = now.Width, h = now.Height, x = to.X - (from.X - _from.X) * w / Math.Max(1, _from.Width), y = to.Y - (from.Y - _from.Y) * h / Math.Max(1, _from.Height);
        if (to.Y >= b.T && to.Y <= b.B)
        {
            var (lo, hi) = Along(b, k, w, _onto); x = Math.Max(lo, Math.Min(hi, x)); Plate(false);
            _spot = new(true, Logic.Share(x, lo, hi, 20 * k, false), 0); Move(x, (b.T + b.B - h) / 2.0, k);
        }
        else
        {
            var a = Across(k, w, h, _onto); x = Math.Max(a.L, Math.Min(a.R, x)); y = Math.Max(a.T, Math.Min(a.B, y)); Plate(true);
            _spot = new(false, Logic.Share(x, a.L, a.R, 20 * k, true), Logic.Share(y, a.T, a.B, 20 * k, false)); Move(x, y, k);
        }
    }

    void LetGo()
    {
        bool moved = _moving; var to = _onto; _moving = false; _grab = null; _onto = IntPtr.Zero; ReleaseCapture(); if (!moved) return;
        Cursor = null; var at = _spot; if (to != IntPtr.Zero && to != Bar) Hide(); else { to = Bar; Place(); }
        Dispatcher.BeginInvoke(() => { if (to != Bar) Crossed?.Invoke(to, at); else Moved?.Invoke(at); Onto?.Invoke(IntPtr.Zero); });
    }

    void Move(double x, double y, double k)
    {
        if (Math.Abs(x / k - Left) > 0.5) Left = x / k;
        if (Math.Abs(y / k - Top) > 0.5) Top = y / k;
    }

    /// Away from the taskbar the numbers get a background of their own, so they can be read over anything.
    void Plate(bool on)
    {
        if (on == _plate) return;
        _plate = on; Recolor();
    }

    /// Whether what is under the numbers is light.
    bool Light => _plate ? _own is { } c && (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 < 0.4 : _light;

    Color InkColor => _own ?? (Light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : System.Windows.Media.Colors.White);
    Brush Ink => new SolidColorBrush(InkColor);

    /// "" follows the taskbar.
    public string TextColor { set { _own = value == "" ? null : (Color)System.Windows.Media.ColorConverter.ConvertFromString(value); Recolor(); } }

    void Recolor()
    {
        var c = InkColor; var ink = Ink; var quiet = new SolidColorBrush(Color.FromArgb(200, c.R, c.G, c.B));
        foreach (var (_, value, label) in _items.Values) { value.Paint(ink, quiet); label.Foreground = ink; label.Opacity = Light ? 0.8 : 0.65; }
        _box.Background = !_plate ? Clear : new SolidColorBrush(Light ? Color.FromArgb(246, 246, 247, 249) : Color.FromArgb(242, 24, 26, 30));
        _box.BorderBrush = new SolidColorBrush(!_plate ? System.Windows.Media.Colors.Transparent : Light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255));
        _mark.Stroke = ink; _more.Foreground = ink; _shown = -1; Paint();
    }

    /// Looks at the taskbar's real color, which also covers accent colors and see-through taskbars.
    void Look(RECT b)
    {
        if (DateTime.Now - _looked < TimeSpan.FromSeconds(20)) return;
        _looked = DateTime.Now; double k = VisualTreeHelper.GetDpi(this).DpiScaleX; int x = (int)(Left * k), w = (int)(ActualWidth * k);
        if (Behind(x, b.B - 3, w) is not { } l) return;
        bool light = _light ? l > 0.42 : l > 0.50; // a gap between the two, so it does not flip back and forth
        if (light != _light) { _light = light; Recolor(); }
    }

    /// Brightness from 0 to 1 of a one pixel line of the screen, just under the strip.
    static double? Behind(int x, int y, int w)
    {
        if (w < 8) return null;
        try
        {
            using var bmp = new System.Drawing.Bitmap(w, 1); using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
            return Enumerable.Range(0, 16).Select(i => bmp.GetPixel(i * (w - 1) / 15, 0)).Select(c => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255).Order().ElementAt(8);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ExternalException or ArgumentException) { return null; } // the screen is locked or changing
    }

    /// Developer check: the strip on taskbars of several colors, and the brightness read from the real ones.
    public static void Samples(string file, double big = 1)
    {
        var bars = new[] { "#1C1C1C", "#EEEEEE", "#0067C0", "#8E1B2B", "#F2C94C", "#7A9E7E", "#FFFFFF" }; var all = new StackPanel(); var log = new List<string>();
        foreach (var hex in bars)
            foreach (var (level, heat, hidden, own) in new[] { (Level.Good, 0.0, false, ""), (Level.Hot, 3.0, false, ""), (Level.Warn, 1.0, true, ""), (Level.Good, 0.0, false, "#FF8AD8") })
            {
                if (own != "" && hex != "#1C1C1C") continue;
                var c = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex); var s = new Strip(IntPtr.Zero, false) { Wanted = false };
                s._light = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 > 0.50; s.TextColor = own;
                s.Update(new Sample { CpuTemp = level == Level.Hot ? 95 : 62, CpuLoad = 41, GpuTemp = 55, GpuLoad = 87, Fps = 144, RamUsed = 23, RamTotal = 32, Ping = 7, GamePing = level == Level.Hot ? null : 38, Server = "game.example.com", ServerOf = "Sample Game", Played = true, PingOn = true, HwinfoOk = true, GameHealth = bars.ToList().IndexOf(hex) % 2 == 1 ? new("Drops", 3, 0, 30, 38) : bars.ToList().IndexOf(hex) == 2 ? new("Spikes", 0, 4, 30, 38) : null, NetHealth = bars.ToList().IndexOf(hex) == 1 ? new("Spikes", 0, 4, 30, 7) : bars.ToList().IndexOf(hex) == 2 ? new("Down", 3, 0, 30, 7) : null }, new Verdict(level, "", "") { Heat = heat }, new List<Raw>());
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
        // The user's own names can be a little wider than a column.
        bool own = id[0] == '+'; t.Margin = new Thickness(own ? 3 : 0, 0, own ? 3 : 0, 0);
        _items[id] = (new StackPanel { Background = Clear, Width = own ? double.NaN : Pitch, MinWidth = Pitch, Children = { n, t } }, n, t);
    }

    /// Shows the chosen numbers in the chosen order.
    public void Arrange(Layout l)
    {
        _row.Children.Clear(); string? before = null;
        _added = l.StripAdded.ToDictionary(a => a.Id, a => a.Name == "" ? Layout.ShortName(a.Id.Split('|', 3)[1]) : a.Name);
        bool more = false; foreach (var id in _added.Keys) if (!_items.ContainsKey(id)) { Add(id); more = true; }
        if (more) Recolor();
        foreach (var id in l.Sort("Strip", l.StripIds()).Where(id => l.IsOn("Strip/" + id)))
        {
            var (box, _, label) = _items[id];
            label.Text = _added.TryGetValue(id, out var name) ? name : Layout.StripLabel(id, before); before = id; _row.Children.Add(box);
        }
        if (IsVisible) { UpdateLayout(); Place(); }
    }

    /// 1, or more for bigger numbers.
    public double Big { set { _box.LayoutTransform = value == 1 ? Transform.Identity : new ScaleTransform(value, value); if (IsVisible) { UpdateLayout(); Place(); } } }

    readonly TextBlock _more = new() { FontSize = 9.5, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 1, 0), Visibility = Visibility.Collapsed };
    HashSet<string> _tucked = new(); bool _pingOn = true, _fpsAlways; int _noFps = 99;
    public bool FpsAlways { set { _fpsAlways = value; ShowBox("FPS"); ShowBox("LOW"); } }
    /// Has nothing to say right now.
    bool Idle(string id) => id == "PING" && !_pingOn || id is "FPS" or "LOW" && !_fpsAlways && _noFps >= 10;
    void ShowBox(string id) => _items[id].box.Visibility = _tucked.Contains(id) || Idle(id) ? Visibility.Collapsed : Visibility.Visible;
    /// By the clock, the strip grows toward the app buttons. When it would cover them, the least important numbers step aside.
    void FitIn(double lo, double right, double k)
    {
        var shown = _row.Children.Cast<StackPanel>().Where(b => !Idle(_items.First(i => i.Value.box == b).Key)).Select(b => (_items.First(i => i.Value.box == b).Key, W: Math.Max(b.MinWidth, double.IsNaN(b.Width) ? b.DesiredSize.Width : b.Width))).ToList();
        double big = _box.LayoutTransform.Value.M11 * k, rest = _box.Padding.Left + 13 + 24; HashSet<string> now = new();
        if (Strips.Taken(Bar) is { } taken)
        {
            double room = (Logic.Room(lo, right, taken) - 6 * k) / big - rest, all = shown.Sum(s => s.W); if (_tucked.Count > 0) room -= 6; // so one that just fits doesn't come and go
            if (room < all * 3) Strips.Tight[Bar] = true; else Strips.Tight.TryRemove(Bar, out _);
            now = Logic.Tuck(shown, room, 18);
        }
        if (now.SetEquals(_tucked)) return;
        _tucked = now; foreach (var id in _items.Keys) ShowBox(id);
        _more.Visibility = now.Count > 0 ? Visibility.Visible : Visibility.Collapsed; _more.Text = "+" + now.Count;
        _more.ToolTip = now.Count == 0 ? null : "Your taskbar is full, so these stepped aside: " + string.Join(", ", shown.Where(s => now.Contains(s.Key)).Select(s => _added.TryGetValue(s.Key, out var own) ? own : Layout.StripItems.First(i => i.id == s.Key).name)) + ".\nThey are in the panel, and come back when there is room.";
        UpdateLayout();
    }

    const string Broken = "CLICK TO RESTART HWINFO64";
    bool _fixing; public bool Fixing { set { _fixing = value; if (_gone > 0) Label(); } }
    object? _cpuTip; // what hovering says while all is well
    bool _hadHeat; int _gone; // seconds without HWiNFO64 after it had worked
    /// Dashes alone don't say what to do, so the label under the CPU does. After a few seconds, so a short gap doesn't flash it, and only if the numbers were there before.
    void Hint(Sample s)
    {
        _hadHeat |= s.HwinfoOk && s.CpuTemp != null; _gone = s.HwinfoOk ? 0 : _gone + 1; Label();
    }

    void Label()
    {
        bool fix = _hadHeat && _gone >= 4;
        var (box, _, label) = _items["CPU"]; string word = !fix ? "CPU" : _fixing ? "RESTARTING HWINFO64…" : Broken; if (label.Text == word) return;
        if (label.Text == "CPU") _cpuTip = box.ToolTip;
        box.ToolTip = !fix ? _cpuTip : _fixing ? "HWiNFO64 is starting. The numbers return in a few seconds." : "HWiNFO64 stopped giving readings. Click to start it again, minimized. Windows may ask for permission.";
        label.Text = word; box.Width = fix ? 142 : Pitch;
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
        _dot.Fill = !_colors ? Ink : (Light ? Theme.OnLight : Theme.OnDark)[_level];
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

    /// White when cool, then yellow, orange and red as the heat goes from 1 to 3.
    Color GlowColor(double heat, double fade)
    {
        var ink = InkColor;
        var steps = Light ? new[] { Color.FromArgb(44, ink.R, ink.G, ink.B), Color.FromArgb(120, 214, 150, 0), Color.FromArgb(120, 226, 98, 0), Color.FromArgb(120, 214, 40, 40) } : new[] { Color.FromArgb(50, ink.R, ink.G, ink.B), Color.FromArgb(56, 255, 214, 90), Color.FromArgb(64, 255, 150, 70), Color.FromArgb(74, 255, 84, 84) };
        int i = Math.Clamp((int)heat, 0, 2); double f = Math.Clamp(heat - i, 0, 1); var (a, b) = (steps[i], steps[i + 1]);
        byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * f);
        return Color.FromArgb((byte)(Mix(a.A, b.A) * fade), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
    }

    public void SetHidden(bool on)
    {
        _hidden = on;
        _mark.Data = Geometry.Parse(on ? "M 5,0 L 0,4.5 L 5,9" : "M 0,0 L 5,4.5 L 0,9"); Mark();
        ToggleTip();
        Veil();
    }

    /// Quiet until the mouse is on the strip.
    void Mark() => _mark.Opacity = _toggle.IsMouseOver ? 1 : IsMouseOver ? 0.8 : 0.5;

    void Veil()
    {
        bool hide = _hidden && !_stats.IsMouseOver;
        _row.Opacity = _dot.Opacity = hide ? 0 : 1; _more.Opacity = hide ? 0 : 0.65;
        _oval.Visibility = hide ? Visibility.Visible : Visibility.Hidden;
    }

    bool OnToggle(IntPtr lParam)
    {
        double x = (short)(lParam.ToInt64() & 0xFFFF) / VisualTreeHelper.GetDpi(this).DpiScaleX;
        return x >= _toggle.TranslatePoint(new System.Windows.Point(0, 0), this).X - 2;
    }

    bool OnFix(IntPtr lParam)
    {
        var (box, _, label) = _items["CPU"]; if (label.Text != Broken || !box.IsVisible) return false;
        double x = (short)(lParam.ToInt64() & 0xFFFF) / VisualTreeHelper.GetDpi(this).DpiScaleX, from = box.TranslatePoint(new System.Windows.Point(0, 0), this).X;
        return x >= from && x < box.TranslatePoint(new System.Windows.Point(box.ActualWidth, 0), this).X;
    }

    public void Update(Sample s, Verdict v, IReadOnlyList<Raw> raw)
    {
        static void P(Num n, double? x, string unit) { var (t, u) = x is { } y ? Degrees.Write(y, "0", unit) : ("–", ""); n.Set(t, u); }
        _level = v.Level; _target = v.Heat; Paint(); Rest(v.Heat > 0);
        void Q(string id, double? x, string unit) => P(_items[id].value, x, unit);
        Hint(s); Q("CPU", s.CpuTemp, "°"); Q("CPU %", s.CpuLoad, "%"); Q("GPU", s.GpuTemp, "°"); Q("GPU %", s.GpuLoad, "%");
        Q("FPS", s.Fps, ""); Q("RAM", s.RamUsed / s.RamTotal * 100, "%"); var (ping, word, tip, bad) = Logic.StripPing(s); _items["PING"].value.Set(ping, "", bad && _colors ? (Light ? Theme.OnLight : Theme.OnDark)[Level.Warn] : null); if (_items["PING"].label.Text != word) { _items["PING"].label.Text = word; _items["PING"].box.Width = word.Length > 9 ? 68 : word.Length > 6 ? 56 : Pitch; } if (!Equals(_items["PING"].box.ToolTip, tip)) _items["PING"].box.ToolTip = tip;
        Q("LOW", s.FpsLow, ""); Q("VRAM", s.VramUsed / s.VramTotal * 100, "%"); Q("DRIVE", s.Drives.Count > 0 ? s.Drives.Values.Max() : null, "°"); Q("DOWN", s.NetDown, "");
        if (_added.Count > 0)
        {
            var now = new Dictionary<string, Raw>();
            foreach (var r in raw) now.TryAdd(AllData.IdOf(r), r);
            foreach (var id in _added.Keys)
            {
                var (n, u) = now.TryGetValue(id, out var r) ? Layout.Tiny(r.Now, r.Unit, r.Label) : ("–", "");
                _items[id].value.Set(n, u);
            }
        }
        _pingOn = s.PingOn; ShowBox("PING"); _noFps = Logic.ShowsFps(s.Fps, s.InGame) ? 0 : _noFps + 1; ShowBox("FPS"); ShowBox("LOW"); // a loading screen of a few seconds changes nothing
    }

    public void Place()
    {
        if (_moving) { if (Logic.DragOver(Environment.TickCount64 - _dragged, Held)) LetGo(); return; }
        if (_aside) return;
        var cover = IntPtr.Zero;
        if (!Wanted || !GetWindowRect(Bar, out var b) || ((cover = Covered(b)) != IntPtr.Zero && !Logic.StaysOver(OverGames, System.Windows.Forms.Screen.AllScreens.Length, OfGame(cover), _hidden))) { if (IsVisible) Hide(); return; }
        if (!IsVisible) Show();
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX, w = ActualWidth * k, h = ActualHeight * k; Over(cover != IntPtr.Zero); Plate(!_spot.OnBar || _over); // over a game they need a background of their own, and the game's colors are never looked at
        var (dx, dy) = Logic.Drift(Environment.TickCount64 / 60000);
        if (_spot.OnBar)
        {
            var (lo, hi) = Along(b, k, w, Bar); if (_spot.X == 1) { FitIn(lo, hi + w, k); hi += w - ActualWidth * k; } else if (_tucked.Count > 0) FitIn(0, 1e9, k);
            double x = lo + _spot.X * (hi - lo);
            if (_spot.X == 0) x = Strips.Taken(Bar) is { } taken ? Logic.Gap(lo, hi + w, w, taken) ?? hi : lo; // next to what is already there
            Move(x + (x >= hi ? -dx : dx), (b.T + b.B - h) / 2.0 + dy, k);
        }
        else { var a = Across(k, w, h, Bar); Move(a.L + _spot.X * (a.R - a.L) + (_spot.X == 1 ? -dx : dx), a.T + _spot.Y * (a.B - a.T) + (_spot.Y == 1 ? -dy : dy), k); }
        if (!_plate) Look(b);
        for (var up = GetWindow(_hwnd, 3); up != IntPtr.Zero; up = GetWindow(up, 3)) // is the taskbar or the game above us?
            if (up == Bar || up == cover) { SetWindowPos(_hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); break; }
    }

    bool _over; IntPtr _known; bool _knownGame;
    void Over(bool on) { if (on == _over) return; _over = on; ToggleTip(); }
    void ToggleTip() => _toggle.ToolTip = _hidden ? "Show Numbers" : _over ? "Hide Numbers\nThey come back with the same arrow on your taskbar. To never see them over games, right-click them and turn off Show over Full-Screen Games." : "Hide Numbers";

    /// Whether this window belongs to a game, and not to a browser or video player that is full screen.
    bool OfGame(IntPtr h)
    {
        if (h == _known) return _knownGame;
        _known = h; GetWindowThreadProcessId(h, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); _knownGame = SessionLog.IsGame(p.ProcessName); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { _knownGame = false; }
        return _knownGame;
    }

    /// The full screen window on this taskbar's monitor: in front, or lying over the taskbar while another monitor is in use. Zero when there is none.
    IntPtr Covered(RECT b)
    {
        var s = System.Windows.Forms.Screen.FromHandle(Bar).Bounds;
        var front = GetForegroundWindow(); if (Fills(front, s)) return front;
        var over = GetAncestor(WindowFromPoint(new POINT { X = b.L + 4, Y = (b.T + b.B) / 2 }), 2); return Fills(over, s) ? over : IntPtr.Zero;
    }

    /// Is anything full screen on the primary monitor or any other?
    public static bool GameInFront() => GetForegroundWindow() is var f && System.Windows.Forms.Screen.AllScreens.Any(s => Fills(f, s.Bounds));

    /// A window that covers a whole monitor, also while another monitor is in use. Zero when there is none.
    public static IntPtr Filling()
    {
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
            if (GetAncestor(WindowFromPoint(new POINT { X = s.Bounds.Left + s.Bounds.Width / 2, Y = s.Bounds.Top + 4 }), 2) is var h && Fills(h, s.Bounds)) return h;
        return IntPtr.Zero;
    }

    static bool Fills(IntPtr f, System.Drawing.Rectangle s)
    {
        if (f == IntPtr.Zero || !GetWindowRect(f, out var r)) return false;
        var c = new StringBuilder(64); GetClassName(f, c, 64);
        if (c.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") return false;
        return r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom;
    }

    struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint kind);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    struct RECT { public int L, T, R, B; }
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc f, uint pid, uint tid, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string? n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern long GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] static extern long SetWindowLongPtr(IntPtr h, int i, long v);
}
