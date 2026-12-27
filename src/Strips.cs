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
    public System.Drawing.Rectangle? Where(IntPtr bar) => (_all.FirstOrDefault(s => s.Bar == bar) ?? _all.FirstOrDefault()) is { } s && s.Spot != Spot.Clock ? s.Pixels : null;
    ICollection<string> _off = Array.Empty<string>();
    /// Every monitor except these, or only the main one.
    public void On(bool every, ICollection<string>? off) { _every = every; _off = off ?? Array.Empty<string>(); Sync(); }

    /// The monitors that have a taskbar, main one first: a name that stays the same after a restart, and the monitor.
    public static List<(string Id, System.Windows.Forms.Screen Screen)> Monitors() =>
        new[] { FindWindow("Shell_TrayWnd", null) }.Concat(Others()).Where(b => b != IntPtr.Zero).Select(b => (Id(b), System.Windows.Forms.Screen.FromHandle(b))).ToList();

    static string Id(IntPtr bar)
    {
        string name = System.Windows.Forms.Screen.FromHandle(bar).DeviceName; var d = new Display { Size = Marshal.SizeOf<Display>() };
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
        _edgeTimer = new Timer(_ => { try { foreach (var b in Others()) FindEdge(b); bool all = _wantGaps || _ticks++ % 3 == 0; foreach (var b in Others().Append(FindWindow("Shell_TrayWnd", null))) if (b != IntPtr.Zero && (all || Tight.ContainsKey(b) || Widgets.ContainsKey(b))) FindTaken(b); } catch (Exception) { } finally { _edgeTimer!.Change(10000, -1); } }, null, 0, -1);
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
        return Others().Prepend(FindWindow("Shell_TrayWnd", null)).FirstOrDefault(b => b != IntPtr.Zero && System.Windows.Forms.Screen.FromHandle(b).DeviceName == there);
    }
    public static bool IsMain(IntPtr bar) => bar == FindWindow("Shell_TrayWnd", null);

    /// Reads this taskbar in real pixels, whatever the scale of its monitor, and turns them into the pixels DataHUD's own windows count in.
    /// Without this, monitors with different scales mix up the two, and the numbers end up away from the weather or on top of it.
    static void Measure(IntPtr bar, Action<AutomationElement, Func<double, double>> look)
    {
        if (!GetWindowRect(bar, out var mine)) return;
        var before = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            if (!GetWindowRect(bar, out var real)) return;
            look(AutomationElement.FromHandle(bar), x => Logic.Scaled(x, real.L, real.R, mine.L, mine.R));
        }
        catch (Exception) { } // only the strip's position depends on it, and an error on this thread would close the app
        finally { if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before); }
    }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);

    static void FindTaken(IntPtr bar) => Measure(bar, (all, to) =>
    {
        var l = new List<(double L, double R)>(); (double, double)? weather = null;
        foreach (AutomationElement i in all.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
        {
            var r = i.Current.BoundingRectangle; if (r.IsEmpty || r.Width <= 0) continue;
            l.Add((to(r.Left), to(r.Right))); if (i.Current.AutomationId == "WidgetsButton") weather = l[^1];
        }
        if (weather is { } w) Widgets[bar] = w; else Widgets.TryRemove(bar, out _); Buttons[bar] = l;
    });

    /// Asks Windows' accessibility layer, off the main thread because Explorer can be slow to answer.
    static void FindEdge(IntPtr bar) => Measure(bar, (all, to) =>
    {
        double left = double.MaxValue;
        foreach (AutomationElement i in all.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"))) { var r = i.Current.BoundingRectangle; if (!r.IsEmpty) left = Math.Min(left, r.Left); }
        if (left < double.MaxValue) Edges[bar] = (int)to(left); else Edges.TryRemove(bar, out int _);
    });

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string? n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string? n);
}
