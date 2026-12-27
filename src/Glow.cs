using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DataHUD;

/// Lets the light on a menu line fade in and out instead of jumping from line to line. DataHUD Lite uses this file too.
/// It works from the painting: Windows Forms paints a line when the mouse comes or goes, and from then on this paints it again until the fade is done.
public static class Glow
{
    public const int In = 110, Out = 220; // milliseconds
    sealed class State { public bool On; public double From; public long Since; }
    static readonly ConditionalWeakTable<ToolStripItem, State> States = new(); static readonly HashSet<ToolStripItem> Moving = new(); static Timer? _timer;

    /// How lit a line is, given what it was when the change began. Starts quickly and ends gently.
    public static double At(double from, bool on, double ms)
    {
        double to = on ? 1 : 0, t = Math.Min(1, Math.Max(0, ms / (on ? In : Out))); return from + (to - from) * (1 - (1 - t) * (1 - t));
    }

    /// How lit this line is now, 0 to 1. Called while it is painted.
    public static double Of(ToolStripItem i)
    {
        bool on = i.Selected && i.Enabled; if (!Moves) return on ? 1 : 0;
        var s = States.GetValue(i, _ => new State()); long now = Stopwatch.GetTimestamp(); double Passed() => (now - s.Since) * 1000.0 / Stopwatch.Frequency;
        if (on != s.On) { s.From = At(s.From, s.On, Passed()); s.On = on; s.Since = now; }
        double lit = At(s.From, s.On, Passed()); if (lit != (on ? 1 : 0) && Moving.Add(i)) Run(); return lit;
    }

    static void Run() { if (_timer == null) { _timer = new() { Interval = 15 }; _timer.Tick += (_, _) => Step(); } _timer.Start(); }
    static void Step()
    {
        foreach (var i in Moving.ToList())
        {
            if (i.IsDisposed || i.Owner is not { IsDisposed: false, Visible: true }) { States.Remove(i); Moving.Remove(i); continue; } // closed: the next time it starts unlit
            if (States.TryGetValue(i, out var s) && (Stopwatch.GetTimestamp() - s.Since) * 1000.0 / Stopwatch.Frequency >= (s.On ? In : Out)) Moving.Remove(i); // painted once more, at its end
            i.Invalidate();
        }
        if (Moving.Count == 0) _timer!.Stop();
    }

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// Off when someone turned off animations in Windows.
    static bool Moves { get { bool on = true; return !SystemParametersInfo(0x1042, 0, ref on, 0) || on; } }
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(int what, int n, ref bool on, int flags);
}
