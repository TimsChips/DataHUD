using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Threading;

namespace DataHUD;

/// One strip for each taskbar. Follows monitors being plugged in or out, and Explorer restarting.
public sealed class Strips
{
    readonly List<Strip> _all = new();
    static readonly ConcurrentDictionary<IntPtr, int> Edges = new(); // where the clock starts, on taskbars that have no window for it
    readonly Timer _edgeTimer;
    bool? _overGames; bool _wanted = true, _every = true, _hidden, _colors = true;
    string _ink = "";
    (Sample s, Verdict v, IReadOnlyList<Raw> raw)? _last;
    Layout _layout = new();

    public event Action<Strip>? Clicked, RightClicked, FixClicked;
    public event Action? ToggleClicked;
    public bool Wanted { set { _wanted = value; Sync(); } }
    /// Null decides by the number of monitors.
    public bool? OverGames { set { _overGames = value; Sync(); } }
    bool _fpsAlways; public bool FpsAlways { set { _fpsAlways = value; foreach (var s in _all) s.FpsAlways = value; } }
    public bool Colors { set { _colors = value; foreach (var s in _all) s.Colors = value; } }
    long? _fixing; /// Says RESTARTING until the numbers are back, or for 45 seconds.
    public bool Fixing { set { _fixing = value ? Environment.TickCount64 : null; foreach (var s in _all) s.Fixing = value; if (value) TriedAt = Environment.TickCount64; } }
    /// When a restart was last tried without the numbers coming back.
    public long? TriedAt { get; private set; }
    public string TextColor { set { _ink = value; foreach (var s in _all) s.TextColor = value; } }
    double _big = 1; public double Big { set { _big = value; foreach (var s in _all) s.Big = value; } }
    /// The numbers were dragged on this monitor.
    public event Action<string, Spot>? Moved;
    /// The numbers were dragged from one monitor to another.
    public event Action<string, string, Spot>? Crossed;
    Func<string, Spot> _spotOn = _ => Spot.Clock;
    static volatile bool _wantGaps; int _ticks;
    /// Taskbars with little room left are looked at every 10 seconds, the others every 30.
    public static readonly ConcurrentDictionary<IntPtr, bool> Tight = new();
    /// Where they go on each monitor.
    public Func<string, Spot> SpotOn { set { _spotOn = value; foreach (var s in _all) s.Spot = value(Id(s.Bar)); _wantGaps = _all.Any(s => s.Spot is { OnBar: true, X: 0 }); if (_wantGaps) _edgeTimer.Change(0, -1); } }
    /// The strip on this taskbar's monitor, or the main one, in screen pixels. Null while it is hidden or in its usual spot by the clock.
    /// Where the numbers show right now, or null.
    public System.Drawing.Rectangle? Seen(IntPtr bar) => _hidden ? null : (_all.FirstOrDefault(s => s.Bar == bar && s.IsVisible) ?? _all.FirstOrDefault(s => s.IsVisible))?.Pixels;
    public System.Drawing.Rectangle? Where(IntPtr bar) => (_all.FirstOrDefault(s => s.Bar == bar) ?? _all.FirstOrDefault()) is { } s && (s.Spot != Spot.Clock || !AtBottom(s.Bar)) ? s.Pixels : null;
    static bool AtBottom(IntPtr bar) => !GetWindowRect(bar, out var r) || !Logic.Tall(r.R - r.L, r.B - r.T) && r.T > ScreenOf(bar).Bounds.Top + ScreenOf(bar).Bounds.Height / 2;

    static readonly ConcurrentDictionary<IntPtr, string> Homes = new();
    /// The monitor of a taskbar. An auto-hidden one lies mostly outside its monitor, so where it was seen last counts.
    public static System.Windows.Forms.Screen ScreenOf(IntPtr bar)
    {
        var now = System.Windows.Forms.Screen.FromHandle(bar); if (!GetWindowRect(bar, out var r)) return now;
        if (now.Bounds.Contains(System.Drawing.Rectangle.FromLTRB(r.L, r.T, r.R, r.B))) { Homes[bar] = now.DeviceName; return now; }
        return Homes.TryGetValue(bar, out var home) && System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == home) is { } known ? known : now;
    }
    ICollection<string> _off = Array.Empty<string>();
    /// Every monitor except these, or only the main one.
    public void On(bool every, ICollection<string>? off) { _every = every; _off = off ?? Array.Empty<string>(); Sync(); }

    /// The monitors that have a taskbar, main one first: a name that stays the same after a restart, and the monitor.
    public static List<(string Id, System.Windows.Forms.Screen Screen)> Monitors() =>
        new[] { FindWindow("Shell_TrayWnd", null) }.Concat(Others()).Where(b => b != IntPtr.Zero).Select(b => (Id(b), ScreenOf(b))).ToList();

    static string Id(IntPtr bar)
    {
        string name = ScreenOf(bar).DeviceName; var d = new Display { Size = Marshal.SizeOf<Display>() };
        return EnumDisplayDevices(name, 0, ref d, 1) && d.Id != "" ? d.Id : name;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Display { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id, Key; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint n, ref Display d, uint flags);

    public Strips(bool wanted, bool? overGames, bool every, ICollection<string>? off)
    {
        _wanted = wanted; _overGames = overGames; _every = every; _off = off ?? Array.Empty<string>();
        Sync();
        new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Sync(), Dispatcher.CurrentDispatcher).Start();
        _edgeTimer = new Timer(_ => { _looked = Environment.TickCount64; try { foreach (var b in Others()) FindEdge(b); bool all = _wantGaps || _ticks++ % 3 == 0; foreach (var b in Others().Append(FindWindow("Shell_TrayWnd", null))) if (b != IntPtr.Zero && (all || Tight.ContainsKey(b) || Widgets.ContainsKey(b))) FindTaken(b); } catch (Exception) { } finally { long soon = _lookAt - Environment.TickCount64; _edgeTimer!.Change(soon > 0 ? soon : 10000, -1); } }, null, 0, -1);
        _me = this;
    }

    void Sync()
    {
        var bars = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) bars.Add(main);
        if (_every) bars.AddRange(Others());
        if (_every && _off.Count > 0 && bars.Count > 0) { var ids = bars.Select(Id).ToList(); var on = Logic.ShowOn(ids, true, _off); bars = bars.Where((_, i) => on.Contains(ids[i])).ToList(); }
        foreach (var gone in _all.Where(s => !bars.Contains(s.Bar)).ToList()) { _all.Remove(gone); gone.Close(); }
        foreach (var b in bars.Where(b => _all.All(s => s.Bar != b)))
        {
            var s = new Strip(b, b == main);
            s.Clicked += () => Clicked?.Invoke(s); s.FixClicked += () => FixClicked?.Invoke(s); s.Fixing = _fixing != null; s.RightClicked += () => RightClicked?.Invoke(s); s.ToggleClicked += () => ToggleClicked?.Invoke(); s.Moved += x => Moved?.Invoke(Id(s.Bar), x); s.Spot = _spotOn(Id(b));
            s.Onto += bar => { foreach (var o in _all) if (o != s) o.Aside = o.Bar == bar; };
            s.Crossed += (to, at) => Crossed?.Invoke(Id(s.Bar), Id(to), at);
            s.Arrange(_layout); s.SetHidden(_hidden); s.Colors = _colors; s.FpsAlways = _fpsAlways; s.TextColor = _ink; s.Big = _big; if (_last is { } l) s.Update(l.s, l.v, l.raw);
            _all.Add(s);
        }
        foreach (var s in _all) { s.Wanted = _wanted; s.OverGames = _overGames; s.Place(); }
    }

    static List<IntPtr> Others()
    {
        var l = new List<IntPtr>();
        for (var h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;) l.Add(h);
        return l;
    }

    /// Starts over with new strips, whatever state the old ones were in.
    public void Renew() { foreach (var s in _all) s.Close(); _all.Clear(); Sync(); }

    public void Arrange(Layout l) { _layout = l; foreach (var s in _all) { s.Arrange(l); if (_last is { } x) s.Update(x.s, x.v, x.raw); } }
    public void Toggle() => ToggleClicked?.Invoke();
    public void SetHidden(bool on) { _hidden = on; foreach (var s in _all) s.SetHidden(on); }
    public void Update(Sample s, Verdict v, IReadOnlyList<Raw> raw) { _last = (s, v, raw); if (s.HwinfoOk) TriedAt = null; if (_fixing is { } t && (s.HwinfoOk || Environment.TickCount64 - t > 45_000)) Fixing = false; foreach (var x in _all) x.Update(s, v, raw); }

    static Strips? _me;
    /// A taskbar moved or changed its size: what was known about it is wrong now, so it is looked at again right away.
    public static void Changed(IntPtr bar) { Edges.TryRemove(bar, out int _); Buttons.TryRemove(bar, out _); Widgets.TryRemove(bar, out _); if (_me is { } me) { _lookAt = Environment.TickCount64 + 400; me._ticks = 0; me._edgeTimer.Change(400, -1); } }

    static long _lookAt, _looked;
    /// A window opened or closed, so the taskbar may have a button more or less. Looks soon, but not more than once in three seconds however many there are.
    public static void Crowded()
    {
        long now = Environment.TickCount64; if (_me is not { } me || _lookAt > now) return;
        long wait = Math.Max(1200, _looked + 3000 - now); _lookAt = now + wait; me._ticks = 0; me._edgeTimer.Change(wait, -1);
    }

    public static int? Edge(IntPtr bar) => Edges.TryGetValue(bar, out var x) ? x : null;

    static readonly ConcurrentDictionary<IntPtr, List<(double L, double R)>> Buttons = new();
    /// Where the taskbar has buttons, or null while that isn't known yet.
    public static List<(double L, double R)>? Taken(IntPtr bar) => Buttons.TryGetValue(bar, out var x) ? x : null;

    static readonly ConcurrentDictionary<IntPtr, (double L, double R)> Widgets = new();
    /// The weather button of Windows. With the app buttons on the left, it sits right next to the clock, and changes its width with the weather.
    public static (double L, double R)? Weather(IntPtr bar) => Widgets.TryGetValue(bar, out var x) ? x : null;

    /// The taskbar on the monitor at this spot, or zero when that monitor has none.
    public static IntPtr BarAt(int x, int y)
    {
        var there = System.Windows.Forms.Screen.FromPoint(new(x, y)).DeviceName;
        return Others().Prepend(FindWindow("Shell_TrayWnd", null)).FirstOrDefault(b => b != IntPtr.Zero && ScreenOf(b).DeviceName == there);
    }
    public static bool IsMain(IntPtr bar) => bar == FindWindow("Shell_TrayWnd", null);

    /// Reads this taskbar in real pixels, whatever the scale of its monitor, and turns them into the pixels DataHUD's own windows count in.
    /// Without this, monitors with different scales mix up the two, and the numbers end up away from the weather or on top of it.
    static void Measure(IntPtr bar, Action<AutomationElement, Func<System.Windows.Rect, (double L, double R)>> look)
    {
        if (!GetWindowRect(bar, out var mine)) return;
        var before = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            if (!GetWindowRect(bar, out var real)) return;
            bool tall = Logic.Tall(real.R - real.L, real.B - real.T); // then everything runs from top to bottom
            double Along(double x) => tall ? Logic.Scaled(x, real.T, real.B, mine.T, mine.B) : Logic.Scaled(x, real.L, real.R, mine.L, mine.R);
            look(AutomationElement.FromHandle(bar), r => tall ? (Along(r.Top), Along(r.Bottom)) : (Along(r.Left), Along(r.Right)));
        }
        catch (Exception) { } // only the strip's position depends on it, and an error on this thread would close the app
        finally { if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before); }
    }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);

    static void FindTaken(IntPtr bar) => Measure(bar, (all, to) =>
    {
        var l = new List<(double L, double R)>(); var tray = new List<(double L, double R)>(); (double L, double R)? weather = null; var note = new List<string>();
        foreach (AutomationElement i in all.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
        {
            var r = i.Current.BoundingRectangle; if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) continue;
            var at = to(r); string id = i.Current.AutomationId;
            if (id == "WidgetsButton")
            {
                var inside = i.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Select(x => x.Current.BoundingRectangle).Where(x => !x.IsEmpty).Select(to).ToList();
                weather = GetWindowRect(bar, out var m) && !Logic.Tall(m.R - m.L, m.B - m.T) ? Logic.Filled(at, inside, m.B - m.T) : at;
                note.Add($"weather {at.L:0} to {at.R:0}, inside: {string.Join(", ", inside.Select(x => $"{x.L:0} to {x.R:0}"))}");
            }
            if (id == "SystemTrayIcon") { tray.Add(at); note.Add($"icon {at.L:0} to {at.R:0}{(i.Current.IsOffscreen ? ", not visible" : "")}"); } else l.Add(at);
        }
        l.AddRange(tray.Where(t => weather is not { } w || t.R > w.R)); // icons left of the weather are ones nobody sees
        if (weather is { } known) Widgets[bar] = known; else Widgets.TryRemove(bar, out _); Buttons[bar] = l;
        if (GetWindowRect(bar, out var b)) Notes[bar] = $"taskbar {b.L},{b.T} to {b.R},{b.B}\r\n  " + string.Join("\r\n  ", note);
    });

    static readonly ConcurrentDictionary<IntPtr, string> Notes = new();
    /// What Windows says about each taskbar, and where the numbers are. Only positions, no names. For finding out why they sit in an odd place on some PC.
    public string Positions() => string.Join("\r\n", _all.Select(s => $"{(Notes.TryGetValue(s.Bar, out var n) ? n : "not looked at yet")}\r\n  clock {Edge(s.Bar)?.ToString() ?? "unknown"}, numbers {s.Pixels.Left},{s.Pixels.Top} to {s.Pixels.Right},{s.Pixels.Bottom}, spot {s.Spot.Write()}")) + "\r\n";

    /// Asks Windows' accessibility layer, off the main thread because Explorer can be slow to answer.
    static void FindEdge(IntPtr bar) => Measure(bar, (all, to) =>
    {
        double left = double.MaxValue;
        foreach (AutomationElement i in all.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"))) { var r = i.Current.BoundingRectangle; if (!r.IsEmpty) left = Math.Min(left, to(r).L); }
        // Left of the main monitor the numbers are negative, and cutting them off would end right of the clock's edge.
        if (left < double.MaxValue) Edges[bar] = (int)Math.Floor(left); else Edges.TryRemove(bar, out int _);
    });

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string? n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string? n);
}
