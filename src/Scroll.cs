using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Size = System.Windows.Size;

namespace DataHUD;

/// Which sections of the one page are awake, from plain numbers, so the tests can check it without a window.
public static class Naps
{
    public const double Spare = 80; // a section wakes this far before it comes into view, and sleeps twice as far after it

    /// Where each section starts. One of height 0 is left out, with the gap above it.
    public static double[] Tops(IReadOnlyList<double> talls, double gap)
    {
        var l = new double[talls.Count]; double y = 0; bool any = false;
        for (int i = 0; i < l.Length; i++) { if (talls[i] <= 0) { l[i] = y; continue; } if (any) y += gap; any = true; l[i] = y; y += talls[i]; }
        return l;
    }

    /// The section at this height of the page.
    public static int At(IReadOnlyList<double> tops, IReadOnlyList<double> talls, double y)
    {
        int at = -1; for (int i = 0; i < tops.Count; i++) if (talls[i] > 0 && (at < 0 || tops[i] <= y)) at = i;
        return Math.Max(at, 0);
    }

    /// The section someone is reading: the last one that starts in the upper part of the window, or the last of all at the end of the page.
    public static int Read(IReadOnlyList<double> tops, IReadOnlyList<double> talls, double y, double view)
    {
        double end = 0; for (int i = 0; i < tops.Count; i++) end = Math.Max(end, tops[i] + talls[i]);
        return At(tops, talls, y > 0 && y + view >= end - 4 ? end : y + view * 0.4);
    }

    public static bool[] Awake(IReadOnlyList<double> tops, IReadOnlyList<double> talls, double y, double view, IReadOnlyList<bool> was)
    {
        var l = new bool[tops.Count];
        for (int i = 0; i < l.Length; i++) { double far = was[i] ? Spare * 2 : Spare; l[i] = talls[i] > 0 && tops[i] + talls[i] > y - far && tops[i] < y + view + far; }
        return l;
    }
}

/// The one page in place of Look's tabs. The cards are the ones the tabs have, moved here once, so nothing is there twice.
public sealed partial class Panel
{
    /// How the panel starts, set before it is made. After that its two buttons decide, see ViewWay.cs. Extra windows have tabs.
    public static bool OnePage;
    bool Scrolls => _scrolls;
    /// The one page, or the tabs for whoever chose them. --scroll and --tabs are for the checks.
    internal static bool PageAsked(IReadOnlyCollection<string> args, bool tabs) => args.Contains("--scroll") || !tabs && !args.Contains("--tabs");
    /// The page of the open view is what shows, not Glance and not one of the long lists.
    bool Scrolling => Scrolls && _sheet != null && (Showing == View.Look ? _sheet == _sheets[0] : Showing == View.Inspect && !Listing && _sheets.Count > 1 && _sheet == _sheets[1]);

    const double PartGap = TitleLook.Lead + TitleLook.Row, Tallest = 846 - TitleLook.Row; // the room for a title between two sections; with the pinned one the page is as tall as the tabs are
    const int FewSessions = 5; // more on a click: a long list would push This PC far down

    /// What is in each section, by tab and card. The tab is the one that lights up, and the one an old jump to it means.
    static readonly (string Name, int Tab, string[] Cards)[] PartList =
    {
        ("Now", 0, new[] { CpuDial, GpuDial, "Overview/Memory", "Overview/Drives", "Overview/CPU", "Overview/GPU" }),
        ("Game", 1, new[] { FpsChart, LastGame, "Gaming/CPU vs GPU", "Gaming/Frame Rate", "Gaming/Frame Time", "Overview/Game", "Graphs/Game" }),
        ("Heat", 2, new[] { HeatRoom, "Overview/Temperature", "Heat/Fans", "Heat/Power", "Heat/Temperatures", "Graphs/CPU", "Graphs/GPU", "Graphs/System" }),
        ("Apps", 3, new[] { AppTable, "Apps/CPU", "Apps/RAM", "Apps/GPU", "Apps/Network Use" }),
        ("Internet", 1, new[] { "Overview/Network", "Gaming/Internet Connection" }),
        ("Past Games", 4, new[] { "Sessions/Sessions" }),
        ("This PC", 7, new[] { "Device/Device" }),
    };
    /// Cards that say what others here say too. They are off until someone wants them.
    static readonly HashSet<string> StartsOff = new() { "Overview/CPU", "Overview/GPU", "Gaming/Frame Rate", "Gaming/Frame Time", "Heat/Temperatures", "Apps/CPU", "Apps/RAM", "Apps/GPU", "Apps/Network Use", "Overview/Game", "Graphs/Game", "Graphs/CPU", "Graphs/GPU", "Graphs/System" };
    static bool OffAtFirst(string id) => StartsOff.Contains(id) || Array.IndexOf(DeepOff, id) >= 0;

    sealed class Section { public required string Name; public required int Tab; public required CardFlow Flow; public List<string> Standard = new(); public required Nap Nap; public readonly WrapPanel Chips = new() { Margin = new Thickness(0, 0, 0, 6) }; public readonly Dictionary<string, Button> Buttons = new(); public readonly TextBlock Nothing = T("No tiles are on, so this section leaves the page.", 12.5, Dim), Says = T("", 14, Theme.Words); public readonly CalmWords Calm = new(); }

    /// Holds a section. Asleep it keeps its height, but what is in it is out of the layout, like a tab nobody sees.
    sealed class Nap : Decorator
    {
        public double Tall { get; private set; } = 600; // a guess, until it was awake once
        public bool Known { get; private set; }
        public bool Awake { get; private set; }
        public Nap(UIElement inside, bool awake) { Child = inside; Awake = awake; inside.Visibility = awake ? Visibility.Visible : Visibility.Collapsed; }
        public void Wake(bool on) { if (on == Awake) return; Awake = on; Child.Visibility = on ? Visibility.Visible : Visibility.Collapsed; InvalidateMeasure(); }
        protected override Size MeasureOverride(Size room)
        {
            if (!Awake) return new Size(0, Tall);
            Child.Measure(new Size(room.Width, double.PositiveInfinity)); Tall = Child.DesiredSize.Height; Known = true; return Child.DesiredSize;
        }
    }

    /// One page: the one of Look or the one of Inspect. Each remembers where it was.
    sealed class Sheet
    {
        public required string Group; // in the saved layout
        public readonly List<Section> Sections = new(); public ScrollViewer Scroll = null!; public Grid Box = null!; public readonly List<Heading> Titles = new(); public readonly Canvas Layer = new() { IsHitTestVisible = false, ClipToBounds = true };
        public bool Switches; public (int part, double within) Hold; public double Pos; public int Reading = -1, Sent = -1; public bool? Game; public bool AllCards;
    }
    readonly List<Sheet> _sheets = new(); Sheet? _sheet; static readonly List<Section> NoSections = new(); static readonly List<Heading> NoTitles = new();
    List<Section> _sections => _sheet?.Sections ?? NoSections; ScrollViewer? _scroll => _sheet?.Scroll; Grid? _scrollBox => _sheet?.Box;
    void UseSheet(Sheet s) { if (_sheet == s) return; Halt(); _sheet = s; }
    readonly StackPanel _pastSpot = new(); readonly Border _deviceSpot = new(), _deviceHome = new(); // where This PC is in Look, and in Inspect
    Button _older = null!;
    bool _alone; // one card is being edited

    // ---- building ----

    /// Makes the page and takes the cards out of the tabs. Only the first time: after that they just move.
    void BuildScroll()
    {
        BuildNames(); MakeSheet(new Sheet { Group = "Scroll/" }, PartList, id =>
        {
            if (id == "Sessions/Sessions") return (_pastSpot, false, null); if (id == "Device/Device") return (_deviceSpot, false, null); // these two were never cards; each is one tile
            return MakeCard(id);
        });
        // What a tab has under its cards goes along to the section that stands for it.
        foreach (int i in CardTabs)
        {
            var page = (StackPanel)((Roll)_pages[i]).Tall.Child;
            foreach (var e in page.Children.OfType<UIElement>().Where(e => e != _flows[i]).ToList()) { var to = Inside(_sections[Home(i)]); _under.Add((e, page, to, to.Children.Count)); page.Children.Remove(e); to.Children.Add(e); }
        }
        _sessionsView.Content = null; _sessionsMost = FewSessions;
        _older = SmallButton("Show More"); _older.Visibility = Visibility.Collapsed; _older.HorizontalAlignment = HorizontalAlignment.Left; _older.Margin = new Thickness(0, 8, 0, 8);
        _older.Click += (_, _) => { if (_sessionsView.Tag is not SessionLog log) return; _sessionsMost += SessionStep; ShowSessions(log); ShowOlder(); };
        _pastSpot.Children.Add(_sessions); _pastSpot.Children.Add(_older);
        _deviceView.Content = null; _deviceSpot.Child = _device; BuildTiles();
    }

    /// Builds one page. "own" makes a card, or gives null for one that is on a tab.
    void MakeSheet(Sheet sheet, (string Name, int Tab, string[] Cards)[] list, Func<string, (UIElement El, bool Half, UIElement? Note)?> own)
    {
        _sheets.Add(sheet); _sheet = sheet; var column = new StackPanel();
        foreach (var (name, tab, cards) in list)
        {
            var inside = new StackPanel(); var flow = new CardFlow(); flow.Changed += Save; inside.Children.Add(flow);
            foreach (string id in cards)
            {
                if (own(id) is { } made) { flow.Add(id, made.Half, made.El, made.Note); flow.Pieces[^1].On = !OffAtFirst(id); if (_deepCards.ContainsKey(id)) _deepPieces[id] = flow.Pieces[^1]; continue; }
                int cut = id.IndexOf('/'), from = Array.IndexOf(TabNames, id[..cut]); var p = _flows[from].Pieces.First(x => x.Id == id[(cut + 1)..]);
                _lent.Add((p, _flows[from], p.Id, flow, id)); Move(p, flow, id); p.On = !StartsOff.Contains(id); // the whole id: three tabs have a card called CPU
            }
            flow.Editing = false; // hides what starts off
            var part = new Section { Name = name, Tab = tab, Flow = flow, Standard = cards.ToList(), Nap = new Nap(inside, _sections.Count < 2) };
            if (_sections.Count > 0) part.Nap.Margin = new Thickness(0, PartGap, 0, 0);
            _sections.Add(part); column.Children.Add(part.Nap);
        }
        var scroll = sheet.Scroll = new ScrollViewer { Content = column, Template = Roll.Look, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Tallest };
        if (BarStyle is { } bar) scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bar;
        scroll.ScrollChanged += Scrolled;
        scroll.PreviewMouseWheel += (_, e) => { if (_alone || ListTakes(e, scroll)) return; e.Handled = true; Wheel(e.Delta); };
        sheet.Box = BuildTitles(sheet); AddSwitches(); ((Grid)_body.Parent).Children.Insert(1, sheet.Box);
    }
    /// A list on the page scrolls by itself while the pointer is on it, until its end. Then the page goes on.
    static bool ListTakes(MouseWheelEventArgs e, ScrollViewer page)
    {
        for (var at = e.OriginalSource as DependencyObject; at != null && at != page; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is ScrollViewer { ScrollableHeight: > 0 } v) return e.Delta < 0 ? v.VerticalOffset < v.ScrollableHeight - 0.5 : v.VerticalOffset > 0.5;
        return false;
    }
    static StackPanel Inside(Section p) => (StackPanel)p.Nap.Child;

    /// The section that stands for a tab. Graphs went to Heat.
    static int Home(int tab) => tab == 6 ? 2 : Array.FindIndex(PartList, p => p.Tab == tab);

    // ---- the saved layout ----

    /// Every flow of cards with the name its order is saved under. The sections have names of their own, so the tabs and the one page don't change each other.
    IEnumerable<(string Name, CardFlow Flow, List<string> Standard)> Groups =>
        Scrolls ? _sheets.SelectMany(s => s.Sections.Select(p => (s.Group + p.Name, p.Flow, p.Standard))) : CardTabs.Select(i => (TabNames[i], _flows[i], _standard[i]));

    /// The layout only knows what is off. A card that starts off is saved when it is on, with a word behind its name.
    static bool Flipped(string group, string id) => group.StartsWith("Scroll/", StringComparison.Ordinal) && OffAtFirst(id);
    internal static string? OffMark(string group, string id, bool on) => Flipped(group, id) ? on ? $"{group}/{id} on" : null : on ? null : $"{group}/{id}";
    internal static bool IsOn(Layout l, string group, string id) => Flipped(group, id) ? l.Off.Contains($"{group}/{id} on") : l.IsOn($"{group}/{id}");

    /// Saving starts from nothing, so what belongs to the other way to show the cards is carried over.
    internal static void KeepOther(Layout from, Layout to, bool scrolls)
    {
        bool Other(string key) => scrolls ? CardTabs.Any(i => key == TabNames[i] || key.StartsWith(TabNames[i] + "/", StringComparison.Ordinal)) : key.StartsWith("Scroll/", StringComparison.Ordinal);
        foreach (var (k, v) in from.Order) if (Other(k)) to.Order[k] = v;
        to.Off.AddRange(from.Off.Where(Other));
    }

    /// The standard layout, but with what belongs to the other way to show the cards. So a reset on the page leaves the tabs alone, and the other way round.
    internal static Layout Fresh(Layout was, bool scrolls) { var l = new Layout(); KeepOther(was, l, scrolls); return l; }
    /// Whether nothing of what is shown now was changed.
    internal static bool Plain(Layout l, bool scrolls)
    {
        if (l.IsStandard) return true; var rest = Fresh(l, scrolls); return l.Added.Count == 0 && l.StripAdded.Count == 0 && l.CardEdits.Count == 0 && l.Order.Count == rest.Order.Count && new HashSet<string>(l.Off).SetEquals(rest.Off);
    }

    /// Which card of the page took the place of one on a tab.
    static readonly Dictionary<string, string> TookOver = new() { ["Overview/CPU"] = CpuDial, ["Overview/GPU"] = GpuDial, ["Gaming/Frame Rate"] = FpsChart, ["Heat/Temperatures"] = HeatRoom };
    /// Cards someone hid on the tabs, as what to switch off on the page. Nothing when the page has choices of its own. The one table of apps goes only when all three lists it stands for were hidden.
    /// Past Games and This PC were never cards, so the page can't end up empty.
    internal static List<string> Carry(Layout? was)
    {
        var l = new List<string>(); if (was == null || was.Order.Keys.Concat(was.Off).Any(k => k.StartsWith("Scroll/", StringComparison.Ordinal))) return l;
        bool Hid(string id) => was.Off.Contains(id); var gone = PartList.SelectMany(p => p.Cards).Where(id => !OffAtFirst(id) && Hid(id)).Concat(TookOver.Where(t => Hid(t.Key)).Select(t => t.Value)).ToHashSet();
        if (new[] { "Apps/CPU", "Apps/RAM", "Apps/GPU" }.All(Hid)) gone.Add(AppTable);
        foreach (var (name, _, cards) in PartList) l.AddRange(cards.Where(gone.Contains).Select(id => $"Scroll/{name}/{id}")); return l;
    }

    // ---- which sections are awake ----

    double[] Talls() => _sections.Select(p => p.Nap.Visibility == Visibility.Visible ? Math.Max(1, p.Nap.Tall) : 0).ToArray(); // one that is still empty has to wake too, or it would never be filled
    double[] Tops() => Naps.Tops(Talls(), PartGap);

    /// Whether this tab is open, or on the one page whether a section with its cards is on screen. Only then it is drawn.
    public bool Sees(int tab, string? card = null)
    {
        if (!Scrolling) return Shown == tab;
        string id = card?.Contains('/') == true ? card : TabNames[tab] + "/" + card;
        return _sections.Any(p => p.Nap.Awake && p.Flow.Pieces.Any(x => x.Visibility == Visibility.Visible && (card == null ? x.Id.StartsWith(id, StringComparison.Ordinal) : x.Id == id)));
    }

    /// Wakes what comes into view and puts the rest to sleep.
    void Tend()
    {
        if (!Scrolling || _alone || _scroll is not { ViewportHeight: > 0 } s) return;
        double[] talls = Talls(), tops = Naps.Tops(talls, PartGap); double y = s.VerticalOffset; var now = Naps.Awake(tops, talls, y, s.ViewportHeight, _sections.Select(p => p.Nap.Awake).ToList());
        var woke = new List<Section>();
        for (int i = 0; i < now.Length; i++) { var n = _sections[i].Nap; if (now[i] && !n.Awake) woke.Add(_sections[i]); n.Wake(now[i]); }
        foreach (var p in woke) Freshen(p);
        if (woke.Any(p => p.Tab is not (4 or 7) || Showing == View.Inspect)) Redraw();
        PlaceTitles(); int at = _goal is { within: 0 } g ? g.part : _sent >= 0 ? _sent : Naps.Read(tops, talls, y, s.ViewportHeight); if (at != _reading) { bool first = _reading < 0; _reading = at; LightNames(!first && !_arriving); ForgetMatch(); }
        int tab = _sections[at].Tab; if (tab != Tab && Showing == View.Look) { Tab = tab; LightTabs(); Hint(); }
    }
    void Freshen(Section p)
    {
        if (p.Tab == 7) Dispatcher.BeginInvoke(ShowDevice); // as a tab does when it is opened
        else if (p.Tab == 4 && Showing == View.Look && _sessionsView.Tag is SessionLog log) { ShowSessions(log); ShowOlder(); }
    }

    /// Once a second.
    void ShowOlder() { if (_sessionsView.Tag is SessionLog log) _older.Visibility = !_managing && (_heavy ? log.Work.Past.Count : log.Past.Count) > _sessionsMost ? Visibility.Visible : Visibility.Collapsed; }

    void ShowScroll(bool on)
    {
        if (_sheets.Count == 0) return; if (Showing == View.Inspect ? _sheets.Count > 1 : Showing == View.Look) UseSheet(_sheets[Showing == View.Inspect ? 1 : 0]);
        foreach (var s in _sheets) s.Box.Visibility = on && s == _sheet ? Visibility.Visible : Visibility.Collapsed; _nameRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        bool list = Scrolls && Showing == View.Inspect && Listing; _listBar.Visibility = list ? Visibility.Visible : Visibility.Collapsed; _listName.Text = _deepTab == DeepAll ? "All Data" : "All Processes"; ShowTiles(); if (!on) { Halt(); return; }
        LightNames(false); Tend(); if (_next is >= 0 and var n) { var card = _nextCard; _due = null; _next = -1; _nextCard = null; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => Land(n, card)); } else if (_due != null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Arrive); // once it is laid out
    }

    /// This PC is one page for Look and Inspect.
    void PlaceDevice()
    {
        if (!Scrolls) return; var to = Showing == View.Inspect ? _deviceHome : _deviceSpot; if (to.Child == _device) return;
        (to == _deviceHome ? _deviceSpot : _deviceHome).Child = null; to.Child = _device;
    }

    /// Shows one card on its own for the pencil, and with null all of them where they were.
    void OnlyCard(string? id)
    {
        if (id != null && !_alone) { Halt(); _before = _hold; _alone = true; }
        foreach (var p in _sections)
        {
            var one = id == null ? null : p.Flow.Pieces.FirstOrDefault(x => x.Id == id); p.Flow.Only = one; if (id != null) p.Chips.Visibility = p.Nothing.Visibility = p.Says.Visibility = Visibility.Collapsed;
            p.Nap.Visibility = id == null || one != null ? Visibility.Visible : Visibility.Collapsed; if (one != null) p.Nap.Wake(true);
        }
        if (_sheet != null) _sheet.Layer.Visibility = id == null ? Visibility.Visible : Visibility.Hidden;
        if (id == null && _alone) { UpdateLayout(); _alone = false; ShowTiles(); UpdateLayout(); Put(Y(_before)); Tend(); }
    }

    /// How much smaller the panel has to be, like Fit: first the page gets shorter, then everything smaller.
    double FitScroll(double now, double height, double want)
    {
        double other = now - _scroll!.ActualHeight, room = Math.Clamp(height / want - other, _cardPicker.IsVisible ? 90 : Short, Tallest);
        if (Math.Abs(_scroll.MaxHeight - room) > 0.5) _scroll.MaxHeight = room; // each page has its own
        return Math.Clamp(height / (other + Math.Min(room, _scroll.ExtentHeight)), 0.4, want);
    }

    // ---- moving ----

    // A place on the page is a section and how far into it. Sections that wake can turn out taller or shorter than they were, and what is on screen has to stay where it is.
    (int part, double within) _hold { get => _sheet!.Hold; set => _sheet!.Hold = value; } (int part, double within) _before; (int part, double within)? _goal;
    double _pos { get => _sheet!.Pos; set => _sheet!.Pos = value; } TimeSpan _frame; bool _gliding;
    int _sent { get => _sheet?.Sent ?? -1; set { if (_sheet != null) _sheet.Sent = value; } } // the section a jump went to. Its name stays lit until someone scrolls, also when it is too short to fill the page

    double Farthest => Math.Max(0, _scroll!.ExtentHeight - _scroll.ViewportHeight);
    double Y((int part, double within) at) => Math.Clamp(Tops()[at.part] + at.within, 0, Farthest);
    (int part, double within) PlaceOf(double y)
    {
        double[] talls = Talls(), tops = Naps.Tops(talls, PartGap); int i = Naps.At(tops, talls, y);
        if (!_sections[i].Nap.Known && i + 1 < tops.Length && tops[i + 1] < y + _scroll!.ViewportHeight) i++; // its height is still a guess, so the next one is what stays in place
        return (i, y - tops[i]);
    }
    void Put(double y) { _pos = Math.Clamp(y, 0, Farthest); _hold = PlaceOf(_pos); _scroll!.ScrollToVerticalOffset(Math.Round(_pos)); } // whole steps keep the text sharp

    void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource != _scroll || _alone) return;
        if (e.ExtentHeightChange != 0) { double y = Y(_hold); if (Math.Abs(y - _scroll!.VerticalOffset) >= 1) { _pos = y; _scroll.ScrollToVerticalOffset(Math.Round(y)); } }
        else if (e.VerticalChange != 0 && !_gliding) { if (Math.Abs(_scroll!.VerticalOffset - _pos) > 1) _sent = -1; _pos = _scroll!.VerticalOffset; _hold = PlaceOf(_pos); }
        Tend();
    }

    void Wheel(int delta)
    {
        int lines = SystemParameters.WheelScrollLines; double far = lines < 0 ? _scroll!.ViewportHeight * 0.9 : lines * 32;
        Roam(PlaceOf(Math.Clamp((_goal is { } g ? Y(g) : _scroll!.VerticalOffset) - delta / 120.0 * far, 0, Farthest)));
    }

    /// Goes to the section that stands for a tab.
    void GoTo(int tab) { if (_scroll != null) Roam((Home(tab), 0)); }

    void Roam((int part, double within) to)
    {
        _sent = to.within == 0 ? to.part : -1;
        if (!IsVisible || !SystemParameters.ClientAreaAnimation)
        {
            Halt(); for (int i = 0; i < 3; i++) { Put(Y(to)); UpdateLayout(); Tend(); } // what wakes on the way moves the place, so once more
            if (Farthest == 0) _hold = to; // not laid out yet: it goes there when it is
            return;
        }
        _goal = to; if (_gliding) return;
        _gliding = true; _frame = default; _pos = _scroll!.VerticalOffset; CompositionTarget.Rendering += Glide;
    }

    /// One picture further. Windows only draws all the time while this runs, so it stops as soon as it is there.
    void Glide(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime; if (now == _frame) return; double ms = _frame == default ? 16 : Math.Min(100, (now - _frame).TotalMilliseconds); _frame = now;
        if (_goal is not { } g || !Scrolling || !IsVisible || Math.Abs(_scroll!.VerticalOffset - _pos) > 2) { Halt(); return; } // the last one: someone took hold of the bar
        double to = Y(g), left = to - _pos;
        if (Math.Abs(left) < 0.5) { Put(to); Halt(); Tend(); return; }
        Put(_pos + left * (1 - Math.Exp(-ms / 70)));
    }
    void Halt() { _goal = null; if (!_gliding) return; _gliding = false; CompositionTarget.Rendering -= Glide; }

    // ---- developer checks ----

    /// Which sections are awake, and where the page is.
    internal string ScrollState => $"{string.Join(", ", _sections.Where(p => p.Nap.Awake).Select(p => p.Name))} | {_scroll?.VerticalOffset:0} of {(_scroll == null ? 0 : Farthest):0}";
    internal IEnumerable<(string Name, bool Awake, double Tall, string[] On)> ScrollParts => _sections.Select(p => (p.Name, p.Nap.Awake, p.Nap.Tall, p.Flow.Pieces.Where(x => x.On).Select(x => x.Id).ToArray()));
    internal IEnumerable<string> TabCards => CardTabs.SelectMany(i => _flows[i].Pieces.Select(p => TabNames[i] + "/" + p.Id));
    internal double ScrollY => _scroll?.VerticalOffset ?? 0;
    internal void ScrollAt(double y) { Halt(); _sent = -1; for (int k = 0; k < 3; k++) { Put(y); UpdateLayout(); Tend(); } }
    internal void ScrollTo(string name) { int i = _sections.FindIndex(p => p.Name == name); Halt(); _sent = i; for (int k = 0; k < 3; k++) { Put(Y((i, 0))); UpdateLayout(); Tend(); } }

    /// Goes through everything Look has, twice, and writes down how long the longest gap between two pictures was: the one page by wheel and by jumps, or tab by tab.
    async void TryRoll(string file)
    {
        var say = new List<string> { $"{(Scrolls ? "one page" : "tabs")}, {ActualWidth:0}x{ActualHeight:0}, zoom {_zoom:0.00}" }; using var me = Process.GetCurrentProcess();
        async System.Threading.Tasks.Task Time(string what, Func<System.Threading.Tasks.Task> go)
        {
            var gaps = new List<double>(); TimeSpan last = default; EventHandler tick = (_, e) => { var t = ((RenderingEventArgs)e).RenderingTime; if (t == last) return; if (last != default) gaps.Add((t - last).TotalMilliseconds); last = t; };
            me.Refresh(); var cpu = me.TotalProcessorTime; var clock = Stopwatch.StartNew(); CompositionTarget.Rendering += tick; try { await go(); } finally { CompositionTarget.Rendering -= tick; }
            me.Refresh(); gaps.Sort(); double Share(double p) => gaps.Count == 0 ? 0 : gaps[(int)(p * (gaps.Count - 1))];
            say.Add($"{what,-28} {clock.ElapsedMilliseconds,6} ms, {gaps.Count,4} pictures, middle {Share(0.5):0.0}, 95% {Share(0.95):0.0}, longest {Share(1):0.0} ms, over 34 ms {gaps.Count(g => g > 34)}, processor {(me.TotalProcessorTime - cpu).TotalMilliseconds:0} ms");
        }
        foreach (string round in new[] { "first", "again" })
        {
            if (Scrolls)
            {
                foreach (int way in new[] { -120, 120 })
                    await Time($"{round}, wheel {(way < 0 ? "down" : "up")}", async () => { for (int i = 0; i < 400; i++) { Wheel(way); await Rest(50); if (!_gliding && (way < 0 ? _scroll!.VerticalOffset >= Farthest - 1 : _scroll!.VerticalOffset < 1)) break; } });
            }
            foreach (int t in TabOrder) await Time($"{round}, {(Scrolls ? "jump to " + PartList[Home(t)].Name : "tab " + TabNames[t])}", async () => { Select(t); await Rest(900); });
        }
        System.IO.File.WriteAllLines(file, say);
    }
}
