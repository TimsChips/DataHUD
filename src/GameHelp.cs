using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// What the Game Bar widget says about itself, in status.json beside our numbers. Any program could have written it, so only exactly the right thing counts.
public sealed record WidgetStatus(long At, long Since, bool Pinned, bool Visible, bool Playing, bool Showing)
{
    public const int MostBytes = 1024;
    public static WidgetStatus? Read(ReadOnlyMemory<byte> file, long now)
    {
        if (file.Length is 0 or > MostBytes) return null;
        try
        {
            using var d = JsonDocument.Parse(file, new() { MaxDepth = 4 }); var r = d.RootElement; if (r.ValueKind != JsonValueKind.Object) return null;
            long? N(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : null; bool? B(string name) => r.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
            if (N("v") != 1 || N("at") is not { } at || at <= 0 || at > now + 60_000 || N("since") is not { } since || since < 0 || since > at) return null;
            return B("pinned") is { } p && B("visible") is { } v && B("playing") is { } g && B("showing") is { } s ? new(at, since, p, v, g, s) : null;
        }
        catch (JsonException) { return null; }
    }
}

/// Decides when to help someone whose numbers couldn't be seen in true Fullscreen. Never during the game, only when the widget itself says what was missing, and once for each cause.
public sealed class GameHelp
{
    public const string Pin = "pin", Bar = "bar", Never = "off"; // as kept in the settings
    public const long Needs = 30_000, Fresh = 15_000; public const int Calm = 3;
    /// One second. Now: Unix time in milliseconds. Open: a game is open. Full: it draws straight to the screen now. Wanted: the numbers should show over games. Elsewhere: they are on another monitor. Free: nothing is full screen and no game is in front.
    public readonly record struct Moment(long Now, string Game, bool Open, bool Full, bool Wanted, bool Elsewhere, WidgetStatus? Status, bool Free);

    string _game = ""; long _run; long? _at; bool _long, _ran, _shown; WidgetStatus? _last; int _calm; (string Cause, string Game)? _next;

    /// What to say now, or null. It stays the same until it was seen, so it can wait for other messages.
    public (string Cause, string Game)? Look(Moment m, ICollection<string>? seen)
    {
        long gap = _at is { } at ? m.Now - at : 0; _at = m.Now; if (gap is < 0 or > 3000) { gap = 0; _run = 0; } // the PC slept, or its clock was set
        if (m.Full && m.Game != "")
        {
            if (m.Game != _game) { Judge(); (_game, _run, _ran, _shown, _last) = (m.Game, 0, false, false, null); gap = 0; }
            _calm = 0; _run = m.Wanted && !m.Elsewhere ? _run + gap : 0; _long |= _run >= Needs; _last = m.Status;
            if (m.Status is { } s && m.Now - s.At <= Fresh) { _ran = true; _shown |= s.Visible && s.Showing; }
            return null;
        }
        _run = 0; if (!m.Free) { _calm = 0; return null; } if (++_calm < Calm) return null;
        Judge(); if (!m.Open) (_game, _ran, _shown, _last) = ("", false, false, null);
        if (_next is { } n && seen != null && (seen.Contains(Never) || seen.Contains(n.Cause))) _next = null;
        return _next;
    }

    void Judge()
    {
        if (!_long) return; _long = false; if (_shown || _last is not { } s) return; // it could be seen, or an older widget doesn't say
        if (!s.Pinned) _next = (Pin, _game); else if (!_ran) _next = (Bar, _game); // pinned and running, yet not seen: we don't know why, so nothing is said
    }

    /// The name people know, or else the program's, as in the game history.
    public static string Name(string game) { string n = Titles.Of(game) is var t && t != Titles.Other ? t : game; return n.Length > 40 ? n[..39].TrimEnd() + "…" : n; }
    public static string Words(string cause, string game) => cause == Pin ? $"Your numbers were hidden in {Name(game)}. Press Win+G, open DataHUD and click the pin." : "Your numbers were waiting for Game Bar. Press Win+G once in the game, then close it.";
    public const string Steps = "1. Press Win+G in the game. That opens Game Bar.\n2. Open its list of widgets and choose DataHUD.\n3. Click the pin on DataHUD's widget.\n4. Press Win+G again to go back to the game.\n\nLater, if they are missing, press Win+G once and close it again.";
}

/// The small note above the taskbar. It never takes the keyboard from anyone.
public sealed class HelpNote : Window
{
    /// The sharing question waits while one is open.
    public static bool Open { get; private set; }
    /// Someone was there while it was on screen, so it counts as seen. The other one: never again.
    public event Action<string>? Seen; public event Action? NeverAgain;
    internal static Func<long> Quiet = Presence.Quiet; public const int Look = 3, Stay = 30; // seconds
    readonly TextBlock _words; readonly WrapPanel _buttons = new() { Margin = new Thickness(0, 10, 0, 0) }; readonly IntPtr _hwnd; string _cause = ""; int _seconds; public string Shown { get; private set; } = "";

    public HelpNote()
    {
        Title = "DataHUD note"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = System.Windows.Media.Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false;
        SizeToContent = SizeToContent.Height; Width = 330; Left = Top = -9000; FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
        _words = new TextBlock { FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Foreground = Theme.Text };
        Content = new Border { Background = Theme.Raised, BorderBrush = Theme.Frame, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 11, 14, 12), Child = new StackPanel { Children = { _words, _buttons } } };
        _hwnd = new WindowInteropHelper(this).EnsureHandle(); SetWindowLongPtr(_hwnd, -20, GetWindowLongPtr(_hwnd, -20) | 0x08000000 | 0x80); // never takes focus, not in Alt+Tab
        IsVisibleChanged += (_, _) => Open = IsVisible; SizeChanged += (_, _) => Place();
    }

    /// A note about what happened in a game. Already open with the same one: nothing changes.
    public void Say(string cause, string game)
    {
        string words = GameHelp.Words(cause, game); if (IsVisible && (_cause == cause || Shown == GameHelp.Steps)) return; _cause = cause;
        if (cause == GameHelp.Pin) Fill(words, ("Show Me How", ShowSteps), ("Don't Show Again", Stop)); else Fill(words, ("Got It", Done), ("Don't Show Again", Stop));
    }
    /// The steps alone, also from Settings.
    public void ShowSteps() { Saw(); Fill(GameHelp.Steps, ("Got It", Done)); }

    void Fill(string words, params (string Name, Action Go)[] buttons)
    {
        Shown = words; _words.Text = words.Replace("Win+G", "Win\u2060+\u2060G"); /* the keys stay on one line */ _seconds = 0; _buttons.Children.Clear();
        foreach (var (name, go) in buttons)
        {
            var b = Panel.SmallButton(name); b.Margin = new Thickness(0, 0, 7, 0); b.Focusable = false; if (_buttons.Children.Count == 0) b.Background = Theme.Button; System.Windows.Automation.AutomationProperties.SetName(b, name); b.Click += (_, _) => go(); _buttons.Children.Add(b);
        }
        if (!IsVisible) Show(); UpdateLayout(); Place();
    }
    void Saw() { if (_cause == "") return; string c = _cause; _cause = ""; Seen?.Invoke(c); }
    void Done() { Saw(); Away(); }
    void Stop() { _cause = ""; NeverAgain?.Invoke(); Away(); }
    /// Off the screen. One that nobody saw yet comes back later.
    public void Away() { _seconds = 0; if (IsVisible) Hide(); }

    /// Once a second. It counts as seen after a few seconds with someone at the PC, and goes away by itself half a minute later. Until then it waits.
    public void Tick()
    {
        if (!IsVisible) return; if (_seconds == 0 && Quiet() > 10_000) return; _seconds++;
        if (_seconds >= Look) Saw(); if (Shown != GameHelp.Steps && _seconds >= Look + Stay) Away(); // whoever reads the steps closes them
    }

    /// Bottom right of the main monitor, just above its taskbar.
    void Place()
    {
        if (Panel.OutOfSight) { Left = Top = -9000; return; } if (!IsVisible || System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea is not { } a) return;
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX; int gap = (int)(12 * k); if (!GetWindowRect(_hwnd, out var r)) return; SetWindowPos(_hwnd, new IntPtr(-1), Math.Max(a.Left, a.Right - (r.R - r.L) - gap), Math.Max(a.Top, a.Bottom - (r.B - r.T) - gap), 0, 0, 0x11);
    }

    /// For the checks.
    public IReadOnlyList<string> Names => _buttons.Children.Cast<Button>().Select(b => (string)b.Content).ToList();
    public void Press(string name) => _buttons.Children.Cast<Button>().First(b => (string)b.Content == name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    internal long Style => GetWindowLongPtr(_hwnd, -20).ToInt64();

    struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
}

public sealed partial class Panel
{
    /// A message, the tour or an update has someone's attention, so a note about a game waits.
    public static bool Talking => Every.Any(p => p._updating || p.InTour || p.IsVisible && (!p.Own || p._new.Visibility == Visibility.Visible));
}

public sealed partial class Strips
{
    /// Whether the numbers can be seen on a monitor other than this one.
    public bool Beside(string screen) => _all.Any(s => s.IsVisible && ScreenOf(s.Bar).DeviceName != screen);
}
