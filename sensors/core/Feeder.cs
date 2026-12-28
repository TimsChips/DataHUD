using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Threading;
namespace DataHud.Reader;

/// The background part: reads the temperature four times a second and the rest once, hands out four times a second, opens the driver again after an error, and ends when nobody uses DataHUD.
public sealed class Feeder
{
    readonly Chip _chip; readonly Func<IRegisters> _open; readonly Board _board; readonly FrameTool? _tool; readonly Func<bool> _wanted; readonly Func<double> _utc;
    public double IdleSeconds = 60; public int Opens; public string Ended = ""; IRegisters? _r; readonly PowerMeter _power = new(); double? _step; double _retry, _wait = 1; float? _t, _w, _c1, _c2; bool _hot; double _good, _full;
    public Feeder(Chip chip, Func<IRegisters> open, Board board, FrameTool? tool, Func<bool> wanted, Func<double> utc) { _chip = chip; _open = open; _board = board; _tool = tool; _wanted = wanted; _utc = utc; }

    public void Run(CancellationToken stop)
    {
        var w = Stopwatch.StartNew(); double lastTurn = 0, lastSeen = 0, lastAsk = -99; double wallWas = _utc();
        while (true)
        {
            double now = w.Elapsed.TotalSeconds, wall = _utc(); if (now - lastTurn > 5 || Math.Abs(wall - wallWas - (now - lastTurn) * 1000) > 5000) { Drop(); _retry = now + 1; _tool?.Again(); lastSeen = now; }     // slept, or the clock was changed: begin afresh
            lastTurn = now; wallWas = wall;
            if (now - lastAsk > 5) { lastAsk = now; if (_wanted()) lastSeen = now; } if (now - lastSeen > IdleSeconds) { Ended = "nobody uses it"; break; }
            Read(now);
            var f = _tool?.Lines.Take(wall); _board.Write((long)wall, f?.Quarter ?? (long)(wall / 250), _t, _w, _hot, f?.Counts ?? new(), _c1, _c2);
            if (stop.WaitHandle.WaitOne(250)) { Ended = "asked to stop"; break; }
        }
        Drop(); _board.Write(0, 0, null, null, false, new List<(long, Drawn)>());
    }
    void Read(double now)
    {
        if (_chip.Module == null) return;
        try
        {
            if (_r == null) { if (now < _retry) return; _r = _open(); Opens++; _step = _chip.Step(_r); _power.Forget(); _full = now - 9; }
            if (_chip.Temperature(_r) is { } t) { _t = (float)t; _good = now; } else if (now - _good > 2) _t = null;     // another program can hold the line for a moment; the last number stays for up to two seconds
            _wait = 1; if (now - _full < .98) return; _full = now;
            _hot = _chip.Hot(_r); _c1 = (float?)_chip.Cores(_r, 0); _c2 = (float?)_chip.Cores(_r, 1); var p = _step is { } s ? _power.Next(_chip.Energy(_r), now, s) : null; _w = (float?)p;
        }
        catch (Exception x) when (x is System.ComponentModel.Win32Exception or ObjectDisposedException or System.IO.IOException) { Drop(); _retry = now + _wait; _wait = Math.Min(_wait * 2, 60); }
    }
    void Drop() { (_r as IDisposable)?.Dispose(); _r = null; _t = _w = _c1 = _c2 = null; _hot = false; }
}
