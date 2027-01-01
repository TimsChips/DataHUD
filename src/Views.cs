using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// How much the panel shows: a few plain answers, the usual cards, or everything, on a wider page with tabs of its own.
public enum View { Glance, Look, Inspect }

public sealed partial class Panel
{
    public View Showing { get; private set; } = View.Look;
    public event Action<View>? ViewChosen;
    static readonly Dictionary<View, string> ViewTips = new()
    {
        [View.Glance] = "The few numbers that matter, in everyday words.", [View.Look] = "Everything that matters, with friendly names.",
        [View.Inspect] = "What Windows, the CPU, graphics card, memory, drives and network are really doing, with the technical names. Point at anything to see what it means."
    };
    readonly Dictionary<View, Button> _views = new();
    Grid _tabBar = null!;

    /// Sits at the bottom, so it stays under the pointer when the panel changes height.
    UIElement BuildViews()
    {
        var g = new UniformGrid { Rows = 1, Width = 186 };
        foreach (var v in Enum.GetValues<View>())
        {
            var b = _views[v] = new Button { Content = v.ToString(), FontSize = 11.5, Padding = new Thickness(4, 3, 4, 4), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = ViewTips[v] };
            b.Click += (_, _) => ChooseView(v); g.Children.Add(b);
        }
        var far = new UniformGrid { Rows = 1, Width = 120 };
        foreach (var (s, label, words) in Reach.Choices)
        {
            var b = _reaches[s] = new Button { Content = label, FontSize = 11, Padding = new Thickness(2, 3, 2, 4), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = $"Charts show the {words.ToLowerInvariant()}. Longer spans fill in while DataHUD runs." };
            b.Click += (_, _) => ChooseReach(s); far.Children.Add(b);
        }
        Border Box(UIElement child, HorizontalAlignment side) => new() { Child = child, Background = CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), HorizontalAlignment = side };
        _reachBox = Box(far, HorizontalAlignment.Right);
        // Placed from the right, where the panel stays put, so these buttons don't move when Inspect makes it wider.
        var views = Box(g, HorizontalAlignment.Right); views.Margin = new Thickness(0, 0, Inner - 190, 0);
        return new Grid { Margin = new Thickness(0, 2, 0, 6), Children = { views, BuildWay(), _reachBox } };
    }

    // ---- how far back the charts go ----

    readonly Dictionary<int, Button> _reaches = new(); Border _reachBox = null!;
    readonly List<TextBlock> _spanned = new();
    public event Action<int>? ReachChosen;
    /// A label that names the span the charts show.
    TextBlock Spanned(TextBlock t) { t.Text = Reach.Words; _spanned.Add(t); return t; }

    public void ChooseReach(int s) { if (s == Reach.Seconds) return; SetReach(s); ReachChosen?.Invoke(s); }
    public void SetReach(int s)
    {
        Reach.Seconds = s;
        foreach (var (k, b) in _reaches) { b.Foreground = k == Reach.Seconds ? Text : Dim; b.Background = k == Reach.Seconds ? Raised : System.Windows.Media.Brushes.Transparent; }
        foreach (var t in _spanned) t.Text = Reach.Words;
        _lanes.Point(null); _coreMap.Point(null);
        if (_all.Count == 0) return;
        _seenHistory = Reach.Cut(_all); Redraw(); UpdateHeat(_seenHistory[^1], _seenHistory);
    }
    void Redraw() { DrawCharts(_seenHistory); DrawGraphs(); FillExtras(); if (_seenHistory.Count > 0) ShowViews(_seenHistory[^1], _seenHistory); }
    bool HasCharts => !Customizing && (Scrolling || Shown is 0 or 1 or 2 or 6 || Showing == View.Inspect && _deepTab < DeepProcs);

    public void ChooseView(View v) { if (v == Showing && !_switching) return; Morph(v); ViewChosen?.Invoke(v); }
    void LightViews(View v) { TellWay(v); foreach (var (k, b) in _views) { b.Foreground = k == v ? Text : Dim; b.Background = k == v ? Raised : System.Windows.Media.Brushes.Transparent; } }
    public void SetView(View v)
    {
        if (_card != null) EditCard(null);
        if (v == View.Inspect && Showing != v) { _lookTab = Tab; _deepTab = _deepNext ?? DeepFrom[Tab]; } else if (Showing == View.Inspect && v != Showing) Tab = _lookTab;
        if (Scrolls && v != Showing) Follow(v);
        Showing = v; CameFrom(v == View.Inspect && _deepNext != null ? _lookTab : -1); _deepNext = null; Wake(); LightViews(v);
        ShowSection();
        foreach (var f in Flows) f.Editing = f.Editing; // shows and hides the cards
        ShowPages(); Hint(); Width = Wide * _zoom; // the window lays itself out at once when its width changes, so the right pages have to be in it by then
        Redraw(); NameIt(); if (Shown == 7) Dispatcher.BeginInvoke(ShowDevice); if (IsLoaded) TabChosen?.Invoke();
    }

    // ---- glance ----

    readonly StackPanel _glance = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 13, 0, 2) };
    readonly Dictionary<string, (Num n, TextBlock word)> _plainTiles = new();

    UIElement BuildGlance()
    {
        var g = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 0) };
        foreach (var name in new[] { "Processor", "Graphics Card", "Game", "Memory", "Internet", "Busiest App" })
        {
            var n = N(27); n.TextAlignment = TextAlignment.Left; var word = T("", 13, Dim, true); var label = T(name, 12.5, Dim); word.TextWrapping = n.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = word.TextTrimming = TextTrimming.CharacterEllipsis;
            var tile = new StackPanel { Children = { label, n, word } };
            g.Children.Add(new Rounded { Background = CardBack, Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(4, 0, 4, 8), Child = tile });
            Hover.Add(tile, label, Tips.For("Glance", name), "Glance/" + name); _plainTiles[name] = (n, word);
        }
        _glance.Children.Add(g); return _glance;
    }

    void ShowGlance(Sample s, IReadOnlyList<Sample> h)
    {
        double? Lately(Func<Sample, double?> get) => h.TakeLast(5).Average(get); // like the headline, so the two agree
        void Say(string tile, string v, string unit, (string word, Level level) p) { var (n, w) = _plainTiles[tile]; n.Set(v, unit); w.Text = p.word; w.Foreground = v == "–" ? Dim : Colors[p.level]; }
        double? H(double? c) => c is { } x ? Degrees.Show(x) : null;
        string F(double? v, string f = "0") => v?.ToString(f) ?? "–";
        Say("Processor", F(H(s.CpuTemp)), s.CpuTemp == null ? "" : Degrees.Unit, Logic.HeatWord(Lately(x => x.CpuTemp), Logic.CpuWarm, Logic.CpuHot));
        Say("Graphics Card", F(H(s.GpuTemp)), s.GpuTemp == null ? "" : Degrees.Unit, Logic.HeatWord(Lately(x => x.GpuTemp), Logic.GpuWarm, Logic.GpuHot));
        Say("Game", F(s.Fps), s.Fps == null ? "" : "FPS", Logic.FpsWord(s.Fps, s.FpsLow, Logic.NoFpsRead(s)));
        Say("Memory", F(s.RamUsed / s.RamTotal * 100), "% Full", Logic.RamWord(s.RamUsed / s.RamTotal, Logic.Tight(s)));
        Say("Internet", F(s.Ping), s.Ping == null ? "" : "ms", s.PingOn ? Logic.PingWord(s.Ping, s.NetHealth?.Word ?? "") : ("Not Measured", Level.Good));
        var (name, use) = _plainTiles["Busiest App"]; name.FontSize = 20; name.Margin = new Thickness(0, 5, 0, 5); name.Set(s.App ?? "–"); use.Text = s.App == null ? "" : $"{s.AppCpu:0}% of the Processor"; use.Foreground = Dim;
    }

    // ---- inspect ----

    readonly Lanes _lanes = new(); readonly CoreMap _coreMap = new(); readonly LimitMap _limitMap = new(); readonly FrameTrace _trace = new();
    readonly TextBlock _laneNote = T(Reach.Words, 11, Dim), _coreNote = T(Reach.Words, 11, Dim), _limitNow = T("–", 15, Text, true), _limitShare = T("", 12, Dim);

    static string Ago(int s) => s == 0 ? "Now" : $"{s / 60}:{s % 60:00} Ago";
    static string Hot(double? c) => c is { } x ? $"{Degrees.Show(x):0}°" : "–";
    void TellTraces()
    {
        _lanes.Pointed += p => _laneNote.Text = p is not { } x ? Reach.Words : $"{Ago(x.ago)}   CPU {Hot(x.s.CpuTemp)}   GPU {Hot(x.s.GpuTemp)}   {(x.s.Fps is { } f ? $"{f:0} FPS   " : "")}{x.s.App} {x.s.AppCpu:0}%";
        _coreMap.Pointed += p => _coreNote.Text = p is { } x && x.s.Cores is { Length: > 0 } c ? $"{Ago(x.ago)}   Busiest: CPU {Array.IndexOf(c, c.Max())} at {c.Max():0}%   {x.s.App}" : Reach.Words;
    }

    void ShowViews(Sample s, IReadOnlyList<Sample> h)
    {
        if (!IsVisible) return;
        if (Showing == View.Glance) ShowGlance(s, h);
        ShowInspect(s, h); ShowPage(s, h);
    }
}
