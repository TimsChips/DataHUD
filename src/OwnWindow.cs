using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Screen = System.Windows.Forms.Screen;

namespace DataHUD;

/// A window the user left open: what it shows and where it is, in screen pixels. X is its right edge, because the panel grows to the left when it gets wider.
public sealed record Pinned(string View, int Tab, int X, int Y, double Size = 1, bool Front = false, bool Games = false);

/// The panel in a window of its own. It stays open on any monitor until it is closed, next to as many others as fit.
public sealed partial class Panel
{
    public bool Own { get; }
    /// Every panel there is, the main one first. Closed windows are kept hidden and used again.
    internal static readonly List<Panel> Every = new();
    public static IEnumerable<Panel> Active => Every.Where(p => !p.Own || p.IsVisible);

    /// The main panel asks for a window of its own; a window that moved, changed or closed asks to be remembered.
    public event Action<Panel, bool>? PopOut; public event Action? Kept, Shut;

    static Button HeadButton(string glyph, string tip) { var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, Foreground = Dim, Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(7, 6, 7, 6), Margin = new Thickness(2, -4, -4, -4), Template = Pill(), ToolTip = tip, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(b, tip.Split(new[] { ':', ',' })[0]); return b; }

    readonly Button _pop = HeadButton("\uE8A7", "Opens this in a window of its own, always or only in games."),
        _front = HeadButton("\uE718", "Keep on Top: stays in front of other windows.")
        , _shut = HeadButton("\uE8BB", "Close");
    public const string Always = "Always Open", ForGames = "Only in Games";
    /// Says in words when the window is open. A click offers both choices.
    readonly Button _when = new() { FontSize = 11, Foreground = Text, Background = Raised, Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(6, -4, 2, -4), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
    readonly DockPanel _placing = new() { Margin = new Thickness(0, 9, 0, 0), Visibility = Visibility.Collapsed };
    /// The user has put a game window where it belongs, so it can wait for the next game.
    public event Action? Placed;
    public bool InGames { get; private set; }
    bool _inFront; (int right, int top) _at; double _size = 1; bool _dragging;

    void BuildOwn(DockPanel head, Border frame, Grid inside)
    {
        foreach (var b in new[] { _shut, _front, _when, _pop }) { if (Own == (b == _pop)) continue; DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); }
        _pop.Click += (_, _) => ShowMenu((Always, () => PopOut?.Invoke(this, false)), (ForGames, () => PopOut?.Invoke(this, true)));
        if (!Own) return;
        _customize.Visibility = Visibility.Collapsed; Topmost = false; ShowInTaskbar = true; _detail.Visibility = Visibility.Collapsed; _title.FontSize = 13; _dot.Width = _dot.Height = 9; Scene.Paused = true; // several moving themes at once would cost too much
        _shut.Click += (_, _) => Shut?.Invoke(); _front.Click += (_, _) => { KeepInFront(!_inFront); Kept?.Invoke(); };
        void Choose(bool games) { if (InGames != games) { OnlyInGames(games); Kept?.Invoke(); } }
        _when.Click += (_, _) => ShowMenu((Always, () => Choose(false)), (ForGames, () => Choose(true)));
        var done = SmallButton("Done"); done.Margin = new Thickness(10, 0, 0, 0); done.Background = Theme.Button; done.ToolTip = "Hides it until the next game. To see it sooner, right-click and choose Extra Windows."; done.Click += (_, _) => Placed?.Invoke();
        DockPanel.SetDock(done, Dock.Right); _placing.Children.Add(done); _placing.Children.Add(T("Drag this to where you want it in games. It opens and closes with them.", 12, Dim));
        frame.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) Carry(); };
        var grip = new Thumb { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = System.Windows.Input.Cursors.SizeNWSE, ToolTip = "Drag to make this window smaller or bigger.", Template = Grip() };
        (double x, double size, int left) from = default;
        grip.DragStarted += (_, _) => { _dragging = true; from = (System.Windows.Forms.Cursor.Position.X, _size, Pixels.Left); };
        grip.DragDelta += (_, _) =>
        {
            double wide = Wide * Scale, size = Logic.WindowSize((wide * from.size + System.Windows.Forms.Cursor.Position.X - from.x) / wide); if (Math.Abs(size - _size) < 0.01) return;
            _size = size; Zoom(size); UpdateLayout(); _at = (from.left + (int)Math.Round(ActualWidth * Scale), Pixels.Top); // the top left corner stays
        };
        grip.DragCompleted += (_, _) => { _dragging = false; Place(); Kept?.Invoke(); };
        inside.Children.Add(grip);
        SizeChanged += (_, _) => Place(); DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
    }

    static ControlTemplate Grip()
    {
        var p = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path)); p.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 13,5 L 5,13 M 13,9 L 9,13")); p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Dim"); /* by name: a template would freeze the brush itself, and then no theme could be picked anymore */ p.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.0); p.SetValue(OpacityProperty, 0.6);
        var b = new FrameworkElementFactory(typeof(Border)); b.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent); b.AppendChild(p); return new ControlTemplate(typeof(Thumb)) { VisualTree = b };
    }

    double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;
    IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();
    System.Drawing.Rectangle Pixels { get { GetWindowRect(Handle, out var r); return System.Drawing.Rectangle.FromLTRB(r.L, r.T, r.R, r.B); } }
    /// Where it is, for finding a free spot next to it.
    public System.Drawing.Rectangle Taken => Pixels;

    void KeepInFront(bool on) { _inFront = Topmost = on; _front.Content = on ? "\uE77A" : "\uE718"; _front.Foreground = on ? Text : Dim; _front.Background = on ? Raised : System.Windows.Media.Brushes.Transparent; }
    /// Comes in front of the other programs without taking the keyboard from the game. On the game's own monitor it goes behind the game instead.
    public void Lift()
    {
        if (_inFront) return;
        if (Strip.GameInFront() && GetForegroundWindow() is var game && Screen.FromHandle(game).Equals(Screen.FromHandle(Handle))) { SetWindowPos(Handle, game, 0, 0, 0, 0, 0x13); return; }
        SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, 0x13); // Windows ignores a plain request from a program in the background
    }
    void OnlyInGames(bool on)
    {
        InGames = on; _when.Content = (on ? ForGames : Always) + "  \u25BE"; _when.ToolTip = on ? "Opens by itself when a game starts and closes when the game does. Click to change." : "Stays open until you close it. Click to open it only in games."; Settle();
    }
    public void SetGames(bool on) { OnlyInGames(on); Kept?.Invoke(); }
    /// Outside a game, a game window asks for its place.
    public void Settle() => _placing.Visibility = InGames && !OwnWindows.InPlay ? Visibility.Visible : Visibility.Collapsed;
    public double Zoomed => _zoom;
    void Zoom(double z) { if (Math.Abs(z - _zoom) < 0.005) return; _zoom = z; ((FrameworkElement)Content).LayoutTransform = new ScaleTransform(z, z); Width = Wide * z; } // the size of the contents first: a new width can lay the window out at once

    /// Moves with the mouse. Let go near a screen edge or another window, it lines up with it.
    void Carry()
    {
        _dragging = true; try { DragMove(); } finally { _dragging = false; }
        var p = Pixels; var others = Every.Where(o => o.Own && o != this && o.IsVisible).Select(o => o.Pixels).ToList(); var (x, y) = Logic.Snap(p, others, Screen.FromRectangle(p).WorkingArea);
        if (_at == (x + p.Width, y) && p.X == x && p.Y == y) return; // a click, not a drag
        _at = (x + p.Width, y); Place(); Kept?.Invoke();
    }

    /// Puts the window where it belongs and keeps all of it on a screen. With its monitor unplugged it goes to the closest one, but its own spot is not forgotten.
    void PlaceOwn()
    {
        if (_dragging || ActualHeight <= 0) return;
        var area = Screen.FromPoint(new(_at.right - 20, _at.top + 20)).WorkingArea; double k = Scale, fit = Fit(area.Height / k, area.Width / k, _size);
        if (Math.Abs(fit - _zoom) > 0.005) { Zoom(fit); return; } // resizing calls this again
        var p = Pixels; int x = Math.Clamp(_at.right - p.Width, area.Left, Math.Max(area.Left, area.Right - p.Width)), y = Math.Clamp(_at.top, area.Top, Math.Max(area.Top, area.Bottom - p.Height));
        if (x != p.X || y != p.Y) SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x15); // not resized, not raised, not activated
    }

    public Pinned Spec => new(Showing.ToString(), Showing == View.Inspect ? _deepTab : Tab, _at.right, _at.top, Math.Round(_size, 2), _inFront, InGames);

    /// Opens as described. Its first readings come from the main panel, so peaks and charts agree.
    public void OpenAs(Pinned p, Panel main, bool activate)
    {
        _size = Logic.WindowSize(p.Size); _at = (p.X, p.Y); KeepInFront(p.Front); OnlyInGames(p.Games); Opacity = main.Opacity; LinksOn = main.LinksOn; Arrange(main._layout);
        var v = Enum.TryParse<View>(p.View, out var got) && Enum.IsDefined(got) ? got : View.Look; SetView(v);
        if (v == View.Inspect) SelectDeep(Math.Clamp(p.Tab, 0, DeepNames.Length - 1)); else if (v == View.Look) Select(Math.Clamp(p.Tab, 0, 7));
        SetWindowPos(Handle, IntPtr.Zero, p.X - 60, p.Y, 0, 0, 0x15); // on its monitor first, whose scaling may differ
        ShowActivated = activate; Show(); if (p.Games && !activate) Lift();
        if (main._last is { } l) { Update(l.s, l.v, l.h, l.raw); Agree(main); Update(l.s, l.v, l.h, l.raw); Agree(main); }
        UpdateLayout(); Place(); if (activate) Activate();
    }
    (Sample s, Verdict v, IReadOnlyList<Sample> h, IReadOnlyList<Raw> raw)? _last;

    void Agree(Panel main)
    {
        if (_stats.Count == main._stats.Count) for (int i = 0; i < _stats.Count; i++) _stats[i].Peak = main._stats[i].Peak;
        foreach (var (id, p) in _points) foreach (var (key, x) in p.Extras) if (main._points.TryGetValue(id, out var o) && o.Extras.TryGetValue(key, out var y)) { x.Peak = y.Peak; if (x.Graph != null && y.Graph != null) { x.Graph.Kept.Clear(); x.Graph.Kept.AddRange(y.Graph.Kept); } }
    }

    /// Windows' own way to close, from the taskbar or with Alt+F4, does the same as the button.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e); if (!Own) return;
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) => { if (msg == 0x112 && ((int)w & 0xFFF0) == 0xF060) { handled = true; Shut?.Invoke(); } return IntPtr.Zero; });
    }
    protected override void OnClosed(EventArgs e) { Every.Remove(this); base.OnClosed(e); }

    /// Developer check: a picture of every open window, and a list of where they are.
    static void Portraits(string file)
    {
        var say = new List<string>(); int n = 0;
        foreach (var p in Every.Where(p => p.IsVisible))
        {
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(p.ActualWidth * 1.5), (int)(p.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32); b.Render(p);
            var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using (var f = System.IO.File.Create($"{file}{n}.png")) e.Save(f);
            var r = p.Pixels; say.Add($"{n++} {(p.Own ? "own" : "main")} {p.Title} {r.X},{r.Y} {r.Width}x{r.Height} zoom {p._zoom:0.00} top {p.Topmost} peaks {string.Join(" ", p._stats.Take(6).Select(s => s.Peak?.ToString("0")))}");
        }
        System.IO.File.WriteAllLines(file + "list.txt", say);
    }
    /// Developer check: "own 1 view Inspect" does the same as that click in the second window.
    static void InOwn(string[] a)
    {
        var w = Every.Where(p => p.Own && p.IsVisible).ElementAt(int.Parse(a[1]));
        if (a[2] == "games") { w.OnlyInGames(!w.InGames); w.Kept?.Invoke(); } else if (a[2] == "close") w.Shut?.Invoke(); else if (a[2] == "top") { w.KeepInFront(!w._inFront); w.Kept?.Invoke(); } else if (a[2] == "placed") w.Placed?.Invoke(); else if (a[2] == "size") { w._size = Logic.WindowSize(double.Parse(a[3])); w.Place(); w.Kept?.Invoke(); }
        else if (a[2] == "to") { w._at = (int.Parse(a[3]), int.Parse(a[4])); w.Place(); w.Kept?.Invoke(); } else w.Script(string.Join(' ', a.Skip(2)));
    }

    public static string NameOf(Pinned p) => p.View == nameof(View.Glance) ? "Glance" : p.View == nameof(View.Inspect) ? "Inspect " + DeepNames[Math.Clamp(p.Tab, 0, DeepNames.Length - 1)] : p.Tab == 5 ? "Inspect All Data" : TabNames[Math.Clamp(p.Tab, 0, 7)];
    void NameIt() { if (Shown == 5 && IsLoaded && _last is { raw.Count: > 0 } l) All.Update(l.raw); if (Own) Title = "DataHUD " + (Showing == View.Glance ? "Glance" : Showing == View.Look ? TabNames[Tab] : DeepNames[_deepTab]); }

    struct Box4 { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box4 r);
}

/// Keeps the open windows, and what they showed for the next start.
public sealed class OwnWindows
{
    public const int Most = 8;
    readonly Panel _main; readonly Action<Panel> _wire; readonly Action<List<Pinned>?> _save; readonly bool _quiet; readonly List<Panel> _open = new(), _spare = new(); List<Pinned> _waiting = new(); // for the next game
    public bool Leaving; // while DataHUD closes, the windows close without being forgotten
    public OwnWindows(Panel main, Action<Panel> wire, Action<List<Pinned>?> save, bool quiet) { _main = main; _wire = wire; _save = save; _quiet = quiet; main.PopOut += From; }
    public IReadOnlyList<Panel> Open => _open;

    /// A window with what this panel shows now. It takes the place of the main panel, or the closest free spot.
    public void From(Panel p, bool games) { if (Add(p.Spec, p.Taken, games) && p == _main) { Moved?.Invoke(); } }
    /// A window for one of the tabs, from the menu.
    public void New(int tab, bool games) => Add(_main.Spec with { View = nameof(View.Look), Tab = tab }, _main.IsVisible ? _main.Taken : default, games);

    bool Add(Pinned spec, System.Drawing.Rectangle at, bool games)
    {
        if (_open.Count + _waiting.Count >= Most) return false;
        if (at.Width < 200) { var a = Screen.PrimaryScreen!.WorkingArea; int w = Math.Min(a.Width, a.Height * 45 / 100); at = new(a.Right - w - 20, a.Top + 20, w, a.Height * 85 / 100); }
        var home = Screen.FromRectangle(at).WorkingArea; // never on another monitor than the one clicked on
        var spot = Logic.FreeSpot(at, _open.Select(o => o.Taken).ToList(), new[] { home });
        spot.X = Math.Max(home.Left, Math.Min(spot.X, home.Right - spot.Width)); spot.Y = Math.Max(home.Top, Math.Min(spot.Y, home.Bottom - spot.Height));
        Start(spec with { X = spot.Right, Y = spot.Top, Front = false, Games = games }, !_quiet); Save(); return true;
    }

    public sealed record Entry(string Name, bool Games, Action<bool> Set, Action Close);
    /// Every window, also those that wait for a game, for the menu.
    public IEnumerable<Entry> List() => _open.Select(w => new Entry(Panel.NameOf(w.Spec), w.InGames, w.SetGames, () => { Put(w); Save(); }))
        .Concat(_waiting.Select(s => new Entry(Panel.NameOf(s), true, games => { if (games) return; _waiting.Remove(s); Start(s with { Games = false }, false); Save(); }, () => { _waiting.Remove(s); Save(); })));
    /// The main panel's place was taken over by a window.
    public event Action? Moved;

    public void Restore(List<Pinned>? saved) { var all = (saved ?? new()).Take(Most).ToList(); _waiting = all.Where(s => s.Games).ToList(); foreach (var s in all.Where(s => !s.Games)) Start(s, false); }

    /// Whether any window belongs to games, and whether one of them is open now.
    public bool HasGames => _waiting.Count > 0 || GamesOpen; public bool GamesOpen => _open.Any(w => w.InGames);
    bool _playing, _lifted; public static bool InPlay { get; private set; }
    /// Told every second whether a game is being played. Acts only when that changes, so the user can open and hide the windows in between.
    public void Playing(bool on) {
        if (on != _playing) { _playing = InPlay = on; _lifted = false; ShowGames(on); foreach (var w in _open) w.Settle(); }
        if (on && !_lifted && Strip.GameInFront()) { _lifted = true; foreach (var w in _open.Where(w => w.InGames)) w.Lift(); } // whatever the game was started from may cover them by now
    }
    public void ShowGames(bool on)
    {
        if (on) { var next = _waiting; _waiting = new(); foreach (var s in next) Start(s, false); }
        else foreach (var w in _open.Where(w => w.InGames).ToList()) { _waiting.Add(w.Spec); Put(w); }
    }
    void Put(Panel w) { w.Hide(); _open.Remove(w); _spare.Add(w); }

    void Start(Pinned s, bool activate)
    {
        var w = _spare.FirstOrDefault(); if (w != null) _spare.Remove(w); else { w = Make(); }
        _open.Add(w); w.OpenAs(s, _main, activate);
    }
    Panel Make()
    {
        var w = new Panel(true); _wire(w); w.PopOut += From; w.Kept += Save; w.TabChosen += Save;
        w.Placed += () => { _waiting.Add(w.Spec); Put(w); Save(); };
        w.Shut += () => { Put(w); Save(); };
        w.Closed += (_, _) => { _spare.Remove(w); if (_open.Remove(w)) Save(); }; return w;
    }
    /// Those for games only go away until the next one.
    public void CloseAll() { ShowGames(false); foreach (var w in _open.ToList()) Put(w); Save(); }
    void Save() { if (!Leaving) { var all = _open.Select(o => o.Spec).Concat(_waiting).ToList(); _save(all.Count == 0 ? null : all); } }
    public static (string? game, string running)? Pretend; // developer check
}
