using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DataHUD;

/// One strip for each taskbar. Follows monitors being plugged in or out, and Explorer restarting. What it knows about taskbars is in src/Bars.cs.
public sealed partial class Strips
{
    readonly List<Strip> _all = new(); readonly Settings _set; List<Cell> _cells = new(); Verdict _v = new(Level.Good, "", "");
    internal event Action<Strip>? Opened, MenuWanted; internal event Action? Toggled, Fixed;
    internal Strips(Settings set) { _set = set; LookTimer.Change(0, -1); }

    internal void Sync()
    {
        var bars = new[] { FindWindow("Shell_TrayWnd", null) }.Concat(Others()).Where(b => b != IntPtr.Zero).Select(b => (Bar: b, Id: Id(b))).Where(b => !_set.OffMonitors.Contains(b.Id)).ToList();
        if (bars.Count == 0 && FindWindow("Shell_TrayWnd", null) is var main && main != IntPtr.Zero && _set.OffMonitors.Count > 0 && !Monitors().Any(m => !_set.OffMonitors.Contains(m.Id))) bars.Add((main, Id(main))); // the only monitor left is one that was turned off
        foreach (var gone in _all.Where(s => !bars.Any(b => b.Bar == s.Bar && b.Id == s.Id)).ToList()) { _all.Remove(gone); gone.Dispose(); }
        foreach (var (bar, id) in bars.Where(b => _all.All(s => s.Bar != b.Bar)))
        {
            var s = new Strip(bar, id, IsMain(bar)); s.Opened += () => Opened?.Invoke(s); s.MenuWanted += () => MenuWanted?.Invoke(s); s.Toggled += () => Toggled?.Invoke(); s.Fixed += () => Fixed?.Invoke();
            s.Moved += x => { _set.Spots[id] = x; _set.Save(); }; _all.Add(s);
        }
        foreach (var s in _all) { s.Spot = _set.Spots.TryGetValue(s.Id, out var at) ? at : 1; s.OverGames = _set.OverGames ?? System.Windows.Forms.Screen.AllScreens.Length == 1; s.Update(_cells, _v, _set.Hidden); }
        _wantGaps = _all.Any(s => s.Spot == 0);
    }

    internal void Update(List<Cell> cells, Verdict v) { _cells = cells; _v = v; foreach (var s in _all) s.Update(cells, v, _set.Hidden); }
    internal (IntPtr Bar, Rectangle At) First()
    {
        var s = _all.FirstOrDefault(x => IsMain(x.Bar)) ?? _all.FirstOrDefault(); var bar = s?.Bar ?? FindWindow("Shell_TrayWnd", null);
        return (bar, s is { Shown_: true } ? s.Pixels : BarBounds(bar));
    }
    static Rectangle BarBounds(IntPtr bar) { if (!GetWindowRect(bar, out var r)) return default; var all = Rectangle.FromLTRB(r.L, r.T, r.R, r.B); return Logic.Tall(all.Width, all.Height) ? new(all.X, all.Bottom - 10, all.Width, 10) : new(all.Right - 10, all.Y, 10, all.Height); }
    internal static IntPtr Full() => FindWindowByName(null, "DataHUD strip");
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindowByName(string? c, string n);
}
