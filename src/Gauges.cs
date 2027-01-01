using System;
using System.Collections.Generic;
using System.Linq;
using Brush = System.Windows.Media.Brush;

namespace DataHUD;

/// What a widget says about a reading: the word below its number, and the level behind that word. Without a level it is a plain fact. Text takes the place of the number when a number would be wrong.
public readonly record struct Said(string Word, Level? Level, string? Text = null);

/// One reading a widget can follow. The words, limits and colors are those of the panel; nothing is judged here.
public sealed class Gauge
{
    public string Id { get; private init; } = ""; public string Name { get => Named?.Invoke() ?? field; private init; } = ""; public string Short { get => Named?.Invoke() ?? field; private init; } = ""; public string Unit { get; private init; } = "";
    Func<string>? Named { get; init; } // for an app, whose real name can be learned later
    public Brush Color { get; private init; } = Theme.Text;
    public Func<Sample, double?> Get { get; private init; } = _ => null;
    /// The last seconds, the newest last.
    public Func<IReadOnlyList<Sample>, Said> Say { get; private init; } = _ => default;
    /// How much of the ring a value fills. Null: up to a round number above the highest in view, as on the charts.
    public Func<double, Sample, double>? Share { get; private init; }
    /// Which earlier readings are of the same kind as this one. Null is all of them.
    public Func<Sample, Func<Sample, double?>>? Like { get; private init; }
    Func<IReadOnlyList<Sample>, bool> Here { get; init; } = _ => true;
    /// For one that shows something else in a game: what it is right now.
    Func<Sample, Gauge>? Turns { get; init; }
    public Gauge As(IReadOnlyList<Sample> h) => Turns == null ? this : Turns(h.Count == 0 ? new() : h[^1]);
    /// Small numbers with one decimal, as in the lists of apps.
    bool Fine { get; init; }
    public string Write(double v) => Unit == "°C" ? $"{Degrees.Show(v):0}" : Fine && v < 9.95 ? $"{v:0.0}" : $"{v:0}";

    // The same scale as the bars on the Heat tab: too hot is always at the same place.
    const double Cold = 20, HotAt = 0.85;
    static double Heat(double v, double hot) => (v - Cold) / (hot - Cold) * HotAt;
    static double? Lately(IReadOnlyList<Sample> h, Func<Sample, double?> get) => h.TakeLast(5).Average(get); // like the headline and Glance
    static (string Id, double T)? Hottest(Sample s) { (string, double)? top = null; foreach (var (id, t) in s.Drives) if (top is not { } x || t > x.Item2) top = (id, t); return top; }
    static string Part(Sample s) => Hottest(s) is { } d ? "Drive " + d.Id : "Drives";
    static bool Hidden(Sample s) => s.GamePing == null && s.Played && s.ServerOf != ""; // the strip shows a word then, see Logic.StripPing

    static Gauge Temp(string id, string name, string little, Brush color, Func<Sample, string> part, Func<Sample, double?> get, bool listed = true) => new()
    {
        Id = id, Name = name, Short = little, Unit = "°C", Color = color, Get = get, Share = (v, s) => Heat(v, Logic.LevelsFor(part(s)).Hot), Here = h => Seen(h, get) || listed && Given.Kept != null && !Given.Never(get),
        Say = h => { if (get(h[^1]) == null) return new("Not Read", null); var l = Logic.LevelsFor(part(h[^1])); var (word, level) = Logic.HeatWord(Lately(h, get), l.Warm, l.Hot); return new(word, level); }
    };
    static bool Seen(IReadOnlyList<Sample> h, Func<Sample, double?> get) { for (int i = h.Count - 1; i >= 0; i--) if (get(h[i]) != null) return true; return false; }
    /// At its limit by the rule of the headline and the event lanes. Otherwise a fact about it.
    static Said Load(IReadOnlyList<Sample> h, Func<Sample, double?> get, int lane, string fact)
    {
        if (get(h[^1]) == null) return new("Not Read", null); var story = Logic.Story(h.TakeLast(5).ToList()); var level = story[story.Count / 2][lane]; return level == Level.Good ? new(fact, null) : new("At its Limit", level);
    }
    static Said Frames(IReadOnlyList<Sample> h, Func<Sample, double?> get)
    {
        var s = h[^1]; if (!Logic.StripFps(s).Right) return new("Not Measured", null, "–"); var (word, level) = Logic.FpsWord(s.Fps, s.FpsLow, Logic.NoFpsRead(s)); return get(s) == null ? new(s.Fps > 0 ? "Not Read" : word, null) : new(word, level);
    }
    /// The number of the strip, with its rule: in a game only ever the game's own ping, or a word about the internet.
    static Said Pings(IReadOnlyList<Sample> h)
    {
        var s = h[^1]; if (!s.PingOn && s.Ping == null && s.GamePing == null) return new("Not Measured", null, "–");
        var p = Logic.StripPing(s); string health = (s.GamePing != null ? s.GameHealth : s.NetHealth)?.Word ?? ""; bool number = p.Value.Length > 0 && char.IsDigit(p.Value[0]);
        if (!number) return new(p.Label == "HOST" ? "You Host" : p.Label == "INTERNET" ? "No Internet" : p.Value == "–" ? "No Answer" : "Your Internet", p.Bad ? Logic.PingWord(null, health).Item2 : null, p.Value);
        var (word, level) = Logic.PingWord(double.Parse(p.Value), health); return new(word, level, p.Value);
    }

    /// The game's ping and the internet's never end up in one average.
    static Func<Sample, double?> SamePing(Sample now)
    {
        if (now.GamePing != null) return s => s.ServerOf == now.ServerOf ? s.GamePing : null;
        if (Hidden(now)) return _ => null; return s => s.Ping;
    }

    static double? Percent(double? used, double? all) => used is { } u && all is > 0 and var a ? u / a * 100 : null;
    static readonly Func<Sample, double?> Vram = s => Percent(s.VramUsed, s.VramTotal), Ram = s => Percent(s.RamUsed, s.RamTotal);

    public static readonly Gauge[] All =
    {
        Temp("CpuTemp", "CPU Temperature", "CPU Temp", Theme.Cpu, _ => "CPU", s => s.CpuTemp), Temp("GpuTemp", "GPU Temperature", "GPU Temp", Theme.Gpu, _ => "GPU", s => s.GpuTemp),
        Temp("GpuMemTemp", "Video Memory Temperature", "VRAM Temp", Theme.Gpu, _ => "Video Memory", s => s.GpuMemTemp), Temp("RamTemp", "RAM Temperature", "RAM Temp", Theme.Ram, _ => "RAM", s => s.RamTemp),
        Temp("Drive", "Hottest Drive", "Hottest Drive", Theme.Ram, Part, s => Hottest(s)?.T, false),
        new() { Id = "Fps", Name = "FPS", Short = "FPS", Color = Theme.Game, Get = s => s.Fps, Say = h => Frames(h, s => s.Fps) },
        new() { Id = "FpsLow", Name = "Slowest 1%", Short = "Slowest 1%", Unit = "FPS", Color = Theme.Game, Get = s => s.FpsLow, Say = h => Frames(h, s => s.FpsLow) },
        new() { Id = "Ping", Name = "Ping", Short = "Ping", Unit = "ms", Color = Theme.Accent, Get = s => s.GamePing ?? (Hidden(s) ? null : s.Ping), Say = Pings, Here = h => h.Count == 0 || h[^1].PingOn,
            Like = SamePing },
        new() { Id = "CpuLoad", Name = "CPU Load", Short = "CPU Load", Unit = "%", Color = Theme.Cpu, Get = s => s.CpuLoad, Share = (v, _) => v / 100, Say = h => Load(h, s => s.CpuLoad, 1, h[^1].CpuClock is > 0 and var g ? $"{g:0.00} GHz" : "") },
        new() { Id = "GpuLoad", Name = "GPU Load", Short = "GPU Load", Unit = "%", Color = Theme.Gpu, Get = s => s.GpuLoad, Share = (v, _) => v / 100, Say = h => Load(h, s => s.GpuLoad, 2, h[^1].GpuPower is { } w ? $"{w:0} W" : ""), Here = h => Seen(h, s => s.GpuLoad) },
        new() { Id = "Vram", Name = "Video Memory", Short = "VRAM", Unit = "%", Color = Theme.Gpu, Get = Vram, Share = (v, _) => v / 100, Here = h => Seen(h, Vram),
            Say = h => Vram(h[^1]) == null ? new("Not Read", null) : Lately(h, Vram) >= 95 ? new("Full", Level.Warn) : new($"{Math.Max(0, h[^1].VramTotal!.Value - h[^1].VramUsed!.Value):0.0} GB Free", null) },
        new() { Id = "Ram", Name = "RAM", Short = "RAM", Unit = "%", Color = Theme.Ram, Get = Ram, Share = (v, _) => v / 100, Say = h => { if (Ram(h[^1]) == null) return new("Not Read", null); var (word, level) = Logic.RamWord(Ram(h[^1]) / 100, Logic.Tight(h[^1])); return new(word, level); } },
        new() { Id = "Busiest", Name = "Busiest App", Short = "Busiest App", Unit = "%", Fine = true, Color = Theme.Cpu, Get = s => s.App == null ? null : s.AppCpu, Share = (v, _) => v / 100, Say = h => new(h[^1].App ?? "Not Read", null) },
    };

    /// FPS while a game is open, and RAM otherwise. Only in the set called Basics, and in the list only where it is chosen.
    public static readonly Gauge GameOrRam = new() { Id = "FpsOrRam", Name = "FPS in Games, Else RAM", Short = "RAM", Color = Theme.Ram, Turns = s => s.InGame ? Find("Fps") : Find("Ram") };

    /// An unknown name, such as one from a newer version, gives the first one.
    public static Gauge Find(string? id) => All.FirstOrDefault(g => g.Id == id) ?? (id == GameOrRam.Id ? GameOrRam : id?.StartsWith(AppMark, StringComparison.Ordinal) == true && id.Length > AppMark.Length ? Followed.GetValueOrDefault(id) ?? App(id) : All[0]);

    // ---- apps ----

    const string AppMark = "app:"; static readonly Dictionary<string, Gauge> Followed = new();
    /// The CPU use of an app in the last hour, one number a second. Only apps on a widget have it.
    List<float>? _trail; bool _closed; float _now = float.NaN;
    public bool IsApp => Id.StartsWith(AppMark, StringComparison.Ordinal);
    public static string OfApp(string program) => AppMark + program;
    static Gauge App(string id)
    {
        string program = id[AppMark.Length..]; Gauge me = null!;
        return me = new() { Id = id, Named = () => AppMonitor.Met(program)?.label ?? program, Unit = "%", Fine = true, Color = Theme.Cpu, Share = (v, _) => v / 100, Say = _ => me._trail == null ? new("Starting Up", null) : me._closed ? new("Not Open", null) : float.IsNaN(me._now) ? new("Not Read", null) : new("of the CPU", null) };
    }
    /// Once a second, with the apps DataHUD has read anyway and what the open widgets follow. An app no widget shows anymore is forgotten.
    public static void Follow(IReadOnlyList<AppUse> apps, IEnumerable<string> ids, int seconds)
    {
        var want = ids.Where(i => i.StartsWith(AppMark, StringComparison.Ordinal)).ToHashSet(); if (want.Count == 0 && Followed.Count == 0) return;
        foreach (var gone in Followed.Keys.Where(k => !want.Contains(k)).ToList()) Followed.Remove(gone);
        foreach (var id in want)
        {
            if (!Followed.TryGetValue(id, out var g)) Followed[id] = g = App(id); string program = id[AppMark.Length..]; var a = apps.FirstOrDefault(x => x.Name.Equals(program, StringComparison.OrdinalIgnoreCase));
            bool first = g._trail == null; g._trail ??= new(); g._closed = a == null && apps.Count > 0; g._now = a == null ? float.NaN : (float)Math.Clamp(a.Cpu, 0, 100);
            for (int i = 1; i < seconds && !first; i++) g._trail.Add(float.NaN); g._trail.Add(g._now); if (g._trail.Count > Reach.Longest) g._trail.RemoveRange(0, g._trail.Count - Reach.Longest);
            if (a != null && first && AppMonitor.Met(program) == null) Learn(program);
        }
    }
    /// The name people know it by, read from its file once.
    static void Learn(string program)
    {
        var all = System.Diagnostics.Process.GetProcessesByName(program); try { if (all.Length > 0) AppMonitor.Describe(program, AppMonitor.PathOf(all[0].Id)); } finally { foreach (var p in all) p.Dispose(); }
    }
    /// The apps that have a window right now, by name. Looked up only when someone opens the options.
    public static List<Gauge> Apps()
    {
        var l = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (long id in AppTree.Windowed())
            try { using var p = System.Diagnostics.Process.GetProcessById((int)id); string n = p.ProcessName; if (WindowsParts.IsPart(n) || !l.Add(n)) continue; if (AppMonitor.Met(n) == null) AppMonitor.Describe(n, AppMonitor.PathOf(id)); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // it closed in between
        return l.Select(n => Find(OfApp(n))).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    /// One second of the history, counted as h is.
    public double? At(IReadOnlyList<Sample> h, int i, Func<Sample, double?> get)
    {
        if (!IsApp) return get(h[i]); int k = i - h.Count + (_trail?.Count ?? 0); return _trail != null && k >= 0 && !float.IsNaN(_trail[k]) ? _trail[k] : null;
    }
    /// Those this PC has. One that worked before and stopped stays, as in the panel.
    public static List<Gauge> Offered(IReadOnlyList<Sample> h) => All.Where(g => g.Here(h)).ToList();

    /// The words of Glance are sentences. On a widget there is room for what matters in them.
    public static string Brief(string word) => word.EndsWith("Some Hitches", StringComparison.Ordinal) ? "Some Hitches" : word.StartsWith("Little Left", StringComparison.Ordinal) ? "Little Left" : word.Split(',')[0];

    /// What the strip says when its number is pointed at, or the same for readings it doesn't have.
    public string Tip(IReadOnlyList<Sample> h)
    {
        if (Turns != null) return As(h).Tip(h); if (h.Count == 0) return Name; var s = h[^1]; if (Id == "Busiest" || IsApp) return $"{(Id == "Busiest" ? $"Busiest app: {s.App ?? "no reading"}" : Name)}\n{(At(h, h.Count - 1, Get) is { } use ? $"{use:0.0}% of the CPU, all its processes together" : "Not open")}"; if (Id == "Ping") return s.PingOn ? Logic.StripPing(s).Tip : "Ping: not measured"; if (Id is "Fps" or "FpsLow") return Logic.StripFps(s).Tip;
        string? strip = Id switch { "CpuTemp" => "CPU", "GpuTemp" => "GPU", "CpuLoad" => "CPU %", "GpuLoad" => "GPU %", "Ram" => "RAM", "Vram" => "VRAM", _ => null };
        string words = strip != null ? Logic.StripTips(s).First(t => t.Id == strip).Tip : Get(s) is { } v ? $"{(Id == "Drive" ? Part(s) : Name)}: {v:0} °C\nToo hot from {Logic.LevelsFor(Id == "Drive" ? Part(s) : Id == "RamTemp" ? "RAM" : "Video Memory").Hot:0} °C" : Name + ": no reading";
        return Unit == "°C" && Say(h) is { Level: not null } said ? words + "\n" + said.Word : words;
    }
}

/// Everything a widget shows at one moment. Two that are equal look the same, so nothing has to be drawn again.
public readonly record struct Shown(string Text, string Unit, string Word, Level? Level, double Share, string Low, string Average, string High)
{
    static readonly List<double?> Read = new(); // one for all widgets, which are read one after the other
    /// Reads one gauge. line gets the readings for the chart, already thinned, and is left empty when nobody asks for it.
    public static Shown Of(Gauge g, View detail, IReadOnlyList<Sample> h, List<double?> line)
    {
        line.Clear(); Read.Clear(); if (h.Count == 0) return new("–", "", "Starting Up", null, 0, "–", "–", "–");
        var s = h[^1]; var said = g.Say(h); double? now = said.Text == "–" ? null : g.At(h, h.Count - 1, g.Get); bool heat = g.Unit == "°C";
        double low = double.MaxValue, high = double.MinValue, sum = 0; int have = 0;
        if (detail != View.Glance || g.Share == null)
        {
            var get = g.Like?.Invoke(s) ?? g.Get; for (int i = Math.Max(0, h.Count - Reach.Seconds); i < h.Count; i++) { var v = g.At(h, i, get); Read.Add(v); if (v is { } x) { low = Math.Min(low, x); high = Math.Max(high, x); sum += x; have++; } }
            if (detail != View.Glance) line.AddRange(Reach.Thin(Read, g.Unit == "ms"));
        }
        string Many(double v) => have == 0 ? "–" : g.Write(v);
        string text = said.Text ?? (now is { } n ? g.Write(n) : "–"), unit = !char.IsDigit(text[^1]) ? "" : heat ? Degrees.Unit : g.Unit;
        double share = now is not { } at ? 0 : g.Share is { } fill ? fill(at, s) : have == 0 ? 0 : at / Logic.Fit(0, high, 3, 10, true).Max;
        return new(text, unit, said.Level == null ? said.Word : Gauge.Brief(said.Word), said.Level, Math.Round(Math.Clamp(share, 0, 1), 3), Many(low), Many(sum / Math.Max(1, have)), Many(high));
    }
}
