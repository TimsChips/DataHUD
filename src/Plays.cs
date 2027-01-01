using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// How a game went from start to end, in at most 240 points however long it was. Numbers only.
public sealed class Trail
{
    public const int Most = 240, First = 5;
    public int Step { get; set; } = First; // seconds behind each point
    public List<short> Fps { get; set => field = value ?? new(); } = new(); // -1 is no reading
    public List<short> Low { get; set => field = value ?? new(); } = new();
    public List<short> Cpu { get; set => field = value ?? new(); } = new();
    public List<short> Gpu { get; set => field = value ?? new(); } = new();
    readonly double[] _sum = new double[4]; readonly int[] _n = new int[4]; int _seconds;
    List<short>[] All => new[] { Fps, Low, Cpu, Gpu };

    public void Add(double? fps, double? low, double? cpu, double? gpu)
    {
        var v = new[] { fps, low, cpu, gpu }; for (int i = 0; i < 4; i++) if (v[i] is { } x && double.IsFinite(x)) { _sum[i] += x; _n[i]++; }
        if (++_seconds < Step) return;
        for (int i = 0; i < 4; i++) { All[i].Add(_n[i] == 0 ? (short)-1 : (short)Math.Clamp(Math.Round(_sum[i] / _n[i]), 0, 9999)); _sum[i] = _n[i] = 0; }
        _seconds = 0; if (Fps.Count < Most) return;
        foreach (var l in All) { for (int i = 0; i + 1 < l.Count; i += 2) l[i / 2] = l[i] < 0 ? l[i + 1] : l[i + 1] < 0 ? l[i] : (short)((l[i] + l[i + 1]) / 2); l.RemoveRange(l.Count / 2, l.Count - l.Count / 2); }
        Step *= 2;
    }
    /// Damaged files can hold anything.
    [System.Text.Json.Serialization.JsonIgnore] public bool Whole => Step is >= First and <= 1 << 20 && Fps.Count is >= 3 and <= Most && Low.Count == Fps.Count && Cpu.Count == Fps.Count && Gpu.Count == Fps.Count;
    [System.Text.Json.Serialization.JsonIgnore] public int Seconds => Fps.Count * Step + _seconds;
    [System.Text.Json.Serialization.JsonIgnore] public double Minutes => Fps.Count * Step / 60.0;
}

public static class Plays
{
    public static string Long(double minutes) => minutes < 60 ? $"{Math.Max(1, minutes):0} min" : $"{Math.Floor(Math.Round(minutes) / 60):0} h {Math.Round(minutes) % 60:0} min";

    /// Which temperature nothing read during the whole game, to stand beside "Nothing".
    public static string Unread(Session s) => (s.MaxCpu, s.MaxGpu) switch { (null, null) => ", temperatures not read", (null, _) => ", CPU temperature not read", (_, null) => ", GPU temperature not read", _ => "" };

    /// The same game the time before.
    public static Session? Before(IEnumerable<Session> past, Session s) => past.Where(p => p != s && p.App == s.App && p.Start < s.Start && p.AvgFps > 0).MaxBy(p => p.Start);

    /// Who measured the slowest 1%. Before DataHUD's own sensors came, it was always HWiNFO64. Between then and the version that writes it down, nobody knows.
    static readonly DateTime OwnFrom = new(2026, 12, 27); public static string? LowBy(Session s) => s.LowBy ?? (s.Start < OwnFrom ? "hwinfo" : null);
    public static bool SameLow(Session a, Session b) => LowBy(a) is { } x and not ("mixed" or SessionLog.Unnamed) && x == LowBy(b);

    /// What changed since then. Good is 1 for better, -1 for worse and 0 for about the same, which covers what differs from one play to the next anyway.
    public static List<(string Label, string Text, int Good)> Compare(Session now, Session was)
    {
        var l = new List<(string, string, int)>();
        void Add(string label, double? a, double? b, double same, bool more, Func<double, string> say)
        {
            if (a is not { } x || b is not { } y || x <= 0 || y <= 0) return;
            double d = x - y; bool flat = Math.Abs(d) < same; l.Add((label, flat ? "About the Same" : (d > 0 ? "+" : "−") + say(Math.Abs(d)), flat ? 0 : d > 0 == more ? 1 : -1));
        }
        Add("Average", now.AvgFps, was.AvgFps, Math.Max(2, was.AvgFps * 0.04), true, d => $"{d:0} FPS"); if (SameLow(now, was)) Add("Slowest 1%", now.UsualLow, was.UsualLow, Math.Max(2, (was.UsualLow ?? 0) * 0.06), true, d => $"{d:0} FPS");
        Add("Hottest CPU", now.MaxCpu, was.MaxCpu, 3, false, d => $"{(Degrees.F ? d * 1.8 : d):0}°"); Add("Hottest GPU", now.MaxGpu, was.MaxGpu, 3, false, d => $"{(Degrees.F ? d * 1.8 : d):0}°"); return l;
    }

    /// What else was going on when the FPS fell. It happened at the same time, which doesn't prove it was the reason.
    public static string Meanwhile(Verdict v, IReadOnlyList<AppUse>? apps, string game)
    {
        var busy = apps?.Apps().Where(a => a.Cpu >= 15 && a.Name != game && a.Name != "DataHUD").MaxBy(a => a.Cpu);
        string title = v.Level != Level.Good && v.Title is not ("Unstable Connection" or Logic.GpuFull or "Some Readings are Missing") ? v.Title : "";
        string also = string.Join(", ", new[] { title, busy != null ? $"{busy.Name} using {busy.Cpu:0}% CPU" : "" }.Where(x => x != "")); return also == "" ? "" : $". Meanwhile: {also}";
    }

    public const string Unknown = "Not Known";
    /// The share of a game spent under each headline, the longest first. What is under 1% isn't worth a word.
    public static List<(string Title, double Share)> Held(Session s)
    {
        double all = s.Limits?.Values.Where(v => v > 0).Sum(v => (double)v) ?? 0; if (all <= 0) return new();
        // Warm and hot don't hold anything back. Games saved up to 1.2.3 counted them in place of what did, so that part isn't known.
        return s.Limits!.Where(x => x.Value > 0).GroupBy(x => x.Key.Contains("Running Warm") || x.Key.Contains("Running Hot") ? Unknown : Logic.Tidy(x.Key)).Select(g => (Title: g.Key, Share: g.Sum(x => (double)x.Value) / all)).Where(x => x.Share >= 0.01).OrderByDescending(x => x.Share).Take(5).ToList();
    }

    public sealed record OfGame(string App, int Times, double Minutes, double Average, double? Low);
    /// One line per game, the latest played first. Averages count longer plays for more.
    public static List<OfGame> Games(IEnumerable<Session> past) => past.Where(s => s.AvgFps > 0).GroupBy(s => s.App).OrderByDescending(g => g.Max(s => s.Start)).Select(g =>
    {
        double M(Session s) => Math.Max(1, (s.End - s.Start).TotalMinutes); var lows = g.Where(s => s.UsualLow > 0).ToList();
        return new OfGame(g.Key, g.Count(), g.Sum(M), g.Sum(s => s.AvgFps * M(s)) / g.Sum(M), lows.Count == 0 ? null : lows.Sum(s => s.UsualLow!.Value * M(s)) / lows.Sum(M));
    }).ToList();
}

/// Lines of one finished game, with the numbers under the mouse.
public sealed class TrailChart : FrameworkElement
{
    const double Left = 34, Foot = 15;
    readonly (string name, IReadOnlyList<short> v, Brush c)[] _lines; readonly double _minutes, _min, _max; readonly string _unit; double _at = -1;
    readonly Func<double, double> _show;
    /// Moments worth a dot at the foot of the chart: the second in the game, and what a stutter went with.
    public IReadOnlyList<(int Second, string Why)> Marks { get; init; } = Array.Empty<(int, string)>();

    public TrailChart(double minutes, string unit, params (string name, IReadOnlyList<short> v, Brush c)[] lines) : this(minutes, false, lines) => _unit = unit;
    public TrailChart(double minutes, bool heat, params (string name, IReadOnlyList<short> v, Brush c)[] lines)
    {
        _lines = lines; _minutes = minutes; Height = 92; _show = heat ? c => Degrees.Show(c) : x => x; _unit = heat ? "°" : " FPS";
        var all = lines.SelectMany(l => l.v).Where(v => v >= 0).Select(v => _show(v)).DefaultIfEmpty(0).ToList(); (_min, _max) = Logic.Fit(all.Min(), all.Max(), 3, 10, !heat);
        MouseMove += (_, e) => { _at = e.GetPosition(this).X; InvalidateVisual(); }; MouseLeave += (_, _) => { _at = -1; InvalidateVisual(); };
    }

    FormattedText Words(string s, Brush c) => new(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text, Segoe UI"), 10, c, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight - Foot, room = w - Left - 2; int n = _lines[0].v.Count; if (room < 20 || n < 2) return;
        d.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); // so the mouse is felt between the lines
        double X(int i) => Left + room * i / (n - 1); double Y(double v) => 6 + (h - 12) * (1 - (_show(v) - _min) / Math.Max(1, _max - _min));
        for (int i = 0; i < 3; i++) { double y = 6 + (h - 12) * i / 2; d.DrawLine(new(Panel.Line, 1), new(Left, y), new(w, y)); var t = Words($"{_max - (_max - _min) * i / 2:0}", Panel.Dim); d.DrawText(t, new(Left - 6 - t.Width, y - t.Height / 2)); }
        foreach (var (_, v, c) in _lines)
        {
            var g = new StreamGeometry(); using (var p = g.Open()) { bool on = false; for (int i = 0; i < n; i++) { if (v[i] < 0) { on = false; continue; } var at = new Point(X(i), Y(v[i])); if (on) p.LineTo(at, true, true); else p.BeginFigure(at, false, false); on = true; } }
            g.Freeze(); d.DrawGeometry(null, new(c, 1.6) { LineJoin = PenLineJoin.Round }, g);
        }
        double At(int second) => Left + room * Math.Clamp(second / Math.Max(1, _minutes * 60), 0, 1);
        foreach (var (second, why) in Marks) { d.PushOpacity(why == Stutters.Unknown ? 0.45 : 1); d.DrawEllipse(Panel.Colors[Level.Warn], null, new(At(second), h - 3), 2.4, 2.4); d.Pop(); }
        d.DrawText(Words("Start", Panel.Dim), new(Left, h + 1));
        if (_at < Left) { var end = Words(Plays.Long(_minutes), Panel.Dim); d.DrawText(end, new(w - end.Width, h + 1)); return; }
        int k = Math.Clamp((int)Math.Round((_at - Left) / room * (n - 1)), 0, n - 1); d.DrawLine(new(Panel.Dim, 1), new(X(k), 2), new(X(k), h - 2));
        if (Marks.Count > 0 && Marks.MinBy(m => Math.Abs(At(m.Second) - _at)) is var near && Math.Abs(At(near.Second) - _at) <= 5) { var hit = Words($"{Plays.Long(near.Second / 60.0)}:  stutter {Stutters.Say(near.Why)}", Panel.Text); d.DrawText(hit, new(w - hit.Width, h + 1)); return; }
        var say = Words($"{Plays.Long(_minutes * k / (n - 1))}:  " + string.Join("   ", _lines.Where(l => l.v[k] >= 0).Select(l => $"{l.name} {_show(l.v[k]):0}{_unit}")), Panel.Text); d.DrawText(say, new(w - say.Width, h + 1));
    }
}

public sealed partial class Panel
{
    DateTime? _openPlay; string? _onlyGame; // the play that is opened up, and the game the list is narrowed to

    /// One row per game: how often, how long, and how smooth. A click shows only its plays.
    UIElement? GamesCard(SessionLog log)
    {
        var games = Plays.Games(log.Past); if (games.Count < 2) return null; if (_onlyGame != null && games.All(g => g.App != _onlyGame)) _onlyGame = null;
        var p = new StackPanel(); double top = games.Max(g => g.Average); var key = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        void Key(string s, double solid) { key.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = GameC, Opacity = solid, Margin = new Thickness(10, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center }); key.Children.Add(T(s, 11, Dim)); }
        Key("Slowest 1%", 1); Key("Average", 0.4); p.Children.Add(new Grid { Children = { T("Your Games", 13, Text, true), key }, Margin = new Thickness(0, 0, 0, 5) });
        foreach (var g in games.Where(g => _onlyGame == null || g.App == _onlyGame).Take(6))
        {
            var bar = new Grid { Height = 8, VerticalAlignment = VerticalAlignment.Center }; const double room = 126;
            void Fill(double v, double solid) => bar.Children.Add(new Border { Width = Math.Max(3, room * v / top), CornerRadius = new CornerRadius(3), Background = GameC, Opacity = solid, HorizontalAlignment = HorizontalAlignment.Left });
            Fill(g.Average, 0.4); if (g.Low is { } low) Fill(Math.Min(low, g.Average), 1);
            var name = T(g.App, 12.5, Text); name.Margin = new Thickness(0, 0, 8, 0); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap;
            var icon = Icons.Small(16, n => log.Icons.Of(g.App, n)); DockPanel.SetDock(icon, Dock.Left); var named = new DockPanel { Children = { icon, name } };
            var row = Cols(new[] { 0.0, 96, room + 8, 62 }, named, T($"{(g.Times == 1 ? "once" : g.Times + " times")}, {(g.Minutes < 60 ? $"{g.Minutes:0} min" : $"{g.Minutes / 60:0.#} h")}", 11, Dim), bar, H($"{g.Average:0} FPS"));
            var hit = new Border { Child = row, Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(0, 3, 0, 3), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = $"{g.App}: {g.Average:0} FPS on average" + (g.Low is { } l ? $", slowest 1% {l:0} FPS" : "") + $".\nPlayed {(g.Times == 1 ? "once" : g.Times + " times")}, {Plays.Long(g.Minutes)} in all.\n{(_onlyGame == null ? "Click to see only this game." : "Click to see all games.")}" };
            hit.MouseLeftButtonUp += (_, _) => { _onlyGame = _onlyGame == null ? g.App : null; _sessionsShown = null; ShowSessions(log); }; p.Children.Add(hit);
        }
        if (_onlyGame != null) { var all = SmallButton("Show All Games"); all.FontSize = 11.5; all.HorizontalAlignment = HorizontalAlignment.Left; all.Margin = new Thickness(0, 5, 0, 0); all.Click += (_, _) => { _onlyGame = null; _sessionsShown = null; ShowSessions(log); }; p.Children.Add(all); }
        else if (games.Count > 6) p.Children.Add(T($"And {games.Count - 6} more", 11, Dim));
        return new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 10), Margin = new Thickness(0, 0, 0, 8), Child = p };
    }

    bool _moreNormal; // whether the numbers behind "Compared to Normal" are open
    /// How this play differs from the last ones of the same game, and what its parts could do. Quiet when there is nothing to say.
    void NormalPart(StackPanel p, Session s, SessionLog log, Normal.Result n, Func<string, TextBlock> head)
    {
        void Again() { _sessionsShown = null; ShowSessions(log); } TextBlock Line(string t, Brush c, double top = 2) { var x = T(t, 12.5, c); x.Margin = new Thickness(0, top, 0, 0); return x; }
        Button Small(string t, string tip, Action go) { var b = SmallButton(t); b.FontSize = 11; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(8, 0, 0, 0); b.ToolTip = tip; b.VerticalAlignment = VerticalAlignment.Center; b.Click += (_, e) => { e.Handled = true; go(); }; return b; }
        var title = head("Compared to Normal"); title.ToolTip = $"This session next to the last {Normal.Most} of the same game on this PC that ran at least {Normal.Shortest:0} minutes. It only speaks up when a number is outside all of them.";
        var top = new DockPanel { LastChildFill = false, Children = { title } }; if (n.State == "ready") { var more = Small(_moreNormal ? "Hide Numbers" : "Show Numbers", "The numbers this is based on.", () => { _moreNormal = !_moreNormal; Again(); }); more.Margin = new Thickness(8, 6, 0, 0); DockPanel.SetDock(more, Dock.Right); top.Children.Add(more); }
        p.Children.Add(top);
        if (n.State == "short") p.Children.Add(Line($"Too short to compare. That needs {Normal.Shortest:0} minutes with an FPS reading.", Dim));
        else if (n.State != "ready") { foreach (var f in n.Found) p.Children.Add(Line(f, Text)); p.Children.Add(Line($"Needs {Normal.Needs} earlier sessions{(n.State == "changed" ? " with the same setup" : "")} to know what is normal here. {(n.Of == 0 ? "There were none yet" : n.Of == 1 ? "There was 1" : $"There were {n.Of}")}.", Dim)); }
        else
        {
            if (n.Found.Count == 0) p.Children.Add(Line(n.Quiet, Dim)); foreach (var f in n.Found) p.Children.Add(Line(f, Text));
            if (n.Since.Count > 0) { p.Children.Add(Line("Different from before: " + string.Join(". ", n.Since) + ".", Dim)); }
            if (_moreNormal)
            {
                var w = new[] { 0.0, 74, 74, 112 }; p.Children.Add(Cols(w, H(""), H("This Time"), H("Usually"), H("Lowest to Highest")));
                foreach (var l in n.Lines)
                {
                    string V(double v, bool unit = true) { var (a, u) = Degrees.Write(v, "0", l.Unit); return unit && u != "" ? u.StartsWith('°') || u == "%" ? a + u[..1] : $"{a} {u}" : a; }
                    var row = Cols(w, T(l.Label, 12, Dim), T(V(l.Now), 12, Text, l.Way != 0, TextAlignment.Right), T(V(l.Usual), 12, Dim, false, TextAlignment.Right), T($"{V(l.Low, false)} to {V(l.High, false)}", 12, Dim, false, TextAlignment.Right)); row.Margin = new Thickness(0, 1, 0, 1); p.Children.Add(row);
                }
                p.Children.Add(Line($"From {n.Of} earlier sessions." + (n.Careful ? " Some didn't save the graphics card or window size, so their settings may have been others." : ""), Dim, 4));
            }
        }
        void Facts(string name, List<ThisPc.Fact> all)
        {
            var show = all.Where(f => !ThisPc.Hushed.Contains(f.Id)).ToList(); if (show.Count == 0) return; p.Children.Add(head(name));
            foreach (var f in show) { var hide = Small("Hide", "Don't show this again.", () => { ThisPc.Hush(f.Id); Again(); }); DockPanel.SetDock(hide, Dock.Right); var words = new StackPanel { Children = { T(f.Text, 12.5, Text), T(f.Help, 11.5, Dim) } }; p.Children.Add(new DockPanel { Margin = new Thickness(0, 2, 0, 3), Children = { hide, words } }); }
        }
        var seen = ThisPc.Seen(s); Facts("Your Parts While Playing", seen);
        if (log.Past.Count > 0 && log.Past.MaxBy(x => x.Start) == s && ThisPc.Now(() => Dispatcher.BeginInvoke(() => { if (_openPlay == s.Start) Again(); })) is { } now) { Facts("Your Parts Right Now", now); seen = seen.Concat(now).ToList(); }
        int hidden = seen.Count(f => ThisPc.Hushed.Contains(f.Id)); if (hidden > 0) { var back = Small(hidden == 1 ? "Show 1 Hidden Fact" : $"Show {hidden} Hidden Facts", "Brings back what you hid about your parts.", () => { ThisPc.Unhush(); Again(); }); back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 6, 0, 0); p.Children.Add(back); }
    }

    /// Under a play that is opened up: how it went, what happened, and how it compares with the time before.
    void PlayDetails(StackPanel p, Session s, SessionLog log)
    {
        TextBlock Head(string t) { var h = T(t, 12, Text, true); h.Margin = new Thickness(0, 10, 0, 2); return h; }
        UIElement Legend(string title, params (string name, Brush c)[] keys)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (name, c) in keys) { row.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = c, Margin = new Thickness(10, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(T(name, 11, Dim)); }
            return new Grid { Children = { Head(title), row } };
        }
        var normal = Normal.Of(log.Past, s); if (s != log.Current) NormalPart(p, s, log, normal, Head);
        if (s.Trail is { Whole: true } t)
        {
            if (t.Fps.Any(v => v >= 0)) { var marks = (s.Stutters ?? new()).Where(x => x.Value != null).SelectMany(x => x.Value.Select(at => (at, x.Key))).ToList(); var keys = new List<(string, Brush)> { ("Average", GameC), ("Slowest 1%", RamC) }; if (marks.Count > 0) keys.Add(("Stutter", Colors[Level.Warn])); p.Children.Add(Legend("Frame Rate", keys.ToArray())); p.Children.Add(new TrailChart(t.Minutes, false, ("Average", t.Fps, GameC), ("Slowest 1%", t.Low, RamC)) { Marks = marks }); }
            if (t.Cpu.Concat(t.Gpu).Any(v => v >= 0)) { p.Children.Add(Legend("Temperature", ("CPU", CpuC), ("GPU", GpuC))); p.Children.Add(new TrailChart(t.Minutes, true, ("CPU", t.Cpu, CpuC), ("GPU", t.Gpu, GpuC))); }
        }
        else { var none = T(s == log.Current ? "The charts start after about 15 seconds." : "This game was saved before DataHUD kept charts. The next one will have them.", 12, Dim); none.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(none); }
        if (Plays.Held(s) is { Count: > 0 } held)
        {
            Brush Of(string t) => t.Contains("Overheating") || t.Contains("Throttling") || t == Logic.AtLimit ? Colors[Level.Hot] : t.StartsWith("GPU", StringComparison.Ordinal) ? GpuC : t.StartsWith("CPU", StringComparison.Ordinal) ? CpuC : t.Contains("Memory") || t.Contains("RAM") ? RamC : t == "Running Smoothly" ? Colors[Level.Good] : Dim;
            p.Children.Add(Head("What Held It Back")); var bar = new Grid { Height = 8, Margin = new Thickness(0, 5, 0, 5) }; var words = new WrapPanel();
            foreach (var (title, share) in held)
            {
                bar.ColumnDefinitions.Add(new() { Width = new GridLength(share, GridUnitType.Star) }); var part = new Border { Background = Of(title), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 2, 0) }; Grid.SetColumn(part, bar.ColumnDefinitions.Count - 1); bar.Children.Add(part);
                words.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 2), Children = { new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = Of(title), Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center }, T($"{(title == "Running Smoothly" ? "Nothing" : title)} {share * 100:0}%{(title == "Running Smoothly" ? Plays.Unread(s) : "")}", 12, Dim) } });
            }
            p.Children.Add(bar); p.Children.Add(words);
        }
        if ((s == log.Current || normal.State != "ready" || _moreNormal) && Plays.Before(log.Past, s) is { } was && Plays.Compare(s, was) is { Count: > 0 } c)
        {
            p.Children.Add(Head($"Compared with {was.Start:MMM d}")); var g = new UniformGridPanel(4) { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var (label, text, good) in c) g.Children.Add(new StackPanel { Children = { T(label, 11, Dim), T(text, 12.5, good > 0 ? Colors[Level.Good] : good < 0 ? Colors[Level.Warn] : Text, good != 0) } });
            p.Children.Add(g);
        }
        if (s.Stutters is { Count: > 0 } hitches && hitches.Values.Sum(v => v?.Count ?? 0) is > 0 and var many)
        {
            var title = Head(many == 1 ? "1 Stutter" : $"{many} Stutters"); title.ToolTip = "Short hitches, and what else was going on at that moment. That is a hint, not proof."; p.Children.Add(title);
            foreach (var (why, n) in hitches.Select(x => (x.Key, x.Value?.Count ?? 0)).Where(x => x.Item2 > 0).OrderBy(x => x.Key == Stutters.Unknown).ThenByDescending(x => x.Item2).Take(5)) p.Children.Add(T($"{n} {Stutters.Say(why)}", 12, Dim));
        }
        p.Children.Add(Head("What Happened"));
        if (s.Events.Count == 0) p.Children.Add(T("No overheating or big FPS drops.", 12, Dim));
        foreach (var e in s.Events.Take(12)) p.Children.Add(T(Degrees.Words(Logic.Tidy(e)), 12, Colors[Level.Warn]));
        if (s.Events.Count > 12) p.Children.Add(T($"And {s.Events.Count - 12} more, in the game history file.", 11, Dim));
    }
}
