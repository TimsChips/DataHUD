using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Point = System.Windows.Point;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// Scroll or tabs: two ways to see the same cards. One click changes between them, and the panel stays open.
/// There is one set of cards. It moves from the tabs to the page and back, so charts, peaks, messages and a running sensor test go on, and many clicks leave nothing behind.
public sealed partial class Panel
{
    bool _scrolls, _wantsScroll;
    /// Raised after every change: true for scroll. Program saves it.
    public event Action<bool>? WayChosen;
    /// Whether cards hidden in the tabs were carried over to the page once. After that each has its own.
    public bool Carried;

    // ---- the two buttons ----

    readonly Button _scrollButton = new(), _tabsButton = new();
    Border BuildWay()
    {
        var g = new UniformGrid { Rows = 1, Width = 98 };
        foreach (var (b, name) in new[] { (_scrollButton, "Scroll"), (_tabsButton, "Tabs") })
        {
            b.Content = name; b.FontSize = 11.5; b.Padding = new Thickness(4, 3, 4, 4); b.Template = Pill(); b.Cursor = System.Windows.Input.Cursors.Hand; AutomationProperties.SetName(b, "Panel View, " + name);
            b.Click += (_, _) => ChooseWay(b == _scrollButton); g.Children.Add(b);
        }
        LightWay(_scrolls);
        return new Border { Child = g, Background = CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 138, 0), Visibility = Own ? Visibility.Collapsed : Visibility.Visible }; // from the right, like the two groups beside it. Extra windows have tabs
    }
    void LightWay(bool scroll)
    {
        foreach (var b in new[] { _scrollButton, _tabsButton }) { bool on = b == _scrollButton == scroll; b.Foreground = on ? Text : Dim; b.Background = on ? Raised : Brushes.Transparent; AutomationProperties.SetItemStatus(b, on ? "Selected" : ""); }
    }

    /// Glance has neither, so there the buttons say what they are for.
    void TellWay(View v)
    {
        bool glance = v == View.Glance; _scrollButton.ToolTip = glance ? "Look and Inspect then open on one page you scroll." : "Everything on one page."; _tabsButton.ToolTip = glance ? "Look and Inspect then open with tabs." : "One subject at a time.";
    }

    /// From the panel or from Settings. The latest click wins, also while the last change is still melting away.
    public void ChooseWay(bool scroll)
    {
        if (Own) return; _wantsScroll = scroll; LightWay(scroll);
        if (InSettings || InTour) UseWay(scroll); else Swap(() => UseWay(_wantsScroll)); // Settings covers the cards anyway
    }

    // ---- keeping the place ----

    /// A tab and the section that stands for it, so a click there and back ends where it began. Part is -1 for the two long lists of Inspect. At is how far into the page it was.
    sealed record Match(int Tab, int Part, (int part, double within)? At);
    readonly Match?[] _matches = new Match?[2]; // of Look, and of Inspect
    (Sheet Sheet, int Part, (int part, double within)? At, string? Card)? _due; bool _arriving; // where the page has to go as soon as it is laid out
    void ForgetMatch() { if (!_arriving && _due == null) _matches[Showing == View.Inspect ? 1 : 0] = null; }

    void UseWay(bool scroll)
    {
        if (Own || scroll == _scrolls) return;
        Customize(false); if (_card != null) EditCard(null); CameFrom(-1); Halt(); _due = null; _next = -1; _nextCard = null;
        bool deep = Showing == View.Inspect; int k = deep ? 1 : 0; var match = _matches[k]; string? card = null;
        if (scroll)
        {
            int tab = deep ? _deepTab : Tab; if (match?.Tab != tab) match = new(tab, deep ? tab == DeepAll ? 6 : tab == DeepProcs ? 3 : DeepHome[tab] : Home(tab), null);
            if (deep && match.At == null) card = tab switch { 3 => "Memory/Physical Memory", 4 => "Storage/Drive Activity", _ => null };
        }
        else
        {
            int part = deep && Listing ? -1 : Math.Max(0, deep ? _reading : _sheets[0].Reading); int tab = part < 0 ? _deepTab : match?.Part == part ? match.Tab : deep ? DeepNow : PartList[part].Tab;
            match = new(tab, part, part < 0 ? null : _sheets[k].Hold);
        }

        if (scroll) { MoveToPage(); _scrolls = true; HouseDeep(); } else { ReturnToTabs(); _scrolls = false; HouseDeep(); }
        foreach (var lead in _leadsOf) lead();
        bool carried = false; if (scroll && !Carried) { var hidden = Carry(_layout); _layout.Off.AddRange(hidden); carried = hidden.Count > 0; } Carried = true;
        Arrange(_layout); if (carried) LayoutChanged?.Invoke(_layout);

        if (scroll)
        {
            if (_lookTab == 6) _lookTab = 2; // Graphs is part of Heat there
            if (deep) { _deepTab = match.Part < 0 ? match.Tab : 0; Tab = _deepTab == DeepAll ? 5 : _lookTab; } else Tab = PartList[match.Part].Tab;
            var s = _sheets[k]; if (match.Part >= 0) { _due = (s, match.Part, match.At, card); s.Reading = match.Part; if (match.At == null) s.Sent = match.Part; }
        }
        else if (deep) { _deepTab = match.Tab; Tab = _deepTab == DeepAll ? 5 : _lookTab; }
        else Tab = match.Tab;
        _matches[k] = match; _matches[1 - k] = null;

        LightWay(scroll); ShowSection(); foreach (var f in Flows) f.Editing = f.Editing; ShowPages(); Hint(); Redraw(); NameIt();
        if (Shown == 7) Dispatcher.BeginInvoke(ShowDevice); if (_sessionsView.Tag is SessionLog log && Sees(4)) ShowSessions(log);
        Arrive(); WayChosen?.Invoke(scroll);
    }

    /// Goes to where the tabs were, once the page has a height. A closed panel and one that shows Settings do it when the page comes back.
    void Arrive()
    {
        if (_due is not { } d || !IsVisible || _main.Visibility != Visibility.Visible || !Scrolling || _sheet != d.Sheet) return;
        _arriving = true;
        try
        {
            UpdateLayout(); if (_scroll is not { ViewportHeight: > 0 }) return; _due = null;
            if (d.At is { } at) { Halt(); for (int i = 0; i < 3; i++) { Put(Y(at)); UpdateLayout(); Tend(); } } else Land(d.Part, d.Card);
            LightNames(false);
        }
        finally { _arriving = false; }
    }

    // ---- the cards of Look ----

    /// A card that belongs to a tab, and where it is on the page.
    readonly List<(Piece Piece, CardFlow Tab, string TabId, CardFlow Page, string PageId)> _lent = new();
    /// What stands under the cards of a tab, and where it goes on the page.
    readonly List<(UIElement What, StackPanel Tab, StackPanel Page, int At)> _under = new();

    static void Move(Piece p, CardFlow to, string id) { p.At = default; p.Here = true; p.Id = id; to.Adopt(p); } // without a place from before, nothing slides in from there

    void MoveToPage()
    {
        if (_sheets.Count == 0) { BuildScroll(); return; }
        foreach (var (p, _, _, page, id) in _lent) Move(p, page, id);
        foreach (var (what, tab, page, at) in _under) { tab.Children.Remove(what); page.Children.Insert(at, what); }
        _sessionsView.Content = null; _sessionsMost = FewSessions; _pastSpot.Children.Insert(0, _sessions); _deviceView.Content = null; _deviceSpot.Child = _device;
    }

    void ReturnToTabs()
    {
        foreach (var (p, tab, id, _, _) in _lent) Move(p, tab, id);
        foreach (var (what, tab, page, _) in _under) { page.Children.Remove(what); tab.Children.Add(what); }
        _pastSpot.Children.Remove(_sessions); _sessionsView.Content = _sessions; _sessionsMost = SessionStep; _deviceSpot.Child = _deviceHome.Child = null; _deviceView.Content = _device;
        foreach (var s in _sheets) { s.Game = null; foreach (var x in s.Sections) foreach (var p in x.Flow.Pieces) p.Here = true; } // which cards wait for a game is asked again there
    }

    // ---- the cards of Inspect ----

    /// Every card in the order it was made: its tab, itself, the one beside it if there is one, and whether its list takes the rest of the tab.
    readonly List<(int Tab, FrameworkElement Card, FrameworkElement? Beside, bool Last)> _deepPlan = new();
    readonly List<Grid> _deepRows = new(); readonly Dictionary<string, Piece> _deepPieces = new();

    /// Puts them on the page or on the tabs. The frame around each is all that differs.
    void HouseDeep()
    {
        foreach (var (_, card, beside, _) in _deepPlan) foreach (var c in new[] { card, beside }) if (c != null) { Loose(c); Frame(c); }
        _deepRows.Clear(); foreach (var p in _deepPages) p?.Children.Clear();
        foreach (var (_, l) in _lists) if (((FrameworkElement)l).Parent is Leftover o) o.Fixed = _scrolls;
        if (_scrolls)
        {
            foreach (var r in _deepRolls) if (r != null) _deepBody.Children.Remove(r);
            if (_sheets.Count < 2) { foreach (var (_, card, beside, _) in _deepPlan) { Keep(card, beside != null); if (beside != null) Keep(beside, true); } BuildDeepSheet(); }
            else foreach (var (id, c) in _deepCards) if (_deepPieces.TryGetValue(id, out var p)) p.Children.Insert(0, c.Card);
            _deepBody.Always = true; _deepBody.Least = 846;
        }
        else
        {
            foreach (int i in _deepPlan.Select(p => p.Tab).Distinct())
            {
                var page = _deepPages[i] ??= new DockPanel(); var roll = _deepRolls[i] ??= new Roll(page, BarStyle); if (!_deepBody.Children.Contains(roll)) _deepBody.Children.Add(roll);
                foreach (var (_, card, beside, last) in _deepPlan.Where(p => p.Tab == i))
                {
                    if (last) { page.Children.Add(card); continue; } FrameworkElement one = card;
                    if (beside != null) { var g = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(8) }, new ColumnDefinition() }, Children = { card, beside } }; Grid.SetColumn(beside, 2); _deepRows.Add(g); one = g; }
                    DockPanel.SetDock(one, Dock.Top); page.Children.Add(one);
                }
                if (!_lists.Any(l => l.tab == i)) page.Children.Add(new Border()); // takes the leftover room instead of the last card
            }
            _deepBody.Always = false; _deepBody.Least = 0;
        }
        _deepBody.InvalidateMeasure();
    }
    static void Loose(FrameworkElement c) { Grid.SetColumn(c, 0); c.Opacity = 1; if (c.Parent is System.Windows.Controls.Panel p) p.Children.Remove(c); }
    /// On a tab each card brings the gap under it. On the page the flow of cards does.
    void Frame(FrameworkElement c)
    {
        if (c is Border b && _deepTitles.ContainsKey(b)) b.Margin = new Thickness(0, 0, 0, _scrolls ? 0 : 8);
        if (c is DockPanel { Children.Count: 2 } d) { ((FrameworkElement)d.Children[0]).Margin = new Thickness(0, 0, 0, 8); ((FrameworkElement)d.Children[1]).Margin = new Thickness(0, 0, 0, _scrolls ? 0 : 8); } // Security over Settings
    }

    // ---- the arrows on Overview's cards ----

    /// Three of them lead to a tab of Look. On the page that is only a turn of the wheel, so there they have no arrow.
    readonly List<Action> _leadsOf = new();

    // ---- developer checks ----

    internal bool ScrollsNow => _scrolls;
    internal string WayState => $"{(_scrolls ? "scroll" : "tabs")} {Showing} {(_scrolls ? Showing == View.Inspect && Listing ? "list " + _deepTab : Scrolling ? _sections[Math.Max(0, _reading)].Name : "-" : Showing == View.Inspect ? DeepNames[_deepTab] : TabNames[Tab])}";
    internal void PressWay(bool scroll) => (scroll ? _scrollButton : _tabsButton).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    internal bool Changing => _switching;
    internal (bool Shown, string[] Words, string[] Status, double Left, double Right, double Before, double After) WayNow
    {
        get
        {
            var box = (FrameworkElement)((FrameworkElement)_scrollButton.Parent).Parent; var row = (UIElement)box.Parent; double At(FrameworkElement e, bool end) => e.TranslatePoint(new Point(end ? e.ActualWidth : 0, 0), row).X; var views = (FrameworkElement)((FrameworkElement)_views[View.Glance].Parent).Parent;
            return (box.Visibility == Visibility.Visible, new[] { (string)_scrollButton.Content, (string)_tabsButton.Content }, new[] { AutomationProperties.GetItemStatus(_scrollButton), AutomationProperties.GetItemStatus(_tabsButton) }, At(box, false), At(box, true), At(views, true), At(_reachBox, false));
        }
    }
    /// Every card and list once, with where it is. A few of Inspect's tabs repeat a card of another one, and the page leaves those out. A card that got lost or is in two places would show here.
    internal IEnumerable<(string Id, bool Placed)> CardsPlaced => _deepPlan.SelectMany(p => new[] { p.Card, p.Beside }).Where(c => c != null && !(_scrolls && c is Border b && _deepTitles.TryGetValue(b, out var id) && !_deepPieces.ContainsKey(id))).Select((c, i) => ($"Inspect {i}", IsUnder(c!, _main))).Concat(_lent.Select(l => (l.PageId, IsUnder(l.Piece, _main)))).Append(("sessions", IsUnder(_sessions, _main)));
    static bool IsUnder(DependencyObject at, DependencyObject top) { for (var x = at; x != null; x = LogicalTreeHelper.GetParent(x)) if (x == top) return true; return false; }
    internal int PartsNow { get { int n = 0; void Count(DependencyObject at) { n++; foreach (var c in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>()) Count(c); } Count(_main); return n; } }
}
