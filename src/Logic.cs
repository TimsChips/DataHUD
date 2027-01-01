using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// One second of readings. Null means "could not be read", never zero.
public record Sample
{
    public double? Fps, FpsLow, FpsLow01, FrameMs, FrameMsHigh, CpuBusy, GpuBusy;
    public double? GpuHotSpot, GpuMemTemp, RamTemp, BoardTemp, CpuFan, CaseFan, GpuFan, CpuPower, CpuPowerLimit, CpuTempLimit;
    public SortedDictionary<string, double> Drives = new(); // "C:" -> temperature
    public double? CpuTemp, CpuLoad, CpuClock, CpuCoreMax;
    public bool CpuThrottle, KnowsSlowing; // whether what is read can tell that the processor slows down. Without it, no is only a guess
    public double? GpuTemp, GpuLoad, GpuClock, GpuPower, GpuPowerLimit;
    public bool GpuThrottle;
    public double? RamUsed, RamTotal, VramUsed, VramTotal; // GB
    public double? Room, RoomTotal; // GB: what programs can still ask for, RAM and page file together
    public double? RoomMore; // GB: how much larger Windows can make the page file. Only known when little is left
    public double? DiskActive, DiskRate, NetDown, NetUp;    // %, MB/s, Mbps, Mbps
    public double? Ping, Router, Loss, GamePing; // ms, ms, %, ms
    public string? LowBy; // who measured the FPS: "hwinfo" or "own"
    public string? From; // where CPU temperature and FPS came from this time: "hwinfo", "own", "mixed" or nowhere
    public string Way = ""; public int WaySent, WayLost, WayMoves; // how the game's ping was found, for GamePings.cs
    public string Server = "", ServerOf = "", PingCity = ""; // what GamePing measures, and the game it belongs to
    public bool Hosting; // that game runs its match on this PC
    public double[] Guests = System.Array.Empty<double>(); // and the players' ping to it, if the game writes that down
    public bool InGame; // a game is open
    public bool Played; // that program is surely a game, and not just something that draws frames
    public NetStats? Net; public NetHealth? NetHealth, GameHealth, RouterHealth; // the last minute
    public bool PingOn;
    public bool HwinfoOk;
    public bool OwnHeat; // the CPU temperature is from DataHUD's own sensors
    public int TheirAge; // seconds since HWiNFO64 last renewed its readings
    public bool GameGone; // InGame only because a game that has closed is still followed for a while
    public (int Gen, int Lanes, int Most, int MostLanes)? Link; // the PCIe connection of an NVIDIA card, only now and then
    public double[]? Cores; // load of each CPU thread
    public string? Drawing; // the program the frame rate belongs to
    public List<(string Name, double Fps)>? AllFps; // every game that draws, from the own reader
    public string InFront = ""; // the program in front, from the own reader
    public string FrontGame = ""; // the game clicked last
    public string? App; public double AppCpu; // the app using the most CPU
}

public enum Level { Good, Info, Warn, High, Hot }

public record Verdict(Level Level, string Title, string Detail)
{
    /// How hot the hottest main part is: 0 cool, 1 warm, 2 hot, 3 overheating, and everything between.
    public double Heat { get; init; }
    /// What holds the PC back right now. Warm and hot don't, so then it is what lies under them.
    public string Held { get => field ?? Title; init; }
}

/// A clock speed. Windows says 0 for one second now and then, about once an hour, and a running processor never stands still: so that is no reading.
/// For that one second the last speed stays, or lists would lose a row and get it back. After that it is unknown.
public sealed class ClockSpeed
{
    double? _last; bool _again;
    public double? Next(double? now)
    {
        if (now is > 0 && double.IsFinite(now.Value)) { _again = false; return _last = now; }
        if (_again) _last = null; _again = true; return _last;
    }
}

public static class Logic
{
    /// How CPU load is counted, everywhere: the share of the time the processor was busy, as Task Manager on current Windows 11 and HWiNFO64's "Total CPU Usage" do. Task Manager on older Windows still counts boost.
    /// "% Processor Utility" also counts boost, so it reads higher and can pass 100%. DataHUD used that up to 1.2.3.
    public const string LoadCounter = "% Processor Time";
    /// Saved with every game, so numbers counted in another way are never compared. Games from before have none.
    public const int LoadWay = 2;
    /// A megabyte as Windows counts it, in Task Manager and Explorer.
    public const double MB = 1048576;

    /// HWiNFO64 lists up to a dozen CPU temperatures. This picks the main one: Tctl/Tdie on AMD, Package on Intel. Both follow the hottest spot, and the processor slows itself down by them, so the heat warnings need them.
    /// Ryzen Master is said to be closer to CPU Die (average), a few degrees lower; AMD doesn't say. Lower goes first, 99 is none of them.
    /// Not used: CCD and single cores (part of the chip), Core Max on newer chips, and the socket sensor on the motherboard, which is slow and reads lower.
    public static int CpuTempRank(string label) =>
        label.StartsWith("CPU (Tctl/Tdie)", System.StringComparison.Ordinal) ? 0 : label.StartsWith("CPU (Tdie)", System.StringComparison.Ordinal) ? 1 : label.StartsWith("CPU Die (average)", System.StringComparison.Ordinal) ? 2
        : label.StartsWith("CPU Package", System.StringComparison.Ordinal) ? 3 : label == "Core Max" ? 4 : 99;

    /// What was going on in one reading, in the order of the event lanes. The limits follow the same rules as the headline.
    public static Level[] Events(Sample s)
    {
        Level If(bool on, Level l = Level.Warn) => on ? l : Level.Good;
        var heat = new[] { HeatLevel(s.CpuTemp, CpuWarm, CpuHot), HeatLevel(s.GpuTemp, GpuWarm, GpuHot), HeatLevel(s.GpuMemTemp, VramWarm, VramHot), If(s.CpuThrottle || s.GpuThrottle, Level.Hot) }.Max();
        double gpu = s.GpuLoad ?? 0;
        return new[]
        {
            heat, If(s.CpuLoad >= 90 || s.CpuCoreMax >= 90 && gpu >= 25), If(gpu >= 93 || gpu >= 60 && s.GpuBusy / s.FrameMs >= 0.9, Level.Info),
            If(s.RamUsed / s.RamTotal >= 0.92 || s.VramUsed / s.VramTotal >= 0.95), If(s.DiskActive >= 95),
            If(s.Fps > 0 && s.FrameMsHigh >= s.FrameMs * 2.5 && s.FrameMsHigh - s.FrameMs >= 8, Level.High), If(s.Ping >= Math.Max(80, 3 * (s.Net?.Average ?? 0)), Level.High)
        };
    }

    /// The events of every reading. Heat and limits go by the middle of five seconds, so they don't flicker. Stutter and ping stay exact.
    public static List<Level[]> Story(IReadOnlyList<Sample> h)
    {
        var raw = h.Select(Events).ToList();
        var o = new List<Level[]>(raw.Count); var near = new Level[5];
        for (int i = 0; i < raw.Count; i++)
        {
            var e = (Level[])raw[i].Clone(); int from = Math.Max(0, i - 2), n = Math.Min(raw.Count - 1, i + 2) - from + 1;
            for (int k = 0; k <= 4; k++) { for (int j = 0; j < n; j++) near[j] = raw[from + j][k]; Array.Sort(near, 0, n); e[k] = near[(n - 1) / 2]; }
            o.Add(e);
        }
        return o;
    }

    /// The top of a chart whose spikes matter: the highest reading, unless a rare one would flatten all the others.
    public static double Ceiling(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return 10;
        var o = v.Order().ToList(); return Math.Min(o[^1], Math.Max(o[(int)((o.Count - 1) * 0.98)] * 1.5, o[o.Count / 2] * 5));
    }

    /// For long spans: each group of readings gets the level most of it had, so a crowded lane shows how much instead of one solid bar.
    /// Stutter and ping are single moments, so they keep their worst.
    public static List<Level[]> Settle(List<Level[]> story, int step, int start)
    {
        if (step < 2) return story;
        for (int i = 0; i < story.Count;)
        {
            int n = Math.Min(step - (start + i) % step, story.Count - i); var group = story.GetRange(i, n);
            var one = Enumerable.Range(0, story[i].Length).Select(k => { var v = group.Select(e => e[k]).Order().ToList(); return k > 4 ? v[^1] : v[(n - 1) / 2]; }).ToArray();
            for (int k = 0; k < n; k++) story[i + k] = one; i += n;
        }
        return story;
    }

    /// The most common name in each stretch of readings, repeated for all of it.
    public static List<string?> Busiest(IReadOnlyList<string?> apps, int stretch)
    {
        var o = new List<string?>(); int first = apps.Count % stretch;
        for (int i = 0; i < apps.Count;) { int n = i == 0 && first > 0 ? first : stretch; var top = apps.Skip(i).Take(n).GroupBy(a => a).OrderByDescending(g => g.Count()).First().Key; for (int k = 0; k < n; k++) o.Add(top); i += n; }
        return o;
    }

    // The words of the Glance view.
    public static (string, Level) HeatWord(double? t, double warm, double hot) => t == null ? ("Not Read", Level.Good) : HeatLevel(t, warm, hot) switch { Level.Hot => ("Too Hot", Level.Hot), Level.High => ("Hot", Level.High), Level.Warn => ("Warm, Fine for Now", Level.Warn), _ => ("Nice and Cool", Level.Good) };
    /// No FPS says nothing about a game: one is open, or nothing here reads FPS.
    public static bool NoFpsRead(Sample s) => s.Fps is not > 0 && (s.InGame && !s.GameGone || !s.HwinfoOk);
    public static (string, Level) FpsWord(double? fps, double? low, bool unread = false) => fps is not > 0 ? (unread ? "Not Read" : "No Game Open", Level.Good) : fps < 30 ? ("Choppy", Level.High) : low < fps * 0.35 ? ("Fast, with Some Hitches", Level.Warn) : fps < 55 ? ("Playable", Level.Warn) : fps < 100 ? ("Smooth", Level.Good) : ("Very Smooth", Level.Good);
    public static (string, Level) RamWord(double? full, bool tight = false) => tight ? ("Little Left to Hand Out, Close Some Apps", Level.High) : full == null ? ("Not Read", Level.Good) : full >= 0.92 ? ("Nearly Full, Close Some Apps", Level.High) : full >= 0.75 ? ("Getting Full", Level.Warn) : ("Plenty Free", Level.Good);
    /// "PresentMon [RuneLite.exe]" becomes "RuneLite".
    public static string? DrawnBy(string sensor)
    {
        int a = sensor.IndexOf('['), b = sensor.LastIndexOf(']'); if (a < 0 || b <= a + 1) return null;
        string n = sensor[(a + 1)..b]; return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n;
    }

    /// The FPS on the strip, and whose they are. HWiNFO64 measures one program and can stay with the first when two games are open. The other game then gets no number instead of a wrong one.
    public static (bool Right, string Tip) StripFps(Sample s)
    {
        static string Short(string game) => System.Text.RegularExpressions.Regex.Replace(game, "-(Win64|WinGDK)-Shipping$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (s.AllFps is { Count: > 0 } all)
        {
            bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase); bool Behind(string n) => s.InFront != "" && !Is(n, s.InFront); var show = all.OrderByDescending(x => Is(x.Name, s.Drawing ?? "")).Take(4).ToList();
            return (true, string.Join("\n", show.Select(x => $"{Short(x.Name)}: {x.Fps:0}{(Behind(x.Name) ? ", in the background" : Is(x.Name, s.Drawing ?? "") && s.FpsLow is { } l0 ? $", slowest 1%: {l0:0}" : "")}")) + (show.Any(x => Behind(x.Name)) ? "\n\nMany games slow down when you tab out." : ""));
        }
        if (s.Fps is not > 0) return (true, NoFpsRead(s) ? "FPS: no reading" : "FPS: no game open"); if (s.Drawing is not { Length: > 0 } of) return (true, "Frames per second");
        string line = $"{Short(of)}: {s.Fps:0}{(s.FpsLow is { } l ? $", slowest 1%: {l:0}" : "")}";
        return s.FrontGame == "" || s.FrontGame.Equals(of, StringComparison.OrdinalIgnoreCase) ? (true, line)
            : (false, $"{line}\n{Short(s.FrontGame)}: not measured, HWiNFO64 is watching {Short(of)}");
    }

    /// What each number on the strip says when pointed at: itself, and one or two things that belong to it. What isn't known is left out.
    public static List<(string Id, string Tip)> StripTips(Sample s)
    {
        static string Lines(params string?[] l) => string.Join("\n", l.Where(x => x != null)); string? Heat(string name, double? t, double hot) => t is { } x ? $"{name} temperature: {x:0} °C\nToo hot from {hot:0} °C" : $"{name} temperature: no reading";
        string? Room(double? used, double? all) => used is { } u && all is > 0 and var a ? $"Free: {Math.Max(0, a - u):0.0} GB" : null; string Used(string name, double? used, double? all) => used is { } u && all is > 0 and var a ? $"{name}: {u:0.0} of {a:0} GB used" : $"{name}: no reading";
        return new()
        {
            ("CPU", Heat("CPU", s.CpuTemp, CpuHot)!), ("GPU", Heat("GPU", s.GpuTemp, GpuHot)!),
            ("CPU %", Lines(s.CpuLoad is { } c ? $"CPU load: {c:0}%" : "CPU load: no reading", s.CpuClock is > 0 and var g ? $"Speed: {g:0.00} GHz" : null, string.IsNullOrEmpty(s.App) ? null : $"Busiest app: {s.App}, {s.AppCpu:0}%")),
            ("GPU %", Lines(s.GpuLoad is { } l ? $"GPU load: {l:0}%" : "GPU load: no reading", s.VramTotal is > 0 && s.VramUsed != null ? Used("Video memory", s.VramUsed, s.VramTotal) : null, s.GpuPower is { } w ? $"Power: {w:0} W" : null)),
            ("RAM", Lines(Used("RAM", s.RamUsed, s.RamTotal), Room(s.RamUsed, s.RamTotal))), ("VRAM", Lines(Used("Video memory", s.VramUsed, s.VramTotal), Room(s.VramUsed, s.VramTotal))),
        };
    }

    /// What a monitor is set to, and what it can do at this resolution only when that is more. Windows says 59 for 59.94.
    public static string Refresh(string name, int now, int best)
    {
        static int Whole(int hz) => hz + 1 is 24 or 30 or 60 or 75 or 120 or 144 or 165 or 180 or 240 or 360 ? hz + 1 : hz;
        (now, best) = (Whole(now), Whole(best)); return $"{name}: {now} Hz{(best > 0 ? $"\tmax {Math.Max(now, best)} Hz" : "")}"; // what follows the tab is shown on the right, in gray
    }

    /// The ping on the strip. In a game, a number is only ever the game's own. When its server can't be found, the strip says how the internet is doing in a word, in small letters and light, so it steps back until something is wrong:
    /// a number there was lower than the one in the game, and people took it for a wrong ping. While pings get lost or jump, the label says so. The label never starts with that word: "36 DROPS" reads like 36 of them.
    public static (string Value, string Label, string Tip, bool Bad) StripPing(Sample s)
    {
        var h = s.NetHealth ?? new(s.Ping != null ? "Stable" : "", 0, 0, 0, s.Ping); double? ms = s.Ping ?? (h.Word == "Down" ? null : h.Last);
        string net = $"Internet ping: {(ms is { } p ? $"{p:0} ms" : "no answer")}, to {(s.PingCity == "" ? "a server close to you" : $"a server in or near {s.PingCity}")}";
        string where = !h.Bad ? "" : s.RouterHealth is not { Word: not "" } r ? "" : r.Bad ? "\nYour router has trouble too: check your Wi-Fi or cable." : "\nYour router is fine, so it's probably your provider.";
        string more = h.Bad ? "\n\n" + Trouble(h) + where : "";
        // No internet at all is something else than a few lost pings. A game that still answers, such as one on the home network, keeps its number.
        if (h.Word == "Down" && (s.GamePing == null || s.GameHealth?.Word == "Down"))
            return (Offline, "INTERNET", "No internet right now" + (s.RouterHealth is not { Word: not "" } home ? "" : home.Bad ? "\nYour PC can't reach your router: check the cable or Wi-Fi." : "\nYour router is fine, so it's probably your provider.") + "\n\nYour ping comes back by itself.", true);
        // Both pings come first, each with its full name: the strip has room for one, and the two are easily mixed up.
        if (s.GamePing is { } g)
        {
            bool bad = s.GameHealth?.Bad == true;
            string why = !bad ? more : "\n\n" + Trouble(s.GameHealth!) + (h.Bad ? "\nYour internet has trouble too." + where : "\nYour internet is fine, so it's probably the game's server.");
            return ($"{g:0}", bad ? Notice(s.GameHealth!) : "PING", $"Game ping: {g:0} ms, {(s.Server == "" ? $"measured by {s.ServerOf} itself" : $"to the server {s.ServerOf} is on")}\n{net}{why}{(s.Server == "" ? "" : $"\n\nServer: {s.Server}")}", bad);
        }
        if (!s.Played || s.ServerOf == "") return (ms is { } i ? $"{i:0}" : "–", h.Bad ? Notice(h) : "PING", $"Game ping: no game open\n{net}{more}\n\nIn a game, this becomes the game's ping.\nIf a game hides it, you see how your internet is doing, such as Stable.", h.Bad);
        if (s.Hosting) return (h.Word == "" ? "–" : h.Word, "HOST", $"Game ping: none, your PC is the server\n{GuestPings(s.Guests)}{net}{more}\n\n• You have no delay\n• Others connect over your internet\n• {(h.Bad ? "They probably notice this too" : "Stable means your side is fine")}", h.Bad);
        return (h.Word == "" ? "–" : h.Word, "NET", $"Game ping: not shown\n{net}{more}\n\n{NoServer(s.ServerOf)}{(h.Word == "" || h.Bad ? "" : $"\n{h.Word} is about your internet, not the game.")}", h.Bad);
    }

    /// Each player's ping, or what is usual and the slowest when there are too many to read.
    static string GuestPings(double[] all)
    {
        if (all.Length == 0) return ""; if (all.Length <= 8) return $"{(all.Length == 1 ? "Player's" : "Players'")} ping to you: {string.Join(", ", all.Select(p => $"{p:0}"))} ms\n";
        var s = all.OrderBy(p => p).ToArray(); double middle = (s[(s.Length - 1) / 2] + s[s.Length / 2]) / 2;
        return FormattableString.Invariant($"Players: {all.Length:#,0}\nTheir ping to you: usually {middle:0} ms\nSlowest: {s[^1]:0} ms\n");
    }

    /// Why a game has no ping, as far as DataHUD knows. By the program's name; the second part is the game's own.
    enum Play { Alone, Found, Hides }
    static readonly Dictionary<string, (string Name, Play Is)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        // Without any online play of their own. Only games where that is certain.
        ["TESV"] = ("Skyrim", Play.Alone), ["SkyrimSE"] = ("Skyrim", Play.Alone), ["SkyrimVR"] = ("Skyrim VR", Play.Alone), ["Oblivion"] = ("Oblivion", Play.Alone), ["Fallout3"] = ("Fallout 3", Play.Alone), ["FalloutNV"] = ("Fallout: New Vegas", Play.Alone), ["Fallout4"] = ("Fallout 4", Play.Alone), ["Starfield"] = ("Starfield", Play.Alone),
        ["witcher3"] = ("The Witcher 3", Play.Alone), ["Cyberpunk2077"] = ("Cyberpunk 2077", Play.Alone), ["HogwartsLegacy"] = ("Hogwarts Legacy", Play.Alone), ["hollow_knight"] = ("Hollow Knight", Play.Alone), ["Hollow Knight Silksong"] = ("Hollow Knight: Silksong", Play.Alone), ["Hades"] = ("Hades", Play.Alone), ["Hades2"] = ("Hades II", Play.Alone), ["Balatro"] = ("Balatro", Play.Alone),
        // Their server is found during a match, so without one there is most likely no match.
        ["RocketLeague"] = ("Rocket League", Play.Found), ["FortniteClient-Win64-Shipping"] = ("Fortnite", Play.Found), ["EscapeFromTarkov"] = ("Escape from Tarkov", Play.Found), ["valheim"] = ("Valheim", Play.Found), ["enshrouded"] = ("Enshrouded", Play.Found), ["SlayTheSpire2"] = ("Slay the Spire 2", Play.Found), ["League of Legends"] = ("League of Legends", Play.Found),
        // Online, but no other program can see where.
        ["VALORANT-Win64-Shipping"] = ("Valorant", Play.Hides), ["Marvel-Win64-Shipping"] = ("Marvel Rivals", Play.Hides), ["r5apex"] = ("Apex Legends", Play.Hides), ["r5apex_dx12"] = ("Apex Legends", Play.Hides), ["cs2"] = ("Counter-Strike 2", Play.Hides), ["Overwatch"] = ("Overwatch", Play.Hides),
    };
    /// Never says for certain that someone plays alone when it is only likely.
    public static string NoServer(string game) => !Known.TryGetValue(game, out var k) ? "No game server found. You may be playing alone,\nor the game doesn't show its server." : k.Is switch
    {
        Play.Alone => $"{k.Name} is a single-player game,\nso there's no server to ping.",
        Play.Hides => $"{k.Name} keeps its server hidden from other programs.\nThe game itself may show your ping.",
        _ => k.Name == "Rocket League" ? "No match server right now. You're probably\nin Free Play, training or a menu." : $"No {k.Name} server right now. You're probably\nin a menu or playing alone.",
    };
    public const string Offline = "Offline";
    static string Notice(NetHealth h) => h.Word == "Spikes" ? "PING SPIKES" : "PING LOSS";
    static string Trouble(NetHealth h) => h.Word == "Down" ? "No answer in the last few seconds." : h.Word == "Drops" ? $"{h.Lost} of the last {h.Of} pings got lost, so games can freeze or jump." : $"{h.Spikes} of the last {h.Of} pings were slow, so games can stutter.";

    /// Keeps the games in the order they were used, latest first. The ping belongs to the first one that is open.
    /// Clicking into a game puts it first. One that is only seen, full screen on another monitor or drawing frames, goes last, so it can't take over.
    public static void LastUsed(List<string> games, string front, params string[] seen)
    {
        if (front != "") { games.Remove(front); games.Insert(0, front); }
        foreach (var g in seen) if (g != "" && !games.Contains(g)) games.Add(g);
        while (games.Count > 4) games.RemoveAt(4);
    }

    /// Older versions saved "off" for everyone, so only an old "on" counts as a choice.
    public static bool? Chosen(bool? now, bool old) => now ?? (old ? true : null);

    /// The monitors that show the numbers, out of the connected ones, main one first. When every connected one is turned off,
    /// for example after unplugging the others, the main one shows them, so they never just vanish.
    public static List<string> ShowOn(IReadOnlyList<string> all, bool every, ICollection<string> off)
    {
        var on = every ? all.Where(m => !off.Contains(m)).ToList() : new List<string>();
        return on.Count > 0 ? on : all.Take(1).ToList();
    }

    /// One click on a monitor in the menu. While hidden, it brings the numbers back on just that one. Turning off the last one hides them and remembers it.
    public static (bool Show, List<string> Off) PickMonitor(IReadOnlyList<string> all, bool shown, bool every, ICollection<string> off, string id)
    {
        var on = ShowOn(all, every, off); bool show = true;
        if (!shown) on = new() { id }; else if (!on.Contains(id)) on.Add(id); else if (on.Count > 1) on.Remove(id); else show = false;
        return (show, off.Where(m => !all.Contains(m)).Concat(all.Where(m => !on.Contains(m))).ToList()); // one that isn't connected now keeps its choice
    }

    /// The numbers were dragged to another monitor: they leave the one they came from, and are never on one twice.
    public static List<string> MoveMonitor(IReadOnlyList<string> all, bool every, ICollection<string> off, string from, string to)
    {
        var on = ShowOn(all, every, off); on.Remove(from); if (!on.Contains(to)) on.Add(to);
        return off.Where(m => !all.Contains(m)).Concat(all.Where(m => !on.Contains(m))).ToList();
    }

    /// Years behind: a whole number older, like 6.40 when 8.70 is out. Such a version doesn't know newer hardware.
    public static bool FarBehind(string? have, string? newest) => Major(have) is { } a && Major(newest) is { } b && a < b;
    static int? Major(string? v) => int.TryParse((v ?? "").Trim().Split('.', ',', '-', ' ')[0], out var n) ? n : null;

    /// What people call their monitors, from where they stand in Windows' display settings. Counted from the left when two would get the same name.
    public static List<string> MonitorNames(IReadOnlyList<System.Drawing.Rectangle> all)
    {
        string[]? Line(Func<System.Drawing.Rectangle, int> from, Func<System.Drawing.Rectangle, int> to, string[] names)
        {
            var o = Enumerable.Range(0, all.Count).OrderBy(i => from(all[i])).ToList(); for (int i = 1; i < o.Count; i++) if (from(all[o[i]]) < to(all[o[i - 1]])) return null;
            var r = new string[all.Count]; for (int i = 0; i < o.Count; i++) r[o[i]] = names[i == 0 ? 0 : i == o.Count - 1 ? 2 : 1] + " Monitor"; return r;
        }
        var said = all.Count is 2 or 3 ? Line(r => r.Left, r => r.Right, new[] { "Left", "Middle", "Right" }) ?? Line(r => r.Top, r => r.Bottom, new[] { "Top", "Middle", "Bottom" }) : null;
        if (said != null) return said.ToList();
        // Any other arrangement: which third of the whole each one's middle is in.
        string Third(Func<System.Drawing.Rectangle, double> mid, double least, string low, string high, System.Drawing.Rectangle r)
        {
            double a = all.Min(mid), b = all.Max(mid); if (b - a < least) return ""; double x = (mid(r) - a) / (b - a); return x < 1 / 3.0 ? low : x > 2 / 3.0 ? high : "Middle";
        }
        var at = all.Select(r => (Third(q => q.Top + q.Height / 2.0, all.Count == 0 ? 0 : all.Min(q => q.Height) / 2.0, "Top", "Bottom", r) + " " + Third(q => q.Left + q.Width / 2.0, all.Min(q => q.Width) / 2.0, "Left", "Right", r)).Trim().Replace("Middle Middle", "Middle") + " Monitor").ToList();
        if (all.Count > 1 && at.Distinct().Count() == at.Count) return at;
        var order = Enumerable.Range(0, all.Count).OrderBy(i => all[i].Left).ThenBy(i => all[i].Top).ToList(); return all.Select((_, i) => $"Monitor {order.IndexOf(i) + 1} from Left").ToList();
    }

    /// The order to list them in: the top row first, each row from the left.
    public static List<int> MonitorOrder(IReadOnlyList<System.Drawing.Rectangle> all)
    {
        var names = MonitorNames(all); return Enumerable.Range(0, all.Count).OrderBy(i => names[i].StartsWith("Top", StringComparison.Ordinal) ? 0 : names[i].StartsWith("Bottom", StringComparison.Ordinal) ? 2 : 1).ThenBy(i => all[i].Left).ThenBy(i => all[i].Top).ToList();
    }

    /// Whether numbers dropped here go on the taskbar. Not while a game lies over it: nobody sees a taskbar there, and the corner belongs to the game.
    public static bool DropsOnBar(bool game, (double L, double T, double R, double B) bar, double x, double y) => !game && (Tall(bar.R - bar.L, bar.B - bar.T) ? x >= bar.L && x <= bar.R : y >= bar.T && y <= bar.B);
    /// Where their top left corner can be, with a little space to the edges of the screen over a game, and beside the taskbar otherwise.
    public static (double L, double T, double R, double B) Reach(bool game, (double L, double T, double R, double B) screen, (double L, double T, double R, double B) work, double k, double w, double h)
    {
        var a = game ? screen : work; double gap = 8 * k; return (a.L + gap, a.T + gap, a.R - gap - w, a.B - gap - h);
    }
    /// One side of a place: a share of the way from lo to hi, or right on the edge of the screen behind that space, before lo or past hi.
    public static double Side(double share, double lo, double hi, double gap) => share == Spot.Past ? hi + gap : share == Spot.Before ? lo - gap : lo + share * (hi - lo);

    /// The place for numbers that are dragged over a game. Near a corner, the middle of an edge or where the taskbar lies behind the game they rest a little away from the edge; pushed on, they go right onto it. Anywhere else they stay where they are.
    /// x and y are their top left corner as the mouse has it, room is Reach. bar: the taskbar behind the game lies at the top (-1), the bottom (1) or elsewhere (0), clock is their usual place on it, and inBar whether the mouse is there.
    public static (Spot Spot, double X, double Y) Snap(double x, double y, (double L, double T, double R, double B) room, double gap, int bar, double? clock, bool inBar, double near)
    {
        double Rest(double v, double lo, double hi, bool middle) => v >= hi + gap * 0.75 ? Spot.Past : v <= lo - gap * 0.75 ? Spot.Before : Share(Math.Clamp(v, lo, Math.Max(lo, hi)), lo, hi, near, middle);
        double sx = Rest(x, room.L, room.R, true), sy = Rest(y, room.T, room.B, sx is not (> 0 and < 1));
        if (inBar && bar != 0 && sy is > 0 and < 1) sy = bar > 0 ? 1 : 0;
        if (clock is { } c && Math.Abs(x - c) <= near && Math.Abs(x - c) < Math.Abs(x - room.R) && (bar > 0 ? sy >= 1 : bar < 0 && sy <= 0)) sx = Math.Clamp(Math.Round((c - room.L) / Math.Max(1, room.R - room.L), 4), 0, 1);
        return (new(false, sx, sy), Side(sx, room.L, room.R, gap), Side(sy, room.T, room.B, gap));
    }

    /// Where the numbers go while the taskbar is in a layer above them: right beside it, on the side of the screen's middle, and otherwise where they would be on it.
    /// open is what would lie over them there, such as Start: they move along the taskbar to the nearer side of it that has room.
    public static (double X, double Y) OffBar((double L, double T, double R, double B) bar, (double L, double T, double R, double B) screen, double x, double y, double w, double h, double gap, (double L, double T, double R, double B)? open = null)
    {
        bool tall = Tall(bar.R - bar.L, bar.B - bar.T);
        if (tall) x = bar.L + bar.R < screen.L + screen.R ? bar.R + gap : bar.L - w - gap; else y = bar.T + bar.B < screen.T + screen.B ? bar.B + gap : bar.T - h - gap;
        if (open is not { } o || x >= o.R || x + w <= o.L || y >= o.B || y + h <= o.T) return (x, y);
        double Past(double at, double size, double from, double to, double lo, double hi)
        {
            double before = from - size - gap, after = to + gap; bool can = before >= lo, may = after + size <= hi;
            return can && (!may || at - before <= after - at) ? before : may ? after : at; // no room on either side: they stay behind it
        }
        return tall ? (x, Past(y, h, o.T, o.B, screen.T, screen.B)) : (Past(x, w, o.L, o.R, screen.L, screen.R), y);
    }

    /// The game whose taskbar came up over it, for as long as only Windows' own parts, such as Start, or DataHUD are in front. Zero once another program is, or when the game is gone.
    /// Between two presses of the Windows key nothing at all can be in front for a moment. That changes nothing.
    public static IntPtr Behind(IntPtr was, IntPtr covers, bool shellInFront, bool stillThere) => covers != IntPtr.Zero ? covers : shellInFront && stillThere ? was : IntPtr.Zero;
    /// The parts of Windows that come up over a game without taking its place. The desktop isn't one: with that in front, the game is out of sight.
    public static bool IsShell(string window) => window is "" or "Windows.UI.Core.CoreWindow" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow";
    /// Where the numbers of a game show while the taskbar is up over it: just clear of the taskbar when they would touch it, and otherwise exactly where they are.
    public static (double X, double Y) Clear((double L, double T, double R, double B) bar, (double L, double T, double R, double B) screen, double x, double y, double w, double h, double gap, (double L, double T, double R, double B)? open = null) =>
        x >= bar.R || x + w <= bar.L || y >= bar.B || y + h <= bar.T ? (x, y) : OffBar(bar, screen, x, y, w, h, gap, open);
    /// Whether numbers that were moved off the taskbar are pulled away from it, and not just slid along it. moved is how far they were moved across it, pull how far the mouse went that way.
    public static bool Loose(double moved, double pull, double near) => moved != 0 && pull * Math.Sign(moved) > near;

    /// Whether the numbers stay while something full screen covers the taskbar. The user's own choice counts first.
    /// Without one they stay over games when there is no second monitor to see them on. Hidden numbers never show there.
    public static bool StaysOver(bool? chosen, int monitors, bool game, bool hidden) => !hidden && (chosen ?? (monitors == 1 && game));
    /// Whether a drag has ended without the strip hearing of it. A game can take the mouse and keep the release to itself, and the strip would wait for it forever.
    public static bool DragOver(long quietMs, bool held) => !held && quietMs > 1000;
    public static (string, Level) PingWord(double? ms, string health) => health == "Down" || ms == null && health == "" ? ("No Answer", Level.High) : health == "Drops" ? ("Dropping Out", Level.High) : health == "Spikes" ? ("Jumping Around", Level.Warn) : ms == null ? ("Fine", Level.Good) : ms < 40 ? ("Fast", Level.Good) : ms < 90 ? ("Fine", Level.Good) : ("Slow", Level.Warn);

    /// A chart scale with round numbers that fits lo to hi closely. It never covers less than `least`, so a small wobble can't look like a big jump.
    public static (double Min, double Max) Fit(double lo, double hi, int lines, double least, bool zero = false)
    {
        int gaps = lines - 1; if (zero) lo = 0;
        for (double ten = 0.01; ; ten *= 10)
            foreach (double unit in new[] { 1, 2, 2.5, 5 })
            {
                double step = unit * ten; if (step * gaps < least) continue;
                double grid = step >= 10 ? step / 2 : step, min = Math.Floor(lo / grid) * grid;
                if (min + step * gaps >= hi) { while (!zero && min - grid >= 0 && min + step * gaps - hi > lo - min + grid) min -= grid; return (min, min + step * gaps); }
            }
    }

    /// The scale of a small graph. Percent starts at zero and stops at 25, 50 or 100. The rest zoom in on what is in view, but not so far that a tiny change fills the graph.
    public static (double Min, double Max) Zoom(double lo, double hi, string unit)
    {
        if (unit == "%") return (0, hi > 45 ? Math.Max(100, hi) : hi > 22 ? 50 : 25);
        if (lo < hi * 0.5 || hi <= 0) return (Math.Min(0, lo), hi <= 0 ? 1 : hi * 1.15); // it really does go up and down a lot
        double mid = (lo + hi) / 2, half = Math.Max(unit.StartsWith('°') ? 6 : mid * 0.08, (hi - lo) * 0.6); return (mid - half, mid + half);
    }

    /// Takes the stair steps out of a sensor that only reports whole numbers, by averaging each reading with its neighbors.
    public static List<double?> Smooth(IReadOnlyList<double?> v)
    {
        var o = new List<double?>(v.Count);
        for (int i = 0; i < v.Count; i++)
        {
            if (v[i] == null) { o.Add(null); continue; }
            double sum = 0, weight = 0; for (int k = -3; k <= 3; k++) if (i + k >= 0 && i + k < v.Count && v[i + k] is { } x) { int w = 4 - Math.Abs(k); sum += x * w; weight += w; }
            o.Add(sum / weight);
        }
        return o;
    }

    /// The panel can't fade further than this, so nobody loses it.
    public const int LeastSolid = 40;
    public static int Solid(int percent) => Math.Clamp(percent, LeastSolid, 100);

    /// How strong the glow over hidden numbers is. Softer once nothing has been warm for ten minutes, full again as soon as something is.
    public static double Glow(double coolMinutes) => coolMinutes >= 10 ? 0.6 : 1;

    /// How far along a stretch something was dropped, from 0 to 1. Close to an end, or the middle of the screen, counts as exactly there.
    public static double Share(double at, double from, double to, double near, bool middle)
        => to <= from || to - at <= near ? 1 : at - from <= near ? 0 : middle && Math.Abs(at - (from + to) / 2) <= near ? 0.5 : Math.Round((at - from) / (to - from), 4);

    /// The first free stretch of taskbar wide enough for the strip, or null when there is none.
    public static double? Gap(double from, double to, double width, IEnumerable<(double L, double R)> taken)
    {
        foreach (var (l, r) in taken.Where(t => t.R > from).OrderBy(t => t.L)) { if (Math.Min(l, to) - from >= width) return from; from = Math.Max(from, r + 6); }
        return to - from >= width ? from : null;
    }

    /// Which numbers make room first when the taskbar is full. The user's own come after these, and the two temperatures go last: only when they would sit on top of other buttons. The dot and the "+6" are left then.
    static readonly string[] Spare = { "DOWN", "DRIVE", "VRAM", "LOW", "RAM", "CPU %", "GPU %", "PING" };

    /// The numbers to tuck away so the rest fits. "more" is what the small "+2" takes.
    public static HashSet<string> Tuck(IReadOnlyList<(string Id, double W)> items, double room, double more)
    {
        var gone = new HashSet<string>(); double all = items.Sum(i => i.W); if (all <= room) return gone;
        all += more; int Rank(string id) => id == "CPU" ? 99 : id == "GPU" ? 98 : id == "FPS" ? 50 : Array.IndexOf(Spare, id) is >= 0 and var n ? n : 20;
        foreach (var (id, w) in items.OrderBy(i => Rank(i.Id))) { if (all <= room) break; gone.Add(id); all -= w; }
        return gone;
    }

    /// Room on the taskbar left of "right", up to the last button there.
    public static double Room(double from, double right, IEnumerable<(double L, double R)> taken) => right - taken.Where(t => t.L < right && t.R <= right + 12).Select(t => t.R).Append(from).Max();

    /// Windows' accessibility layer counts in real pixels. Windows hands an app scaled ones on a monitor whose scale differs from the main one. The taskbar is known both ways, so it is the ruler.
    public static double Scaled(double x, double realL, double realR, double l, double r) => realR <= realL ? x : l + (x - realL) * (r - l) / (realR - realL);

    /// Whether FPS has something to say. Windows' own desktop and apps draw frames too, sometimes over 100 a second, and that is no game.
    public static bool ShowsFps(double? fps, bool game, string? drawing = null) => fps > 0 && game && (drawing is null or "" || GameNames.IsGame(drawing));

    /// Where the strip has to end: at the clock, or at the weather and news button when Windows shows that next to the clock.
    /// Only the side it is on counts. Comparing it with the icons by the clock went wrong by a fraction of a pixel, or while icons were still loading after signing in.
    public static double End(double right, double middle, (double L, double R)? weather) => Beside(weather, middle) is { } w ? Math.Min(right, w.L) : right;

    /// The same on the other monitors, where the clock is only known from a list of icons. Windows can list some there that nobody sees, left of the weather, so there the weather decides.
    public static double EndBeside(double right, double middle, (double L, double R)? weather) => Beside(weather, middle) is { } w ? w.L : right;

    /// The weather, if it is on the clock's half of the taskbar. With the app buttons in the middle, Windows puts it at the other end.
    static (double L, double R)? Beside((double L, double R)? weather, double middle) => weather is { } w && (w.L + w.R) / 2 > middle ? w : null;

    /// Whether a taskbar button is the weather and news. Its name is known, but a later Windows may change it, so a button that is no app and sits right next to the clock counts too.
    public static bool IsWeather(string id, string kind, double gap, double height) => id == "WidgetsButton" || id.Contains("Widget") || kind.Contains("Widget")
        || gap >= -height && gap < height / 2 && !kind.Contains("TaskListButton") && !id.StartsWith("Appid", StringComparison.Ordinal) && !id.Contains("verflow") && !kind.Contains("verflow") && id is not ("StartButton" or "SearchButton" or "TaskViewButton" or "SystemTrayIcon" or "");

    /// The weather button without a long empty stretch at its left end, which Windows can count in. Its picture may not be listed, so there is always room left for one.
    public static (double L, double R) Filled((double L, double R) button, IEnumerable<(double L, double R)> inside, double height)
    {
        var seen = inside.Where(i => i.R - i.L > 1 && i.L >= button.L - 1 && i.R <= button.R + 1 && i.R - i.L < (button.R - button.L) * 0.95).ToList();
        return seen.Count > 0 && seen.Min(i => i.L) is var first && first - button.L > height * 1.5 ? (first - height * 1.2, button.R) : button;
    }

    /// A taskbar on the left or right side of the screen. Windows 11 26H2 has them again.
    public static bool Tall(double w, double h) => h > w;

    /// A maximized window with the title bar and frame of Windows. Full-screen games and videos have neither.
    public static bool JustMaximized(bool zoomed, long style) => zoomed && (style & 0xC40000) == 0xC40000;

    /// An auto-hidden taskbar keeps a sliver on its monitor. The rest lies outside, which can be on top of a monitor next to it.
    public static bool Tucked(System.Drawing.Rectangle bar, System.Drawing.Rectangle screen) { var on = System.Drawing.Rectangle.Intersect(bar, screen); return (long)on.Width * on.Height * 2 < (long)bar.Width * bar.Height; }

    /// Where the panel opens: in the right corner (null), the Left one, or by the Numbers. The corner is the one at the taskbar, and it is given up only when the numbers themselves are there.
    public static (double X, double Y) Opens(string? where, (double X, double Y, double W, double H) room, (double X, double Y, double W, double H) strip, double w, double h)
    {
        if (where == "Numbers") return Beside(room, strip, w, h);
        bool above = strip.Y + strip.H <= room.Y; double x = where == "Left" ? room.X + 12 : Math.Max(room.X, room.X + room.W - w - 12), y = above ? room.Y + 12 : Math.Max(room.Y, room.Y + room.H - h - 12);
        return x < strip.X + strip.W && x + w > strip.X && y < strip.Y + strip.H && y + h > strip.Y ? Beside(room, strip, w, h) : (x, y);
    }
    public static readonly (string? Id, string Name)[] Corners = { (null, "Right Corner"), ("Left", "Left Corner"), ("Numbers", "By the Numbers") };

    /// Where the panel opens so it doesn't cover the strip: above or below it, or next to it when there is no room.
    public static (double X, double Y) Beside((double X, double Y, double W, double H) room, (double X, double Y, double W, double H) strip, double w, double h)
    {
        double left = room.X + 12, right = room.X + room.W - w - 12, top = room.Y + 12, bottom = Math.Max(room.Y, room.Y + room.H - h - 12), end = strip.Y + strip.H;
        double x = Math.Max(left, Math.Min(right, strip.X + strip.W / 2 - w / 2)); bool high = strip.Y + strip.H / 2 < room.Y + room.H / 2;
        double level = Math.Max(top, Math.Min(bottom, strip.Y + strip.H / 2 - h / 2));
        if (strip.X + strip.W <= room.X) return (left, level); if (strip.X >= room.X + room.W) return (right, level); // the taskbar is at the side
        if (end <= room.Y || strip.Y >= room.Y + room.H) return (x, high ? top : bottom); // the strip is on the taskbar
        if (high && end + 8 + h + 12 <= room.Y + room.H) return (x, end + 8);
        if (!high && strip.Y - 8 - h >= top) return (x, strip.Y - 8 - h);
        double before = strip.X - 8 - w, after = strip.X + strip.W + 8;
        return (before >= left ? before : after <= right ? after : x, high ? Math.Min(top, bottom) : bottom);
    }

    /// How big a window of its own can be dragged, compared with the panel.
    /// Where an extra window goes: at its own place when that monitor is there, or else on the closest one, all of it in reach. at is its top right corner, as the user left it; that is never changed here.
    public static (int Screen, int X, int Y) OwnPlace((int Right, int Top) at, int w, int h, IReadOnlyList<(System.Drawing.Rectangle Bounds, System.Drawing.Rectangle Work)> screens)
    {
        int x = at.Right - 20, y = at.Top + 20; long Far(System.Drawing.Rectangle b) { long dx = Math.Max(0, Math.Max(b.Left - x, x - b.Right + 1)), dy = Math.Max(0, Math.Max(b.Top - y, y - b.Bottom + 1)); return dx * dx + dy * dy; }
        int i = Enumerable.Range(0, screens.Count).MinBy(n => Far(screens[n].Bounds)); var a = screens[i].Work;
        return (i, Math.Clamp(at.Right - w, a.Left, Math.Max(a.Left, a.Right - w)), Math.Clamp(at.Top, a.Top, Math.Max(a.Top, a.Bottom - h)));
    }
    public static double WindowSize(double v) => double.IsFinite(v) ? Math.Clamp(v, 0.5, 1.6) : 1;

    /// Lines a window up with the screen or another window when it was let go close to it.
    public static (int X, int Y) Snap(System.Drawing.Rectangle w, IReadOnlyList<System.Drawing.Rectangle> others, System.Drawing.Rectangle room, int near = 16, int gap = 6)
    {
        var xs = new List<int> { room.Left, room.Right - w.Width }; var ys = new List<int> { room.Top, room.Bottom - w.Height };
        foreach (var o in others)
        {
            if (w.Top < o.Bottom + near && o.Top < w.Bottom + near) { xs.Add(o.Right + gap); xs.Add(o.Left - gap - w.Width); xs.Add(o.Left); xs.Add(o.Right - w.Width); }
            if (w.Left < o.Right + near && o.Left < w.Right + near) { ys.Add(o.Bottom + gap); ys.Add(o.Top - gap - w.Height); ys.Add(o.Top); ys.Add(o.Bottom - w.Height); }
        }
        int To(int v, List<int> all) { int best = all.MinBy(a => Math.Abs(a - v)); return Math.Abs(best - v) <= near ? best : v; }
        return (To(w.X, xs), To(w.Y, ys));
    }

    /// Where a new window or widget opens: in the upper left of the first screen that has room, or in the upper right when the numbers are in that corner. Further ones go below, then beside. It covers nothing in taken and no numbers. Each screen comes with the size the window has there.
    /// With all of them full it goes where it covers least, all of it on a screen, and never exactly onto another one unless it fills the screen.
    public static System.Drawing.Rectangle FreeSpot(IReadOnlyList<System.Drawing.Rectangle> taken, IReadOnlyList<System.Drawing.Rectangle> numbers, IReadOnlyList<(System.Drawing.Rectangle Room, System.Drawing.Size Size)> screens, int gap = 6)
    {
        var all = taken.Concat(numbers).ToList(); var full = new List<System.Drawing.Rectangle>();
        long Covers(System.Drawing.Rectangle s) => all.Sum(t => { var c = System.Drawing.Rectangle.Intersect(s, t); return (long)c.Width * c.Height; });
        foreach (var (r, size) in screens)
        {
            int w = Math.Min(size.Width, r.Width), h = Math.Min(size.Height, r.Height); bool right = numbers.Any(n => InUpperLeft(n, r)); int From(System.Drawing.Rectangle s) => right ? r.Right - s.Right : s.X - r.Left;
            var near = all.Where(t => t.IntersectsWith(r)).ToList(); var xs = near.SelectMany(t => new[] { t.Right + gap, t.Left - gap - w }).Append(right ? r.Right - w - 12 : r.Left + 12).Distinct(); var ys = near.SelectMany(t => new[] { t.Bottom + gap, t.Top - gap - h }).Append(r.Top + 12).Distinct().ToList();
            var here = (from x in xs from y in ys let s = new System.Drawing.Rectangle(x, y, w, h) where r.Contains(s) select s).ToList();
            var free = here.Where(s => !all.Any(t => t.IntersectsWith(s))).OrderBy(From).ThenBy(s => s.Y).ToList(); if (free.Count > 0) return free[0];
            for (int i = 0; i <= 12; i++) for (int j = 0; j <= 12; j++) here.Add(new(r.Left + (r.Width - w) * i / 12, r.Top + (r.Height - h) * j / 12, w, h));
            full.AddRange(here.OrderBy(From).ThenBy(s => s.Y));
        }
        return full.OrderBy(s => all.Any(t => Math.Abs(t.X - s.X) < 24 && Math.Abs(t.Y - s.Y) < 24)).ThenBy(Covers).FirstOrDefault(); // the earlier one of equals
    }
    /// Whether the numbers are in that corner of a screen, also when they are on a taskbar beside it.
    static bool InUpperLeft(System.Drawing.Rectangle n, System.Drawing.Rectangle r) => n.Width > 0 && n.Right > r.Left - 200 && n.Bottom > r.Top - 200 && n.Left < r.Left + r.Width / 3 && n.Top < r.Top + r.Height / 3;

    /// Where the strip sits, in pixels from its usual spot. It moves one pixel every three minutes, so nothing wears into an OLED screen.
    public static (int X, int Y) Drift(long minutes) => (minutes / 3 % 8) switch { 0 => (0, 0), 1 => (1, 0), 2 => (2, 0), 3 => (2, 1), 4 => (2, 2), 5 => (1, 2), 6 => (0, 2), _ => (0, 1) };

    /// The version in winget's answer. Its labels are translated, so this takes the first line whose value is only a version number.
    public static string? FindVersion(string answer) => System.Text.RegularExpressions.Regex.Match(answer, @"^\s*[^:\r\n]+:\s*(\d+(\.\d+)+)\s*$", System.Text.RegularExpressions.RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value : null;
    /// "8.60-6120" is shown as 8.60.
    public static string Short(string version) => version.Split('-', ' ')[0];
    public static bool Newer(string a, string b) => Version.TryParse(Short(a), out var x) && Version.TryParse(Short(b), out var y) && x > y;

    /// Sessions saved by older versions have "Is" and "Its" capitalized, and a few headlines with other words.
    public static string Tidy(string? title) => (title ?? "").Replace(" Is ", " is ").Replace(" Its ", " its ").Replace("GPU at Full Power", GpuFull).Replace("Almost No Memory Left to Hand Out", NoRoom);

    /// The temperature where this CPU slows itself down. The levels below are counted back from it.
    public static double CpuLimit = 95;
    /// True once the limit comes from the CPU itself. Until then it is the usual one for the model.
    public static bool LimitRead;
    static double _usual = 95, _seen; static int _same;
    static string LimitText => LimitRead ? Degrees.Say(CpuLimit) : $"about {Degrees.Say(CpuLimit)}";

    public static void StartLimit(string cpu) { CpuLimit = _usual = LimitFor(cpu); LimitRead = false; _seen = 0; _same = 0; }

    /// Works out the real limit from what HWiNFO shares, or null. AMD: the average temperature and what percentage of the limit it is.
    /// Intel: each core's temperature plus how far that core is from its limit.
    public static double? RealLimit(double? average, double? percent, IReadOnlyDictionary<string, double> temps, IReadOnlyDictionary<string, double> room)
    {
        double? limit = average > 20 && percent > 20 ? average / percent * 100 : null;
        var cores = room.Where(r => temps.ContainsKey(r.Key)).Select(r => temps[r.Key] + r.Value).OrderBy(x => x).ToList();
        if (limit == null && cores.Count > 0) limit = cores[cores.Count / 2];
        return limit is >= 60 and <= 115 ? Math.Round(limit.Value) : null;
    }

    /// Takes a new limit once it has been the same for five seconds. True when it changed.
    public static bool TakeLimit(double? limit)
    {
        if (limit is not { } l) return false;
        _same = l == _seen ? _same + 1 : 1; _seen = l;
        if (_same < 5 || LimitRead && l == CpuLimit) return false;
        CpuLimit = l; LimitRead = true; return true;
    }
    public sealed record Levels(double Warm, double Hot);

    /// A real reading. Broken sensors can report endless or absurd values.
    /// The processor's own speed in MHz as Windows wrote it down, or 0. Never trusts that it is a number.
    public static double BaseMhz() => Mhz(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", 0));
    public static double Mhz(object? v) => v is int n and > 0 ? n : 0;
    /// The Documents folder. Windows gives none when it is on a drive or server that is away.
    public static string Documents() => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) is { Length: > 0 } d ? d : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    /// Whether this can be the temperature of anything in a PC. A broken sensor can say thousands of degrees.
    public static bool Warmth(double v, string unit) => (unit.EndsWith("F", StringComparison.Ordinal) ? (v - 32) / 1.8 : v) is > -100 and < 300;
    public static bool Believable(double v) => double.IsFinite(v) && Math.Abs(v) < 1e13;

    /// The sizes to choose from, in percent, and the one a saved number stands for.
    public static readonly (string name, int size)[] TextSizes = { ("Standard", 100), ("Large", 115), ("Extra Large", 130) };
    public static int TextSize(int? saved) => TextSizes.MinBy(t => Math.Abs((long)t.size - (saved ?? 100))).size;

    /// Windows refuses longer texts on a tray icon.
    public static string TrayText(string s) => s.Length <= 127 ? s : s[..126] + "…";

    /// Parts whose levels can be set, in the order of the Heat tab.
    public static readonly string[] LevelNames = { "CPU", "GPU", "GPU Hot Spot", "Video Memory", "RAM", "Motherboard", "Drives" };

    /// The levels the user set, by those names. The rest stay automatic.
    public static Dictionary<string, Levels> Own = new();

    public static Levels Automatic(string part) => part switch
    {
        // A processor may run at its limit: AMD calls that normal under full load, and it slows down to stay there. Only above it something is wrong.
        // Someone who sets a lower limit in the BIOS runs right at it on purpose. The card's own limit where NVIDIA tells it.
        "CPU" => new(Math.Max(CpuLimit, _usual) - 15, Math.Max(CpuLimit, _usual) + Over), "GPU" => CardLimit is { } card ? new(card - 10, card) : new(78, 84), "GPU Hot Spot" or "Video Memory" => new(95, 105), "RAM" => new(65, 80), "Motherboard" => new(70, 85), _ => new(70, 80)
    };
    /// Readings swing a degree or two around the limit.
    const double Over = 3;
    /// The highest temperature the graphics card is made for, from its driver. Null when it doesn't say.
    public static double? CardLimit; public static double? Card(uint? most, uint? slows) => most is >= 70 and <= 110 ? most : slows is >= 72 and <= 112 ? slows - 2 : null;
    /// What each drive says about itself, and whether it is a hard disk, by its letters.
    public static Dictionary<string, (double? Warn, double? Critical, bool Disk)> DriveLimits = new();
    static Levels ForDrive(string letters)
    {
        DriveLimits.TryGetValue(letters, out var d); double hot = d.Warn is >= 45 and <= 110 ? d.Warn.Value : d.Critical is >= 50 and <= 115 ? d.Critical.Value - 5 : d.Disk ? 60 : 80; return new(hot - 10, hot);
    }
    /// Levels for a part. A drive has its own, unless someone set one for all drives.
    public static Levels LevelsFor(string part) { if (part.StartsWith("Drive ", StringComparison.Ordinal)) { if (Own.TryGetValue("Drives", out var all) && Sane(all.Warm, all.Hot)) return all; return ForDrive(part[6..]); } if (part.StartsWith("Drive ", StringComparison.Ordinal)) part = "Drives"; return Own.TryGetValue(part, out var l) && Sane(l.Warm, l.Hot) ? l : Automatic(part); }
    public static bool Sane(double warm, double hot) => warm >= 30 && hot <= 120 && hot - warm >= 2;

    public static double CpuWarm => LevelsFor("CPU").Warm;
    public static double CpuHot => LevelsFor("CPU").Hot;
    public static double GpuWarm => LevelsFor("GPU").Warm;
    public static double GpuHot => LevelsFor("GPU").Hot;
    public static double VramWarm => LevelsFor("Video Memory").Warm;
    public static double VramHot => LevelsFor("Video Memory").Hot;
    public static double DriveWarm => LevelsFor("Drives").Warm;
    public static double DriveHot => LevelsFor("Drives").Hot;
    public static double LimitFor(string cpu)
    {
        if (cpu.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return 100;
        if (System.Text.RegularExpressions.Regex.IsMatch(cpu, @"\b7\d{3}X3D")) return 89;
        if (System.Text.RegularExpressions.Regex.IsMatch(cpu, @"Ryzen \d (PRO )?(5600XT?|5\d{3}G[TE]?)\b")) return 95; // unlike the rest of the desktop 5000s
        return System.Text.RegularExpressions.Regex.IsMatch(cpu, @"Ryzen \d 5\d{3}(X|XT|X3D)?\b") ? 90 : 95;
    }

    /// Every part has a warm level and an overheating level; "running hot" starts halfway between them.
    public static double Halfway(double warm, double hot) => (warm + hot) / 2;
    public static Level HeatLevel(double? t, double warm, double hot) => t >= hot ? Level.Hot : t >= Halfway(warm, hot) ? Level.High : t >= warm ? Level.Warn : Level.Good;

    /// The same scale without steps. It starts to rise 5 degrees before warm.
    public static double HeatOf(double? t, double warm, double hot) => t is not { } x || x <= warm - 5 ? 0 : x < warm ? (x - warm + 5) / 5 : Math.Min(3, 1 + (x - warm) / (hot - warm) * 2);

    /// Names the app behind a CPU or RAM warning.
    public static Verdict Blame(Verdict v, IReadOnlyList<AppUse> apps)
    {
        apps = apps.Apps().ToList(); if (apps.Count == 0) return v;
        if (v.Title == "CPU at its Limit" && apps.MaxBy(a => a.Cpu) is { Cpu: >= 5 } c) return v with { Detail = $"Busiest app: {Name(c)}, {c.Cpu:0}% of the CPU." };
        if (v.Title is "CPU is Running Warm" or "CPU is Running Hot" or "CPU is Overheating" or "CPU is Throttling" or AtLimit && apps.MaxBy(a => a.Cpu) is { Cpu: >= 5 } h)
            return v with { Detail = $"{v.Detail} Busiest app: {Name(h)}, {h.Cpu:0}%." };
        if (v.Title == NoRoom && apps.MaxBy(a => a.Held) is { Held: > 0 } m) return v with { Detail = $"{v.Detail} Most: {Name(m)}, {m.Held:0.0} GB." };
        if (v.Title == "RAM is Nearly Full" && apps.MaxBy(a => a.Ram) is { } r) return v with { Detail = $"Biggest app: {Name(r)}, {r.Ram:0.0} GB." };
        return v;
    }

    public static bool IsGpu(string sensor) => sensor.StartsWith("GPU [", StringComparison.Ordinal) || sensor.StartsWith("dGPU [", StringComparison.Ordinal) || sensor.StartsWith("iGPU [", StringComparison.Ordinal);

    public static readonly string[] Parts = { "CPU", "GPU", "RAM", "Storage", "Network", "Board", "Game" };

    /// Whether a reading is about this part of the PC. Some are about two: the CPU fan is plugged into the motherboard.
    public static bool IsAbout(string part, uint type, string sensor, string label)
    {
        const StringComparison O = StringComparison.OrdinalIgnoreCase;
        bool cpu = sensor.StartsWith("CPU [", O), ram = sensor.StartsWith("Memory Timings", O) || sensor.Contains("DIMM", O) || label.StartsWith("Physical Memory", O) || label.StartsWith("Virtual Memory", O) || label.StartsWith("Page File", O);
        string home = IsGpu(sensor) ? "GPU" : cpu ? "CPU" : ram ? "RAM" : sensor.Contains("PresentMon", O) ? "Game" : sensor.StartsWith("Network", O) ? "Network"
            : sensor.StartsWith("S.M.A.R.T.", O) || sensor.StartsWith("Drive", O) ? "Storage" : "Board"; // anything unknown is found under Board
        if (home == part) return true;
        if (home == "CPU") return part == "RAM" && (label.Contains("DRAM", O) || label.Contains("Memory Controller", O));
        return home == "Board" && part == "CPU" && (label.StartsWith("CPU", O) || label.StartsWith("Vcore", O));
    }

    /// Long app names are cut, so the line always fits.
    static string Name(AppUse a) => a.Label.Length > 17 ? a.Label[..16].TrimEnd() + "…" : a.Label;

    static double? Avg(IEnumerable<double?> v)
    {
        var a = v.Where(x => x.HasValue).Select(x => x!.Value).ToList();
        return a.Count == 0 ? null : a.Average();
    }

    /// This PC should have a CPU temperature, and it has been away for a while although other readings come in. Set once a second.
    public static bool HeatGone;
    /// Judges the last few samples together, so a one-second spike does not flip the answer.
    public static Verdict Judge(IReadOnlyList<Sample> s)
    {
        var v = Decide(s);
        // Without HWiNFO there is no CPU temperature, so "running smoothly" would be a guess.
        if (v.Level is Level.Good or Level.Info && s.Count >= 5 && s.All(x => !x.HwinfoOk && x.CpuTemp == null)) v = new(Level.Warn, "Some Readings are Missing", "No CPU temperature or FPS is coming in.");
        // With the rest there, only the all-clear would be wrong. What holds the PC back is still said, and a game's history counts as before.
        else if (HeatGone && v.Level == Level.Good && s.Count >= 5 && s.All(x => x.CpuTemp == null)) v = new(Level.Warn, "Some Readings are Missing", "The CPU temperature isn't read, so overheating can't be noticed.") { Held = v.Title };
        double heat = v.Level == Level.Hot ? 3 : Math.Max(HeatOf(Avg(s.Select(x => x.CpuTemp)), CpuWarm, CpuHot), Math.Max(HeatOf(Avg(s.Select(x => x.GpuTemp)), GpuWarm, GpuHot), HeatOf(Avg(s.Select(x => x.GpuMemTemp)), VramWarm, VramHot)));
        return v with { Heat = heat, Held = v.Title.Contains("is Running ") ? Decide(s, false).Title : v.Held };
    }

    /// Windows has hardly anything left to hand out, and can't make its page file larger. A program that asks for more then can close by itself, also while some RAM is still free.
    public static bool Tight(Sample s) => s.Room is { } room && s.RoomTotal is > 0 and var all && s.RoomMore is var more && room + (more ?? 0) < Math.Max(1, (all + (more ?? 0)) * 0.03);
    public const string NoRoom = "Almost Out of Memory";

    public const string AtLimit = "CPU at its Temperature Limit", GpuFull = "GPU at its Limit";
    static double? _base; static double BaseGhz => _base ??= BaseMhz() / 1000;
    /// At its limit although it hardly works, or so slow that it falls below its normal speed: then the cooler isn't doing its job.
    public static string? BadCooling(double load, double? ghz, double normal) => load < 25 ? "although it isn't working hard" : load >= 50 && ghz is > 0 && normal > 0 && ghz < normal * 0.9 ? "and slower than its normal speed" : null;

    /// heat: also say when something is only warm or hot. Without it, what holds the PC back is found under that.
    static Verdict Decide(IReadOnlyList<Sample> s, bool heat = true)
    {
        if (s.Count == 0) return new(Level.Good, "Starting Up", "Collecting the first readings.");
        double? A(Func<Sample, double?> f) => Avg(s.Select(f));
        double? cpuT = A(x => x.CpuTemp), gpuT = A(x => x.GpuTemp);
        double gpu = A(x => x.GpuLoad) ?? 0, core = A(x => x.CpuCoreMax) ?? 0, cpu = A(x => x.CpuLoad) ?? 0;
        double ram = A(x => x.RamUsed / x.RamTotal * 100) ?? 0, vram = A(x => x.VramUsed / x.VramTotal * 100) ?? 0;
        double disk = A(x => x.DiskActive) ?? 0;
        double busy = A(x => x.GpuBusy / x.FrameMs * 100) ?? 0; // share of each frame the GPU spends working
        int half = s.Count / 2 + 1;

        if (s.Count(x => x.CpuThrottle) >= half)
            return new(Level.Hot, "CPU is Throttling", "Slowing itself down to cool off.");
        if (s.Count(x => x.GpuThrottle) >= half)
            return new(Level.Hot, "GPU is Throttling", "Slowing itself down to cool off.");
        if (cpuT >= CpuHot) return new(Level.Hot, "CPU is Overheating", Own.ContainsKey("CPU") ? $"{Degrees.Say(cpuT.Value)}, past the {Degrees.Say(CpuHot)} you set." : $"{Degrees.Say(cpuT.Value)}, above its limit of {LimitText}. Check its cooler.");
        bool atLimit = cpuT >= CpuLimit - 1; if (atLimit && BadCooling(cpu, A(x => x.CpuClock), BaseGhz) is { } bad) return new(Level.Hot, "CPU is Overheating", $"{Degrees.Say(cpuT!.Value)}, {bad}. Check its cooler.");
        if (gpuT >= GpuHot) return new(Level.Hot, "GPU is Overheating", $"{Degrees.Say(gpuT.Value)}. Check its fans and the airflow in the case.");
        if (A(x => x.GpuMemTemp) >= VramHot) return new(Level.Hot, "Video Memory is Overheating", "Check the graphics card's airflow.");
        if (s.Count(Tight) >= half) return new(Level.High, NoRoom, $"Apps have reserved {s[^1].RoomTotal - s[^1].Room:0.0} of {s[^1].RoomTotal:0.0} GB, some of it not in RAM. Close a few.");
        if (atLimit) return new(CpuLimit < _usual - Over ? Level.Warn : Level.High, AtLimit, $"{Degrees.Say(cpuT!.Value)}, as hot as it is made to run. It slows down a little to stay there.");
        if (heat && cpuT >= Halfway(CpuWarm, CpuHot)) return new(Level.High, "CPU is Running Hot", $"{Degrees.Say(cpuT.Value)}. Slows down at {LimitText}.");
        if (heat && gpuT >= Halfway(GpuWarm, GpuHot)) return new(Level.High, "GPU is Running Hot", $"{Degrees.Say(gpuT.Value)}. Check its fans and the airflow in the case.");
        if (heat) foreach (var d in s[^1].Drives.Keys)
            if (A(x => x.Drives.TryGetValue(d, out var t) ? t : null) >= LevelsFor("Drive " + d).Hot)
                return new(Level.High, $"Drive {d} is Running Hot", "It may slow down to cool off. Check its heatsink and airflow.");
        if (vram >= 95) return new(Level.Warn, "Video Memory is Full", "Lower texture quality to avoid stutter.");
        if (ram >= 92) return new(Level.Warn, "RAM is Nearly Full", "Close some apps to avoid stutter.");
        if (gpu >= 93 || (gpu >= 60 && busy >= 90)) return new(Level.Info, GpuFull, s.Any(x => x.InGame) ? "Normal in games. Lower the graphics settings for more FPS." : "The graphics card is fully busy.");
        if (cpu >= 90 || (core >= 90 && gpu >= 25))
            return new(Level.Warn, "CPU at its Limit", gpu >= 25 && s.Any(x => x.InGame) ? "The graphics card is waiting on the processor." : "The processor is fully busy.");
        if (disk >= 95) return new(Level.Warn, "Drive at its Limit", "A drive is constantly busy, so loading will be slow.");
        if (heat && cpuT >= CpuWarm) return new(Level.Warn, "CPU is Running Warm", $"{Degrees.Say(cpuT.Value)}. Fine for now.");
        if (heat && gpuT >= GpuWarm) return new(Level.Warn, "GPU is Running Warm", $"{Degrees.Say(gpuT.Value)}. Fine for now.");
        if (s[^1].Loss >= 3) return new(Level.Warn, "Unstable Connection", $"{s[^1].Loss:0}% of pings lost in the last 5 minutes.");
        return new(Level.Good, "Running Smoothly", (cpuT, gpuT) switch { (null, null) => "Nothing is holding it back. No temperatures are read.", (null, _) => "The GPU temperature is fine. The CPU's isn't read.", (_, null) => "The CPU temperature is fine.", _ => "Temperatures are fine." }); // only what was measured
    }
}

/// Where the numbers are. On the taskbar, X runs from its left end (0) to the clock (1). On the screen, X and Y run from corner to corner.
public readonly record struct Spot(bool OnBar, double X, double Y)
{
    public static readonly Spot Clock = new(true, 1, 0);
    /// Over a game: right on the edge of the screen, before the space that is usually kept there, or past it.
    public const double Before = -2, Past = 2;
    public static readonly (string Name, Spot At)[] Named =
    {
        ("By the Clock", Clock), ("Taskbar Left", new(true, 0, 0)),
        ("Top Left", new(false, 0, 0)), ("Top Center", new(false, 0.5, 0)), ("Top Right", new(false, 1, 0)),
        ("Bottom Left", new(false, 0, 1)), ("Bottom Center", new(false, 0.5, 1)), ("Bottom Right", new(false, 1, 1)),
    };
    public string Name { get { var me = this; return Named.FirstOrDefault(n => n.At == me).Name ?? "Your Own Spot"; } }

    /// As kept in the settings. Anything that makes no sense puts the numbers by the clock.
    public static Spot Read(string? s)
    {
        var a = (s ?? "").Split(' ');
        double? N(int i) => i < a.Length && double.TryParse(a[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) && (x is >= 0 and <= 1 || x is Before or Past && a[0] == "screen") ? x : null;
        return a[0] == "taskbar" && N(1) is { } b ? new(true, b, 0) : a[0] == "screen" && N(1) is { } x && N(2) is { } y ? new(false, x, y) : Clock;
    }
    public string Write() => FormattableString.Invariant(OnBar ? $"taskbar {X}" : (FormattableString)$"screen {X} {Y}");
}
