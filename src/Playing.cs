using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DataHUD;

/// Decides whether a program is a game. Drawing frames isn't enough: every app does that when something in its window changes.
/// Games that are known count at once: saved before, on our own list, in a game shop's folder, or known to Windows as a game. Any other program has to behave like one for a while.
public sealed class Playing
{
    static readonly ConcurrentDictionary<string, bool> Games = new(StringComparer.OrdinalIgnoreCase);
    /// Found to be a game since DataHUD was opened.
    public static bool Sure(string app) => app != "" && Games.ContainsKey(app);
    /// Only in tests.
    internal static void Forget() { Games.Clear(); Tools.Clear(); }
    public static void Remember(string app) { if (GameNames.IsGame(app)) Games[app] = true; }

    public const int Needs = 30; readonly Dictionary<string, int> _signs = new(StringComparer.OrdinalIgnoreCase), _asked = new(StringComparer.OrdinalIgnoreCase);

    /// Once a second for a program that is in front or fills a monitor. fps: what is measured now. its: whether that is this program's own, as far as anyone knows. gpu: what it uses of the graphics card, in percent.
    /// An unknown one has to draw steadily and work the graphics card for 30 seconds, or fill the screen while it draws for 10.
    /// A launcher only counts when it fills the screen, whatever is known about it, in case a game runs under such a name. Windows' own list of games has launchers in it too.
    public bool Look(string app, double? fps, bool its, double gpu, bool full, bool saved, Func<bool> listed)
    {
        if (!GameNames.IsGame(app)) return false; if (Sure(app)) return true; if (fps is not > 0) return false;
        bool launcher = Launcher(app), known = (its || full) && Listed(app, listed); if (Tools.ContainsKey(app)) return false;
        if (!launcher && (saved || known)) { Remember(app); return true; }
        int more = launcher && !full ? -1 : full && (its && fps >= 10 || gpu >= 20) ? 3 : its && fps >= 20 && gpu >= 20 ? 1 : -1;
        if (_signs.Count > 100) _signs.Clear(); int n = _signs[app] = Math.Max(0, (_signs.TryGetValue(app, out int had) ? had : 0) + more); if (n < Needs) return false;
        _signs.Remove(app); Remember(app); return true;
    }
    /// Looked up when a program is new, and twice more in case it was just starting.
    bool Listed(string app, Func<bool> listed) { if (_asked.Count > 200) _asked.Clear(); int n = _asked.TryGetValue(app, out int had) ? had : 0; if (n >= 3) return false; _asked[app] = n + 1; return listed(); }

    /// The folders the big shops put games in. Programs they also sell, such as Blender, are on the list of those that are no game.
    static readonly string[] Shops = { @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\XboxGames\", @"\GOG Games\", @"\GOG Galaxy\Games\", @"\EA Games\", @"\Origin Games\", @"\Ubisoft Game Launcher\games\", @"\Rockstar Games\", @"\Battlestate Games\", @"\Roblox\Versions\" };
    static readonly string[] Launchers = { @"\Epic Games\Launcher\", @"\Riot Client\", @"\Rockstar Games\Launcher\", @"\Rockstar Games\Social Club\" };
    public static bool InShop(string? path) => path != null && Shops.Any(s => path.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) && !Launchers.Any(s => path.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);

    /// A program that starts games, by its own name. They sit in the same folders as the games, draw busily, and there are too many for a list.
    public static bool Launcher(string app) => app.Contains("launcher", StringComparison.OrdinalIgnoreCase) && Titles.Of(app) == Titles.Other;
    /// The tools that come with the Unreal engine, such as its editor. Some games lie in that folder too: those end in "Shipping" or "Game", as Satisfactory does.
    public static bool Tool(string path) => path.IndexOf(@"\Engine\Binaries\", StringComparison.OrdinalIgnoreCase) >= 0 && Path.GetFileNameWithoutExtension(path) is var n && !n.EndsWith("Shipping", StringComparison.OrdinalIgnoreCase) && !n.EndsWith("Game", StringComparison.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, bool> Tools = new(StringComparer.OrdinalIgnoreCase);

    /// Whether a program is a known game: by our list, its folder, or the list Windows keeps for its Game Bar. Nothing of it is saved.
    public static bool Known(string app, uint pid)
    {
        if (Titles.Of(app) != Titles.Other) return true; string? path = PathOf(pid); if (path == null || !Path.GetFileNameWithoutExtension(path).Equals(app, StringComparison.OrdinalIgnoreCase)) return false; if (Tool(path)) { Tools[app] = true; return false; } if (InShop(path)) return true;
        try
        {
            using var games = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            foreach (var k in games?.GetSubKeyNames() ?? new string[0]) { using var g = games!.OpenSubKey(k); if (g?.GetValue("MatchedExeFullPath") is string f && f.Equals(path, StringComparison.OrdinalIgnoreCase)) return true; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return false;
    }
    static string? PathOf(uint pid)
    {
        var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
        try { var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; } finally { CloseHandle(h); }
    }
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int n);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    /// Takes out the frames of a program that is no game, so no page, chart or alert speaks of a game's frame rate then.
    public static void OnlyGames(Sample s, bool game)
    {
        if (s.AllFps != null) s.AllFps = s.AllFps.Where(x => Sure(x.Name) || x.Name.LastIndexOf(' ') is > 0 and var i && int.TryParse(x.Name.Substring(i + 1), out _) && Sure(x.Name.Substring(0, i))).ToList();
        if (game) return; s.Fps = s.FpsLow = s.FpsLow01 = s.FrameMs = s.FrameMsHigh = s.CpuBusy = s.GpuBusy = null;
    }
}
