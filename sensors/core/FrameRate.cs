using System; using System.Collections.Generic; using System.Linq;
namespace DataHud.Reader;

/// What DataHUD shows about the program in front. Slowest 1%: the average of the slowest frames of the last second, the same meaning as HWiNFO64's "1% low". Where FPS is high and uneven HWiNFO64 reads higher (17% at 290 FPS): it uses the same frame times but counts fewer of them. Why isn't known.
public sealed record Rate(double Fps, double Ms, double? Low, double? Low01, double? HighMs, double? CpuMs, double? GpuMs, int Pid);

/// FPS of the program in front, from quarter-second counts of the frames every program draws. When it isn't sure it gives nothing.
public sealed class FrameRate
{
    public const int Window = 8, First = 4;     // quarters: a number averages 2 seconds and first shows after 1. The slowest frames are those of the last second
    sealed record Count(long Quarter, int Pid, string App, string Chain, int Frames, double Sum, double Cpu, double Gpu, float[]? Slow);
    readonly List<Count> _all = new(); int _pid; string _app = ""; long _since = long.MinValue;

    public void Add(long quarter, int pid, string app, string chain, int frames, double sumMs, double cpu = 0, double gpu = 0, float[]? slow = null)
    { if (frames > 0 && sumMs > 0) _all.Add(new(quarter, pid, Bare(app), chain, frames, sumMs, cpu, gpu, slow)); }

    /// The window in front. After a change counting starts again, so the slow frames of the background don't count.
    public void Front(int pid, string app, long quarter, bool afresh = false) { if (pid == _pid && !afresh) return; _pid = pid; _app = Bare(app); _since = quarter; }

    /// Whether it drew something in the last ten seconds. A text editor never does, a game that loads does.
    public bool Drew(int pid) => _all.Any(c => c.Pid == pid);

    /// Whether it has drawn long enough for its FPS to be known without counting afresh.
    public bool Steady(int pid, long quarter) => _all.Any(c => c.Pid == pid && c.Quarter <= quarter - Window && c.Quarter > quarter - Window - 4);

    public double? Read(long quarter) => Look(quarter)?.Fps;
    public Rate? Look(long quarter)
    {
        _all.RemoveAll(c => c.Quarter < quarter - 40); long from = Math.Max(_since == long.MinValue ? long.MinValue : _since + 1, quarter - Window); long length = quarter - from;
        if (_pid == 0 || length < First) return null;
        var span = _all.Where(c => c.Quarter >= from && c.Quarter < quarter).ToList();
        var own = span.Where(c => c.Pid == _pid).ToList();
        if (own.Count == 0) { var helpers = span.Where(c => _app != "" && c.App == _app).ToList(); if (helpers.Select(c => c.Pid).Distinct().Count() == 1) own = helpers; }     // Claude, Spotify and browsers draw through a helper with the same name
        if (own.Count == 0) return null;
        var main = own.GroupBy(c => (c.Pid, c.Chain)).OrderByDescending(g => g.Sum(c => c.Frames)).First().ToList();     // a game can draw to several places; the busiest is the picture
        int frames = main.Sum(c => c.Frames); double covered = main.Sum(c => c.Sum), wall = length * 250.0;
        if (frames < 2) return null;
        double fps = Speed(main, frames, covered, wall);
        if (fps is not (> 0 and < 2000)) return null;
        var slow = main.Where(c => c.Slow != null).SelectMany(c => c.Slow!).Where(x => x > 0).OrderByDescending(x => x).ToList(); bool known = main.All(c => c.Slow != null);
        bool Sure(int k) => known && slow.Count >= k && (k <= Drawn.Kept || main.All(c => c.Frames <= Drawn.Kept || c.Slow!.Min() <= slow[k - 1]));     // eight per quarter are kept; none of the others may have been slower than the last one used
        var late = main.Where(c => c.Quarter >= quarter - First).ToList(); if (late.Sum(c => c.Frames) < 2) late = main; int recent = late.Sum(c => c.Frames); var worst = late.Where(c => c.Slow != null).SelectMany(c => c.Slow!).Where(x => x > 0).OrderByDescending(x => x).ToList();
        double? Slowest(double part) { int k = Math.Max(1, (int)Math.Ceiling(recent * part)); return known && worst.Count >= k && (k <= Drawn.Kept || late.All(c => c.Frames <= Drawn.Kept || c.Slow!.Min() <= worst[k - 1])) ? worst.Take(k).Average(x => (double)x) : null; }
        double? one = Slowest(.01), tenth = Slowest(.001); int edge = (int)(frames * .01); double cpu = main.Sum(c => c.Cpu) / frames, gpu = main.Sum(c => c.Gpu) / frames;
        return new(fps, covered / frames, one > 0 ? 1000 / one : null, tenth > 0 ? 1000 / tenth : null, Sure(edge + 1) ? slow[edge] : null, cpu > 0 ? cpu : null, gpu > 0 ? gpu : null, main[0].Pid);
    }
    /// Every program that drew during the last two seconds, with its own FPS. None of them needs to be in front.
    public List<(int Pid, double Fps)> Everyone(long quarter)
    {
        var o = new List<(int, double)>();
        foreach (var p in _all.Where(c => c.Quarter >= quarter - Window && c.Quarter < quarter).GroupBy(c => c.Pid))
        {
            var main = p.GroupBy(c => c.Chain).OrderByDescending(g => g.Sum(c => c.Frames)).First(); int frames = main.Sum(c => c.Frames); double covered = main.Sum(c => c.Sum), wall = Window * 250.0; if (frames < 2) continue;
            o.Add((p.Key, Speed(main, frames, covered, wall)));
        }
        return o;
    }
    /// Steady: exact frame times. A freeze or a pause: the time that really passed. More frames than fit in that time, even without the longest: some were reported late on a busy PC, so only their own times count.
    static double Speed(IEnumerable<Count> main, int frames, double covered, double wall)
    {
        double longest = main.Max(c => c.Slow is { Length: > 0 } s ? s.Max() : 0);
        return covered > wall * .8 && covered < wall * 1.25 || longest > 0 && covered - longest > wall * 1.05 ? 1000 * frames / covered : 1000 * frames / wall;
    }
    static string Bare(string a) => (a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a.Substring(0, a.Length - 4) : a).ToLowerInvariant();
}
