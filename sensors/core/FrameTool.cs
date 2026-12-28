using System; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.IO; using System.Linq; using System.Threading;
namespace DataHud.Reader;

/// Turns the FPS tool's lines into quarter-second counts per program. Quarters count from 1970, so every part speaks of the same moment.
public sealed class FrameLines
{
    int _pid = -1, _chain, _time, _between, _least, _cpu, _gpu; bool _head; double _shift = double.NaN; long _now = -1; readonly Dictionary<(int, uint), Sum> _open = new(); readonly List<(long, Drawn)> _done = new(); readonly object _lock = new();
    sealed class Sum { public int N; public double All, Cpu, Gpu; public readonly float[] Slow = new float[Drawn.Kept]; public void Take(double ms) { N++; All += ms; float f = (float)ms; for (int i = 0; i < Slow.Length; i++) if (f > Slow[i]) (f, Slow[i]) = (Slow[i], f); } }
    /// True once the tool's columns were understood. A new version with other names gives nothing instead of something wrong.
    public bool Understood => _pid >= 0;
    public void Line(string l, double utcMs)
    {
        var c = l.Split(','); lock (_lock)
        {
            if (!_head) { if (Array.IndexOf(c, "ProcessID") < 0) return; _head = true; int I(string n) => Array.IndexOf(c, n); _chain = I("SwapChainAddress"); _time = I("TimeInMs"); _between = I("MsBetweenPresents"); _cpu = I("MsCPUBusy"); _gpu = I("MsGPUBusy"); if (_chain >= 0 && _time >= 0 && _between >= 0) _pid = I("ProcessID"); _least = Math.Max(Math.Max(_pid, _chain), Math.Max(_time, _between)) + 1; return; }
            if (_pid < 0 || c.Length < _least || !int.TryParse(c[_pid], out int pid) || !double.TryParse(c[_time], NumberStyles.Float, CultureInfo.InvariantCulture, out double t) || !double.TryParse(c[_between], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) || !(ms >= 0)) return;
            double shift = utcMs - t; if (double.IsNaN(_shift) || shift < _shift || shift > _shift + 10000) _shift = shift;     // the quickest line gives the best clock; ten seconds off means Windows' clock was changed
            long q = (long)((t + _shift) / 250); if (q > _now) Close(q); uint ch = 2166136261; foreach (char x in c[_chain]) ch = (ch ^ x) * 16777619; if (!_open.TryGetValue((pid, ch), out var o)) _open[(pid, ch)] = o = new(); o.Take(ms); double Extra(int at) => at >= 0 && at < c.Length && double.TryParse(c[at], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) && x is > 0 and < 100000 ? x : 0; o.Cpu += Extra(_cpu); o.Gpu += Extra(_gpu);
        }
    }
    void Close(long q) { foreach (var k in _open) _done.Add((_now, new(k.Key.Item1, k.Key.Item2, k.Value.N, (float)k.Value.All, (float)k.Value.Cpu, (float)k.Value.Gpu, k.Value.Slow))); _open.Clear(); _now = q; }
    /// Everything counted since the last time, and up to which quarter. When nothing draws, time goes on two seconds behind.
    public (long Quarter, List<(long, Drawn)> Counts) Take(double utcMs)
    {
        lock (_lock) { long wall = (long)(utcMs / 250) - 8; if (wall > _now) Close(wall); var l = _done.ToList(); _done.Clear(); return (_now, l); }
    }
}

/// Keeps the FPS tool running: started again after 1, 2, 4... at most 60 seconds, and never left behind.
public sealed class FrameTool : IDisposable
{
    readonly Func<Process?> _start; readonly Action _clean; readonly Func<double> _utc; readonly Thread _t; volatile bool _stop; volatile FrameLines _lines = new(); Process? _p; readonly ManualResetEventSlim _wake = new(); public int Starts; public int Longest = 60000;
    public FrameTool(Func<Process?> start, Action clean, Func<double> utc) { _start = start; _clean = clean; _utc = utc; _t = new Thread(Run) { IsBackground = true, Name = "FPS" }; _t.Start(); }
    public FrameLines Lines => _lines;
    void Run()
    {
        int wait = 1000; while (!_stop)
        {
            long at = Stopwatch.GetTimestamp(); try { _clean(); using var p = _start(); if (p != null) { _p = p; Starts++; if (_stop) Kill(p); var l = new FrameLines(); _lines = l; string? s; while ((s = p.StandardOutput.ReadLine()) != null) l.Line(s, _utc()); if (!p.WaitForExit(2000)) Kill(p); } } catch (Exception x) when (x is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            _p = null; if ((Stopwatch.GetTimestamp() - at) / (double)Stopwatch.Frequency > 60) wait = 1000; if (_stop) break; _wake.Wait(Math.Min(wait, Longest)); wait = Math.Min(wait * 2, 60000);
        }
        try { _clean(); } catch (Exception) { }
    }
    /// After sleep the tool can go quiet without ending; the feeder asks for a fresh one.
    public void Again() { var p = _p; if (p != null) Kill(p); }
    static void Kill(Process p) { try { p.Kill(); } catch (Exception x) when (x is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
    public void Dispose() { _stop = true; _wake.Set(); Again(); _t.Join(8000); }
}
