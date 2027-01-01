using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DataHUD;

/// Knows whether a game is being played, for windows that open only then. It starts with the session and lasts until the game itself closes, so looking at something else for a while changes nothing.
public sealed class GameWatch
{
    string _app = ""; int _missed;
    public bool On { get; private set; }

    /// Called every second with the game being followed, if any, the names of all running programs, and whether that game has a window, null when Windows does not tell.
    /// The window is the quicker sign: it goes first when a game closes, and the list is a few seconds old.
    public bool Look(string? session, IReadOnlySet<string> running, Func<string, bool?>? window = null)
    {
        if (session != null && session != _app) { _app = session; _missed = 0; }
        if (_app == "") return On;
        bool? seen = window?.Invoke(_app); if (seen == null && running.Count == 0) return On;
        if (seen ?? running.Contains(_app)) { _missed = 0; return On = true; }
        if (++_missed < (seen == null ? 3 : 2)) return On; // some games swap their window for another one
        On = false; if (session == null) _app = ""; // a game that restarts right away is still the same session
        return On;
    }

    /// Whether a program has a window, also a minimized one. Asked only during a game.
    public static bool? HasWindow(string app)
    {
        bool found = false, unsure = false; uint last = 0;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            GetWindowThreadProcessId(h, out uint pid); if (pid == last) return true; last = pid;
            if (AppMonitor.PathOf((int)pid) is not { } file) { unsure = true; return true; }
            found = Path.GetFileNameWithoutExtension(file).Equals(app, StringComparison.OrdinalIgnoreCase); return !found;
        }, IntPtr.Zero);
        return found ? true : unsure ? null : false;
    }
    /// Where its window is, in screen pixels, or null while it is minimized or can't be found.
    public static System.Drawing.Rectangle? WindowOf(string app)
    {
        System.Drawing.Rectangle? at = null;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h, out var r) || r.R - r.L < 200 || r.B - r.T < 200) return true; GetWindowThreadProcessId(h, out uint pid);
            if (AppMonitor.PathOf((int)pid) is { } file && Path.GetFileNameWithoutExtension(file).Equals(app, StringComparison.OrdinalIgnoreCase)) at = System.Drawing.Rectangle.FromLTRB(r.L, r.T, r.R, r.B); return at == null;
        }, IntPtr.Zero);
        return at;
    }
    struct Box4 { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box4 r);
    delegate bool Each(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
}
