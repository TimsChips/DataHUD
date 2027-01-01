using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// The short sentence under each title of the one page. It comes from the readings, the heat levels and the words Glance uses too. Null means nothing can be said for sure, and then nothing is said.
public static class PageSays
{
    static readonly (string Part, string Name, Func<Sample, double?> Get)[] Parts =
    {
        ("CPU", "The CPU", s => s.CpuTemp), ("GPU", "The GPU", s => s.GpuTemp), ("GPU Hot Spot", "The GPU's hot spot", s => s.GpuHotSpot), ("Video Memory", "The video memory", s => s.GpuMemTemp), ("RAM", "The RAM", s => s.RamTemp), ("Motherboard", "The motherboard", s => s.BoardTemp)
    };
    /// Every temperature that is read, with its own levels.
    static IEnumerable<(string Name, double T, Logic.Levels L)> Temps(Sample s) => Parts.Where(p => p.Get(s) != null).Select(p => (p.Name, p.Get(s)!.Value, Logic.LevelsFor(p.Part))).Concat(s.Drives.Select(d => ("Drive " + d.Key, d.Value, Logic.LevelsFor("Drive " + d.Key))));

    /// The last few seconds as one, so a single jump doesn't change what is said. Like Glance.
    public static Sample Lately(IReadOnlyList<Sample> h) { var l = h.TakeLast(5).ToList(); return l[^1] with { CpuTemp = l[^1].CpuTemp == null ? null : l.Average(x => x.CpuTemp), GpuTemp = l[^1].GpuTemp == null ? null : l.Average(x => x.GpuTemp) }; }

    public static bool GameOpen(Sample s) => s.InGame || s.Fps > 0;

    public static string? Now(Sample s)
    {
        if (s.CpuThrottle || s.GpuThrottle) return Heat(s);
        var hot = new[] { (Name: "The CPU", T: s.CpuTemp, L: Logic.LevelsFor("CPU")), (Name: "The GPU", T: s.GpuTemp, L: Logic.LevelsFor("GPU")) }.Select(x => (x.Name, Level: Logic.HeatLevel(x.T, x.L.Warm, x.L.Hot))).MaxBy(x => x.Level);
        if (hot.Level != Level.Good) return $"{hot.Name} is {Word(hot.Level)}.";
        double? full = s.RamUsed / s.RamTotal; if (Logic.Tight(s)) return "Little memory is left. Close some apps."; if (full == null) return null;
        var ram = Logic.RamWord(full).Item2; if (ram != Level.Good) return ram == Level.High ? "The RAM is nearly full. Close some apps." : "The RAM is getting full.";
        return s.CpuTemp != null && s.GpuTemp != null ? "The CPU and GPU are cool, and there is plenty of free RAM." : null; // one that isn't read could be anything
    }
    static string Word(Level l) => l == Level.Hot ? "too hot" : l == Level.High ? "hot" : "warm, which is fine for now";

    public static string? Game(Sample s)
    {
        if (s.Fps is not > 0) return Logic.NoFpsRead(s) ? null : "No game is open.";
        if (!s.InGame) return null; // something draws, but it isn't sure to be a game
        string runs = Logic.FpsWord(s.Fps, s.FpsLow).Item1 switch { "Choppy" => "Choppy.", "Fast, with Some Hitches" => "Fast, with some hitches.", "Playable" => "Playable.", "Smooth" => "Smooth.", _ => "Very smooth." };
        // The same rule as the words in CPU vs GPU.
        return s.GpuBusy / s.FrameMs is not { } share ? runs : share >= 0.9 ? runs + " The GPU sets the pace." : share < 0.6 && s.GpuLoad >= 90 ? runs + " The GPU is busy with another app too." : runs + " The CPU, a cap or V-Sync sets the pace.";
    }

    public static string? Heat(Sample s)
    {
        if (s.CpuThrottle) return "The CPU slows itself down because of heat."; if (s.GpuThrottle) return "The GPU slows itself down because of heat.";
        var l = Temps(s).Select(x => (x.Name, Level: Logic.HeatLevel(x.T, x.L.Warm, x.L.Hot), Room: x.L.Hot - x.T)).ToList(); if (l.Count == 0) return null;
        var worst = l.OrderByDescending(x => x.Level).ThenBy(x => x.Room).First();
        if (worst.Level != Level.Good) return worst.Level == Level.High ? $"{worst.Name} is hot, {Apart(worst.Room)} below too hot." : $"{worst.Name} is {Word(worst.Level)}.";
        if (s.CpuTemp == null || s.GpuTemp == null) return null; // "nothing" would promise too much
        var near = l.MinBy(x => x.Room); return near.Room >= 10 ? "Nothing is close to too hot." : $"{near.Name} is closest to too hot, with {Apart(near.Room)} to spare.";
    }
    /// A difference, not a temperature: 10 °C apart is 18 °F apart.
    static string Apart(double c) => $"{Math.Max(1, Math.Round(Degrees.F ? c * 1.8 : c)):0}°";

    public static string? Apps(Sample s) => s.App != null && s.AppCpu >= 5 ? $"{s.App} uses the most, {s.AppCpu:0}% of the CPU." : s.CpuLoad < 15 && s.GpuLoad < 15 ? "Nothing is working hard." : null;

    public static string? Internet(Sample s)
    {
        if (!s.PingOn || s.Ping == null && (s.NetHealth?.Word ?? "") == "") return null; // off, or not measured yet
        string health = s.NetHealth?.Word ?? "";
        if (health == "Slow") return "The ping is higher than usual here.";
        return Logic.PingWord(s.Ping, health).Item1 switch
        {
            "No Answer" => "The internet doesn't answer.", "Dropping Out" => "The connection is dropping out.", "Jumping Around" => "The ping is jumping around.", "Slow" => "The ping is high.",
            "Fast" => health == "Stable" ? "Fast and steady." : "The ping is low.", _ => s.Ping == null ? null : "The ping is fine."
        };
    }

    public static string? Past(int games) => games > 0 ? "How your last games ran." : null;
}

/// Lets a sentence change or go only once that has held for three seconds, so the page isn't restless. Where there is none, the first one shows at once.
public sealed class CalmWords
{
    const long Wait = 3000; string? _next; long _since; bool _any;
    public string? Now { get; private set; }
    public string? Take(string? words, long at)
    {
        if (!_any || Now == null && words != null) { _any = true; _next = words; return Now = words; }
        if (words != _next) { _next = words; _since = at; }
        if (_next != Now && at - _since >= Wait) Now = _next; return Now;
    }
}
