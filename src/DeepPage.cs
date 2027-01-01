using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// Inspect as one page: the same seven sections with its own cards. The long lists, All Processes and All Data, stay on pages of their own.
public sealed partial class Panel
{
    const string HeatTable = "Inspect/Every Temperature", HeatBoth = "Inspect/CPU and GPU", FanTable = "Inspect/Fans and Power", GameTable = "Inspect/Compare Games", SecurityAndSettings = "Windows/Security and Settings";

    static readonly (string Name, int Tab, string[] Cards)[] DeepList =
    {
        ("Now", 0, new[] { "CPU/CPU Threads", "CPU/Processor Time", "CPU/Limits", "Memory/Physical Memory", "Storage/Drive Activity", "CPU/Sleep and Scheduling", "System/Totals", "System/Kernel", "System/Event Lanes", "Memory/Commit", "Memory/Paging", "Memory/Pools and Cache", "Memory/Memory Hardware", "Storage/Slowest Drive", "Storage/Drive Health", "Storage/Volumes" }),
        ("Game", 1, new[] { "GPU/Frame Times", "GPU/Limit Map", "GPU/GPU Engines", "GPU/Card State" }),
        ("Heat", 2, new[] { HeatTable, HeatBoth, FanTable, "CPU/Sensors", "GPU/Sensors" }),
        ("Apps", 3, new[] { "CPU/Busiest Processes", "GPU/Graphics by Process", "Memory/Memory by Process", "Storage/Reading and Writing by Process" }),
        ("Internet", 1, new[] { "Network/Latency", "Network/Traffic", "Network/Traffic by App", "Network/Connections by App", "Network/Adapter", "Network/Problems" }),
        ("Past Games", 4, new[] { GameTable }),
        ("This PC", 7, new[] { "Windows/Windows Errors", SecurityAndSettings, "Windows/Startup Apps", "Windows/Services", "Device/Device" }),
    };
    static readonly string[] DeepOff =
    {
        "CPU/Sleep and Scheduling", "System/Totals", "System/Kernel", "System/Event Lanes", "Memory/Commit", "Memory/Paging", "Memory/Pools and Cache", "Memory/Memory Hardware", "Storage/Slowest Drive", "Storage/Drive Health", "Storage/Volumes",
        "GPU/Card State", "CPU/Sensors", "GPU/Sensors", "GPU/Graphics by Process", "Memory/Memory by Process", "Storage/Reading and Writing by Process", "Network/Adapter", "Network/Problems"
    };
    /// The section each of Inspect's tabs is in. All Processes and All Data aren't in one.
    static readonly int[] DeepHome = { 0, 0, 1, 0, 0, 4, -1, 6, -1, 6 };
    /// One of the two long lists is open, over the page.
    bool Listing => _deepTab is DeepAll or DeepProcs;
    /// The tab of Inspect that a window of its own opens: the one closest to what is being read.
    int DeepNow => !Scrolls || Listing ? _deepTab : Math.Max(0, _reading) switch { 1 => 2, 2 => 1, 3 => DeepProcs, 4 => 5, 6 => DeepWindows, _ => 0 };

    // ---- taking the cards ----

    readonly Dictionary<Border, string> _deepTitles = new(); readonly Dictionary<StackPanel, string> _deepBodies = new(); readonly Dictionary<string, (FrameworkElement Card, bool Half)> _deepCards = new();

    /// A card that would go on a tab waits for its section instead.
    void Keep(UIElement c, bool half)
    {
        if (c is Border b && _deepTitles.TryGetValue(b, out var id)) { _deepCards.TryAdd(id, (b, half)); return; }
        if (c is DockPanel { Children.Count: 2 } d) _deepCards.TryAdd(SecurityAndSettings, (d, half)); // one over the other, so they are about as tall as Startup Apps beside them
    }

    void BuildDeepSheet()
    {
        MakeSheet(new Sheet { Group = "Scroll/Inspect ", Switches = true }, DeepList, id => id switch
        {
            HeatTable => (MakeStats("Every Temperature", _tempStats), false, null), HeatBoth => (MakeBoth(), false, null), FanTable => (MakeStats("Fans and Power", _fanStats), false, null), GameTable => (MakeCompare(), false, null), "Device/Device" => (_deviceHome, false, null),
            _ => _deepCards.TryGetValue(id, out var c) ? (c.Card, c.Half, null) : throw new InvalidOperationException("Inspect has no card " + id)
        });
        Inside(_sections[3]).Children.Add(ListButton("All Processes", DeepProcs)); Inside(_sections[6]).Children.Add(ListButton("All Data", DeepAll));
        UseSheet(_sheets[0]); Inside(_sections[3]).Children.Add(ListButton("All Processes", DeepProcs)); Inside(_sections[6]).Children.Add(ListButton("All Data", DeepAll));
        var back = SmallButton("‹  Back"); back.Margin = new Thickness(0, 0, 10, 0); back.Click += (_, _) => CloseList(); _listBar.Children.Add(back); _listBar.Children.Add(_listName); _main.Children.Insert(_main.Children.IndexOf(_nameRow) + 1, _listBar);
    }
    readonly StackPanel _listBar = new() { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 13, 0, 10), Visibility = Visibility.Collapsed }; readonly TextBlock _listName = T("", 17, Text, true);

    Button ListButton(string name, int deep)
    {
        var b = SmallButton(name); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 2, 0, 8); b.ToolTip = deep == DeepAll ? "Every single reading, with a search." : "Every process, with a search.";
        b.Click += (_, _) => { if (Showing != View.Inspect) SetView(View.Inspect); SelectDeep(deep); }; return b;
    }
    void CloseList() { if (!Scrolls || !Listing) return; _deepTab = 0; Tab = _lookTab; ShowPages(); ShowSection(); Hint(); Redraw(); }

    /// Opens Inspect where Look was, and the other way round.
    void Follow(View to)
    {
        if (to == View.Inspect) _deepTab = 0; if (to == View.Glance || Showing == View.Glance || _next >= 0) return;
        _due = null; _next = _deepNext is 3 or 4 ? 0 : Math.Max(0, _reading); _nextCard = _deepNext switch { 3 => "Memory/Physical Memory", 4 => "Storage/Drive Activity", _ => null };
    }
    string? _nextCard;

    /// Straight to a section, and to a card in it, without gliding.
    void Land(int section, string? card)
    {
        if (!Scrolling || section < 0) return; double[] talls = Talls(); if (talls[section] <= 0) section = Array.FindIndex(talls, t => t > 0); if (section < 0) return; ScrollTo(_sections[section].Name);
        if (card != null && _sections[section].Flow.Pieces.FirstOrDefault(p => p.Id == card) is { Visibility: Visibility.Visible } p) { double y = p.TranslatePoint(default, (UIElement)_scroll!.Content).Y - 6; if (y > ScrollY + 40) { Put(y); UpdateLayout(); Tend(); } }
    }

    /// The cards of Inspect that are on screen.
    HashSet<string> DeepSeen() => !Scrolling ? new() : _sections.Where(p => p.Nap.Awake).SelectMany(p => p.Flow.Pieces).Where(p => p.Visibility == Visibility.Visible).Select(p => p.Id).ToHashSet();
    /// Whether what this fills can be seen: its card if it is known, or else any card of its old tab.
    bool Fills(HashSet<string> seen, int tab, StackPanel? of) => of != null && _deepBodies.TryGetValue(of, out var id) ? seen.Contains(id) : seen.Any(i => i.StartsWith(DeepNames[tab] + "/", StringComparison.Ordinal));

    // ---- tables with the lowest, average and highest ----

    sealed class StatRow { public required string Name; public required Func<Sample, double?> Get; public required string Unit, Format; public Grid Row = null!; public required Spark Line; public readonly Num Now = new(14), Low = new(12, Dim, false), Average = new(12, Dim, false), High = new(12, Dim, false); public bool Always, Ever; }
    sealed class StatTable { public StackPanel Rows = null!; public readonly List<StatRow> All = new(); }
    readonly StatTable _tempStats = new(), _fanStats = new(); static readonly double[] StatCols = { 150, 0, 84, 66, 66, 66 };
    Chart _bothChart = null!; const double DeepInner = DeepW - 34 - 28;

    UIElement MakeStats(string title, StatTable t)
    {
        var card = Shell(CardTitle(title), out var body); body.Children.Add(Cols(StatCols, new TextBlock(), Spanned(T("", 11, Dim)), H("Now"), H("Low"), H("Average"), H("High"))); body.Children.Add(t.Rows = new StackPanel());
        if (t == _tempStats)
        {
            AddStat(t, "CPU", "°C", "0", CpuC, x => x.CpuTemp, true); AddStat(t, "GPU", "°C", "0", GpuC, x => x.GpuTemp, true); AddStat(t, "GPU Hot Spot", "°C", "0", GpuC, x => x.GpuHotSpot); AddStat(t, "Video Memory", "°C", "0", GpuC, x => x.GpuMemTemp); AddStat(t, "RAM", "°C", "0", RamC, x => x.RamTemp); AddStat(t, "Motherboard", "°C", "0", RamC, x => x.BoardTemp);
        }
        else { AddStat(t, "CPU Fan", "RPM", "0", CpuC, x => x.CpuFan); AddStat(t, "Case Fan", "RPM", "0", RamC, x => x.CaseFan); AddStat(t, "GPU Fan", "RPM", "0", GpuC, x => x.GpuFan); AddStat(t, "CPU Power", "W", "0", CpuC, x => x.CpuPower, true); AddStat(t, "GPU Power", "W", "0", GpuC, x => x.GpuPower, true); }
        return card;
    }
    void AddStat(StatTable t, string name, string unit, string format, Brush color, Func<Sample, double?> get, bool always = false)
    {
        var words = T(name, 12.5, Text); var line = new Spark(color) { Margin = new Thickness(0, 0, 4, 0), Height = 22 }; var r = new StatRow { Name = name, Get = get, Unit = unit, Format = format, Line = line, Always = always };
        r.Row = Cols(StatCols, words, line, r.Now, r.Low, r.Average, r.High); Hover.Add(r.Row, words, Tips.For("Temperatures", name), "Temperatures/" + name); t.All.Add(r); t.Rows.Children.Add(r.Row);
    }
    UIElement MakeBoth() { var card = Shell(CardTitle("CPU and GPU"), out var body, null, Legend((CpuC, "CPU"), (GpuC, "GPU"))); body.Children.Add(_bothChart = new Chart(DeepInner, 170, "°C", 5, (GpuC, x => x.GpuTemp), (CpuC, x => x.CpuTemp)) { Calm = true }); return card; }

    /// Lowest, average and highest of what the charts show. Null where nothing was read.
    internal static (double? Low, double? Average, double? High) Range(IReadOnlyList<double?> v) { var have = v.Where(x => x != null).Select(x => x!.Value).ToList(); return have.Count == 0 ? (null, null, null) : (have.Min(), have.Average(), have.Max()); }

    void ShowStats(StatTable t, IReadOnlyList<Sample> h)
    {
        foreach (var r in t.All)
        {
            var v = h.Select(r.Get).ToList(); var (low, mean, high) = Range(v); r.Ever |= high != null; r.Row.Visibility = r.Ever || r.Always ? Visibility.Visible : Visibility.Collapsed; if (r.Row.Visibility != Visibility.Visible) continue; r.Line.Set(v, r.Unit);
            void Say(Num n, double? x) { var (s, u) = x is { } y ? Degrees.Write(y, r.Format, r.Unit) : ("–", ""); n.Set(s, u); } Say(r.Now, v[^1]); Say(r.Low, low); Say(r.Average, mean); Say(r.High, high);
        }
    }

    Table _compare = null!; long _comparedAt;
    UIElement MakeCompare() { var card = Shell(CardTitle("Compare Games"), out var body, null, T("Newest First", 11, Dim)); _compare = new Table(body, new[] { 0.0, 96, 96, 84, 84, 84 }, new[] { "Game", "Average", "Slowest 1%", "CPU", "GPU", "Length" }, "After a game, this shows how it ran."); return card; }

    /// Once a second, and when a section wakes.
    void ShowDeepPage(IReadOnlyList<Sample> h)
    {
        if (Showing != View.Inspect || !Scrolling) return; var seen = DeepSeen();
        if (seen.Contains(HeatTable)) { foreach (var d in h[^1].Drives.Keys) if (_tempStats.All.All(r => r.Name != "Drive " + d)) AddStat(_tempStats, "Drive " + d, "°C", "0", GameC, x => x.Drives.TryGetValue(d, out var t) ? t : null); ShowStats(_tempStats, h); }
        if (seen.Contains(HeatBoth)) _bothChart.Fit(h, 30, false); if (seen.Contains(FanTable)) ShowStats(_fanStats, h);
        if (seen.Contains(GameTable) && (_comparedAt == 0 || Environment.TickCount64 - _comparedAt > 10_000))
        {
            _comparedAt = Environment.TickCount64; static string Of(double? v, string unit) { if (v is not { } x) return "–"; var (n, u) = Degrees.Write(x, "0", unit); return n + "\u2009" + u; }
            _compare.Fill(_playedGames().TakeLast(10).Reverse().Select(g => new[] { g.App, Of(g.AvgFps > 0 ? g.AvgFps : null, "FPS"), Of(g.UsualLow, "FPS"), Of(g.MaxCpu, "°C"), Of(g.MaxGpu, "°C"), Of(Math.Max(1, (g.End - g.Start).TotalMinutes), "min") }).ToList());
        }
    }
    internal string StatsText => string.Join(" | ", _tempStats.All.Where(r => r.Row.Visibility == Visibility.Visible).Select(r => $"{r.Name} {r.Now.Shown.Text} {r.Low.Shown.Text} {r.Average.Shown.Text} {r.High.Shown.Text}"));
    internal bool ListOpen => _listBar.Visibility == Visibility.Visible; internal void PressBack() => CloseList();

    // ---- the numbers on the taskbar ----

    /// The section a number on the taskbar opens, or -1 for one the user added.
    internal static int SectionOf(string? number) => number switch { "CPU %" or "GPU %" or "RAM" or "VRAM" => 0, "FPS" or "LOW" => 1, "CPU" or "GPU" or "DRIVE" => 2, "PING" or "DOWN" => 4, _ => -1 };
    /// Goes to the section of a number. False when there is none, or when it is the one that is open already, so that click closes the panel as always.
    public bool GoToNumber(string? number)
    {
        int n = SectionOf(number); if (!Scrolls || n < 0 || InSettings || InTour || Customizing) return false;
        if (Showing == View.Glance) { GoToSection(n); return true; } if (Listing && Showing == View.Inspect) CloseList(); if (!Scrolling || n == _reading) return false; GoToSection(n); return true;
    }
}
