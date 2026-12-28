using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DataHUD;

/// The sections people know from Task Manager. An app has a window; Windows is Windows' own core; Background is the rest.
public enum AppKind { Background, App, Windows }

/// Finds out which app a process belongs to: the one that started it, and what started that. So a tool that Claude runs counts as Claude.
/// Compared with Task Manager on 2026-12-28: its Claude counted the same processes. Its rules aren't published, so some rows can differ.
public sealed class AppTree
{
    /// Born is when it started. Windows gives numbers out again, so a number alone says little.
    public readonly record struct One(long Id, long Born, long Parent, string Name);

    // Windows starts nearly everything from these, so what they start stands on its own.
    static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase) { "System", "smss", "csrss", "wininit", "winlogon", "userinit", "services", "lsass", "svchost", "explorer", "sihost", "taskhostw", "RuntimeBroker", "dllhost", "ApplicationFrameHost", "WmiPrvSE", "conhost" }; // conhost, a helper without a window for each text program, is counted apart by Task Manager too
    static readonly HashSet<string> Core = new(StringComparer.OrdinalIgnoreCase) { "System", "Secure System", "Registry", "Memory Compression", "MemCompression", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "LsaIso", "svchost", "dwm", "fontdrvhost", "sihost", "taskhostw", "explorer", "conhost" };

    readonly HashSet<(long, long)> _own = new(); Dictionary<(long, long), string> _was = new();

    /// The app of every process, by its number. "windows" holds the processes with a window of their own, "small" those with only an overlay or the like.
    public Dictionary<long, (string App, AppKind Kind)> Sort(IReadOnlyCollection<One> all, IReadOnlySet<long> windows, IReadOnlySet<long>? small = null)
    {
        var by = new Dictionary<long, One>(); foreach (var p in all) by[p.Id] = p;
        var names = all.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); var app = new Dictionary<long, string>();
        One? Starter(One p) => p.Parent != p.Id && by.TryGetValue(p.Parent, out var q) && q.Born <= p.Born ? q : null; // a younger one only got the number of the real one
        _own.IntersectWith(all.Select(p => (p.Id, p.Born)));
        // A program with a window is an app of its own, as a game from a launcher, and stays one. A launcher's own window is not: steamwebhelper belongs to steam.
        foreach (var p in all) if (windows.Contains(p.Id) && Starter(p) is { } q && !Helper(p.Name, q.Name, windows.Contains(q.Id))) _own.Add((p.Id, p.Born));
        // An overlay counts when nothing above it shows a window: NVIDIA Overlay is started by a silent service, and is no part of that.
        foreach (var p in all) if (small?.Contains(p.Id) == true && Starter(p) is { } q && !Hosts.Contains(q.Name) && !Helper(p.Name, q.Name, false) && !Shown(q)) _own.Add((p.Id, p.Born));
        bool Shown(One p) { for (int i = 0; i < 64; i++) { if (windows.Contains(p.Id)) return true; if (Starter(p) is not { } q || Hosts.Contains(q.Name)) return false; p = q; } return false; }

        string Of(One p, int deep)
        {
            if (app.TryGetValue(p.Id, out var known)) return known;
            string name = p.Name;
            if (!Hosts.Contains(p.Name) && !_own.Contains((p.Id, p.Born)) && deep < 64)
                if (Starter(p) is { } q) { if (!Hosts.Contains(q.Name)) name = Of(q, deep + 1); }
                else if (_was.TryGetValue((p.Id, p.Born), out var before) && names.Contains(before)) name = before; // what started it has closed since: it stays where it was
            return app[p.Id] = name;
        }
        foreach (var p in all) Of(p, 0);
        // An app can go by the name of a process that has closed. Then what is left stands on its own.
        _was = all.ToDictionary(p => (p.Id, p.Born), p => app[p.Id]);
        var open = all.Where(p => windows.Contains(p.Id)).Select(p => app[p.Id]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return app.ToDictionary(x => x.Key, x => (x.Value, open.Contains(x.Value) ? AppKind.App : Core.Contains(x.Value) ? AppKind.Windows : AppKind.Background));
    }

    /// Whether a program with a window is only the face of the one that started it: LeagueClientUx of LeagueClient, or Spotify of SpotifyLauncher when that shows no window.
    public static bool Helper(string name, string starter, bool starterShows)
    {
        static string Plain(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        string a = Plain(name), b = Plain(starter); if (a == b) return true;
        return b.Length >= 4 && a.StartsWith(b, StringComparison.Ordinal) || !starterShows && a.Length >= 4 && b.StartsWith(a, StringComparison.Ordinal);
    }

    // ---- windows ----

    /// The processes with a normal window: one that would get a button on the taskbar, also when it is minimized or on another desktop.
    public static HashSet<long> Windowed(HashSet<long>? small = null)
    {
        var all = new HashSet<long>(); var kind = new StringBuilder(64);
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            long style = GetWindowLong(h, -20); bool must = (style & 0x40000) != 0; // "always on the taskbar"
            if (GetWindowTextLength(h) == 0) return true; bool minor = !must && ((style & 0x80) != 0 || GetWindow(h, 4) != IntPtr.Zero); if (minor && small == null) return true;
            kind.Clear(); GetClassName(h, kind, 64); string c = kind.ToString(); bool store = c is "ApplicationFrameWindow" or "Windows.UI.Core.CoreWindow";
            if (DwmGetWindowAttribute(h, 14, out int hidden, 4) == 0 && hidden != 0 && (store || hidden != 2)) return true; // a store app keeps a hidden window after it is closed
            if (c == "ApplicationFrameWindow") h = FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null); // the frame belongs to Windows, the app is inside
            if (h != IntPtr.Zero) { GetWindowThreadProcessId(h, out uint pid); (minor ? small! : all).Add(pid); }
            return true;
        }, IntPtr.Zero);
        return all;
    }
    delegate bool Each(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int which);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint which);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string? title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int which, out int v, int size);

    // ---- the list ----

    /// One row per app with everything it started. Open, it shows its programs, and a program with several processes opens again. A search opens an app down to what was found.
    /// "open" gets a row's key and whether the search wants it open.
    public static List<Proc> Nest(IReadOnlyList<Proc> all, AppKind? only, string find, Func<string, bool, bool> open, Func<Proc, IComparable> by, bool up, out (int Apps, int Processes) found)
    {
        find = find.Trim(); bool Named(string n) => WindowsParts.Named(n, find);
        List<(Proc Row, List<Proc> Hits, bool Whole)> Sorted(IEnumerable<(Proc Row, List<Proc> Hits, bool Whole)> l) => (up ? l.OrderBy(x => by(x.Row)) : l.OrderByDescending(x => by(x.Row))).ThenBy(x => x.Row.Born).ThenBy(x => x.Row.Id).ToList(); // equal ones keep still
        // One row for several processes, with the face of the oldest one that carries the name.
        static Proc Row(List<Proc> l, string name, string key, int depth) => ProcList.Total(l, l.Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).DefaultIfEmpty(l[0]).MinBy(p => (p.Born, p.Id))!) with { Key = key, Depth = depth, Fold = Fold.Closed };
        IEnumerable<(Proc, List<Proc>, bool)> Groups(IEnumerable<Proc> l, Func<Proc, string> name, string at, int depth, bool wholly)
        {
            foreach (var g in l.GroupBy(name, StringComparer.OrdinalIgnoreCase))
            {
                var its = g.ToList(); bool whole = wholly || Named(g.Key); var hits = whole ? its : its.Where(p => Named(p.Name) || p.Id.ToString() == find).ToList();
                if (hits.Count > 0) yield return (Row(its, g.Key, at + g.Key.ToLowerInvariant(), depth), hits, whole);
            }
        }
        var apps = Sorted(Groups(all.Where(p => only == null || p.Kind == only), p => p.App == "" ? p.Name : p.App, "", 0, find == "")); found = (apps.Count, apps.Sum(a => a.Hits.Count));
        var rows = new List<Proc>();
        void Add((Proc Row, List<Proc> Hits, bool Whole) x, List<Proc> its)
        {
            bool on = x.Row.Count > 1 && open(x.Row.Key, !x.Whole); rows.Add(on ? x.Row with { Fold = Fold.Open } : x.Row); if (!on) return;
            int depth = x.Row.Depth + 1;
            if (its.All(p => p.Name.Equals(its[0].Name, StringComparison.OrdinalIgnoreCase))) rows.AddRange(Sorted(x.Hits.Select(p => (p with { Depth = depth }, x.Hits, true))).Select(p => p.Row));
            else foreach (var one in Sorted(Groups(its, p => p.Name, x.Row.Key + "/", depth, x.Whole))) Add(one, its.Where(p => p.Name.Equals(one.Row.Name, StringComparison.OrdinalIgnoreCase)).ToList());
        }
        var members = all.ToLookup(p => p.App == "" ? p.Name : p.App, StringComparer.OrdinalIgnoreCase);
        foreach (var a in apps) Add(a, members[a.Row.App == "" ? a.Row.Name : a.Row.App].ToList());
        return rows;
    }
}
