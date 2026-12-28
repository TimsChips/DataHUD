using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

public record NetStats(double? Low, double? Average, double? High, double? Jitter, int Sent, int Lost, int Dropouts, double? LossPercent);

/// Notices that the PC slept. Until the network is back, at most half a minute, a lost ping says nothing about the connection.
public sealed class Waking
{
    public static Func<long> Clock = () => Environment.TickCount64; // another one only in tests
    long _at, _until;
    /// Slept: this is the first ping after a break, so what came before is old. Skip: a lost ping that doesn't count.
    public (bool Slept, bool Skip) See(double? ms)
    {
        long now = Clock(); bool slept = _at != 0 && now - _at > 20_000; _at = now; if (slept) _until = now + 30_000;
        if (ms != null) _until = 0; return (slept, ms == null && now < _until);
    }
    public void Clear() => _at = _until = 0;
}

/// Running ping statistics. Low, high, average, lost and dropouts cover the whole run; jitter and loss % the last 5 minutes.
public sealed class PingStats
{
    readonly Queue<double?> _recent = new(); // 150 pings, one every two seconds
    double _sum; double? _low, _high;
    int _sent, _lost, _row, _drops; readonly Waking _wake = new();

    public void Add(double? ms)
    {
        if (_wake.See(ms).Skip) return;
        _sent++;
        _recent.Enqueue(ms); if (_recent.Count > 150) _recent.Dequeue();
        if (ms is not { } v) { _lost++; if (++_row == 3) _drops++; return; } // three in a row is a dropout, not a stray loss
        _row = 0; _sum += v;
        _low = Math.Min(_low ?? v, v); _high = Math.Max(_high ?? v, v);
    }

    public NetStats Now()
    {
        var gaps = _recent.Zip(_recent.Skip(1), (a, b) => a - b).Where(x => x != null).Select(x => Math.Abs(x!.Value)).ToList();
        int ok = _sent - _lost;
        return new(_low, ok > 0 ? _sum / ok : null, _high, gaps.Count > 0 ? gaps.Average() : null, _sent, _lost, _drops,
            _recent.Count >= 10 ? _recent.Count(x => x == null) * 100.0 / _recent.Count : null);
    }

    public void Clear() { _recent.Clear(); _sum = 0; _low = _high = null; _sent = _lost = _row = _drops = 0; _wake.Clear(); }
}

/// How one connection did in the last minute. Word is Stable, Slow, Spikes, Drops or Down, or empty while nothing has answered yet: some networks block pings.
public record NetHealth(string Word, int Lost, int Spikes, int Of, double? Last)
{
    public bool Bad => Word is "Spikes" or "Drops" or "Down";
}

public sealed class PingHealth
{
    readonly List<double?> _minute = new(); double? _last; // 30 pings, one every two seconds
    readonly List<double> _usual = new(); int _count; // the middle ping of each of the last 30 minutes, to know what is normal here
    readonly Waking _wake = new();

    public void Add(double? ms)
    {
        var (slept, skip) = _wake.See(ms); if (slept) { _minute.Clear(); _last = null; } if (skip) return;
        _minute.Add(ms); if (_minute.Count > 30) _minute.RemoveAt(0); _last = ms ?? _last; if (++_count % 30 == 0 && _minute.Any(x => x != null)) { _usual.Add(Middle(_minute.Where(x => x != null).Select(x => x!.Value))); if (_usual.Count > 30) _usual.RemoveAt(0); }
    }
    static double Middle(IEnumerable<double> all) { var l = all.OrderBy(x => x).ToList(); return l[l.Count / 2]; }
    public void Clear() { _minute.Clear(); _usual.Clear(); _count = 0; _last = null; _wake.Clear(); }

    /// One lost or late ping is normal and says nothing; two lost or three late ones in a minute can be felt.
    /// Late and slow are measured against what is usual here, so a steady 100 ms is stable. Slow needs a minute to know that.
    public NetHealth Now()
    {
        var ok = _minute.Where(x => x != null).Select(x => x!.Value).OrderBy(x => x).ToList(); int lost = _minute.Count - ok.Count;
        double usual = ok.Count > 0 ? ok[ok.Count / 2] : 0; int late = ok.Count(x => x > usual + Math.Max(30, usual / 2));
        string word = _last == null ? "" : _minute.Count >= 3 && _minute.TakeLast(3).All(x => x == null) ? "Down" : lost >= 2 ? "Drops" : late >= 3 ? "Spikes" : _usual.Count >= 2 && _usual.OrderBy(x => x).ElementAt((_usual.Count - 1) / 2) is var norm && usual > norm + Math.Max(30, norm / 2) ? "Slow" : "Stable";
        return new(word, lost, late, _minute.Count, _last);
    }
}
