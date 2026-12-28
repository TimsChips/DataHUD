using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// Compares one play with earlier ones of the same game on this PC. It says what was different, not that something is wrong,
/// and only speaks up when a number is outside everything the game did lately and by more than plays normally differ.
public static class Normal
{
    public const int Needs = 5, Most = 10; public const double Shortest = 3; // plays, plays, minutes

    /// One number: this time, the middle of the earlier plays, and their lowest and highest. Way is 1 when it is unusually high, -1 when unusually low.
    public sealed record Line(string Label, string Unit, double Now, double Usual, double Low, double High, int Way);
    /// State is "new" (too few plays, More says how many are missing), "changed" (a part or the resolution is another one), "short", or "ready".
    public sealed record Result(string State, int Of, int More, List<string> Found, List<string> Since, List<Line> Lines, string Short, bool Careful, string Quiet = "");

    static double Minutes(Session s) => (s.End - s.Start).TotalMinutes;
    static bool Fits(Session s) => s.AvgFps > 0 && double.IsFinite(s.AvgFps) && Minutes(s) >= Shortest;
    static double Middle(List<double> l) { l.Sort(); return l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2; }
    static bool Clash(string? a, string? b) => !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && a != b;

    // What people and games limit FPS to: round numbers and refresh rates, and the few below a refresh rate that NVIDIA Reflex and V-Sync with G-SYNC choose.
    static readonly int[] Caps = { 30, 40, 45, 48, 50, 60, 72, 75, 80, 90, 100, 116, 117, 120, 138, 141, 144, 157, 160, 162, 165, 171, 175, 177, 180, 200, 224, 225, 237, 240, 300, 360 };
    /// The FPS a play was held at, or null. Without the chart it can't be told: an average near 60 isn't a cap.
    public static int? Cap(Session s)
    {
        if (s.Trail is not { Whole: true } t) return null; var f = t.Fps.Where(v => v > 0).Select(v => (double)v).ToList(); if (f.Count < 12) return null;
        double mid = Middle(f); int cap = Caps.MinBy(c => Math.Abs(c - mid)); if (Math.Abs(cap - mid) > Math.Max(1, cap * 0.012)) return null;
        return f.Count(v => Math.Abs(v - mid) <= Math.Max(1, mid * 0.02)) >= f.Count * 0.7 ? cap : null;
    }

    static double Slowed(Session s) { double all = s.Limits?.Values.Where(v => v > 0).Sum(v => (double)v) ?? 0; return all <= 0 ? 0 : s.Limits!.Where(x => x.Key.Contains("Throttling") && x.Value > 0).Sum(x => (double)x.Value) / all * 100; }
    static double Stuttered(Session s) => (s.Stutters?.Values.Sum(v => v?.Count ?? 0) ?? 0) / Math.Max(1, Minutes(s)) * 10;

    public static Result Of(IEnumerable<Session> past, Session s)
    {
        Result Not(string state, int of = 0, int more = 0, List<string>? found = null) => new(state, of, more, found ?? new(), new(), new(), "", false);
        if (!Fits(s)) return Not("short");
        var before = past.Where(p => p != s && string.Equals(p.App, s.App, StringComparison.OrdinalIgnoreCase) && p.Start < s.Start && Fits(p)).OrderByDescending(p => p.Start).ToList();
        // A play from before the change can't be compared. One that doesn't know its parts counts only up to the first change.
        var same = new List<Session>(); Session? other = null;
        foreach (var p in before)
        {
            if (Clash(p.Card, s.Card) || Clash(p.Cpu, s.Cpu) || Clash(p.Size, s.Size)) { other ??= p; continue; }
            if (other != null && (p.Card == null || p.Size == null)) continue;
            same.Add(p); if (same.Count == Most) break;
        }
        if (same.Count < Needs)
        {
            var why = new List<string>();
            if (other != null)
            {
                if (Clash(other.Card, s.Card)) why.Add($"New graphics card: {s.Card}, before {other.Card}."); if (Clash(other.Cpu, s.Cpu)) why.Add($"New processor: {s.Cpu}, before {other.Cpu}.");
                if (Clash(other.Size, s.Size)) why.Add($"The game's window is {s.Size} now, before {other.Size}. That changes FPS a lot.");
            }
            return Not(why.Count > 0 ? "changed" : "new", same.Count, Needs - same.Count, why);
        }

        var lines = new List<Line>();
        Line? Add(string label, string unit, double? now, IEnumerable<double?> was, double least, double share)
        {
            var l = was.Where(v => v is { } x && double.IsFinite(x) && x >= 0).Select(v => v!.Value).ToList(); if (now is not { } n || !double.IsFinite(n) || l.Count < Needs) return null;
            double mid = Middle(l), low = l.Min(), high = l.Max(), off = Middle(l.Select(v => Math.Abs(v - mid)).ToList()) * 1.4826;
            double room = Math.Max(Math.Max(least, mid * share), 3 * off); int way = n > high && n - mid > room ? 1 : n < low && mid - n > room ? -1 : 0;
            var made = new Line(label, unit, n, mid, low, high, way); lines.Add(made); return made;
        }
        var fps = Add("Average", "FPS", s.AvgFps, same.Select(p => (double?)p.AvgFps), 5, 0.10); var slow = Add("Slowest 1%", "FPS", s.UsualLow, same.Select(p => Plays.SameLow(s, p) ? p.UsualLow : null), 6, 0.15); // only from the same source
        var stut = s.Stutters == null ? null : Add("Stutters in 10 Min", "", Stuttered(s), same.Where(p => p.Stutters != null).Select(p => (double?)Stuttered(p)), 4, 0.5);
        var cpu = Add("Hottest CPU", "°C", s.MaxCpu, same.Select(p => p.MaxCpu), 6, 0); var gpu = Add("Hottest GPU", "°C", s.MaxGpu, same.Select(p => p.MaxGpu), 6, 0);
        var use = Add("GPU Load", "%", s.GpuUse, same.Select(p => p.GpuUse), 10, 0);
        double slowed = Slowed(s); var slowedBefore = same.Where(p => p.Limits != null).Select(Slowed).ToList(); bool heat = slowed >= 2 && slowedBefore.Count >= Needs && slowed > slowedBefore.Max() + 2;
        int? cap = Cap(s); var caps = same.Select(Cap).ToList(); int? capBefore = caps.Where(c => c != null).GroupBy(c => c).Where(g => g.Count() * 2 > caps.Count).Select(g => g.Key).FirstOrDefault();

        var found = new List<string>(); string brief = ""; void Say(string text, string s0) { found.Add(text); if (brief == "") brief = s0; }
        bool hotCpu = cpu?.Way > 0, hotGpu = gpu?.Way > 0, told = false; string hot = hotCpu && hotGpu ? "the CPU and GPU" : hotCpu ? "the CPU" : "the graphics card";
        if (heat) { Say($"A part slowed itself down to cool off for {slowed:0}% of the time, more than usual. That can cost FPS.", "Slowed Down by Heat"); told = true; }
        if (fps?.Way < 0)
        {
            if (cap != null && cap != capBefore) Say($"FPS stayed close to {cap}, so a frame cap or V-Sync probably set it. That is a setting, not a problem.", $"Probably Capped at {cap} FPS");
            else if (hotCpu || hotGpu) { Say($"FPS was lower and {hot} ran hotter than usual.", "Lower FPS and Hotter than Usual"); told = true; }
            else if (use?.Way < 0) Say("FPS was lower and the graphics card had less to do. A frame cap, a busy processor or a menu left open could explain it.", "Lower FPS than Usual");
            else if (use != null && cpu != null) Say("FPS was lower, but temperatures and load were normal. Different graphics settings or another part of the game could explain it.", "Lower FPS than Usual");
            else Say("FPS was lower" + (cpu != null || gpu != null ? ", but temperatures were normal" : "") + ". Different graphics settings, a new frame cap or another part of the game could explain it.", "Lower FPS than Usual");
        }
        else if (fps?.Way > 0) Say(capBefore != null && cap != capBefore ? $"FPS was higher than usual. Earlier sessions stayed close to {capBefore}, so a frame cap was probably lifted." : "FPS was higher than usual. Lighter graphics settings or another part of the game could explain it.", "Higher FPS than Usual");
        else if (slow?.Way < 0 && Math.Abs(fps!.Now - fps.Usual) <= Math.Max(5, fps.Usual * 0.10)) Say("The average was normal, but the slowest moments were slower than usual. That feels like stutter.", "Slower Moments than Usual");
        if (stut?.Way > 0) Say("There were more stutters than usual. The list of stutters shows what else went on.", "More Stutters than Usual");
        if (!told && (hotCpu || hotGpu)) Say($"{char.ToUpperInvariant(hot[0]) + hot[1..]} ran hotter than usual{(fps?.Way == 0 ? " at normal FPS" : "")}. A warm room, dust or a slower fan can do that.", "Hotter than Usual");

        var since = new List<string>(); var last = same.FirstOrDefault(p => p.Driver != null || p.Windows != null || p.Version != null);
        if (last != null && found.Count > 0)
        {
            if (Clash(last.Driver, s.Driver)) since.Add($"Graphics driver {s.Driver}, before {last.Driver}"); if (Clash(last.Windows, s.Windows)) since.Add($"Windows {s.Windows}, before {last.Windows}"); if (Clash(last.Version, s.Version)) since.Add($"DataHUD {s.Version}, before {last.Version}");
        }
        if (found.Count > 0 && s.Background is { Length: > 0 } b && b.Split(',')[0] is var app && same.Count(p => p.Background?.Split(',')[0] == app) == 0) since.Add($"{b} in the background");
        // A game with very different settings or places has no single normal, and saying "close to normal" would be wrong.
        string quiet = fps != null && Math.Abs(fps.Now - fps.Usual) > Math.Max(5, fps.Usual * 0.10) ? $"Nothing unusual. FPS in this game varies a lot, from {fps.Low:0} to {fps.High:0} lately." : "Close to normal.";
        return new("ready", same.Count, 0, found.Take(3).ToList(), since, lines, brief, same.Any(p => p.Card == null || p.Size == null) || s.Card == null || s.Size == null, quiet);
    }
}
