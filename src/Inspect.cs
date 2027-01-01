using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// Inspect: a wider page with tabs of its own, for people who want to see what Windows itself is doing.
public sealed partial class Panel
{
    const double DeepW = 780, DeepCard = (DeepW - 34 - 8) / 2 - 28;
    static readonly string[] DeepNames = { "System", "CPU", "GPU", "Memory", "Storage", "Network", "Processes", "Windows", "All Data", "Device" };
    static readonly int[] DeepFrom = { 0, 2, 1, 6, 0, 8, 0, 9 }; // the Inspect tab closest to each tab of Look
    const int DeepAll = 8, DeepDevice = 9, DeepProcs = 6, DeepWindows = 7;

    /// What the open tab is drawn from. Deep readings start when Inspect is opened, so the older seconds are empty.
    sealed record Seen(Sample S, IReadOnlyList<Sample> H, IReadOnlyList<Deep?> D, DeepLists? L) { public Deep? Now => L?.Now; }

    static readonly DeepReader Reader = new(); // one for all windows
    static readonly List<Deep?> _deepLog = new();
    readonly Grid _deepBar = new() { Margin = new Thickness(0, 13, 0, 10), Visibility = Visibility.Collapsed };
    readonly Pages _deepBody = new() { Visibility = Visibility.Collapsed };
    readonly Button[] _deepTabs = new Button[DeepNames.Length];
    readonly DockPanel[] _deepPages = new DockPanel[DeepNames.Length]; readonly Roll[] _deepRolls = new Roll[DeepNames.Length];
    readonly List<(int tab, IScrolls list)> _lists = new(); // under other cards; Processes has a page of its own
    readonly List<(int tab, Action<Seen> show, StackPanel? of)> _deepFills = new();
    readonly ProcList _procList = new();
    int _deepTab, _lookTab; // where Look was

    /// The width of the panel before it is shrunk to fit a small screen.
    double Wide => InSettings ? SettingsW : Showing == View.Inspect ? DeepW : W;
    /// The tab of Look on screen, 5 for All Data, or -1.
    public int Shown => Showing == View.Glance ? -1 : Showing == View.Look ? Tab : _deepTab == DeepAll ? 5 : _deepTab == DeepDevice ? 7 : -1;

    // ---- building blocks ----

    int _making; // the tab being built
    Border DeepCardOf(string title, out StackPanel body, Brush? key = null, UIElement? right = null)
    {
        body = new StackPanel(); var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = false };
        if (key != null) head.Children.Add(Swatch(key));
        head.Children.Add(T(title, 13, Text, true)); if (right != null) { DockPanel.SetDock(right, Dock.Right); head.Children.Add(right); }
        body.Children.Add(head); _tipCards.Add((title, body));
        var card = new Rounded { Background = CardBack, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8), Child = body };
        _deepTitles[card] = _deepBodies[body] = DeepNames[_making] + "/" + title; return card;
    }
    void Whole(FrameworkElement card) => _deepPlan.Add((_making, card, null, false));
    /// A card whose list fills the rest of the page. "least" is how many rows always fit.
    void Rest(string title, LiveList list, int least, Brush? key = null, UIElement? right = null)
    {
        var card = DeepCardOf(title, out var body, key, right); var head = body.Children[0]; body.Children.Remove(head); DockPanel.SetDock(head, Dock.Top);
        if (Tips.For(title, title) is { } tip && ((DockPanel)head).Children.OfType<TextBlock>().FirstOrDefault() is { } words) Hover.Add(words, words, tip, title + "/" + title);
        card.Child = new DockPanel { Children = { head, new Leftover(list, 30 + least * 23) } }; _lists.Add((_making, list)); _deepPlan.Add((_making, card, null, true));
    }
    /// Asks for a little room and takes what it gets, so a long list never makes the panel taller. Fixed, on the page that scrolls, it is always that small.
    sealed class Leftover : Decorator
    {
        readonly double _least; bool _fixed; public bool Fixed { set { if (value == _fixed) return; _fixed = value; InvalidateMeasure(); } } public Leftover(UIElement child, double least) { Child = child; _least = least; }
        protected override System.Windows.Size MeasureOverride(System.Windows.Size room)
        {
            if (_fixed) { Child.Measure(new System.Windows.Size(room.Width, _least)); return new System.Windows.Size(0, _least); }
            if (double.IsInfinity(room.Height)) return new System.Windows.Size(0, _least);
            Child.Measure(room); return new System.Windows.Size(0, Math.Max(0, room.Height));
        }
        protected override System.Windows.Size ArrangeOverride(System.Windows.Size size) { Child.Arrange(new Rect(size)); return size; }
    }
    void Pair(FrameworkElement a, FrameworkElement b) => _deepPlan.Add((_making, a, b, false));
    void OnShow(Action<Seen> go, StackPanel? of = null) => _deepFills.Add((_making, go, of));
    TextBlock Note(string s = "") => T(s, 11, Dim);
    static StackPanel Beside(params UIElement[] parts) { var p = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal }; foreach (var e in parts) p.Children.Add(e); return p; }

    /// A name, its recent past and its value now.
    void Trend(StackPanel to, string label, Brush color, string unit, string fmt, Func<Sample, double?>? main, Func<Deep, double?>? deep = null, Func<double, (string, string)>? write = null)
    {
        var line = new Spark(color) { Margin = new Thickness(0, 0, 4, 0), Height = 20 }; var n = N(13); var row = Cols(new[] { 124.0, 0, 84 }, T(label, 12.5, Text), line, n); row.Margin = new Thickness(0, 1.5, 0, 1.5); to.Children.Add(row);
        OnShow(x =>
        {
            var v = main != null ? x.H.Select(main).ToList() : x.D.Select(d => d == null ? null : deep!(d)).ToList(); line.Set(v, unit);
            row.Visibility = main != null && Given.Never(main) || Sensors.Alone && v.Count > 5 && v.All(y => y == null) ? Visibility.Collapsed : Visibility.Visible;
            if (v.Count == 0 || v[^1] is not { } now) { n.Set("–"); return; }
            var (s, u) = write?.Invoke(now) ?? Degrees.Write(now, fmt, unit); n.Set(s, u);
        }, to);
    }
    void Fact(StackPanel to, string label, Func<Seen, (string v, string u)> get, Func<Seen, Brush?>? ink = null)
    {
        var n = N(13); n.TextTrimming = TextTrimming.CharacterEllipsis; n.TextWrapping = TextWrapping.NoWrap; var row = Cols(new[] { 150.0, 0 }, T(label, 12.5, Text), n); row.Margin = new Thickness(0, 2.5, 0, 2.5); to.Children.Add(row);
        int none = 0; OnShow(x => { var (v, u) = get(x); n.Set(v == "" ? "–" : v, v == "" ? "" : u, ink?.Invoke(x)); none = v is "" or "–" && u == "" ? none + 1 : 0; row.Visibility = Sensors.Alone && none > 5 ? Visibility.Collapsed : Visibility.Visible; }, to); // only HWiNFO64 knows it. A dash that says why stays
    }
    /// No only where something looked. Where nothing can tell, a dash and why.
    internal static (string, string) Slowed(Sample s) => s.CpuThrottle ? ("Yes", "") : s.KnowsSlowing ? ("No", "") : ("–", "Not Read");
    static (string, string) Say(double? v, string fmt, string unit) => v is { } x ? Degrees.Write(x, fmt, unit) : ("–", "");
    /// 43512 becomes 43.5 K.
    public static (string n, string u) Many(double v) => v >= 1e6 ? ((v / 1e6).ToString("0.0"), "M/s") : v >= 1e4 ? ((v / 1e3).ToString("0.0"), "K/s") : (v.ToString(v < 10 && v > 0 ? "0.0" : "0"), "/s");
    static (string, string) Size(double? gb) => gb is not { } g ? ("–", "") : g >= 1 ? (g.ToString("0.0"), "GB") : ((g * 1024).ToString("0"), "MB");
    static string Join((string n, string u) x) => x.u == "" ? x.n : x.n + "\u2009" + x.u;

    /// Rows of text under column titles. Rows are kept and refilled, so a tooltip under the pointer stays open.
    sealed class Table
    {
        readonly StackPanel _to; readonly double[] _cols; readonly int _left, _keep; readonly List<(Grid row, TextBlock[] cells)> _rows = new(); readonly TextBlock _none; readonly Action<Grid, int>? _made;
        public Table(StackPanel to, double[] cols, string[] heads, string none, int left = 1, int keep = 0, Action<Grid, int>? made = null)
        {
            _keep = keep; _made = made;
            _to = to; _cols = cols; _left = left; _none = T(none, 12, Dim); _none.Margin = new Thickness(0, 2, 0, 2); var h = Cols(cols, heads.Select((x, i) => (UIElement)T(x, 11, Dim, false, i < left ? TextAlignment.Left : TextAlignment.Right)).ToArray()); h.Margin = new Thickness(0, 0, 0, 1); to.Children.Add(h); to.Children.Add(_none);
        }
        public int Count { get; private set; }
        /// Rows held free stay invisible but keep their room, so the page does not jump.
        public void Fill(IReadOnlyList<string[]> rows, IReadOnlyList<string>? tips = null, Func<int, int, Brush?>? ink = null)
        {
            Count = rows.Count; _none.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            while (_rows.Count < Math.Max(rows.Count, _keep))
            {
                var c = _cols.Select((_, i) => { var t = T("", 12.5, i == 0 ? Text : Panel.Text, false, i < _left ? TextAlignment.Left : TextAlignment.Right); t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; if (i < _left) t.Margin = new Thickness(0, 0, 10, 0); return t; }).ToArray();
                var g = Cols(_cols, c); g.Margin = new Thickness(0, 2, 0, 2); g.Background = System.Windows.Media.Brushes.Transparent; _made?.Invoke(g, _rows.Count); _rows.Add((g, c)); _to.Children.Add(g);
            }
            for (int r = 0; r < _rows.Count; r++)
            {
                var (row, cells) = _rows[r]; row.Visibility = r < rows.Count ? Visibility.Visible : r < _keep && !(rows.Count == 0 && r == 0) ? Visibility.Hidden : Visibility.Collapsed; if (r >= rows.Count) continue;
                for (int i = 0; i < cells.Length; i++) { cells[i].Text = rows[r][i]; cells[i].Foreground = ink?.Invoke(r, i) ?? Text; }
                if (!Equals(row.ToolTip, tips?[r])) row.ToolTip = tips?[r] is { Length: > 0 } t ? t : null;
            }
        }
    }

    /// One bar split into parts, with the parts named under it.
    sealed class Split
    {
        readonly Grid _bar = new() { Height = 14, Margin = new Thickness(0, 2, 0, 7) }; readonly List<(Border part, Num n)> _parts = new(); readonly string _unit, _fmt;
        public readonly StackPanel El;
        public Split(string unit, string fmt, params (string name, Brush color, double strength)[] parts)
        {
            _unit = unit; _fmt = fmt; var names = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            for (int i = 0; i < parts.Length; i++)
            {
                var (name, color, k) = parts[i]; var b = new Border { Background = color, Opacity = k, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, i == parts.Length - 1 ? 0 : 2, 0) }; _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) }); Grid.SetColumn(b, i); _bar.Children.Add(b);
                var n = N(13); n.TextAlignment = TextAlignment.Left; var key = Swatch(color); key.Opacity = k; _parts.Add((b, n));
                names.Children.Add(new StackPanel { Children = { T(name, 11.5, Dim), new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { key, n } } } });
            }
            El = new StackPanel { Children = { _bar, names } };
        }
        public void Set(params double?[] v) { for (int i = 0; i < _parts.Count; i++) { _bar.ColumnDefinitions[i].Width = new GridLength(Math.Max(0, v[i] ?? 0), GridUnitType.Star); _parts[i].n.Set(v[i]?.ToString(_fmt) ?? "–", v[i] == null ? "" : _unit); } }
    }

    /// The first HWiNFO reading with this name, from a sensor that starts this way.
    Raw? Hw(string label, string sensor = "") { foreach (var r in _raw) if (r.Label.Equals(label, StringComparison.OrdinalIgnoreCase) && r.Sensor.StartsWith(sensor, StringComparison.Ordinal)) return r; return null; }
    (string, string) HwSay(string label, string sensor = "") => Hw(label, sensor) is { } r ? AllData.Nice(r.Now, r.Unit, r.Label) : ("–", "");

    // ---- the tabs ----

    void BuildInspect()
    {
        var bar = _deepBar;
        for (int i = 0; i < DeepNames.Length; i++)
        {
            int n = i; bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DeepNames[i].Length + 5, GridUnitType.Star) });
            var t = _deepTabs[i] = new Button { Content = DeepNames[i], FontSize = 12.5, Padding = new Thickness(2, 6, 2, 7), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand }; t.Click += (_, _) => SelectDeep(n); Grid.SetColumn(t, i); bar.Children.Add(t);
        }
        _deepBody.Children.Add(_procList);

        _making = 0; BuildSystem(); _making = 1; BuildDeepCpu(); _making = 2; BuildDeepGpu(); _making = 3; BuildDeepMemory(); _making = 4; BuildStorage(); _making = 5; BuildDeepNetwork(); _making = DeepWindows; BuildWindows();
        HouseDeep();
    }

    static readonly string[] MemoryParts = { "In Use", "Modified", "Standby", "Free" };
    Split MemorySplit() => new("GB", "0.0", MemoryParts.Zip(new (Brush, double)[] { (RamC, 1), (CpuC, 0.9), (RamC, 0.45), (Track, 1) }, (n, c) => (n, c.Item1, c.Item2)).ToArray());
    static void ShowMemory(Split to, Seen x) => to.Set(x.Now?.InUse, x.Now?.Modified, x.Now?.Standby, x.Now?.Free);
    TextBlock Installed() { var t = Note(); OnShow(x => t.Text = x.S.RamTotal is { } r ? $"{r:0.0} GB" : ""); return t; }

    void EngineTrends(StackPanel to) { foreach (var k in DeepReader.EngineKinds) Trend(to, k, GpuC, "%", "0", null, d => d.Engines.TryGetValue(k, out var v) ? v : null); }

    void BuildSystem()
    {
        var names = new StackPanel(); foreach (var n in Lanes.Names) { var t = T(n, 11, Dim); t.Height = Lanes.Row; names.Children.Add(new StackPanel { Children = { t } }); }
        var lanes = DeepCardOf("Event Lanes", out var c, null, _laneNote); c.Children.Add(Cols(new[] { 78.0, 0 }, names, _lanes)); Whole(lanes); OnShow(x => _lanes.Show(x.H));

        var k = DeepCardOf("Kernel", out var a, CpuC, Spanned(Note()));
        Trend(a, "Context Switches", CpuC, "/s", "0", null, d => d.Switches, Many); Trend(a, "System Calls", CpuC, "/s", "0", null, d => d.Calls, Many); Trend(a, "Interrupts", CpuC, "/s", "0", null, d => d.Interrupts, Many);
        Trend(a, "DPC Time", CpuC, "%", "0.0", null, d => d.Dpc); Trend(a, "Run Queue", CpuC, "", "0", null, d => d.Queue);
        var g = DeepCardOf("GPU Engines", out var b, GpuC, Spanned(Note())); EngineTrends(b); Pair(k, g);

        var m = DeepCardOf("Physical Memory", out c, RamC, Installed()); var split = MemorySplit(); c.Children.Add(split.El); Whole(m); OnShow(x => ShowMemory(split, x));

        var d1 = DeepCardOf("Drives", out a); var drives = new Table(a, new[] { 0.0, 62, 62, 54, 60 }, new[] { "Drive", "Read", "Write", "Queue", "IOPS" }, "Waiting for the first readings.");
        OnShow(x => drives.Fill(x.L?.Drives.Take(5).Select(v => new[] { v.Name, Ms(v.ReadMs), Ms(v.WriteMs), v.Queue.ToString("0"), (v.Reads + v.Writes).ToString("#,0") }).ToList() ?? new()));
        var t1 = DeepCardOf("Totals", out b);
        Fact(b, "Processes", x => Say(x.Now?.Processes, "#,0", "")); Fact(b, "Threads", x => Say(x.Now?.Threads, "#,0", "")); Fact(b, "Handles", x => Say(x.Now?.Handles, "#,0", "")); Fact(b, "Open Connections", x => Say(x.Now?.Open, "0", ""));
        Pair(d1, t1);
        BuildEvents(6, false);
    }
    static string Ms(double? v) => v is { } x ? x.ToString(x < 10 ? "0.00" : "0") + "\u2009ms" : "–";

    void BuildDeepCpu()
    {
        var map = DeepCardOf("CPU Threads", out var c, CpuC, _coreNote); c.Children.Add(_coreMap); Whole(map); OnShow(x => { _coreMap.Clocks = x.L?.Clocks ?? Array.Empty<double>(); _coreMap.Show(x.H); });

        var use = DeepCardOf("Processor Time", out var a, CpuC); var split = new Split("%", "0", ("Apps", CpuC, 1), ("Windows", CpuC, 0.6), ("Drivers", Colors[Level.Hot], 0.9), ("Idle", Track, 1)); a.Children.Add(split.El);
        OnShow(x => { var d = x.Now; double? low = d?.Dpc + d?.Interrupt, own = d?.Kernel - low; if (own < 0) own = 0; split.Set(d?.User, own, low, 100 - d?.User - own - low is { } idle ? Math.Max(0, idle) : null); }); var gap = new Border { Height = 7 }; a.Children.Add(gap);
        Trend(a, "Kernel Time", CpuC, "%", "0.0", null, d => d.Kernel); Trend(a, "DPC Time", CpuC, "%", "0.0", null, d => d.Dpc); Trend(a, "Interrupt Time", CpuC, "%", "0.0", null, d => d.Interrupt);
        var heat = DeepCardOf("Sensors", out var b, CpuC, Spanned(Note()));
        Trend(b, "Temperature", CpuC, "°C", "0", s => s.CpuTemp); Trend(b, "Clock", CpuC, "GHz", "0.00", s => s.CpuClock); Trend(b, "Package Power", CpuC, "W", "0", s => s.CpuPower); Trend(b, "Busiest Thread", CpuC, "%", "0", s => s.CpuCoreMax);
        Fact(b, "Core Voltage", _ => _raw.FirstOrDefault(r => r.Type == 2 && r.Sensor.StartsWith("CPU", StringComparison.Ordinal) && (r.Label.StartsWith("CPU VDDCR_VDD Voltage", StringComparison.Ordinal) || r.Label.StartsWith("CPU Core Voltage", StringComparison.Ordinal) || r.Label is "Core 0 VID" or "CPU Core VID")) is { Label: not null } v ? AllData.Nice(v.Now, v.Unit) : ("–", "")); Pair(use, heat);

        var lim = DeepCardOf("Limits", out a, CpuC);
        Fact(a, "Power, of Limit", x => x.S.CpuPower is { } p ? x.S.CpuPowerLimit is { } l ? ($"{p:0} of {l:0}", "W") : ($"{p:0}", "W") : ("–", ""));
        Fact(a, "Current, of Limit", _ => HwSay("CPU TDC Limit", "CPU")); Fact(a, "Peak Current, of Limit", _ => HwSay("CPU EDC Limit", "CPU")); Fact(a, "Heat, of Limit", _ => HwSay("Thermal Limit", "CPU"));
        Fact(a, "Slowed by Heat", x => Slowed(x.S), x => x.S.CpuThrottle ? Colors[Level.Hot] : null);
        var sleep = DeepCardOf("Sleep and Scheduling", out b, CpuC, Link("Power Plan", "Power Options"));
        Fact(b, "Light Sleep (C1)", x => Say(x.Now?.C1, "0", "%")); Fact(b, "Deep Sleep (C2, C3)", x => Say(x.Now?.C2 + x.Now?.C3, "0", "%")); Fact(b, "Parked Threads", x => x.L is { Clocks.Length: > 0 } l ? ($"{l.Parked}", $"of {l.Clocks.Length}") : ("–", ""));
        Fact(b, "Run Queue", x => Say(x.Now?.Queue, "0", "")); Fact(b, "Timer Resolution", x => x.L?.Timer > 0 ? (x.L.Timer.ToString("0.0#"), "ms") : ("–", "")); Pair(lim, sleep);

        TopList("Busiest Processes", CpuC, 5, "CPU", "Threads", "Priority");
    }

    /// Every process with a few of its numbers, sorted by the first of them until another title is clicked.
    void TopList(string title, Brush? key, int least, params string[] columns)
    {
        var list = new ProcList(new[] { "Process", "PID" }.Concat(columns).ToArray(), 2, false, 108); Rest(title, list, least, key, ProcList.Toggle()); OnShow(x => list.Show(x.L?.Procs ?? new()));
    }

    void BuildDeepGpu()
    {
        var tr = DeepCardOf("Frame Times", out var c, null, Legend((GpuC, "Average"), (CpuC, "Slowest 1%"))); var tiles = new UniformGridPanel(6) { Margin = new Thickness(0, 0, 0, 6) }; c.Children.Add(tiles); c.Children.Add(_trace); Whole(tr); OnShow(x => _trace.Show(x.H));
        foreach (var (name, unit, fmt, get) in new (string, string, string, Func<Sample, double?>)[] { ("Frame Rate", "FPS", "0", s => s.Fps), ("1% Low", "FPS", "0", s => s.FpsLow), ("0.1% Low", "FPS", "0", s => s.FpsLow01), ("Frame Time", "ms", "0.0", s => s.FrameMs), ("CPU Busy", "ms", "0.0", s => s.CpuBusy), ("GPU Busy", "ms", "0.0", s => s.GpuBusy) })
        { var n = N(16); n.TextAlignment = TextAlignment.Left; tiles.Children.Add(new StackPanel { Children = { T(name, 11.5, Dim), n } }); OnShow(x => { var (v, u) = Say(get(x.S), fmt, unit); n.Set(v, u); }); }

        _limitShare.LineHeight = 18; _limitShare.Margin = new Thickness(0, 8, 0, 0); var side = new StackPanel { Margin = new Thickness(12, 2, 0, 0), Children = { T("Right Now", 11.5, Dim), _limitNow, _limitShare } };
        var map = DeepCardOf("Limit Map", out var a); a.Children.Add(Cols(new[] { 212.0, 0 }, _limitMap, side)); OnShow(ShowLimits);
        var eng = DeepCardOf("GPU Engines", out var b, GpuC, Spanned(Note())); EngineTrends(b); Trend(b, "Memory Clock", GpuC, "GHz", "0.00", null, d => d.MemClock); Pair(map, eng);

        var sen = DeepCardOf("Sensors", out a, GpuC, Spanned(Note()));
        Trend(a, "Temperature", GpuC, "°C", "0", s => s.GpuTemp); Trend(a, "Hotspot", GpuC, "°C", "0", s => s.GpuHotSpot); Trend(a, "VRAM Temp", GpuC, "°C", "0", s => s.GpuMemTemp); Trend(a, "Core Clock", GpuC, "GHz", "0.00", s => s.GpuClock); Trend(a, "Board Power", GpuC, "W", "0", s => s.GpuPower);
        var st = DeepCardOf("Card State", out b, GpuC);
        Fact(b, "Held Back By", x => (x.L?.Limit ?? "–", ""), x => x.L?.Limit is "Heat" or "Power Supply" ? Colors[Level.Hot] : null); Fact(b, "Power, of Limit", x => x.S.GpuPower is { } p ? x.S.GpuPowerLimit is { } l ? ($"{p:0} of {l:0}", "W") : ($"{p:0}", "W") : ("–", ""));
        Fact(b, "Performance State", x => (x.L?.PState is { } p ? "P" + p : "–", "")); Fact(b, "PCIe Link", x => x.L is { Gen: { } g, Lanes: { } n } l ? ($"{g}.0 x{n}", l.MaxGen != null ? $"of {l.MaxGen}.0 x{l.MaxLanes}" : "") : ("–", ""));
        Fact(b, "VRAM", x => x.S.VramUsed is { } v ? (v.ToString("0.0"), $"of {x.S.VramTotal:0} GB") : ("–", "")); Fact(b, "Shared Memory", x => Size(x.Now?.SharedVram)); Pair(sen, st);

        TopList("Graphics by Process", GpuC, 5, "GPU", "VRAM");
    }

    void ShowLimits(Seen x)
    {
        _limitMap.Show(x.H); var on = Logic.Story(x.H); int cpu = on.Count(e => e[1] != Level.Good && e[2] == Level.Good), gpu = on.Count(e => e[2] != Level.Good), both = on.Count - cpu - gpu;
        _limitNow.Text = on[^1][2] != Level.Good ? "GPU Limited" : on[^1][1] != Level.Good ? "CPU Limited" : "No Limit"; string P(int n) => $"{100.0 * n / on.Count:0}%";
        _limitShare.Text = $"{Reach.Words}\nCPU Limited  {P(cpu)}\nGPU Limited  {P(gpu)}\nNo Limit  {P(both)}";
    }

    void BuildDeepMemory()
    {
        var m = DeepCardOf("Physical Memory", out var c, RamC, Installed()); var split = MemorySplit(); c.Children.Add(split.El); Whole(m); OnShow(x => ShowMemory(split, x));
        var com = DeepCardOf("Commit", out var a, RamC, Spanned(Note()));
        Trend(a, "Committed", RamC, "GB", "0.0", null, d => d.Commit); Fact(a, "Commit Limit", x => Say(x.Now?.CommitLimit, "0.0", "GB")); Fact(a, "Committed, of Limit", x => Say(x.Now?.Commit / x.Now?.CommitLimit * 100, "0", "%"), x => x.Now?.Commit / x.Now?.CommitLimit > 0.92 ? Colors[Level.Warn] : null); Fact(a, "Page File in Use", x => Say(x.Now?.PageFile, "0.0", "%"));
        var pag = DeepCardOf("Paging", out var b, RamC, Beside(Spanned(Note()), Link("Page File", "Options")));
        Trend(b, "Page Faults", RamC, "/s", "0", null, d => d.Faults, Many); Trend(b, "Hard Faults", RamC, "/s", "0", null, d => d.HardFaults, Many); Trend(b, "Pages Written Out", RamC, "/s", "0", null, d => d.PagesOut, Many); Trend(b, "Modified", RamC, "GB", "0.0", null, d => d.Modified, v => Size(v)); Pair(com, pag);
        var pool = DeepCardOf("Pools and Cache", out a, RamC);
        Fact(a, "Compressed", x => Size(x.Now?.Compressed)); Fact(a, "System Cache", x => Size(x.Now?.Cached)); Fact(a, "Paged Pool", x => Size(x.Now?.Paged)); Fact(a, "Nonpaged Pool", x => Size(x.Now?.Nonpaged));
        var hw = DeepCardOf("Memory Hardware", out b, RamC);
        Fact(b, "Speed", _ => RamFacts.Last is { Speed: > 0 } r ? ($"{r.Speed}", "MT/s") : ("–", "")); Fact(b, "Slots Used", _ => RamFacts.Last is { } r ? ($"{r.Used} of {r.Slots}", "") : ("–", "")); Fact(b, "Type", _ => RamFacts.Last is { } r ? ($"{r.Kind} {r.Form}".Trim(), "") : ("–", "")); Fact(b, "Hardware Reserved", _ => RamFacts.Last is { ReservedMB: > 0 } r ? ($"{r.ReservedMB:0}", "MB") : ("–", "")); Fact(b, "Timings", _ => (Timings(), "")); Fact(b, "Command Rate", _ => Hw("Command Rate") is { } r ? ($"{r.Now:0}T", "") : ("–", "")); Fact(b, "Temperature", x => Say(x.S.RamTemp, "0", "°C")); Pair(pool, hw);
        TopList("Memory by Process", RamC, 8, "Memory", "Committed", "Working Set", "Handles");
    }
    string Timings() { var t = new[] { "Tcas", "Trcd", "Trp", "Tras" }.Select(l => Hw(l)?.Now).ToList(); return t.All(v => v > 0) ? string.Join("-", t.Select(v => v!.Value.ToString("0"))) : "–"; }

    void BuildStorage()
    {
        var all = DeepCardOf("Drive Activity", out var c); var t = new Table(c, new[] { 0.0, 76, 86, 86, 78, 78, 60, 76 }, new[] { "Drive", "Active", "Reading", "Writing", "Read Delay", "Write Delay", "Queue", "IOPS" }, "Waiting for the first readings."); Whole(all);
        OnShow(x => t.Fill(x.L?.Drives.Take(8).Select(v => new[] { v.Name, $"{v.Active:0}%", $"{v.ReadRate:0.0}\u2009MB/s", $"{v.WriteRate:0.0}\u2009MB/s", Ms(v.ReadMs), Ms(v.WriteMs), v.Queue.ToString("0"), (v.Reads + v.Writes).ToString("#,0") }).ToList() ?? new()));
        var res = DeepCardOf("Slowest Drive", out var a, null, Spanned(Note()));
        Trend(a, "Read Delay", RamC, "ms", "0.00", null, d => d.ReadMs); Trend(a, "Write Delay", RamC, "ms", "0.00", null, d => d.WriteMs); Trend(a, "Queue", RamC, "", "0", null, d => d.DiskQueue); Trend(a, "Active Time", RamC, "%", "0", s => s.DiskActive); Trend(a, "Throughput", RamC, "MB/s", "0", s => s.DiskRate);
        var health = DeepCardOf("Drive Health", out var b, null, Link("Disks", "Disk Settings")); var h = new Table(b, new[] { 0.0, 60, 70, 84 }, new[] { "Drive", "Heat", "Life Left", "Written" }, "Waiting for the first readings.");
        OnShow(x => h.Fill(x.S.Drives.Take(8).Select(d => { double? V(string l) => _raw.FirstOrDefault(r => r.Label == l && r.Sensor.Contains($"[{d.Key}", StringComparison.Ordinal)) is { Label: not null } r ? r.Now : null; return new[] { d.Key, $"{Degrees.Show(d.Value):0}\u2009{Degrees.Unit}", V("Drive Remaining Life") is { } v ? $"{v:0}%" : "–", V("Total Host Writes") is { } w ? w >= 1000 ? $"{w / 1000:0.0}\u2009TB" : $"{w:0}\u2009GB" : "–" }; }).ToList())); Pair(res, health);
        var vol = DeepCardOf("Volumes", out c, null, Link("Volumes", "Storage Settings")); var s = new Table(c, new[] { 0.0, 90, 100, 100, 80 }, new[] { "Volume", "Format", "Size", "Free", "Full" }, "No drives found."); Whole(vol); DateTime asked = default;
        OnShow(_ =>
        {
            if (DateTime.Now - asked < TimeSpan.FromSeconds(30)) return; asked = DateTime.Now; // can wake a sleeping drive, so not every second, and not on this thread
            Task.Run(() => System.IO.DriveInfo.GetDrives().Where(d => d.DriveType == System.IO.DriveType.Fixed).Select(d => { try { return !d.IsReady ? null : new[] { d.Name[..2] + (d.VolumeLabel == "" ? "" : "  " + d.VolumeLabel), d.DriveFormat, Device.Space(d.TotalSize), Device.Space(d.AvailableFreeSpace), $"{100 - 100.0 * d.AvailableFreeSpace / Math.Max(1, d.TotalSize):0}%" }; } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { return null; } }).Where(r => r != null).Take(8).ToList())
                .ContinueWith(r => { if (r.IsCompletedSuccessfully) s.Fill(r.Result!); }, TaskScheduler.FromCurrentSynchronizationContext());
        });
        TopList("Reading and Writing by Process", null, 8, "I/O MB/s", "CPU");
    }

    void BuildDeepNetwork()
    {
        var lat = DeepCardOf("Latency", out var a, null, Spanned(Note())); var row = 0; OnShow(x => { if (row++ % 10 == 0) TellPing(a, x.S); });
        Trend(a, "WAN Latency", GpuC, "ms", "0", s => s.Ping); Trend(a, "Game Server", GpuC, "ms", "0", s => s.GamePing); Trend(a, "Gateway Latency", GpuC, "ms", "0", s => s.Router); Fact(a, "Jitter", x => Say(x.S.Net?.Jitter, "0.0", "ms")); Fact(a, "Packet Loss", x => Say(x.S.Loss, "0.0", "%"), x => x.S.Loss >= 3 ? Colors[Level.Warn] : null); Fact(a, "Dropouts", x => Say(x.S.Net?.Dropouts, "0", ""));
        var tra = DeepCardOf("Traffic", out var b, null, Spanned(Note()));
        Trend(b, "Download", GpuC, "Mbps", "0.0", s => s.NetDown); Trend(b, "Upload", GpuC, "Mbps", "0.0", s => s.NetUp); Trend(b, "Segments In", GpuC, "/s", "0", null, d => d.SegmentsIn, Many); Trend(b, "Segments Out", GpuC, "/s", "0", null, d => d.SegmentsOut, Many); Trend(b, "Resent Segments", GpuC, "/s", "0", null, d => d.Resent, Many); Pair(lat, tra);
        var name = Note(); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 230; var ad = DeepCardOf("Adapter", out a, null, Beside(name, Link("Adapter", "Settings"))); OnShow(x => name.Text = x.L?.Adapter ?? "");
        Fact(a, "Link Speed", x => x.L is { LinkSpeed: > 0 } l ? l.LinkSpeed >= 1e9 ? ($"{l.LinkSpeed / 1e9:0.#}", "Gbps") : ($"{l.LinkSpeed / 1e6:0}", "Mbps") : ("–", "")); Fact(a, "Largest Packet (MTU)", x => x.L is { Mtu: > 0 } l ? (l.Mtu.ToString(), "bytes") : ("–", ""));
        var er = DeepCardOf("Problems", out b, null, Note("Since Windows Started")); Fact(b, "Adapter Errors", x => Say(x.L is { Adapter: not "" } l ? l.Errors : null, "#,0", "")); Fact(b, "Dropped by Adapter", x => Say(x.L is { Adapter: not "" } l ? l.Discards : null, "#,0", "")); Pair(ad, er);
        var who = DeepCardOf("Traffic by App", out a, null, Beside(Note("Counted by Windows About Once a Minute"), Link("Data Usage", "Data Usage"))); var u = new Table(a, new[] { 0.0, 110, 110, 110, 110 }, new[] { "App", "Down, 5 Min", "Up, 5 Min", "Down, 1 Hour", "Up, 1 Hour" }, "Asking Windows."); Whole(who);
        OnShow(_ => { Traffic.Keep(); u.Fill((Traffic.Last ?? new List<AppTraffic>()).Take(8).Select(x => new[] { x.Label, Traffic.Size(x.Down), Traffic.Size(x.Up), Traffic.Size(x.HourDown), Traffic.Size(x.HourUp) }).ToList()); });
        var t = new LiveList<Sockets>(new LiveList<Sockets>.Column[]
        {
            new("App", 0, "The program that holds the connections.", s => s.App.ToLowerInvariant(), s => s.App), new("Online", 110, "Connections to other computers.", s => s.Online, s => s.Online.ToString()),
            new("On This PC", 110, "Connections between programs on this PC.", s => s.Local, s => s.Local.ToString()), new("Listening", 110, "Ports it keeps open, waiting for others to connect.", s => s.Listening, s => s.Listening.ToString())
        }, 1); Rest("Connections by App", t, 5, null, Note("TCP")); OnShow(x => t.Show(x.L?.Sockets ?? new()));
    }

    /// The tooltips of the two pings say which server they go to.
    static void TellPing(StackPanel card, Sample s)
    {
        foreach (var g in card.Children.OfType<Grid>())
        {
            string? add = g.Children.OfType<TextBlock>().FirstOrDefault()?.Text switch { "WAN Latency" => s.PingCity == "" ? "" : $" Yours is in or near {s.PingCity}.", "Game Server" => s.GamePing == null ? "" : s.Server == "" ? $" Now measured by {s.ServerOf} itself." : $" Now {s.ServerOf}: {s.Server}.", _ => null };
            if (add != null && Tips.For("Latency", g.Children.OfType<TextBlock>().First().Text) + add is var tip && !Equals(g.ToolTip, tip)) g.ToolTip = tip;
        }
    }

    // ---- Windows ----

    WindowsFacts? _facts; DateTime _factsAt; bool _factsBusy; Action<WindowsFacts>? _factsShown;

    async void AskWindows()
    {
        if (_factsBusy || _facts != null && DateTime.Now - _factsAt < TimeSpan.FromMinutes(2)) return; _factsBusy = true;
        try { _facts = await Task.Run(WindowsFacts.Read); _factsAt = DateTime.Now; _factsShown?.Invoke(_facts); }
        catch (AggregateException) { _factsAt = DateTime.Now; }
        finally { _factsBusy = false; }
    }

    void BuildEvents(int most, bool link)
    {
        var card = DeepCardOf("Windows Errors", out var c, null, link ? Beside(Note("Last 7 Days"), Link("Windows Errors", "Event Viewer")) : Note("Last 7 Days")); var e = new List<WindowsFacts.Event>(); var arrows = new List<Button>();
        void Open(int r) { if (r < e.Count) OpenError(e[r]); }
        var t = new Table(c, new[] { 122.0, 52, 150, 0, 22 }, new[] { "Last Seen", "Times", "From", "What Windows Says", "" }, "Reading the event log.", 4, Math.Min(most, 6), (g, r) =>
        {
            var go = Link(new WindowsPage("Opens this error in Event Viewer.", ""), null, () => Open(r)); Grid.SetColumn(go, 4); g.Children.Add(go); arrows.Add(go);
            g.MouseEnter += (_, _) => g.Cursor = r < e.Count ? System.Windows.Input.Cursors.Hand : null; g.MouseLeftButtonUp += (_, _) => Open(r);
        }); Whole(card); OnShow(_ => AskWindows());
        _factsShown += f =>
        {
            e = f.Events.Take(most).ToList(); if (e.Count == 0) { foreach (var b in arrows) b.Opacity = 0; t.Fill(new[] { new[] { "", "", "", f.EventsRead ? "No errors." : "Windows didn't let DataHUD read the event log.", "" } }); return; }
            for (int i = 0; i < arrows.Count; i++) arrows[i].Opacity = i < e.Count ? 1 : 0;
            t.Fill(e.Select(v => new[] { v.Last.ToString("ddd, h:mm tt", System.Globalization.CultureInfo.InvariantCulture), v.Count.ToString(), v.Source, v.Text == "" ? $"Event {v.Id}" : v.Text, "" }).ToList(), e.Select(v => $"{(v.Critical ? "Critical error" : "Error")} {v.Id}, {v.Last:MMM d, h:mm tt}. " + (v.Text.Length > 400 ? v.Text[..400] + "…" : v.Text) + "\n\nClick to open it in Event Viewer.").ToList(), (r, i) => i < 2 && e[r].Critical ? Colors[Level.Hot] : i == 0 ? Dim : null);
        };
    }

    void BuildWindows()
    {
        BuildEvents(7, true);
        void Rows(StackPanel to, IEnumerable<(string label, string value)> rows, string title, bool links = false)
        {
            while (to.Children.Count > 1) to.Children.RemoveAt(1);
            foreach (var (label, value) in rows) { var words = T(label, 12.5, Text); words.TextWrapping = TextWrapping.NoWrap; words.TextTrimming = TextTrimming.CharacterEllipsis; var v = T(value, 12.5, value is "Off" ? Dim : Text, true, TextAlignment.Right); var row = links ? Cols(new[] { 0.0, 170, 22 }, words, v, Places.ContainsKey(label) ? Link(label) : new Border()) : Cols(new[] { 0.0, 130 }, words, v); row.Margin = new Thickness(0, 2.5, 0, 2.5); Hover.Add(row, words, Tips.For(title, label)); to.Children.Add(row); }
        }
        var sec = DeepCardOf("Security", out var d, null, Link("Security", "Windows Security")); var set = DeepCardOf("Settings", out var a); var start = DeepCardOf("Startup Apps", out var b, null, Link("Startup Apps", "Edit Startup Apps"));
        DockPanel.SetDock(sec, Dock.Top); var both = new DockPanel { Children = { sec, set } }; Pair(both, start);
        var ser = DeepCardOf("Services", out var c, null, Link("Services", "Open Services")); Whole(ser);
        _factsShown += f =>
        {
            Rows(d, f.Security, "Security", true); Rows(a, f.Setup, "Settings", true); Rows(b, f.Startup.Take(16).Select(s => (s.name, s.on ? "On" : "Off")).Concat(f.Startup.Count > 16 ? new[] { ($"{f.Startup.Count - 16} More", "") } : Array.Empty<(string, string)>()), "Startup Apps");
            Rows(c, new[] { ("Running", $"{f.Running} of {f.Services}"), ("Stopped with an Error", f.Failed.Count == 0 ? "None" : f.Failed.Count.ToString()) }, "Services");
            foreach (var s in f.Failed.Take(4))
            {
                var name = T(s.Name, 12.5, Text); var why = T(s.Why, 12.5, Dim, false, TextAlignment.Right); foreach (var w in new[] { name, why }) { w.TextWrapping = TextWrapping.NoWrap; w.TextTrimming = TextTrimming.CharacterEllipsis; }
                var row = Cols(new[] { 0.0, 430, 22 }, name, why, Link(ErrorOf(s.Name))); row.Margin = new Thickness(0, 2.5, 0, 2.5); c.Children.Add(row);
                Hover.Add(row, name, (s.When is { } at ? $"{at.ToString("MMM d, h:mm tt", System.Globalization.CultureInfo.InvariantCulture)}. {s.Text}" : $"{s.Why}.") + "\nIt is set to start with Windows. If everything works, you can leave it.");
            }
        };
    }

    // ---- showing ----

    public void SelectDeep(int n)
    {
        if (Picking) Pick(false); _matches[1] = null; _due = null;
        if (Scrolls && n is not (DeepAll or DeepProcs)) { CameFrom(-1); _deepTab = 0; Tab = _lookTab; ShowPages(); ShowSection(); Hint(); Redraw(); Land(DeepHome[n], null); if (IsLoaded) TabChosen?.Invoke(); return; }
        CameFrom(-1); _deepTab = n; Tab = n == DeepAll ? 5 : _lookTab; ShowPages(); if (Scrolls) ShowSection(); LightTabs(); Hint(); Redraw(); NameIt(); if (n == DeepDevice) Dispatcher.BeginInvoke(ShowDevice); if (IsLoaded) TabChosen?.Invoke();
    }

    void ShowDeepPages()
    {
        // One page about this PC, for Look and for Inspect: it moves to whichever is open.
        System.Windows.Controls.Panel home = Showing == View.Inspect ? _deepBody : _body; if (_deviceView.Parent != home) { (_deviceView.Parent as System.Windows.Controls.Panel)?.Children.Remove(_deviceView); home.Children.Add(_deviceView); } PlaceDevice();
        if (Showing == View.Inspect) _deviceView.Visibility = _deepTab == DeepDevice ? Visibility.Visible : Visibility.Hidden;
        for (int i = 0; i < DeepNames.Length; i++)
        {
            bool on = i == _deepTab; if (!Scrolls && _deepRolls[i] is { } p) Pages.Place(p, on ? Visibility.Visible : Visibility.Hidden);
            _deepTabs[i].Foreground = on ? Text : Dim; _deepTabs[i].Background = on ? Raised : System.Windows.Media.Brushes.Transparent;
        }
        _procList.Visibility = _deepTab == DeepProcs ? Visibility.Visible : Visibility.Hidden;
        if (Showing == View.Inspect) All.Visibility = _deepTab == DeepAll ? Visibility.Visible : Visibility.Hidden;
    }

    /// Called some time after the panel closed. What is drawn again within a moment doesn't have to wait in memory.
    public void LetGo() { if (IsVisible) return; All.LetGo(); _procList.LetGo(); foreach (var (_, l) in _lists) (l as LiveList)?.LetGo(); }
    static void Wake() => Reader.On = Every.Any(p => p.IsVisible && p.Showing == View.Inspect);

    /// Called every second. While Inspect is closed the seconds stay empty, so the charts keep their time.
    public static void KeepDeep(int count, int missed = 0)
    {
        Wake();
        for (; missed > 0; missed--) _deepLog.Add(null); _deepLog.Add(Reader.On ? Reader.Last?.Now : null);
        if (_deepLog.Count > count) _deepLog.RemoveRange(0, _deepLog.Count - count); while (_deepLog.Count < count) _deepLog.Insert(0, null);
    }

    void ShowInspect(Sample s, IReadOnlyList<Sample> h)
    {
        if (Showing != View.Inspect || !IsVisible) return;
        var x = new Seen(s, h, Reach.Cut(_deepLog), Reader.Last);
        if (_deepTab == DeepProcs) { _procList.Show(x.L?.Procs ?? new()); return; }
        var seen = Scrolls ? DeepSeen() : null; foreach (var (tab, show, of) in _deepFills) if (seen != null ? Fills(seen, tab, of) : tab == _deepTab) show(x);
    }
}
