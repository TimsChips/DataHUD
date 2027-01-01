using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace DataHUD;

/// Half a circle that fills up to a temperature, with a mark where too hot begins. Without a reading it stays empty.
public sealed class HalfDial : FrameworkElement
{
    double? _t; double _hot = 90; Brush _ink = Brushes.Transparent;
    /// The scale ends at 110 °C, or a little over a higher limit.
    public static double Top(double hot) => Math.Max(110, hot + 10);
    public static double Share(double? t, double hot) => t is { } x ? Math.Clamp(x / Top(hot), 0, 1) : 0;
    /// A place on the arc, on a field of 160 by 84.
    public static Point On(double share, double radius = 64) { double a = Math.PI * (1 - share); return new(80 + radius * Math.Cos(a), 76 - radius * Math.Sin(a)); }

    public void Set(double? t, double hot, Brush ink) { if (_t == t && _hot == hot && _ink == ink) return; (_t, _hot, _ink) = (t, hot, ink); InvalidateVisual(); }
    protected override Size MeasureOverride(Size room) { double w = Math.Min(176, room.Width); return new(w, w * 84 / 160); }
    protected override void OnRender(DrawingContext dc)
    {
        double k = ActualWidth / 160; if (k <= 0) return; dc.PushTransform(new ScaleTransform(k, k));
        void Arc(double share, Brush ink)
        {
            if (share <= 0) return; var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(On(0), false, false); c.ArcTo(On(share), new Size(64, 64), 0, false, SweepDirection.Clockwise, true, false); } g.Freeze();
            dc.DrawGeometry(null, new Pen(ink, 11) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
        Arc(1, Panel.Track); Arc(Share(_t, _hot), _ink); double mark = Share(_hot, _hot); dc.DrawLine(new Pen(Panel.Text, 2.5), On(mark), On(mark, 75)); dc.Pop();
    }
}

/// The cards only the one page has. Each takes the place of older ones, which stay in Tiles, switched off.
public sealed partial class Panel
{
    /// Their names. The part before the line is the tab they would belong to, which decides when they are drawn.
    const string CpuDial = "Overview/CPU Dial", GpuDial = "Overview/GPU Dial", FpsChart = "Gaming/FPS over Time", LastGame = "Gaming/Last Game", HeatRoom = "Heat/Room", AppTable = "Apps/Table";
    /// Cards that say nothing without a game. Then the section only shows the last one played.
    static readonly HashSet<string> NeedGame = new() { "GPU/Frame Times", "GPU/Limit Map", FpsChart, "Gaming/Frame Rate", "Gaming/Frame Time", "Gaming/CPU vs GPU", "Overview/Game" };

    /// Makes one of them, or null for a card the tabs have.
    (UIElement El, bool Half, UIElement? Note)? MakeCard(string id) => id switch
    {
        CpuDial => (MakeDial("CPU", CpuC, _cpuDial), true, null), GpuDial => (MakeDial("GPU", GpuC, _gpuDial), true, null), FpsChart => (MakeFps(), false, _fpsNote), LastGame => (MakeLast(), false, null), HeatRoom => (MakeRoom(), false, _roomNote), AppTable => (MakeTable(), false, null), _ => null
    };

    static Rounded Shell(TextBlock title, out StackPanel body, Brush? key = null, UIElement? right = null)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 7), LastChildFill = false }; if (key != null) head.Children.Add(Swatch(key)); head.Children.Add(title);
        if (right != null) { DockPanel.SetDock(right, Dock.Right); head.Children.Add(right); }
        body = new StackPanel { Children = { head } }; return new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 12), Child = body };
    }
    static TextBlock CardTitle(string s) => T(s, 13, Text, true);

    // ---- the two dials ----

    sealed class DialCard { public readonly HalfDial Arc = new(); public readonly Num Now = new(30) { TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom }, Load = new(14), Power = new(14), Speed = new(14); }
    readonly DialCard _cpuDial = new(), _gpuDial = new();

    UIElement MakeDial(string name, Brush color, DialCard d)
    {
        var card = Shell(CardTitle(name), out var body, color); d.Arc.Tag = color; d.Arc.HorizontalAlignment = HorizontalAlignment.Center; var dial = new Grid { Margin = new Thickness(0, 0, 0, 4), Background = Brushes.Transparent, Children = { d.Arc, d.Now } }; body.Children.Add(dial);
        dial.ToolTip = $"{name} temperature. The mark on the arc is where DataHUD calls it too hot. Change it in Settings, Heat.";
        foreach (var (label, n) in new[] { ("Load", d.Load), ("Power", d.Power), ("Speed", d.Speed) }) { var words = T(label, 12.5, Dim); var row = Cols(new[] { 0.0, 80 }, words, n); Hover.Add(row, words, Tips.For(name, label), name + "/" + label); body.Children.Add(row); }
        return card;
    }
    void ShowDial(DialCard d, string part, double? t, double? load, double? power, double? clock)
    {
        var l = Logic.LevelsFor(part); var level = Logic.HeatLevel(t, l.Warm, l.Hot); d.Arc.Set(t, l.Hot, level == Level.Good ? (Brush)d.Arc.Tag : Colors[level]);
        Put(d.Now, t is { } x ? Degrees.Show(x) : null, Degrees.Unit, "0", level == Level.Good ? null : Colors[level]); Put(d.Load, load, "%"); Put(d.Power, power, "W"); Put(d.Speed, clock, "GHz", "0.00");
    }

    // ---- the game ----

    readonly Num _pageFps = new(24) { TextAlignment = TextAlignment.Left }, _pageLow = new(24) { TextAlignment = TextAlignment.Left }, _pageMs = new(24) { TextAlignment = TextAlignment.Left }; Chart _fpsChart = null!; readonly UIElement _fpsNote = Legend((GameC, "Average"), (CpuC, "Slowest 1%")), _roomNote = T("The line is too hot", 11, Dim); // the pencil's buttons take their place
    UIElement MakeFps()
    {
        var card = Shell(CardTitle("Frame Rate"), out var body, null, _fpsNote); var tiles = new UniformGridPanel(3) { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (label, n) in new[] { ("Frame Rate", _pageFps), ("Slowest 1%", _pageLow), ("Time per Frame", _pageMs) }) { var words = T(label, 11.5, Dim); var tile = new StackPanel { Background = Brushes.Transparent, Children = { words, n } }; Hover.Add(tile, words, Tips.For("Game", label), "Game/" + label); tiles.Children.Add(tile); }
        body.Children.Add(tiles); body.Children.Add(_fpsChart = new Chart(CardInner, 124, "", 4, (CpuC, x => x.FpsLow), (GameC, x => x.Fps))); return card;
    }

    readonly TextBlock _lastName = CardTitle("Last Game"), _lastWords = T("", 12.5, Dim); readonly Num _lastFps = new(24) { TextAlignment = TextAlignment.Left }, _lastLow = new(24) { TextAlignment = TextAlignment.Left }, _lastLong = new(24) { TextAlignment = TextAlignment.Left }; UniformGridPanel _lastTiles = null!; long _lastAt;
    UIElement MakeLast()
    {
        var card = Shell(_lastName, out var body); _lastTiles = new UniformGridPanel(3); foreach (var (label, n) in new[] { ("Average", _lastFps), ("Slowest 1%", _lastLow), ("Length", _lastLong) }) { var words = T(label, 11.5, Dim); var tile = new StackPanel { Background = Brushes.Transparent, Children = { words, n } }; Hover.Add(tile, words, Tips.For("Sessions", label), "Sessions/" + label); _lastTiles.Children.Add(tile); }
        body.Children.Add(_lastTiles); body.Children.Add(_lastWords); return card;
    }
    void ShowLast()
    {
        if (_lastAt != 0 && Environment.TickCount64 - _lastAt < 10_000) return; _lastAt = Environment.TickCount64; var l = _playedGames(); var g = l.Count > 0 ? l[^1] : null; // a game that just ended is saved a moment later
        _lastName.Text = g == null ? "Last Game" : "Last Game: " + g.App; _lastTiles.Visibility = g == null ? Visibility.Collapsed : Visibility.Visible; _lastWords.Visibility = g == null ? Visibility.Visible : Visibility.Collapsed; _lastWords.Text = "After a game, this shows how it ran."; if (g == null) return;
        Put(_lastFps, g.AvgFps > 0 ? g.AvgFps : null, "FPS"); Put(_lastLow, g.UsualLow, "FPS"); Put(_lastLong, Math.Max(1, (g.End - g.Start).TotalMinutes), "min");
    }

    bool? _gameThere { get => _sheet!.Game; set => _sheet!.Game = value; }
    /// With a game the frame cards, without one only the last game. While cards are being edited all of them.
    void MarkGame(bool open)
    {
        bool all = Customizing; if (_gameThere == open && _allThere == all) return; (_gameThere, _allThere) = (open, all); var f = _sections[1].Flow;
        foreach (var p in f.Pieces) p.Here = all || (p.Id == LastGame ? !open : open || !NeedGame.Contains(p.Id)); f.Editing = f.Editing; ShowTiles();
    }
    bool _allThere { get => _sheet!.AllCards; set => _sheet!.AllCards = value; }

    // ---- room before too hot ----

    const double RoomMark = 0.88; static readonly double[] RoomCols = { 104, 0, 64, 64 };
    sealed class Lane { public required string Part; public required Func<Sample, double?> Get; public Grid Row = null!; public readonly Meter Bar = new(10, RoomMark) { Margin = new Thickness(0, 0, 14, 0) }; public readonly Num Now = new(14), Hot = new(12, Dim, false); public bool Ever; }
    readonly List<Lane> _lanesOfHeat = new(); StackPanel _roomRows = null!;

    UIElement MakeRoom()
    {
        var card = Shell(CardTitle("Room Before Too Hot"), out var body, null, _roomNote); body.Children.Add(_roomRows = new StackPanel());
        AddLane("CPU", x => x.CpuTemp); AddLane("GPU", x => x.GpuTemp); AddLane("GPU Hot Spot", x => x.GpuHotSpot); AddLane("Video Memory", x => x.GpuMemTemp); AddLane("RAM", x => x.RamTemp); AddLane("Motherboard", x => x.BoardTemp); return card;
    }
    void AddLane(string part, Func<Sample, double?> get)
    {
        var words = T(part, 13, Text); var l = new Lane { Part = part, Get = get }; l.Row = Cols(RoomCols, words, l.Bar, l.Now, l.Hot); Hover.Add(l.Row, words, Tips.For("Temperatures", part), "Temperatures/" + part); _lanesOfHeat.Add(l); _roomRows.Children.Add(l.Row);
    }
    /// How far the bar goes: the line stands where too hot begins.
    internal static double Along(double? t, double hot) => t is { } x && hot > 0 ? Math.Clamp(x / hot * RoomMark, 0, 1) : 0;
    void ShowRoom(Sample s)
    {
        foreach (var d in s.Drives.Keys) if (_lanesOfHeat.All(l => l.Part != "Drive " + d)) AddLane("Drive " + d, x => x.Drives.TryGetValue(d, out var t) ? t : null);
        foreach (var l in _lanesOfHeat)
        {
            var t = l.Get(s); l.Ever |= t != null; l.Row.Visibility = l.Ever || l.Part is "CPU" or "GPU" ? Visibility.Visible : Visibility.Collapsed; // what this PC never tells has no row; what it told before gets a dash
            var at = Logic.LevelsFor(l.Part); var level = Logic.HeatLevel(t, at.Warm, at.Hot); l.Bar.Set(Along(t, at.Hot), Colors[level]); Put(l.Now, t is { } x ? Degrees.Show(x) : null, Degrees.Unit, "0", level == Level.Good ? null : Colors[level]); Put(l.Hot, Degrees.Show(at.Hot), Degrees.Unit);
        }
    }

    // ---- the apps ----

    /// One app with its four numbers. Null is one that isn't known.
    internal sealed record AppLine(string Name, string? Tip, ImageSource? Icon, double?[] Values);
    const int TableRows = 6; int _tableSort; IReadOnlyList<AppUse>? _tableApps; static readonly double[] TableCols = { 26, 0, 62, 62, 66, 72 };
    readonly Button[] _tableHeads = new Button[4]; readonly List<(Grid Row, AppRow Head, TextBlock Name, Num[] Values, Meter[] Bars)> _tableLines = new();
    static readonly (string Name, string Tip)[] TableHeads =
    {
        ("CPU", "Share of the processor."), ("GPU", "Share of the graphics card."), ("RAM", "Memory in use."), ("Internet", "Download and upload together in the last 5 minutes, as Windows counts them. A dash means Windows names nothing for it.")
    };

    UIElement MakeTable()
    {
        var card = Shell(CardTitle("Apps by Use"), out var body); var heads = new UIElement[6]; heads[0] = new TextBlock(); heads[1] = T("App", 11, Dim);
        for (int i = 0; i < 4; i++)
        {
            int n = i; var b = _tableHeads[i] = new Button { FontSize = 11, Padding = new Thickness(4, 2, 0, 3), Template = Pill(), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = TableHeads[i].Tip + " Click to sort by it." };
            b.Click += (_, _) => { _tableSort = n; if (_tableApps is { } a) ShowTable(a); }; heads[i + 2] = b;
        }
        body.Children.Add(Cols(TableCols, heads));
        for (int i = 0; i <= TableRows; i++)
        {
            if (i == TableRows) body.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 5, 0, 3) }); // the last one is Windows, apart from the apps
            var head = new AppRow { Value = null!, Root = null! }; var name = head.Name; name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
            var v = Enumerable.Range(0, 4).Select(_ => new Num(13)).ToArray(); var bars = new[] { CpuC, GpuC, RamC, GameC }.Select(c => new Meter(4) { Margin = new Thickness(10, 2, 0, 0), Tag = c }).ToArray(); var cells = new UIElement[6]; cells[0] = head.Badge(); cells[1] = name; for (int k = 0; k < 4; k++) cells[k + 2] = new StackPanel { Children = { v[k], bars[k] } };
            var row = Cols(TableCols, cells); body.Children.Add(row); _tableLines.Add((row, head, name, v, bars));
        }
        return card;
    }

    /// The apps in this order, most first. One whose number isn't known comes last.
    internal static List<AppLine> TableOf(IReadOnlyList<AppUse> apps, IReadOnlyList<AppTraffic>? traffic, int sort)
    {
        var net = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); foreach (var t in traffic ?? Array.Empty<AppTraffic>()) net[t.Label] = net.GetValueOrDefault(t.Label) + t.Down + t.Up;
        return apps.Apps().Where(a => !WindowsParts.IsPart(a.Name)).Select(a => new AppLine(a.Label + (a.Count > 1 ? $"  ×{a.Count}" : ""), WindowsParts.About(a.Name, a.Count), a.Icon, new double?[] { a.Cpu, a.Gpu, a.Ram, net.TryGetValue(a.Label, out var mb) ? mb : null }))
            .Where(l => l.Values.Any(v => v >= 0.05)).OrderByDescending(l => l.Values[sort] ?? -1).ThenByDescending(l => l.Values[0]).ToList();
    }

    void ShowTable(IReadOnlyList<AppUse> apps)
    {
        if (_tableLines.Count == 0 || !Sees(3, AppTable)) return; _tableApps = apps; var top = TableOf(apps, Traffic.Last, _tableSort).Take(TableRows).ToList();
        for (int i = 0; i < 4; i++) { bool on = i == _tableSort; _tableHeads[i].Content = TableHeads[i].Name + (on ? " ↓" : ""); _tableHeads[i].Foreground = on ? Text : Dim; System.Windows.Automation.AutomationProperties.SetName(_tableHeads[i], "Sort by " + TableHeads[i].Name); }
        var parts = apps.Where(a => WindowsParts.IsPart(a.Name)).ToList(); var windows = new AppLine("Windows", "All parts of Windows together. They run your PC, so there is nothing to close.", Icons.Named(WindowsParts.Row), new double?[] { Total(parts, a => a.Cpu, false), Total(parts, a => a.Gpu, true), Total(parts, a => a.Ram, false), null });
        double[] most = Enumerable.Range(0, 4).Select(k => Math.Max(k == 2 ? 1 : 5, top.Max(l => l.Values[k]) ?? 0)).ToArray(); // as in the lists by CPU, RAM and GPU: small ones don't fill a bar
        for (int i = 0; i < _tableLines.Count; i++)
        {
            var (row, head, name, v, bars) = _tableLines[i]; var l = i == TableRows ? windows : i < top.Count ? top[i] : null; row.Visibility = l == null ? Visibility.Hidden : Visibility.Visible; if (l == null) continue; // keeps its room
            head.Icon.Source = l.Icon; head.Letter.Text = l.Icon == null ? l.Name[..1].ToUpperInvariant() : ""; ((UIElement)head.Letter.Parent).Visibility = l.Icon == null ? Visibility.Visible : Visibility.Hidden; name.Text = l.Name; name.ToolTip = l.Tip;
            for (int k = 0; k < 4; k++)
            {
                if (l.Values[k] is not { } x) v[k].Set("–"); else if (k == 3) { var t = Traffic.Size(x).Split('\u2009'); v[k].Set(t[0], t.Length > 1 ? t[1] : ""); } else v[k].Set(x.ToString("0.0"), k == 2 ? "GB" : "%");
                bars[k].Set(l.Values[k] / most[k], (Brush)bars[k].Tag);
            }
        }
    }

    // ---- once a second, and when a section wakes ----

    void ShowPage(Sample s, IReadOnlyList<Sample> h)
    {
        if (!Scrolling || _sections.Count == 0 || h.Count == 0) return; bool open = PageSays.GameOpen(s); MarkGame(open);
        if (Sees(0, CpuDial)) ShowDial(_cpuDial, "CPU", s.CpuTemp, s.CpuLoad, s.CpuPower, s.CpuClock); if (Sees(0, GpuDial)) ShowDial(_gpuDial, "GPU", s.GpuTemp, s.GpuLoad, s.GpuPower, s.GpuClock);
        if (Sees(1, FpsChart)) { Put(_pageFps, s.Fps, "FPS"); Put(_pageLow, s.FpsLow, "FPS"); Put(_pageMs, s.FrameMs, "ms", "0.0"); _fpsChart.Fit(h, 20, false); }
        if (Sees(1, LastGame)) ShowLast(); if (Sees(2, HeatRoom)) ShowRoom(s);
        var lately = PageSays.Lately(h); foreach (var p in _sections) if (p.Nap.Awake) SaySection(p, lately);
        ShowDeepPage(h);
    }

    void SaySection(Section p, Sample s)
    {
        string? words = p.Name switch
        {
            "Now" => PageSays.Now(s), "Game" => PageSays.Game(s), "Heat" => PageSays.Heat(s), "Apps" => PageSays.Apps(s), "Internet" => PageSays.Internet(s),
            "Past Games" => PageSays.Past((_sessionsView.Tag as SessionLog)?.Past.Count ?? (Showing == View.Inspect ? _compare.Count : 0)), _ => _parts7 != null ? "What is inside this PC." : null
        };
        words = p.Calm.Take(words, Environment.TickCount64); p.Says.Text = words ?? ""; p.Says.Visibility = words == null || _alone ? Visibility.Collapsed : Visibility.Visible;
    }
    internal string? SaidUnder(string section) { var p = _sections.First(x => x.Name == section); return p.Says.Visibility == Visibility.Visible ? p.Says.Text : null; }
    internal string TableText => string.Join(" | ", _tableLines.Where(l => l.Row.Visibility == Visibility.Visible).Select(l => l.Name.Text + " " + string.Join(" ", l.Values.Select(v => v.Shown.Text))));
    internal string RoomText => string.Join(" | ", _lanesOfHeat.Where(l => l.Row.Visibility == Visibility.Visible).Select(l => $"{l.Part} {l.Now.Shown.Text} of {l.Hot.Shown.Text}"));
    internal string DialText => $"{_cpuDial.Now.Shown.Text} {_cpuDial.Load.Shown.Text} {_cpuDial.Power.Shown.Text} | {_gpuDial.Now.Shown.Text} {_gpuDial.Load.Shown.Text}";
    internal void SortTable(int k) => _tableHeads[k].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
}
