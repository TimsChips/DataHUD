using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

public record NetStats(double? Low, double? Average, double? High, double? Jitter, int Sent, int Lost, int Dropouts, double? LossPercent);

/// Running ping statistics. Low, high, average, lost and dropouts cover the whole run; jitter and loss % the last 5 minutes.
public sealed class PingStats
{
    readonly Queue<double?> _recent = new(); // 150 pings, one every two seconds
    double _sum; double? _low, _high;
    int _sent, _lost, _row, _drops;

    public void Add(double? ms)
    {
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

    public void Clear() { _recent.Clear(); _sum = 0; _low = _high = null; _sent = _lost = _row = _drops = 0; }
}
