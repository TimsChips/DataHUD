using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace DataHUD;

/// What Windows' taskbars look like: where they are, which monitor they belong to, and where their buttons, weather and clock sit. DataHUD Lite uses this file too.
public sealed partial class Strips
{
    /// Whether Windows has lifted this taskbar into a layer of its own, as it does when Start or Search opens over a full-screen game. No ordinary window gets above it there, not even one that is always on top.
    /// It is then missing from the list of ordinary windows. Looked at twice, because the list can change while it is read.
    public static bool Lifted(IntPtr bar) => !Listed(bar) && !Listed(bar);
    static bool Listed(IntPtr bar) { var h = GetTopWindow(IntPtr.Zero); for (int i = 0; h != IntPtr.Zero && i < 5000; i++) { if (h == bar) return true; h = GetWindow(h, 2); } return h != IntPtr.Zero; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder name, int max); [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h); [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint next);

    /// Start, Search or another part of Windows that is open in front, in that same upper layer. Null when there is none.
    public static (double L, double T, double R, double B)? OpenInFront()
    {
        var f = GetForegroundWindow(); var c = new System.Text.StringBuilder(64); GetClassName(f, c, 64);
        return c.ToString() == "Windows.UI.Core.CoreWindow" && GetWindowRect(f, out var r) ? (r.L, r.T, r.R, r.B) : null;
    }

    static readonly ConcurrentDictionary<IntPtr, int> Edges = new(); // where the clock starts, on taskbars that have no window for it

    static readonly Timer LookTimer = new(_ => LookNow(), null, -1, -1);

    static volatile bool _wantGaps; static int _ticks;
    /// Taskbars with little room left are looked at every 10 seconds, the others every 30.
    public static readonly ConcurrentDictionary<IntPtr, bool> Tight = new();

    static bool AtBottom(IntPtr bar) => !GetWindowRect(bar, out var r) || !Logic.Tall(r.R - r.L, r.B - r.T) && r.T > ScreenOf(bar).Bounds.Top + ScreenOf(bar).Bounds.Height / 2;

    static readonly ConcurrentDictionary<IntPtr, string> Homes = new();
    /// The monitor of a taskbar. An auto-hidden one lies mostly outside its monitor, so where it was seen last counts.
    public static System.Windows.Forms.Screen ScreenOf(IntPtr bar)
    {
        var now = System.Windows.Forms.Screen.FromHandle(bar); if (!GetWindowRect(bar, out var r)) return now;
        if (now.Bounds.Contains(System.Drawing.Rectangle.FromLTRB(r.L, r.T, r.R, r.B))) { Homes[bar] = now.DeviceName; return now; }
        return Homes.TryGetValue(bar, out var home) && System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == home) is { } known ? known : now;
    }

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

    static readonly long _began = Environment.TickCount64;
    /// After signing in, Windows adds its buttons one by one, so the first two minutes the taskbars are looked at more often.
    /// The same for half a minute after a taskbar moved or a monitor changed: the weather can come back seconds after the rest, and until then the numbers would sit in its place.
    static bool Settling => Environment.TickCount64 - _began < 120_000 || Environment.TickCount64 - _stirred < 30_000;
    static long _stirred = -60_000;

    static readonly ManualResetEventSlim Looked = new();
    /// Starts looking at the taskbars before there are numbers to place.
    public static void LookAhead() => LookTimer.Change(0, -1);
    /// Waits a moment for that first look, so the numbers don't jump to their place a second later. Never long: Explorer can be busy.
    static void Known() => Looked.Wait(300);

    static int _looking;
    static void LookNow()
    {
        if (Interlocked.Exchange(ref _looking, 1) == 1) return; // Explorer can take long to answer. The look that waits for it does the next one too, so they never pile up
        try
        {
            long now = Environment.TickCount64;
            if (_due || now - _looked > 9500 || Settling)
            {
                _due = false; _looked = now; foreach (var b in Others()) FindEdge(b);
                bool all = _wantGaps || Settling || _ticks++ % 3 == 0; foreach (var b in Others().Append(FindWindow("Shell_TrayWnd", null))) if (b != IntPtr.Zero && (all || Tight.ContainsKey(b) || Widgets.ContainsKey(b))) FindTaken(b);
            }
            else foreach (var b in News.Keys) if (NewsMoved(b)) FindTaken(b);
        }
        catch (Exception) { }
        finally { Looked.Set(); Volatile.Write(ref _looking, 0); long soon = _lookAt - Environment.TickCount64; LookTimer.Change(soon > 0 ? soon : _due ? 50 : Settling ? 2000 : News.IsEmpty ? 10000 : 1500, -1); }
    }

    /// The weather and news button and where it was. It gets wider and narrower with every headline, so just this one is asked again and again, which is quick.
    static readonly ConcurrentDictionary<IntPtr, (TaskbarParts.IPart Button, System.Windows.Rect At)> News = new();
    static bool NewsMoved(IntPtr bar)
    {
        if (!News.TryGetValue(bar, out var n)) return false; var before = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try { return TaskbarParts.Now(n.Button) != n.At; } catch (Exception) { return true; } finally { if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before); }
    }

    static readonly ConcurrentDictionary<IntPtr, double> Clocks = new();
    /// Where the clock's side starts. When icons come or go there, everything next to it moves too, so it is looked at again soon.
    public static void Clock(IntPtr bar, double at) { if (Clocks.TryGetValue(bar, out var was) && was == at) return; Clocks[bar] = at; Crowded(); }

    static List<IntPtr> Others()
    {
        var l = new List<IntPtr>();
        for (var h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero && l.Count < 64 && !l.Contains(h);) l.Add(h); // windows that come and go meanwhile must not keep this going
        return l;
    }

    /// A taskbar moved or changed its size: what was known about it is wrong now, so it is looked at again right away.
    public static void Changed(IntPtr bar) { Edges.TryRemove(bar, out int _); Buttons.TryRemove(bar, out _); Widgets.TryRemove(bar, out _); News.TryRemove(bar, out _); _stirred = Environment.TickCount64; _lookAt = _stirred + 400; _due = true; _ticks = 0; LookTimer.Change(400, -1); }

    static long _lookAt, _looked; static volatile bool _due = true;
    /// A window opened or closed, so the taskbar may have a button more or less. Looks soon, but not more than once in three seconds however many there are.
    public static void Crowded()
    {
        long now = Environment.TickCount64; if (_lookAt > now) return;
        long wait = Math.Max(1200, _looked + 3000 - now); _lookAt = now + wait; _due = true; _ticks = 0; LookTimer.Change(wait, -1);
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
    static void Measure(IntPtr bar, Action<IntPtr, Func<System.Windows.Rect, (double L, double R)>> look)
    {
        if (!GetWindowRect(bar, out var mine)) return;
        var before = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try
        {
            if (!GetWindowRect(bar, out var real)) return;
            bool tall = Logic.Tall(real.R - real.L, real.B - real.T); // then everything runs from top to bottom
            double Along(double x) => tall ? Logic.Scaled(x, real.T, real.B, mine.T, mine.B) : Logic.Scaled(x, real.L, real.R, mine.L, mine.R);
            look(bar, r => tall ? (Along(r.Top), Along(r.Bottom)) : (Along(r.Left), Along(r.Right)));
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
        using var parts = TaskbarParts.Buttons(all); var found = parts.All.Where(x => !x.Box.IsEmpty && x.Box.Width > 0 && x.Box.Height > 0).Select(x => (i: x, r: x.Box, id: x.Id, kind: x.Kind, at: to(x.Box))).ToList();
        bool level = GetWindowRect(bar, out var m) && !Logic.Tall(m.R - m.L, m.B - m.T); double thick = level ? m.B - m.T : m.R - m.L, clock = found.Where(x => x.id == "SystemTrayIcon").Select(x => x.at.L).DefaultIfEmpty(double.MaxValue).Min();
        var news = found.OrderByDescending(x => x.id == "WidgetsButton").FirstOrDefault(x => Logic.IsWeather(x.id, x.kind, clock - x.at.R, thick));
        foreach (var (i, r, id, _, at) in found)
        {
            if (i == news.i)
            {
                var inside = TaskbarParts.Inside(i).Where(x => !x.IsEmpty).Select(to).ToList();
                weather = level ? Logic.Filled(at, inside, thick) : at; News[bar] = (parts.Keep(i), r);
                note.Add($"weather {at.L:0} to {at.R:0}{(id == "WidgetsButton" ? "" : " (" + id + ")")}, inside: {string.Join(", ", inside.Select(x => $"{x.L:0} to {x.R:0}"))}");
            }
            if (id == "SystemTrayIcon") { tray.Add(at); note.Add($"icon {at.L:0} to {at.R:0}{(i.Unseen ? ", not visible" : "")}"); } else l.Add(at);
        }
        l.AddRange(tray.Where(t => weather is not { } w || t.R > w.R)); // icons left of the weather are ones nobody sees
        if (weather is { } known) Widgets[bar] = known; else { Widgets.TryRemove(bar, out _); News.TryRemove(bar, out _); } Buttons[bar] = l;
        if (GetWindowRect(bar, out var b)) Notes[bar] = $"taskbar {b.L},{b.T} to {b.R},{b.B}\r\n  " + string.Join("\r\n  ", note);
    });

    static readonly ConcurrentDictionary<IntPtr, string> Notes = new();
    /// Asks Windows' accessibility layer, off the main thread because Explorer can be slow to answer.
    static void FindEdge(IntPtr bar) => Measure(bar, (all, to) =>
    {
        double left = double.MaxValue;
        using var parts = TaskbarParts.TrayIcons(all); foreach (var r in parts.All.Select(x => x.Box)) { if (!r.IsEmpty) left = Math.Min(left, to(r).L); }
        // Left of the main monitor the numbers are negative, and cutting them off would end right of the clock's edge.
        if (left < double.MaxValue) Edges[bar] = (int)Math.Floor(left); else Edges.TryRemove(bar, out int _);
    });

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string? n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string? n);
}
