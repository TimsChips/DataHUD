using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DataHUD;

public sealed class Session
{
    public string App { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public double AvgFps { get; set; }
    public double? WorstLow { get; set; } // the single worst second
    public double? UsualLow { get; set; } // the middle of all seconds; missing in games saved before 1.0.3
    public double? MaxCpu { get; set; }
    public double? MaxGpu { get; set; }
    public string MainLimit { get; set => field = value ?? ""; } = "";
    public string? Background { get; set; }
    public List<string> Events { get; set => field = value?.Where(e => e != null).ToList() ?? new(); } = new(); // a damaged file can hold anything
    public Dictionary<string, int>? Limits { get; set; } // seconds spent under each headline; missing in games saved before 1.0.6
    public Dictionary<string, List<int>>? Stutters { get; set; } // the seconds of short hitches, by what went on at that moment; missing in games saved before 1.1.7
    public string? LowBy { get; set; } // who measured FPS and the slowest 1%: "hwinfo" or "own". The two differ when FPS is high and uneven
    public int? LoadWay { get; set; } // how CPU load was counted, see Logic.LoadWay; missing in games saved up to 1.2.3
    // What the play can be compared by, see Normal.cs. Model names only, and nothing when it isn't sure. All missing in games saved up to 1.2.3.
    public string? Card { get; set; }
    public string? Cpu { get; set; }
    public string? Size { get; set; } // of the game's window, which can be larger than what the game draws (DLSS, FSR)
    public double? GpuUse { get; set; } // the middle of all seconds, in percent
    public string? Driver { get; set; } // of the graphics card
    public string? Windows { get; set; }
    public string? Version { get; set; } // of DataHUD
    public string? Link { get; set; } // the fastest PCIe connection seen, such as "4 x16 of 5 x16"
    public Trail? Trail { get; set; } // how it went; missing in games saved before 1.0.6
}

/// Follows a game while it is in front, and saves one line of numbers per session. No video, sound or pictures.
/// A session starts after 10 s of real graphics load (or on request) and ends 2 minutes after the game was last in front.
public sealed class SessionLog
{
    public static bool IsGame(string app) => GameNames.IsGame(app);
    readonly string _file;
    readonly Dictionary<string, double> _others = new();
    int _seconds;
    int _warm, _drop, _fpsCount;
    string _candidate = "";
    double _fpsSum;
    readonly SortedDictionary<int, int> _lows = new(); // how many seconds each slowest-1% FPS was seen
    int _lowCount; int[] _by = new int[3];
    DateTime _lastHot, _lastDrop; Stutters _stutters = new();

    public List<Session> Past { get; } = new();
    public Session? Current { get; private set; }

    /// Programs that are no games but work the PC hard. The same switch and Never list count for them.
    public HeavyLog Work { get; }
    public GameIcons Icons { get; }
    bool _keep = true;
    /// Whether games are saved. When off, a game is still followed, because game windows open with it, but nothing is written or listed.
    /// Turned on during a game, it counts from that moment.
    public bool Keep
    {
        get => _keep;
        set { if (value && !_keep && Current is { } c) { Current = null; Begin(c.App, c.End); } _keep = Work.Keep = value; }
    }
    readonly HashSet<string> _never = new(StringComparer.OrdinalIgnoreCase);
    /// Games that are never saved. Like with Keep, they are still followed.
    public IReadOnlyCollection<string> Never => _never;
    public bool IsNever(string app) => _never.Contains(app);
    /// Whether what is being played right now will be saved.
    public bool Saving => Current is { } c && _keep && !IsNever(c.App);
    /// Raised when Never changed, and when someone wants Keep on or off.
    /// What was saved of a game is deleted. Null is every game.
    public event Action<string?>? Forgotten;
    public event Action? NeverChanged; public event Action<bool>? KeepAsked;
    public void AskKeep(bool on) => KeepAsked?.Invoke(on);
    public void TakeNever(IEnumerable<string>? apps) { foreach (var a in apps ?? Array.Empty<string>()) if (!string.IsNullOrEmpty(a)) _never.Add(a); }
    /// Allowed again during a game, it counts from that moment.
    public void SetNever(string app, bool never)
    {
        if (app == "" || !(never ? _never.Add(app) : _never.Remove(app))) return;
        if (!never && Current is { } c && string.Equals(c.App, app, StringComparison.OrdinalIgnoreCase)) { Current = null; Begin(c.App, c.End); }
        NeverChanged?.Invoke();
    }
    /// Every game that was saved, is being played or is never saved, by name.
    public List<(string App, int Times, double Minutes)> Games()
    {
        var saved = Past.Where(s => !string.IsNullOrEmpty(s.App)).GroupBy(s => s.App, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (g.Count(), g.Sum(s => Math.Max(1, (s.End - s.Start).TotalMinutes))), StringComparer.OrdinalIgnoreCase);
        return saved.Keys.Concat(_never).Concat(Current is { } c ? new[] { c.App } : Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(a => a, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => saved.TryGetValue(a, out var x) ? (a, x.Item1, x.Item2) : (a, 0, 0.0)).ToList();
    }

    /// The game the user doesn't want saved this time. Cleared when it closes.
    public string Skipped { get; private set; } = "";
    public void Skip() { if (Current != null) { Skipped = Current.App; Current = null; _warm = 0; } }
    public void Forgive() => Skipped = "";

    public SessionLog(string folder)
    {
        _file = Path.Combine(folder, "sessions.jsonl"); Work = new HeavyLog(folder); Icons = new(folder, app => { lock (Past) return Past.Any(p => string.Equals(p.App, app, StringComparison.OrdinalIgnoreCase)); });
        try { if (!File.Exists(_file) && File.Exists(_file + ".new")) File.Move(_file + ".new", _file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // stopped halfway through Delete
        if (!File.Exists(_file)) return;
        foreach (var line in Lines(_file) ?? Array.Empty<string>())
            try { if (JsonSerializer.Deserialize<Session>(line) is { App.Length: > 0 } s) Past.Add(s); } catch (JsonException) { }
    }

    /// Adds one line. If the last one was cut off, by a full disk or a power cut, the new one starts below it, or both would be lost. Waits a second at most for a file in use.
    internal static bool Append(string file, string line)
    {
        for (int i = 0; ; i++)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!); using var f = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                bool cut = false; if (f.Length > 0) { f.Seek(-1, SeekOrigin.End); cut = f.ReadByte() != '\n'; }
                f.Seek(0, SeekOrigin.End); f.Write(System.Text.Encoding.UTF8.GetBytes((cut ? "\n" : "") + line + "\n")); return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i == 5) return false; System.Threading.Thread.Sleep(200); }
    }

    /// All lines of a file, or null when it stays locked, for example by a backup or a virus scan. Waits a second at most.
    internal static string[]? Lines(string file)
    {
        for (int i = 0; ; i++) try { return File.ReadAllLines(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i == 5) return null; System.Threading.Thread.Sleep(200); }
    }

    public void Add(Sample s, Verdict v, string app, DateTime now, IReadOnlyList<AppUse>? apps = null, bool fullScreen = false, bool plays = true)
    {
        if (Current != null && now - Current.End > TimeSpan.FromMinutes(2)) Finish();
        bool others = !string.IsNullOrEmpty(s.Drawing) && !string.Equals(s.Drawing, app, StringComparison.OrdinalIgnoreCase); // the FPS is that of another program, so it stays out
        if (Current == null)
        {
            // Light games barely load a fast card, so being full screen or saved before counts too.
            // When HWiNFO64 names the program that draws, no other one can be the game, unless it was saved as one before.
            bool game = plays && s.Fps > 0 && (!others || Past.Any(p => p.App == app)) && (s.GpuLoad >= 30 || fullScreen || Past.Any(p => p.App == app)) && !GameNames.NotGames.Contains(app) && app != Skipped;
            _warm = game && app == _candidate ? _warm + 1 : game ? 1 : 0;
            _candidate = app;
            if (_warm < 10) return;
            Begin(app, now);
        }
        if (app != Current!.App) return; // alt-tabbed: do not mix in desktop readings
        Record(others ? s with { Fps = null, FpsLow = null } : s, v, now, apps);
        Others(apps);
    }

    /// Finds which other app used the most CPU while the game ran.
    void Others(IReadOnlyList<AppUse>? apps)
    {
        if (apps == null || apps.Count == 0) return;
        _seconds++;
        foreach (var a in apps.Apps())
            if (a.Cpu > 0 && a.Name != Current!.App && a.Name != "DataHUD") _others[a.Name] = _others.GetValueOrDefault(a.Name) + a.Cpu;
        if (_others.Count == 0) return;
        var top = _others.MaxBy(x => x.Value);
        Current!.Background = top.Value / _seconds >= 3 ? $"{top.Key}, {top.Value / _seconds:0}% CPU" : null;
    }

    public void Begin(string app, DateTime now)
    {
        Finish(); Skipped = "";
        Current = new Session { App = app, Start = now, End = now, LoadWay = Logic.LoadWay }; _by = new int[3]; if (Saving) Icons.Take(app);
        _use.Clear(); _useCount = 0; _sizes.Clear(); if (Facts is { } ask) { var mine = Current; System.Threading.Tasks.Task.Run(() => { var f = ask(); (mine.Card, mine.Cpu, mine.Driver, mine.Windows, mine.Version) = (f.Card, f.Cpu, f.Driver, f.Windows, SelfUpdate.Mine); }); } // takes a moment, so not while the game waits
        _others.Clear(); _lows.Clear(); _stutters = new(); _lowCount = 0; _seconds = 0; _fpsSum = 0; _fpsCount = 0; _drop = 0; _lastHot = _lastDrop = default;
    }

    /// Who knows the parts of this PC, and the size of the window in front. Null in tests, which then save none of it.
    public Func<ThisPc.Is>? Facts { get; init; } public Func<string?>? Window { get; init; }
    /// HWiNFO64 measured, but didn't always say which program: some of it can be another one's. Good enough to show, not to share or to compare.
    public const string Unnamed = "unnamed";
    readonly SortedDictionary<int, int> _use = new(); int _useCount; readonly Dictionary<string, int> _sizes = new();
    void Remember(Session c, Sample s)
    {
        if (s.GpuLoad is { } g && double.IsFinite(g)) { int near = (int)Math.Round(Math.Clamp(g, 0, 100)); _use[near] = _use.GetValueOrDefault(near) + 1; int half = (++_useCount + 1) / 2; foreach (var (v, n) in _use) if ((half -= n) <= 0) { c.GpuUse = v; break; } }
        if (s.Link is { } k) c.Link = ThisPc.Faster(c.Link, k.Gen, k.Lanes, k.Most, k.MostLanes);
        if (Window?.Invoke() is { } size && (_sizes.Count < 50 || _sizes.ContainsKey(size))) { _sizes[size] = _sizes.GetValueOrDefault(size) + 1; c.Size = _sizes.MaxBy(x => x.Value).Key; } // the one it had longest
    }

    void Record(Sample s, Verdict v, DateTime now, IReadOnlyList<AppUse>? apps)
    {
        var c = Current!;
        c.End = now; Remember(c, s); (c.Trail ??= new()).Add(s.Fps, s.FpsLow, s.CpuTemp, s.GpuTemp);
        if (s.CpuTemp is { } ct) c.MaxCpu = Math.Max(c.MaxCpu ?? 0, ct);
        if (s.GpuTemp is { } gt) c.MaxGpu = Math.Max(c.MaxGpu ?? 0, gt);
        var limits = c.Limits ??= new(); if (limits.Count < 40 || limits.ContainsKey(v.Held)) limits[v.Held] = limits.GetValueOrDefault(v.Held) + 1;
        c.MainLimit = limits.MaxBy(x => x.Value).Key;

        if (v.Level == Level.Hot && now - _lastHot > TimeSpan.FromMinutes(1))
        {
            _lastHot = now; Note(now, $"{v.Title} (CPU {s.CpuTemp:0} °C, GPU {s.GpuTemp:0} °C)");
        }
        if (_stutters.Add(s, apps, c.UsualLow, c.App, now, c.Trail!.Seconds) || c.Stutters == null) c.Stutters = _stutters.Marks();
        if (s.Fps is not { } fps) return;
        if (_fpsCount >= 30)
        {
            // Three bad seconds in a row, compared with this session's average so far.
            _drop = fps < c.AvgFps * 0.6 ? _drop + 1 : 0;
            if (_drop == 3 && now - _lastDrop > TimeSpan.FromSeconds(30))
            {
                _lastDrop = now; Note(now, $"FPS Fell to {fps:0} (Average {c.AvgFps:0}){Plays.Meanwhile(v, apps, c.App)}");
            }
        }
        _fpsSum += fps; _fpsCount++; c.AvgFps = _fpsSum / _fpsCount;
        if (s.FpsLow is not { } low || !double.IsFinite(low)) return;
        if (s.LowBy != null) { _by[s.LowBy == "own" ? 1 : string.IsNullOrEmpty(s.Drawing) ? 2 : 0]++; double all = _by.Sum(); c.LowBy = _by[1] / all > .98 ? "own" : _by[0] / all > .98 ? "hwinfo" : _by[1] == 0 ? Unnamed : "mixed"; }
        c.WorstLow = Math.Min(c.WorstLow ?? low, low);
        int near = (int)Math.Round(Math.Clamp(low, 0, 5000)); _lows[near] = _lows.GetValueOrDefault(near) + 1; _lowCount++;
        int half = (_lowCount + 1) / 2; foreach (var (value, seconds) in _lows) if ((half -= seconds) <= 0) { c.UsualLow = value; break; }
    }

    /// Deletes every saved session, by way of the Recycle Bin. A game being played right now carries on.
    public bool Clear(bool recycle = true)
    {
        try
        {
            if (File.Exists(_file))
                if (recycle) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(_file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                else File.Delete(_file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return false; }
        lock (Past) Past.Clear(); Icons.Delete(null); Forgotten?.Invoke(null); return true;
    }

    /// Deletes what was saved of one game. The file is written again without it, and the old one goes to the Recycle Bin.
    public bool Delete(string app, bool recycle = true)
    {
        bool Its(string? a) => string.Equals(a, app, StringComparison.OrdinalIgnoreCase); string next = _file + ".new";
        try
        {
            if (File.Exists(_file))
            {
                File.WriteAllLines(next, File.ReadLines(_file).Where(line => { try { return !Its(JsonSerializer.Deserialize<Session>(line)?.App); } catch (JsonException) { return true; } }));
                if (recycle) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(_file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); else File.Delete(_file);
                File.Move(next, _file);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { try { if (File.Exists(_file)) File.Delete(next); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } return false; }
        lock (Past) Past.RemoveAll(s => Its(s.App)); Icons.Delete(app); Forgotten?.Invoke(app); return true;
    }

    void Note(DateTime now, string text) { if (Current!.Events.Count < 100) Current.Events.Add($"{now:h:mm tt}  {text}"); }

    public void Finish()
    {
        var c = Current; Current = null; _warm = 0; if (c?.Stutters != null) c.Stutters = _stutters.Marks();
        if (c == null || !_keep || IsNever(c.App) || c.End - c.Start < TimeSpan.FromMinutes(1)) return;
        lock (Past) Past.Add(c); Icons.Keep(c.App);
        Append(_file, JsonSerializer.Serialize(c));
    }
}
