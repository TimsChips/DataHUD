using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// Counts the short hitches in a game and what else was going on at that moment. Something that is just as common while the game runs smoothly explains nothing, so that doesn't count.
/// It happened at the same time, which doesn't prove it was the reason.
public sealed class Stutters
{
    public const string Unknown = "";
    const int Window = 3, Settle = 5, Learn = 30; // seconds: what counts as "at that moment", after coming back to the game, and before it is known what is normal here
    readonly Queue<(DateTime At, HashSet<string> Signs)> _recent = new(); readonly Dictionary<string, int> _calm = new(); readonly List<HashSet<string>> _hits = new();
    readonly List<int> _when = new(); int _calmSeconds, _known; bool _in; DateTime _last, _back;

    public int Count => _hits.Count;

    /// One second of the game in front. usual is the slowest 1% that is normal in this game so far.
    public bool Add(Sample s, IReadOnlyList<AppUse>? apps, double? usual, string game, DateTime now, int second = 0)
    {
        if (now - _last > TimeSpan.FromSeconds(3)) { _back = now; _recent.Clear(); _in = false; } _last = now;
        _recent.Enqueue((now, Signs(s, apps, game))); while (_recent.Peek().At < now.AddSeconds(-Window)) _recent.Dequeue();
        if (s.Fps is not > 0 || s.FpsLow is not > 0) return false;
        bool ready = ++_known > Learn && now - _back >= TimeSpan.FromSeconds(Settle), hitch = usual is > 0 && Hitch(s.FpsLow.Value, usual.Value), first = hitch && !_in; _in = hitch;
        if (!ready) return false; var signs = _recent.SelectMany(r => r.Signs).ToHashSet();
        if (hitch) { if (first) { _hits.Add(signs); _when.Add(second); } return first; }
        _calmSeconds++; foreach (var x in signs) _calm[x] = _calm.GetValueOrDefault(x) + 1; return false;
    }

    /// Whether the slowest frames of this second can be felt: well below what is usual, and at least 8 ms later than usual.
    public static bool Hitch(double low, double usual) => low < usual * 0.6 && 1000 / low - 1000 / usual >= 8;

    /// What could make a game hitch right now.
    public static HashSet<string> Signs(Sample s, IReadOnlyList<AppUse>? apps, string game)
    {
        var l = new HashSet<string>();
        if (s.CpuThrottle || s.GpuThrottle || s.CpuTemp >= Logic.CpuLimit - 1) l.Add("Heat");
        if (Logic.Tight(s)) l.Add("Memory"); if (s.VramUsed / s.VramTotal >= 0.95) l.Add("Video Memory"); if (s.RamUsed / s.RamTotal >= 0.92) l.Add("RAM");
        if (s.DiskActive >= 80) l.Add("Drive"); if (s.CpuLoad >= 90 || s.CpuCoreMax >= 95) l.Add("CPU"); if (s.GpuLoad >= 97) l.Add("GPU");
        if (apps?.Apps().Where(a => a.Cpu >= 15 && a.Name != game && a.Name != "DataHUD").MaxBy(a => a.Cpu) is { } busy) l.Add("App:" + busy.Name);
        return l;
    }

    /// How many hitches each thing goes with, the most first. Of several at once, the one that is rarest while the game runs smoothly gets it.
    /// Memory that is full all the time does cause hitches, so that is named when nothing else stands out.
    public Dictionary<string, int> Why()
    {
        var o = new Dictionary<string, int>(); foreach (var (_, why) in Each()) o[why] = o.GetValueOrDefault(why) + 1; return o;
    }

    /// Every hitch with its second in the game and what it went with.
    public List<(int Second, string Why)> Each()
    {
        var o = new List<(int, string)>(); if (_hits.Count == 0) return o;
        double Calm(string x) => (_calm.GetValueOrDefault(x) + 1.0) / (_calmSeconds + 2); double Hits(string x) => _hits.Count(h => h.Contains(x)) / (double)_hits.Count;
        for (int i = 0; i < _hits.Count; i++) { var h = _hits[i]; string why = h.Where(x => Hits(x) >= Calm(x) * 2).OrderBy(Calm).ThenBy(x => x).FirstOrDefault() ?? new[] { "Memory", "Video Memory", "RAM" }.FirstOrDefault(h.Contains) ?? Unknown; o.Add((_when[i], why)); }
        return o;
    }

    /// As kept with the game: for each reason the seconds it happened at. A game that hitches all the time doesn't need every one.
    public Dictionary<string, List<int>> Marks() => Each().GroupBy(x => x.Why).ToDictionary(g => g.Key, g => g.Select(x => x.Second).Take(300).ToList());

    /// The same in plain words.
    public static string Say(string why) => why switch
    {
        "Heat" => "while the PC was slowing down to cool off", "Memory" => "while Windows had almost no memory left to hand out", "Video Memory" => "while video memory was full", "RAM" => "while RAM was nearly full",
        "Drive" => "while a drive was very busy", "CPU" => "while the CPU was at its limit", "GPU" => "while the graphics card was at its limit",
        _ when why.StartsWith("App:", StringComparison.Ordinal) => $"while {why[4..]} was busy", _ => "with no clear reason",
    };
}
