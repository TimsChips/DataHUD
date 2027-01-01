using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

public sealed partial class Panel : Window
{
    public static readonly Brush Text = Theme.Text, Dim = Theme.Dim, Line = Theme.Line, Track = Theme.Track, Back = Theme.Back, CardBack = Theme.Card, Raised = Theme.Raised;
    static readonly Brush CpuC = Theme.Cpu, GpuC = Theme.Gpu, RamC = Theme.Ram;
    public static readonly Dictionary<Level, Brush> Colors = Theme.Status;

    const double W = 480, Inner = W - 34, CardInner = Inner - 28;
    internal static readonly string[] TabNames = { "Overview", "Gaming", "Heat", "Apps", "Sessions", "All Data", "Graphs", "Device" };
    internal static readonly int[] TabOrder = { 0, 1, 2, 6, 3, 4, 7 }; // All Data, 5, is only in Inspect
    static readonly double[] TabRoom = { 67, 59, 42, 44, 63, 59, 57, 55 }; // by the width of each name
    static readonly int[] CardTabs = { 0, 1, 2, 6, 3 }; // the tabs made of cards

    // ---- building blocks ----

    readonly List<Stat> _stats = new();

    /// Adds a card and returns its content. "right" is a small note or legend in the title row.
    StackPanel Card(CardFlow parent, string title, Brush? key = null, UIElement? right = null, bool half = false)
    {
        var body = new StackPanel();
        var card = new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 12), Child = body };
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 7), LastChildFill = false };
            if (key != null) head.Children.Add(Swatch(key));
            head.Children.Add(T(title, 13, Text, true));
            if (parent == _flows[0] && (Details.ContainsKey(title) || Deeper.ContainsKey(title))) right = Leads(card, head, title, right);
            if (right != null) { DockPanel.SetDock(right, Dock.Right); head.Children.Add(right); }
            body.Children.Add(head);
        }
        parent.Add(title, half, card, right);
        _tipCards.Add((title, body)); _cardIds[body] = TabNames[Array.IndexOf(_flows, parent)] + "/" + title;
        return body;
    }

    internal static TextBlock T(string s, double size, Brush c, bool bold = false, TextAlignment a = TextAlignment.Left) => new()
    { Text = s, FontSize = size, Foreground = c, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextAlignment = a, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    static Border Swatch(Brush c) => new() { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Background = c, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };

    static StackPanel Legend(params (Brush c, string t)[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (c, t) in items) { var s = Swatch(c); s.Margin = new Thickness(12, 1, 5, 0); p.Children.Add(s); p.Children.Add(T(t, 11, Dim)); }
        return p;
    }

    static Num N(double size, Brush? c = null, bool bold = true) => new(size, c, bold);
    Stat S(double size, string fmt, string unit, string prefix = "")
    {
        var s = new Stat(size, fmt, unit, prefix); _stats.Add(s); return s;
    }

    /// Lays cells out in columns; 0 means "take the rest".
    static Grid Cols(double[] widths, params UIElement[] cells)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        for (int i = 0; i < widths.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[i] == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(widths[i]) });
            Grid.SetColumn(cells[i], i); g.Children.Add(cells[i]);
        }
        return g;
    }
    static TextBlock H(string s) => T(s, 11, Dim, false, TextAlignment.Right);

    /// Label above a big value, with its peak underneath.
    Stat Tile(Points g, string label, string fmt, string unit, bool peak = true, double size = 22, string? id = null)
    {
        var s = S(size, fmt, unit, "Peak ");
        s.Now.TextAlignment = s.Top.TextAlignment = TextAlignment.Left; s.Top.FontSize = 11;
        var p = new StackPanel { Children = { T(label, 11.5, Dim), s.Now } };
        if (peak) p.Children.Add(s.Top);
        g.Add(id ?? label, Kind.Tile, p); return s;
    }
    Num NumTile(Points g, string label, string? id = null)
    {
        var n = N(16); n.TextAlignment = TextAlignment.Left;
        g.Add(id ?? label, Kind.Tile, new StackPanel { Children = { T(label, 11.5, Dim), n } });
        return n;
    }
    static void Put(Num n, double? v, string unit, string fmt = "0", Brush? c = null) => n.Set(v?.ToString(fmt) ?? "–", v == null ? "" : unit, c);
    sealed class UniformGridPanel : System.Windows.Controls.Primitives.UniformGrid { public UniformGridPanel(int n) { Columns = n; Rows = 1; } }

    // ---- header and tabs ----

    readonly Sign _dot = new() { Width = 20, Height = 20, Margin = new Thickness(-1, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
    /// At the bottom, in the space under the cards, so it takes no room. Read from the program itself.
    readonly TextBlock _version = new() { Text = "DataHUD " + SelfUpdate.Mine, FontSize = 10, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 18, 1), IsHitTestVisible = false };
    internal TextBlock Version => _version;
    readonly TextBlock _title = T("Starting Up", 17, Text, true), _detail = T("Collecting the first readings.", 12.5, Dim);
    readonly Button[] _tabs = new Button[8];
    readonly CardFlow[] _flows = new CardFlow[8];
    readonly UIElement[] _pages = new UIElement[8];
    readonly Pages _body = new() { Least = 846 }; // as tall as Graphs with three fans and two drives, so the panel keeps its height before Graphs has been open

    /// Holds the tabs on top of each other. All Data, Sessions and Device scroll, so they take the height of the tallest other tab instead of asking for their own.
    /// On a screen too short for that height there is a cap, and then the cards scroll too.
    sealed class Pages : Grid
    {
        double _cap = double.PositiveInfinity;
        public double Cap { get => _cap; set { if (value == _cap || Math.Abs(value - _cap) < 1) return; _cap = value; InvalidateMeasure(); } }
        public double Least; public bool Always; // even without a page of cards
        /// The height without a cap.
        public double Full { get; private set; }

        protected override System.Windows.Size MeasureOverride(System.Windows.Size room)
        {
            double w = 0, h = 0; var rolls = Children.OfType<Roll>().ToList();
            foreach (var e in rolls) if (e.Aside) { w = Math.Max(w, e.Wide); h = Math.Max(h, e.Tall.Own); } else { e.Measure(new System.Windows.Size(room.Width, double.PositiveInfinity)); w = Math.Max(w, e.DesiredSize.Width); if (e.Visibility != Visibility.Collapsed) { h = Math.Max(h, e.Tall.Own); e.Wide = e.DesiredSize.Width; } }
            Full = h = Math.Max(h, Always || rolls.Any(e => e.Aside || e.Visibility == Visibility.Hidden) ? Least : 0); h = Math.Min(h, Cap);
            foreach (var e in rolls) { e.Tall.Room = h; e.Measure(new System.Windows.Size(room.Width, h)); }
            foreach (var e in Children.OfType<FrameworkElement>().Where(e => e is not Roll)) { e.Measure(new System.Windows.Size(room.Width, h)); w = Math.Max(w, e.DesiredSize.Width); }
            return new System.Windows.Size(w, h);
        }
        int _turn;
        /// Once a second. A tab nobody sees is left out of the layout: its numbers go on, but Windows needn't measure them, which was most of the work of a second. One at a time is measured again, so the panel still gets as tall as the tallest.
        public void Turn()
        {
            var l = Children.OfType<Roll>().Where(e => e.Aside || e.Visibility == Visibility.Hidden).ToList(); if (l.Count == 0) return;
            foreach (var e in l) Behind(e); var one = l[_turn++ % l.Count]; if (one.Aside) { one.Aside = false; one.Visibility = Visibility.Hidden; }
        }
        /// Puts a tab behind the one that shows. It has to be measured once before it can be left out.
        public static void Behind(UIElement e)
        {
            if (e is Roll { Aside: false, Tall.Own: > 0 } r && r.IsMeasureValid) { r.Aside = true; r.Visibility = Visibility.Collapsed; } else if (e is not Roll { Aside: true }) e.Visibility = Visibility.Hidden;
        }
        /// Shows a tab, or takes it out altogether.
        public static void Place(UIElement e, Visibility v) { if (v == Visibility.Hidden) { Behind(e); return; } if (e is Roll r) r.Aside = false; e.Visibility = v; }

        protected override System.Windows.Size ArrangeOverride(System.Windows.Size size)
        {
            foreach (UIElement e in Children) e.Arrange(new Rect(size));
            return size;
        }
    }

    /// Scrolls one tab of cards when the panel is shorter than they are. The bar lies in the margin beside them, so nothing gets narrower.
    sealed class Roll : ScrollViewer
    {
        public readonly Fill Tall; public bool Aside; public double Wide;
        internal static readonly ControlTemplate Look = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollViewer">
              <Grid><ScrollContentPresenter x:Name="PART_ScrollContentPresenter"/>
                <ScrollBar x:Name="PART_VerticalScrollBar" HorizontalAlignment="Right" Margin="0,0,-13,8" Maximum="{TemplateBinding ScrollableHeight}" ViewportSize="{TemplateBinding ViewportHeight}"
                  Value="{Binding VerticalOffset, Mode=OneWay, RelativeSource={RelativeSource TemplatedParent}}" Visibility="{TemplateBinding ComputedVerticalScrollBarVisibility}"/></Grid>
            </ControlTemplate>
            """);
        public Roll(FrameworkElement page, Style? bar)
        {
            Tall = new Fill(page); Content = Tall; Focusable = false; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Template = Look;
            if (bar != null) Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bar;
        }
        /// Lets the wheel through when there is nothing to scroll.
        protected override void OnMouseWheel(System.Windows.Input.MouseWheelEventArgs e) { if (ScrollableHeight > 0) base.OnMouseWheel(e); }
    }

    /// As tall as its page wants to be, but at least as tall as the room there is, so a list at the end of it fills the rest.
    sealed class Fill : Decorator
    {
        double _room; public Fill(UIElement page) => Child = page;
        public double Room { set { if (Math.Abs(value - _room) < 0.5) return; _room = value; InvalidateMeasure(); } }
        public double Own { get; private set; }
        protected override System.Windows.Size MeasureOverride(System.Windows.Size room)
        {
            Child.Measure(new System.Windows.Size(room.Width, double.PositiveInfinity)); Own = Child.DesiredSize.Height; double w = Child.DesiredSize.Width, h = Math.Max(Own, _room);
            Child.Measure(new System.Windows.Size(room.Width, h)); return new System.Windows.Size(w, h);
        }
        protected override System.Windows.Size ArrangeOverride(System.Windows.Size size) { Child.Arrange(new Rect(size)); return size; }
    }
    Style? BarStyle => All.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) as Style;
    public int Tab { get; private set; }
    public readonly AllData All = new();

    public static ControlTemplate Pill()
    {
        var b = new FrameworkElementFactory(typeof(Border));
        b.SetResourceReference(Border.CornerRadiusProperty, "Chip");
        b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        var c = new FrameworkElementFactory(typeof(ContentPresenter));
        c.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); c.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        b.AppendChild(c);
        var t = new ControlTemplate(typeof(Button)) { VisualTree = b };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("Text"))); // by name: a setter would freeze the brush itself
        t.Triggers.Add(hover);
        return t;
    }

    IEnumerable<CardFlow> Flows => Groups.Select(g => g.Flow);

    CardFlow Page(int i)
    {
        var f = _flows[i] = new CardFlow(); var p = new StackPanel { Children = { f } };
        _pages[i] = new Roll(p, BarStyle); _body.Children.Add(_pages[i]); f.Changed += Save; string tab = TabNames[i] + "/";
        f.CanEdit = t => _points.ContainsKey(tab + t); f.IsChanged = t => _points.TryGetValue(tab + t, out var e) && !e.Edit.Empty;
        f.Edit = t => EditCard(tab + t); f.Reset = t => { if (_undoCard == tab + t) UndoCard(); else ResetCard(tab + t); }; f.CanUndo = t => _undoCard == tab + t; return f;
    }

    public void Select(int n)
    {
        if (n == 5) { SetView(View.Inspect); SelectDeep(DeepAll); return; } // where it moved to
        if (Picking) Pick(false);
        if (_card != null) EditCard(null);
        CameFrom(-1);
        if (n != 4 && _managing) { _managing = false; _sessionsShown = null; }
        _matches[0] = null; _due = null; Tab = n; ShowPages(); if (n == 7) Dispatcher.BeginInvoke(ShowDevice); Redraw();
        LightTabs(); if (Scrolls) GoTo(n);
        Hint(); NameIt(); if (IsLoaded) TabChosen?.Invoke();
    }
    public event Action? TabChosen;

    /// Escape goes one step back: out of a text box, a card's editor or Customize, and at last it closes the panel.
    public event Action? Escaped;
    void StepBack()
    {
        if (_page is { } typed && typed.Back()) return; if (System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox) System.Windows.Input.Keyboard.ClearFocus();
        else if (_tour is { } t) t.Skip(); else if (_page is { } set) { if (!set.Back()) CloseSettings(); } else if (_card != null) EditCard(null); else if (Customizing) Customize(false); else Escaped?.Invoke();
    }

    void LightTabs()
    {
        ShowDeepPages();
        foreach (int i in TabOrder)
        {
            bool on = i == Tab && Showing != View.Inspect;
            _tabs[i].Foreground = on ? Text : Dim; _tabs[i].Background = on ? Raised : System.Windows.Media.Brushes.Transparent;
        }
    }

    public readonly Scene Scene = new();

    public Panel(bool own = false)
    {
        Own = own; _scrolls = _wantsScroll = OnePage && !own; Every.Add(this);
        Theme.Changed.On(Scene, Scene.Refresh);
        Title = "DataHUD"; Width = W; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent; ShowInTaskbar = false; Topmost = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular); // digits keep their width

        var head = new DockPanel();
        BuildDoor(head); DockPanel.SetDock(_customize, Dock.Right); head.Children.Add(_customize); var inside = new Grid(); var frame = new Border(); BuildOwn(head, frame, inside); _customize.Click += (_, _) => { if (InSettings || InTour) { EndTour(); CloseSettings(); Customize(true); } else Customize(!Customizing); };
        DockPanel.SetDock(_reset, Dock.Right); head.Children.Add(_reset); IsVisibleChanged += (_, _) => { if (!IsVisible && !Customizing) { _offerUndo = false; Hint(); } if (!IsVisible) { if (_from >= 0 && Showing == View.Inspect) SetView(View.Look); CameFrom(-1); } else { Redraw(); if (Showing == View.Inspect) AskWindows(); OfferSensors(); OfferTest(); OfferSharing(); if (_due != null) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Arrive); } Wake(); };
        head.Children.Add(BuildGoogly()); DockPanel.SetDock(_title, Dock.Left); head.Children.Add(_title);
        _title.TextWrapping = _detail.TextWrapping = TextWrapping.NoWrap; _title.TextTrimming = _detail.TextTrimming = TextTrimming.CharacterEllipsis; _detail.Margin = new Thickness(_dot.Margin.Left + _dot.Width + _dot.Margin.Right, 1, 0, 0); // its own line, under the title

        System.Windows.Automation.AutomationProperties.SetName(_customize, "Edit Cards"); if (!own) KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; StepBack(); } };
        var bar = _tabBar = new Grid { Margin = new Thickness(0, 13, 0, 10) };
        foreach (int i in TabOrder) bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TabRoom[i], GridUnitType.Star) });
        foreach (int i in TabOrder)
        {
            int n = i;
            var t = _tabs[i] = new Button { Content = TabNames[i], FontSize = 12.5, Padding = new Thickness(2, 6, 2, 7), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand };
            t.Click += (_, _) => Select(n);
            Grid.SetColumn(t, Array.IndexOf(TabOrder, i)); bar.Children.Add(t);
        }
        Content = frame; frame.Background = Back; frame.BorderBrush = Line; frame.BorderThickness = new Thickness(1); frame.CornerRadius = new CornerRadius(10); frame.Child = inside;
        _main = new StackPanel { Children = { bar, _deepBar, BuildGlance(), BuildEditor(), new Grid { Children = { _body, _deepBody, BuildBack() } }, BuildCardEditor(), BuildViews() } };
        inside.Children.Insert(0, Scene); inside.Children.Insert(1, new StackPanel { Margin = new Thickness(16, 15, 16, 4), Children = { head, _detail, _placing, BuildHelp(), BuildUpdates(), _main, _pageBox } }); if (!own) { inside.Children.Add(_version); inside.Children.Add(Critters); Critters.Earth = (FrameworkElement)inside.Children[1]; }
        BuildOverview(Page(0)); foreach (var lead in _leadsOf) lead(); BuildGaming(Page(1)); BuildHeat(Page(2)); BuildApps(Page(3)); BuildGraphs(Page(6));
        _pages[4] = _sessionsView = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _sessions, Focusable = false }; _body.Children.Add(_sessionsView);
        _pages[5] = All; _deepBody.Children.Add(All); var fresh = BuildFresh(); fresh.Margin = default; fresh.VerticalAlignment = VerticalAlignment.Stretch; All.Side = fresh;
        _deviceView = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _device, Focusable = false };
        if (All.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) is Style bars) _deviceView.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = _sessionsView.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bars;
        _pages[7] = _deviceView; _body.Children.Add(_deviceView);
        foreach (int i in CardTabs) _standard[i] = _flows[i].Pieces.Select(p => p.Id).ToList();
        if (_scrolls) BuildScroll();
        BuildInspect(); _procList.Dress(All.Resources); foreach (var (_, l) in _lists) l.Dress(All.Resources); Select(0);
        foreach (var (title, body) in _tipCards) AddTips(title, body);
        TellTraces(); SetView(View.Look);
    }

    readonly List<(string title, StackPanel body)> _tipCards = new(); readonly HashSet<DependencyObject> _appCards = new(); // lists of apps, which have titles that other cards have too
    readonly List<string> _tipped = new(), _plain = new();

    /// Gives every known label a tooltip. The whole row or tile reacts, not just the words.
    void AddTips(string card, DependencyObject at, DependencyObject? root = null)
    {
        foreach (var c in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>().ToList())
        {
            if (c is not TextBlock t || c is Num) { AddTips(card, c, root ?? at); continue; }
            if (t.Text == "") continue;
            if (((_appCards.Contains(root ?? at) ? Tips.For("Apps " + card, t.Text) : null) ?? Tips.For(card, t.Text)) is not { } tip) { _plain.Add($"{card}/{t.Text}"); continue; }
            
            bool header = t.TextAlignment == TextAlignment.Right || t.Parent is DockPanel; // column titles and card titles stand alone
            bool tile = t.Parent is StackPanel { Orientation: Orientation.Vertical } && at != root && root != null; // not a legend, not the card itself
            FrameworkElement zone = !header && (tile || t.Parent is Grid) ? (FrameworkElement)t.Parent : t;
            _tipped.Add($"{(zone == t ? "word" : zone is Grid ? "row " : "tile")} {card}/{t.Text}: {tip}");
            Hover.Add(zone, t, tip, card + "/" + t.Text);
        }
    }

    /// Developer check: lists which labels have tooltips.
    public void DumpTips(string file) => System.IO.File.WriteAllText(file, "WITH\n" + string.Join("\n", _tipped) + "\nWITHOUT\n" + string.Join("\n", _plain));

    // ---- customizing ----

    readonly Button _customize = new() { Content = "\uE70F", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = Dim, Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(7, 6, 7, 6), Margin = new Thickness(0, -4, 0, -4), Template = Pill(), ToolTip = "Edit the cards.", Cursor = System.Windows.Input.Cursors.Hand };
    readonly ChipFlow _chips = new();
    readonly TextBlock _hint = T("", 12, Dim);
    readonly Button _reset = new() { FontSize = 12, Padding = new Thickness(11, 4, 11, 5), Margin = new Thickness(10, -3, 0, -3), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Puts the cards, taskbar numbers and heat levels back to how they came. Your theme, readings and game history stay.", Background = Raised, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand };
    StackPanel _editor = null!;
    Picker _picker = null!; // for the taskbar numbers; it takes the place of the page while open
    Button _open = null!;
    NameRows _names = null!;
    readonly List<string>[] _standard = new List<string>[8];
    Layout _layout = new();
    Layout? _undo; // what a reset threw away, until something else is changed

    public bool Customizing { get; private set; }
    /// Raised with the new layout, or null when it is the standard one.
    public event Action<Layout?>? LayoutChanged;

    StackPanel BuildEditor()
    {
        foreach (var (id, name, _) in Layout.StripItems) _chips.Add(id, name);
        _chips.Editing = true; _chips.Changed += () => { FillNames(); Save(); }; All.Changed += Save;
        _open = Picker.Opener("+ Add to Taskbar", () => Pick(!Picking)); _open.Margin = new Thickness(0, 4, 0, 8);
        _picker = new Picker(All, 400, i => _chips.Pieces.Any(p => p.Id == AllData.IdOf(All.Raw[i])), ToggleStrip) { Visibility = Visibility.Collapsed };
        All.Reshaped += () => { if (Customizing) FillChips(true); };
        var done = new Button { Content = "Done", FontSize = 12, Padding = new Thickness(14, 5, 14, 6), Background = Theme.Button, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand };
        done.Click += (_, _) => Customize(false);
        _reset.Click += (_, _) => ResetAll();
        _hint.Margin = new Thickness(2, 0, 80, 0);
        _hint.VerticalAlignment = VerticalAlignment.Center; done.HorizontalAlignment = HorizontalAlignment.Right;
        _names = new NameRows("Names on the Taskbar", "What shows under each number you added, up to 6 characters.", 6, 74, Save);
        Theme.Changed.On(_dot, () => { _dot.Gem = Theme.Now; _dot.InvalidateVisual(); });
        return _editor = new StackPanel { Visibility = Visibility.Collapsed, Children = { new Border { BorderBrush = Theme.Button, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 9, 9, 9), Margin = new Thickness(0, 0, 0, 8), Child = new Grid { Children = { _hint, done } } } } };
    }

    bool Picking => _picker.Visibility == Visibility.Visible;
    void Pick(bool on)
    {
        _picker.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Picker.Show(_open, on); Hint();
    }

    /// Adds a reading to the taskbar strip, or takes it off again.
    void ToggleStrip(int i)
    {
        string id = AllData.IdOf(All.Raw[i]);
        if (_chips.Pieces.FirstOrDefault(p => p.Id == id) is { } mine) { _chips.Remove(mine); return; }
        _chips.Add(id, All.NameOf(id), true); FillNames(); Save();
        _names.Boxes[id].Focus(); _names.Boxes[id].SelectAll(); // ready to type over the suggested name
    }

    /// Makes the labels match the layout's added readings.
    void FillChips(bool rename = false)
    {
        foreach (var p in _chips.Pieces.Where(p => p.Extra && (rename || _layout.StripAdded.All(a => a.Id != p.Id))).ToList()) _chips.Take(p);
        foreach (var a in _layout.StripAdded) if (_chips.Pieces.All(p => p.Id != a.Id)) _chips.Add(a.Id, All.NameOf(a.Id), true);
        _chips.Apply(_layout.Sort("Strip", _layout.StripIds()), id => _layout.IsOn("Strip/" + id));
        FillNames();
    }

    void FillNames() => _names.Fill(_chips.Pieces.Where(p => p.Extra).Select(p => (p.Id, All.NameOf(p.Id), _layout.StripAdded.FirstOrDefault(a => a.Id == p.Id)?.Name ?? Layout.ShortName(p.Id.Split('|', 3)[1]))).ToList());

    public void Customize(bool on)
    {
        if (on == Customizing) return;
        CameFrom(-1);
        Customizing = on; if (on) FillChips(true); else Pick(false);
        if (on && !Scrolls && Tab is 4 or 7) Select(0); // sessions have nothing to arrange
        _editor.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) EditCard(null);
        _customize.Foreground = on ? Text : Dim; _customize.Background = on ? Raised : System.Windows.Media.Brushes.Transparent;
        foreach (var f in Flows) f.Editing = on;
        ShowPages(); ShowSection();
        All.Customize(on);
        Hint();
    }

    void Hint()
    {
        _hint.Text = Showing == View.Glance || Showing == View.Inspect && Shown != 5 && !Scrolling ? "Cards can be arranged in Look." : _card != null ? "Changes save as you make them." : Tab is 4 or 7 ? "This tab can't be rearranged." : Tab == 5 ? "Click to show or hide, drag to move." : "Drag to move, Edit to change a card.";
        // Beside the pencil only while cards are being edited, or to take a reset back. It is in Settings too.
        bool undo = CanUndoAll && (Customizing || _offerUndo);
        _reset.Content = undo ? "Undo Reset" : "Reset Layout"; _reset.IsEnabled = undo || CanReset; _reset.Opacity = _reset.IsEnabled ? 1 : 0.4;
        _reset.Visibility = !InSettings && !InTour && (Customizing || undo && !Own) ? Visibility.Visible : Visibility.Collapsed; OfferTiles(); ShowDoor(); _page?.Mark();
    }

    /// Shows a saved layout; null is the standard one.
    public void Arrange(Layout? saved)
    {
        _layout = saved ?? new Layout();
        foreach (var (name, flow, standard) in Groups) flow.Apply(_layout.Sort(name, standard), id => IsOn(_layout, name, id)); ShowTiles();
        FillChips(); _picker.Mark();
        foreach (var p in _points.Values) ApplyCard(p, _layout.CardEdits.GetValueOrDefault(p.Id));
        FillPoints(); foreach (var f in Flows) f.Redraw();
        All.Arrange(_layout);
        Hint();
    }

    void Save()
    {
        var l = new Layout { Off = new() };
        void Take(string group, Flow f, IEnumerable<string> standard)
        {
            var now = f.Pieces.Select(p => p.Id).ToList();
            if (!now.SequenceEqual(standard)) l.Order[group] = now;
            foreach (var p in f.Pieces) if (OffMark(group, p.Id, p.On) is { } mark) l.Off.Add(mark);
        }
        foreach (var (name, flow, standard) in Groups) Take(name, flow, standard);
        KeepOther(_layout, l, Scrolls);
        l.StripAdded = _chips.Pieces.Where(p => p.Extra).Select(p => new Layout.StripReading(p.Id, _names.Boxes[p.Id].Text.Trim())).ToList();
        Take("Strip", _chips, l.StripIds());
        All.Take(l);
        l.CardEdits = _points.Values.Where(p => !p.Edit.Empty).ToDictionary(p => p.Id, p => p.Edit);
        bool card = _undoCard != null; _layout = l; _undo = null; _undoCard = null; if (card) foreach (var f in Flows) f.Redraw(); Hint(); _picker.Mark(); if (Tab == 5) All.Arrange(l); LayoutChanged?.Invoke(l.IsStandard ? null : l);
    }

    /// What the button in Settings says, and whether there is anything to do.
    public (string Name, bool On) ResetSays => CanUndoAll && _offerUndo ? ("Undo Reset", true) : ("Reset", CanReset);
    public bool CanReset => !Plain(_layout, Scrolls) || Logic.Own.Count > 0 || TextColor != "";
    bool CanUndoAll => _undo != null && _undoCard == null;
    bool _offerUndo; // until the panel closes
    Dictionary<string, Logic.Levels> _undoLevels = new();
    string _undoInk = "";

    /// Puts the cards, taskbar numbers and heat levels back to how they came. Pressing it again brings the user's own back.
    public void ResetAll()
    {
        bool undo = CanUndoAll; if (!undo && !CanReset) return;
        Layout? back = undo ? _undo : Fresh(_layout, Scrolls); var levels = undo ? _undoLevels : new();
        (_undo, _undoLevels) = undo ? (null, new()) : (_layout, Logic.Own); _undoCard = null; _offerUndo = !undo;
        if (back is { IsStandard: true }) back = null;
        string ink = undo ? _undoInk : ""; _undoInk = undo ? "" : TextColor; SetInk(ink);
        Logic.Own = levels; FillLevels(); LevelsChanged?.Invoke();
        Arrange(back); LayoutChanged?.Invoke(back);
    }

    /// Developer check: runs steps such as "edit;drag Network 0 -700;flip Game;reset" through the same code as the mouse.
    public void Script(string steps)
    {
        if (Theme.Locked is { Length: > 0 } locked) throw new InvalidOperationException("Locked colors: " + locked);
        foreach (var step in steps.Split(';'))
        {
            var a = step.Split(' '); UpdateLayout();
            Flow f = a[0].EndsWith("pt", StringComparison.Ordinal) ? _pointChips : a[0].EndsWith("chip", StringComparison.Ordinal) ? _chips : a[0].EndsWith("top", StringComparison.Ordinal) ? All.Tops : a[0].EndsWith("sec", StringComparison.Ordinal) ? All.Sections : Scrolls ? _sections[Math.Max(0, _reading)].Flow : _flows[Tab] ?? _flows[3];
            Piece Find() => f.Pieces.First(p => p.Id.StartsWith(a[1].Replace('_', ' ')));
            if (a[0] == "parts") PartsOpen = int.Parse(a[1]); else if (a[0] == "tab") Select(int.Parse(a[1])); else if (a[0] == "deep") SelectDeep(int.Parse(a[1])); else if (a[0] == "sort") _procList.Press(a[1]); else if (a[0] == "unfold") { UpdateLayout(); if (a.Length > 1) _procList.Unfold(a[1]); else _procList.OpenBiggest(); } else if (a[0] == "kind") _procList.Choose(a[1]); else if (a[0] == "find") _procList.Find(a[1]); else if (a[0] == "sortin") _lists.First(l => l.tab == _deepTab).list.Press(a[1].Replace('_', ' ')); else if (a[0] == "edit") Customize(true); else if (a[0] == "done") Customize(false); else if (a[0] == "reset") ResetAll(); else if (a[0] == "fresh") ResetReadings();
            else if (a[0] == "pop") PopOut?.Invoke(this, a.Length > 1); else if (a[0] == "own") InOwn(a); else if (a[0] == "menus") TryMenus(a[1]); else if (a[0] == "edges") TryEdges(a[1]); else if (a[0] == "game") OwnWindows.Pretend = (a[1] == "none" ? null : a[1], a[2]); else if (a[0] == "portraits") { UpdateLayout(); Portraits(a[1]); } else if (a[0] == "later") { string rest = string.Join(';', steps.Split(';').SkipWhile(x => x != step).Skip(1)); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(a[1])) }; t.Tick += (_, _) => { t.Stop(); Script(rest); }; t.Start(); return; }
            else if (a[0] == "undocard") UndoCard();
            else if (a[0] == "card") EditCard(TabNames[Tab] + "/" + a[1].Replace('_', ' ')); else if (a[0] == "back") EditCard(null);
            else if (a[0] == "resetcard") ResetCard(TabNames[Tab] + "/" + a[1].Replace('_', ' '));
            else if (a[0] == "put") { OpenCardPicker(true); UpdateLayout(); _cardPicker.Press(a[1].Replace('_', ' '), a[2].Replace('_', ' ')); }
            else if (a[0] == "level") { _levelScript = true; var (w, h) = _levels[a[1].Replace('_', ' ')]; w.Text = a[2]; h.Text = a[3]; _levelScript = false; }
            else if (a[0] == "autolevels") AutoLevels(); else if (a[0] == "unit") Degrees.Pick(a[1] == "F");
            else if (a[0] == "jump") Jump(a[1]);
            else if (a[0] == "older") { UpdateLayout(); _sessionsView.ScrollToEnd(); } else if (a[0] == "manage" && _sessionsView.Tag is SessionLog known) { ManageGames(known, a[1] == "1"); if (a.Length > 2) { _deleting = a[2]; _sessionsShown = null; ShowSessions(known); } }
            else if (a[0] == "played" && _sessionsView.Tag is SessionLog had) { _moreNormal = a.Length > 2; if (had.Past.Count > 0) OpenPlay(had.Past[^(1 + int.Parse(a[1]))].Start, had); }
            else if (a[0] == "heavy") { _heavy = true; _openNewest = a.Length > 1 && a[1] == "open"; _sessionsShown = null; if (_sessionsView.Tag is SessionLog its) ShowSessions(its); }
            else if (a[0] == "share") { if (a.Length > 1) { if (a[1] == "more") { TellMore(); return; } if (a[1] == "yes") _shared?.Set(true); ShowSent(); } else AskSharing(); }
            else if (a[0] == "pretend") Pretend = Enum.Parse<Hwinfo.State>(a[1]);
            else if (a[0] == "goback") GoBack();
            else if (a[0] == "fun") FunChosen?.Invoke(a[1].Replace('_', ' ')); else if (a[0] == "send") Critters.Send(a[1].Replace('_', ' ')); else if (a[0] == "poke") Critters.PokeFirst(); else if (a[0] == "play") Critters.Play(a[1], new[] { "Hamster" }); else if (a[0] == "gallery") Critters.Gallery(); else if (a[0] == "openplay" && _sessionsView.Tag is SessionLog plays && plays.Past.Count >= int.Parse(a[1])) OpenPlay(plays.Past[^int.Parse(a[1])].Start, plays);
            else if (a[0] == "bubble") All.Press(a[1]);
            else if (a[0] == "newstats") ShowStats(new(a[1], "", 0, ""));
            else if (a[0] == "updated") SayUpdated("1.0.0"); else if (a[0] == "switched") SaySwitched();
            else if (a[0] == "reopened") SayReopened(Environment.ProcessPath!);
            else if (a[0] == "realcheck") _ = CheckUpdates(true, null);
            else if (a[0] == "update") _ = CheckUpdates(a[1] != "quiet", a.Length > 4 ? a[4] : null, null, new(a[2] == "none" ? null : a[2], a[3] == "none" ? null : a[3]));
            else if (a[0] == "theme") Theme.Use(a[1]); else if (a[0] == "way") ChooseWay(a[1] == "scroll"); else if (a[0] == "view") SetView(Enum.Parse<View>(a[1])); else if (a[0] == "morph") ChooseView(Enum.Parse<View>(a[1])); else if (a[0] == "film") { System.IO.File.WriteAllText(a[1], ""); Film = l => System.IO.File.AppendAllText(a[1], l + "\n"); } else if (a[0] == "tour") { var to = a[1]; Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Normal, () => Tour(to)); } else if (a[0] == "point") { _lanes.Point(int.Parse(a[1])); _coreMap.Point(int.Parse(a[1])); } else if (a[0] == "reach") ChooseReach(int.Parse(a[1]));
            else if (a[0] == "spot") { SetSpot(Spot.Read(string.Join(' ', a.Skip(1)))); SpotChosen?.Invoke(Now); }
            else if (a[0] == "opacity") Solid = int.Parse(a[1]);
            else if (a[0] == "ink") PickInk(a[1] == "auto" ? "" : a[1]);
            else if (a[0] == "settings") { if (a.Length > 1 && a[1] == "close") CloseSettings(); else OpenSettings(a.Length > 1 ? Enum.Parse<Topic>(a[1]) : Topic.Numbers, a.Length > 2 ? a[2].Replace('_', ' ') : null); } else if (a[0] == "trip") { if (a.Length == 1) StartTour(); else PressTour(string.Join(' ', a.Skip(1))); } else if (a[0] == "seek") _page?.Seek(string.Join(' ', a.Skip(1)));
            else if (a[0] == "strip") { OpenSettings(Topic.Numbers); Pick(true); UpdateLayout(); _picker.Press(a[1].Replace('_', ' '), a[2].Replace('_', ' ')); }
            else if (a[0] == "name") { var rows = _card != null ? _cardNames : _names; rows.Scripted = true; rows.Boxes.First(n => n.Key.Contains(a[1].Replace('_', ' '))).Value.Text = a[2].Replace('_', ' '); rows.Scripted = false; }
            else if (a[0] == "pick") All.Pick(true); else if (a[0] == "press") All.Press(a[1].Replace('_', ' '), a[2].Replace('_', ' '));
            else if (a[0] == "roll") TryRoll(a[1]); else if (a[0] == "tiles") PressTiles(); else if (a[0] == "section") GoToSection(int.Parse(a[1]) - 1); else if (a[0] == "wheel") Wheel(int.Parse(a[1]));
            else if (a[0].StartsWith("flip", StringComparison.Ordinal)) f.Flip(Find());
            else if (a[0].StartsWith("drag", StringComparison.Ordinal))
            {
                var p = Find(); double x = double.Parse(a[2]), y = double.Parse(a[3]); f.Grab(p, new System.Windows.Point());
                for (int i = 1; i <= 20; i++) { f.Drag(new System.Windows.Point(x * i / 20, y * i / 20)); UpdateLayout(); }
                f.LetGo();
            }
        }
    }

    // ---- overview ----

    Stat _fps = null!, _low = null!, _ms = null!, _ct = null!, _cl = null!, _cm = null!, _cc = null!, _cp = null!, _gt = null!, _gl = null!, _gh = null!, _gc = null!, _gp = null!, _dA = null!, _dR = null!, _dT = null!;
    Num _oP = null!, _oLow = null!, _oAvg = null!, _oHigh = null!, _nD = null!, _nU = null!, _oLost = null!, _oDrops = null!;
    Num _ram = null!, _vram = null!;
    readonly Meter _ramBar = new(), _vramBar = new();
    Chart _temps = null!;

    void BuildOverview(CardFlow page)
    {
        var g = Edits(Card(page, "Game"), Look.Tiles, 3, 22);
        _fps = Tile(g, "Frame Rate", "0", "FPS"); _low = Tile(g, "Slowest 1%", "0", "FPS", false); _ms = Tile(g, "Time per Frame", "0.0", "ms", false);

        Stat[] Part(string name, Brush color, params (string label, string fmt, string unit)[] rows)
        {
            var c = Edits(Card(page, name, color, null, true), Look.Part, heads: Cols(new[] { 0.0, 72, 64 }, new TextBlock(), H("Now"), H("Peak")));
            var temp = S(30, "0", "°C", "Peak "); temp.Now.TextAlignment = TextAlignment.Left;
            c.Add("Temperature", Kind.Block, Cols(new[] { 0.0, 76 }, temp.Now, temp.Top)); temp.Top.VerticalAlignment = VerticalAlignment.Bottom; temp.Top.Margin = new Thickness(0, 0, 0, 7);
            return new[] { temp }.Concat(rows.Select(r =>
            {
                var s = S(14, r.fmt, r.unit); c.Add(r.label, Kind.Row, Cols(new[] { 0.0, 72, 64 }, T(r.label, 12.5, Dim), s.Now, s.Top)); return s;
            })).ToArray();
        }
        var a = Part("CPU", CpuC, ("Load", "0", "%"), ("Top Core", "0", "%"), ("Speed", "0.00", "GHz"), ("Power", "0", "W")); (_ct, _cl, _cm, _cc, _cp) = (a[0], a[1], a[2], a[3], a[4]);
        a = Part("GPU", GpuC, ("Load", "0", "%"), ("Hot Spot", "0", "°C"), ("Speed", "0.00", "GHz"), ("Power", "0", "W")); (_gt, _gl, _gh, _gc, _gp) = (a[0], a[1], a[2], a[3], a[4]);

        _temps = new Chart(CardInner, 112, "°C", 4, (GpuC, x => x.GpuTemp), (CpuC, x => x.CpuTemp)) { Calm = true };
        Edits(Card(page, "Temperature", null, Legend((CpuC, "CPU"), (GpuC, "GPU"))), Look.Tiles).Add("Chart", Kind.Block, _temps);

        var m = Edits(Card(page, "Memory", half: true), Look.Plain);
        _ram = N(14); _vram = N(14);
        foreach (var (t, n, b) in new[] { ("RAM", _ram, _ramBar), ("Video Memory", _vram, _vramBar) })
        {
            b.Margin = new Thickness(0, 1, 0, 6); m.Add(t, Kind.Row, new StackPanel { Children = { Cols(new[] { 0.0, 100 }, T(t, 12.5, Dim), n), b } });
        }
        var d = Edits(Card(page, "Drives", half: true), Look.Plain);
        _dA = S(14, "0", "%"); _dR = S(14, "0", "MB/s"); _dT = S(14, "0", "°C");
        foreach (var (t, s) in new[] { ("Activity", _dA), ("Read and Write", _dR), ("Hottest Drive", _dT) }) d.Add(t, Kind.Row, Cols(new[] { 0.0, 90 }, T(t, 12.5, Dim), s.Now));

        g = Edits(Card(page, "Network"), Look.Tiles);
        _oP = NumTile(g, "Internet Ping", "Ping"); _oLow = NumTile(g, "Lowest"); _oAvg = NumTile(g, "Average"); _oHigh = NumTile(g, "Highest");
        _nD = NumTile(g, "Download"); _nU = NumTile(g, "Upload"); _oLost = NumTile(g, "Lost Pings"); _oDrops = NumTile(g, "Dropouts");
    }

    // ---- gaming ----

    Stat _gF = null!, _gL1 = null!, _gL01 = null!, _gMs = null!, _bC = null!, _bG = null!, _bS = null!, _nP = null!, _nL = null!, _nR = null!, _nJ = null!;
    readonly TextBlock _explain = T("", 12.5, Dim);
    Chart _frames = null!, _pings = null!;

    void BuildGaming(CardFlow page)
    {
        var g = Edits(Card(page, "Frame Rate"), Look.Tiles, 4, 22);
        _gF = Tile(g, "Average", "0", "FPS"); _gL1 = Tile(g, "Slowest 1%", "0", "FPS", false); _gL01 = Tile(g, "Slowest 0.1%", "0", "FPS", false); _gMs = Tile(g, "Time per Frame", "0.0", "ms", false);

        _frames = new Chart(CardInner, 100, " ms", 3, (CpuC, x => x.FrameMsHigh), (GpuC, x => x.FrameMs));
        g = Edits(Card(page, "Frame Time", null, Legend((GpuC, "Average"), (CpuC, "Slowest 1%"))), Look.Tiles);
        g.Add("Chart", Kind.Block, _frames);
        g.Add("Explanation", Kind.Block, new TextBlock { Text = "Lower and flatter means smoother gameplay. Spikes are stutter.", FontSize = 11.5, Foreground = Dim, Margin = new Thickness(0, 5, 0, 0) });

        g = Edits(Card(page, "CPU vs GPU"), Look.Tiles, 3, 22);
        _bC = Tile(g, "CPU Time", "0.0", "ms", false); _bG = Tile(g, "GPU Time", "0.0", "ms", false); _bS = Tile(g, "GPU Busy", "0", "%", false);
        _explain.Margin = new Thickness(0, 6, 0, 0); g.Add("Explanation", Kind.Block, _explain);

        g = Edits(Card(page, "Internet Connection"), Look.Tiles, 4, 22);
        _nP = Tile(g, "Internet Ping", "0", "ms", false, id: "Ping"); _nJ = Tile(g, "Jitter", "0.0", "ms", false); _nL = Tile(g, "Lost, Last 5 Min", "0.0", "%", false); _nR = Tile(g, "Router Ping", "0", "ms", false);
        _pings = new Chart(CardInner, 72, " ms", 3, (GpuC, x => x.Ping)); _pings.Margin = new Thickness(0, 2, 0, 0);
        var pt = T("Ping over Time", 11.5, Dim); pt.Margin = new Thickness(0, 8, 0, 0);
        g.Add("Chart", Kind.Block, new StackPanel { Children = { pt, _pings } });
    }

    // ---- heat ----

    sealed class Part { public FrameworkElement? Root; public bool Ever; public required Stat Stat; public string? Name; public Meter? Bar; public Spark? Spark; public Num? Limit; public required Func<Sample, double?> Get; public Func<Sample, double?>? Max; public double Warm = 1e9, Hot = 1e9; }
    readonly List<Part> _parts = new();
    Points _tempCard = null!;
    readonly HashSet<string> _seen = new();
    static readonly double[] HeatCols = { 104, 0, 72, 64, 64 };
    const double Mark = 0.85, SparkW = CardInner - 104 - 72 - 64 - 64 - 14;

    void BuildHeat(CardFlow page)
    {
        var body = Card(page, "Temperatures", null, Legend((Colors[Level.Good], "Fine"), (Colors[Level.Warn], "Warm"), (Colors[Level.High], "Hot"), (Colors[Level.Hot], "Too Hot")));
        _tempCard = Edits(body, Look.Heat, heads: Cols(HeatCols, new TextBlock(), new TextBlock(), H("Now"), H("Peak"), H("Too Hot")));
        Temp("CPU", x => x.CpuTemp); Temp("GPU", x => x.GpuTemp);
        Temp("GPU Hot Spot", x => x.GpuHotSpot); Temp("Video Memory", x => x.GpuMemTemp);
        Temp("RAM", x => x.RamTemp); Temp("Motherboard", x => x.BoardTemp);

        var note = Caption("The line on each bar is where DataHUD calls it too hot. Change it in Settings, Heat.");
        note.Margin = new Thickness(0); note.VerticalAlignment = VerticalAlignment.Center;
        var unit = new DegreePick(); DockPanel.SetDock(unit, Dock.Right); body.Children.Add(new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { unit, note } });

        var fans = Card(page, "Fans", null, Spanned(T("", 11, Dim))); var c = Edits(fans, Look.Heat, heads: Cols(HeatCols, new TextBlock(), new TextBlock(), H("Now"), H("Peak"), new TextBlock()));
        foreach (var (n, get, max) in new (string, Func<Sample, double?>, double)[] { ("CPU Fan", x => x.CpuFan, 2500), ("Case Fan", x => x.CaseFan, 2500), ("GPU Fan", x => x.GpuFan, 3500) })
        {
            var line = new Spark(GpuC) { Width = SparkW, HorizontalAlignment = HorizontalAlignment.Left };
            var p = new Part { Stat = S(14, "0", "RPM"), Spark = line, Get = get, Hot = max };
            _parts.Add(p);
            c.Add(n, Kind.Row, p.Root = Cols(HeatCols, T(n, 13, Text), line, p.Stat.Now, p.Stat.Top, new TextBlock()));
        }

        Bare(c, fans, "This PC doesn't share how fast its fans turn."); var power = Card(page, "Power", null, T("Share of Power Limit", 11, Dim));
        c = Edits(power, Look.Heat, heads: Cols(HeatCols, new TextBlock(), new TextBlock(), H("Now"), H("Peak"), H("Limit")));
        foreach (var (n, get, max, col) in new (string, Func<Sample, double?>, Func<Sample, double?>, Brush)[] { ("CPU", x => x.CpuPower, x => x.CpuPowerLimit, CpuC), ("GPU", x => x.GpuPower, x => x.GpuPowerLimit, GpuC) })
        {
            var p = new Part { Stat = S(14, "0", "W"), Bar = new Meter(8) { Margin = new Thickness(0, 0, 14, 0), Tag = col }, Limit = N(12, Dim, false), Get = get, Max = max };
            _parts.Add(p);
            c.Add(n, Kind.Row, p.Root = Cols(HeatCols, T(n, 13, Text), p.Bar, p.Stat.Now, p.Stat.Top, p.Limit));
        }
        Bare(c, power, "This PC doesn't share how much power it uses.");
    }

    void Temp(string name, Func<Sample, double?> get)
    {
        var (warm, hot) = Logic.LevelsFor(name);
        var p = new Part { Stat = S(15, "0", "°C"), Bar = new Meter(8, Mark) { Margin = new Thickness(0, 0, 14, 0) }, Limit = N(12, Dim, false), Get = get, Warm = warm, Hot = hot, Name = name };
        p.Limit.Set($"{Degrees.Show(hot):0}", Degrees.Unit);
        _parts.Add(p);
        var words = T(name, 13, Text);
        var row = Cols(HeatCols, words, p.Bar, p.Stat.Now, p.Stat.Top, p.Limit);
        p.Root = row; if (name == "CPU") _cpuRow = row;
        Hover.Add(row, words, Tips.For("Temperatures", name)); // drives are added later, after the others got theirs
        _tempCard.Add(name, Kind.Row, row); if (_card == _tempCard) FillPoints();
    }

    static Brush Heat(double? t, double warm, double hot) => Logic.HeatLevel(t, warm, hot) is var l && l == Level.Good ? Text : Colors[l];

    void SeeDrives(Sample s)
    {
        foreach (var d in s.Drives.Keys)
            if (_seen.Add(d)) { AddDriveGraph(d); Temp("Drive " + d, x => x.Drives.TryGetValue(d, out var t) ? t : null); }
    }

    static readonly (Func<Panel, Stat> Stat, Func<Sample, double?> Get)[] MaybeNone = { (p => p._gh, s => s.GpuHotSpot), (p => p._gp, s => s.GpuPower), (p => p._cp, s => s.CpuPower) };
    /// Cards of Heat that can end up without a row, and what they say then.
    readonly List<(Points Card, TextBlock Words)> _bare = new();
    void Bare(Points c, StackPanel card, string words) { var t = Caption(words); t.Margin = new Thickness(0, 2, 0, 0); t.Visibility = Visibility.Collapsed; card.Children.Add(t); _bare.Add((c, t)); }

    void UpdateHeat(Sample s, IReadOnlyList<Sample> h)
    {
        SeeDrives(s);
        foreach (var p in _parts) Show(p);
        foreach (var (c, words) in _bare) { var on = c.Own.Where(o => !c.Edit.Off.Contains(o.id)).ToList(); bool none = !Customizing && on.Count > 0 && c.Extras.Count == 0 && on.All(o => o.el.Visibility == Visibility.Collapsed); words.Visibility = none ? Visibility.Visible : Visibility.Collapsed; if (c.Heads != null) c.Heads.Visibility = none ? Visibility.Collapsed : Visibility.Visible; }
        void Show(Part p)
        {
            var v = p.Get(s); p.Ever |= v != null; if (p.Root != null) p.Root.Visibility = !Customizing && (Given.Never(p.Get) || Sensors.Alone && !p.Ever) ? Visibility.Collapsed : Visibility.Visible;
            if (p.Spark != null) { p.Stat.Set(v); p.Spark.Set(h.Select(p.Get).ToList(), "RPM"); }
            else if (p.Max != null)
            {
                var max = p.Max(s); p.Stat.Set(v); p.Limit!.Set(max?.ToString("0") ?? "–", max == null ? "" : "W");
                p.Bar!.Set(v / max, (Brush)p.Bar.Tag);
            }
            else
            {
                p.Stat.Set(v, Heat(v, p.Warm, p.Hot));
                // Every bar is scaled so that "hot" lands on the same mark.
                p.Bar!.Set((v - 20) / (p.Hot - 20) * Mark, Colors[Logic.HeatLevel(v, p.Warm, p.Hot)]);
            }
        }
    }

    // ---- apps ----

    sealed class AppRow
    {
        /// Small, and with soft corners, because many programs fill the whole square with a color.
        public readonly System.Windows.Controls.Image Icon = new() { Width = IconSize, Height = IconSize, VerticalAlignment = VerticalAlignment.Center, Clip = Soft }; const double IconSize = 16; static readonly Geometry Soft = Rounded();
        static Geometry Rounded() { var g = new RectangleGeometry(new Rect(0, 0, IconSize, IconSize), 4, 4); g.Freeze(); return g; }
        /// The picture, or the first letter for a program without one. The row keeps its height.
        public Grid Badge() { RenderOptions.SetBitmapScalingMode(Icon, BitmapScalingMode.HighQuality); Letter.FontSize = 10; Letter.VerticalAlignment = VerticalAlignment.Center; return new Grid { Width = IconSize, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0), Children = { new Border { Width = IconSize, Height = IconSize, Background = Raised, CornerRadius = new CornerRadius(4), Child = Letter }, Icon } }; }
        public readonly TextBlock Letter = T("", 11, Text, true, TextAlignment.Center), Name = T("", 13, Text);
        public readonly Meter Bar = new();
        public required Num Value;
        public required Grid Root;
    }
    Grid _packed = null!, _rest = null!; readonly Num _packedSize = N(14), _restSize = N(14);
    /// Under the apps by RAM: what isn't an app but belongs to the RAM in use, in the same columns, without a place or a bar among the apps. Together with them it makes the number at the top.
    void BuildRest(StackPanel to)
    {
        Grid Row(string sign, string name, string? line, string help, Num size)
        {
            var icon = new System.Windows.Controls.Image { Width = 16, Height = 16, Margin = new Thickness(2, 1, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; Signed(icon, sign);
            var words = T(name, 13, Text); words.TextWrapping = TextWrapping.Wrap; var text = new StackPanel { Children = { words } }; // two lines rather than cut
            if (line != null) { var more = T(line, 11.5, Dim); more.TextWrapping = TextWrapping.Wrap; more.Margin = new Thickness(0, 1, 0, 2); text.Children.Add(more); }
            size.VerticalAlignment = VerticalAlignment.Top; var row = Cols(new[] { 30.0, 0, 72 }, icon, text, size); row.Visibility = Visibility.Collapsed; Hover.Add(row, words, help, "RAM/" + name); to.Children.Add(row); return row;
        }
        _packed = Row(WindowsParts.Glyph("Memory Compression"), WindowsParts.Packed, WindowsParts.PackedLine, WindowsParts.PackedHelp, _packedSize); _rest = Row("rest", "Everything Else", null, WindowsParts.RestHelp, _restSize);
    }
    /// "above": what the rows over the line show, Windows included.
    void ShowRest(IReadOnlyList<AppUse> apps, double? used, IEnumerable<double> above)
    {
        double packed = apps.Where(a => WindowsParts.IsPacked(a.Name)).Sum(a => a.Ram); bool some = packed >= 0.05; _packed.Visibility = some ? Visibility.Visible : Visibility.Collapsed; _packedSize.Set(packed.ToString("0.0"), "GB");
        var rest = WindowsParts.Rest(used, some ? above.Append(packed) : above); _rest.Visibility = rest != null ? Visibility.Visible : Visibility.Collapsed; if (rest is { } r) _restSize.Set(r.ToString("0.0"), "GB");
    }
    /// The biggest ones above the line: apps, and a part of Windows only while it is unusually busy.
    public static List<AppUse> Most(IReadOnlyList<AppUse> apps, Func<AppUse, double> by, int most, Func<AppUse, bool>? up = null) => apps.Apps().Where(a => by(a) >= 0.05 && (!WindowsParts.IsPart(a.Name) || up?.Invoke(a) == true)).OrderByDescending(by).Take(most).ToList();
    /// All parts of Windows together. On the graphics card they add up within one part of the card, and the busiest part counts.
    public static double Total(IReadOnlyList<AppUse> parts, Func<AppUse, double> by, bool gpu) => !gpu ? parts.Sum(by) : Math.Min(100, parts.SelectMany(a => a.Engines ?? new Dictionary<string, double> { [""] = a.Gpu }).GroupBy(e => e.Key).Select(g => g.Sum(e => e.Value)).DefaultIfEmpty(0).Max());

    /// The one row "Windows" of a card. A click shows what is in it.
    sealed class PartRow { public required AppRow Head; public required TextBlock Note; public required StackPanel Inside; public required (AppRow Row, TextBlock Line)[] Rows; public required string Card; public readonly Calm Calm = new(); }
    readonly List<PartRow> _winParts = new(); static int _partsOpen; static readonly Signal PartsMoved = new();
    /// Which cards show their parts of Windows: 1 for CPU, 2 for RAM, 4 for GPU.
    public static int PartsOpen { get => _partsOpen; set { if (_partsOpen == value) return; _partsOpen = value; PartsMoved.Fire(); } }
    public static Action<int>? PartsChosen;
    static ControlTemplate Bare() => (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button"><Border Background="Transparent"><ContentPresenter/></Border></ControlTemplate>""");
    static void Signed(System.Windows.Controls.Image i, string glyph) => i.Loaded += (_, _) => i.Source ??= Icons.Named(glyph);
    PartRow BuildParts(StackPanel to, string card)
    {
        (AppRow, TextBlock) Row(bool inside)
        {
            var v = N(14); var r = new AppRow { Value = v, Root = null! }; r.Name.TextTrimming = TextTrimming.CharacterEllipsis; r.Name.TextWrapping = TextWrapping.NoWrap; r.Name.Margin = new Thickness(0, 0, 10, 0); r.Icon.HorizontalAlignment = HorizontalAlignment.Left; r.Icon.Margin = new Thickness(2, 0, 0, 0);
            var line = T("", 11.5, Dim); line.TextTrimming = TextTrimming.CharacterEllipsis; line.TextWrapping = TextWrapping.NoWrap; r.Root = Cols(new[] { 30.0, 142, 0, 62 }, r.Icon, r.Name, line, v); r.Name.Margin = new Thickness(0, 0, 4, 0); if (inside) { r.Icon.Margin = new Thickness(8, 0, 0, 0); r.Name.Margin = new Thickness(6, 0, 4, 0); } return (r, line);
        }
        to.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 7, 0, 3) });
        var (head, note) = Row(false); Signed(head.Icon, WindowsParts.Row); var rows = Enumerable.Range(0, 6).Select(_ => Row(true)).ToArray(); var inside = new StackPanel(); foreach (var r in rows) inside.Children.Add(r.Item1.Root);
        int bit = card == "CPU" ? 1 : card == "RAM" ? 2 : 4; var b = new Button { Template = Bare(), Content = head.Root, HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = System.Windows.Input.Cursors.Hand }; System.Windows.Automation.AutomationProperties.SetName(b, "Windows, parts by " + card); Hover.Add(b, head.Name, WindowsParts.WindowsHelp + (card == "GPU" ? "\nTheir numbers don't add up here: each shows the part of the card it uses most, and this is the busiest part." : ""), card + "/Windows");
        void Mark() { bool on = (PartsOpen & bit) != 0; inside.Visibility = on ? Visibility.Visible : Visibility.Collapsed; head.Name.Text = on ? "▾ Windows" : "▸ Windows"; } Mark(); PartsMoved.On(b, Mark); b.Click += (_, _) => { PartsOpen ^= bit; PartsChosen?.Invoke(PartsOpen); };
        to.Children.Add(b); to.Children.Add(inside); var p = new PartRow { Head = head, Note = note, Inside = inside, Rows = rows, Card = card }; _winParts.Add(p); return p;
    }
    static void ShowParts(PartRow p, IReadOnlyList<AppUse> parts, Func<AppUse, double> by, string fmt, string unit)
    {
        double all = Total(parts, by, p.Card == "GPU"); p.Head.Value.Set(all.ToString(fmt), unit); p.Note.Text = "Runs your PC. Nothing to close."; if (p.Inside.Visibility != Visibility.Visible) return;
        var l = parts.Where(a => by(a) >= 0.05).OrderByDescending(by).ToList(); var top = l.Take(5).ToList(); decimal R(double v) => Math.Round((decimal)v, 1, MidpointRounding.AwayFromZero); double rest = p.Card == "GPU" ? 0 : (double)(R(all) - top.Sum(a => R(by(a))));
        for (int i = 0; i < p.Rows.Length; i++)
        {
            var (r, line) = p.Rows[i]; bool last = i == top.Count && rest >= 0.1; r.Root.Visibility = i < top.Count || last ? Visibility.Visible : Visibility.Hidden; if (i >= top.Count && !last) continue; // hidden rows keep their room, so nothing jumps
            if (last) { r.Name.Text = "Other Parts"; r.Name.ToolTip = null; r.Icon.Source = Icons.Named(WindowsParts.Row); line.Text = "Small ones together."; r.Value.Set(rest.ToString(fmt), unit); continue; }
            var a = top[i]; r.Name.Text = WindowsParts.Name(a.Name) ?? a.Label; r.Name.ToolTip = WindowsParts.About(a.Name, a.Count); r.Icon.Source = Icons.Part(a.Name); line.Text = a.Name == "svchost" ? $"{a.Count} background services." : WindowsParts.Few(a.Name) ?? ""; r.Value.Set(by(a).ToString(fmt), unit);
        }
    }
    AppRow[] _byCpu = null!, _byRam = null!, _byGpu = null!;
    Num _sumCpu = null!, _sumRam = null!, _sumGpu = null!;

    void BuildApps(CardFlow page)
    {
        (_byCpu, _sumCpu) = AppList(page, "CPU", CpuC); (_byRam, _sumRam) = AppList(page, "RAM", RamC); (_byGpu, _sumGpu) = AppList(page, "GPU", GpuC);
        BuildTraffic(page);
        ((StackPanel)((Roll)_pages[3]).Tall.Child).Children.Add(Caption("Bars compare the apps within each list. Windows holds the parts of Windows that run by themselves. ×3 means the app has three processes running."));
    }

    readonly List<(AppRow row, Num up)> _byNet = new(); readonly TextBlock _netNote = T("", 11, Dim);
    void BuildTraffic(CardFlow page)
    {
        var c = Card(page, "Network Use", GameC, _netNote); var cols = new[] { 30.0, 170, 0, 72, 72 };
        c.Children.Add(Cols(cols, new TextBlock(), new TextBlock(), new TextBlock(), H("Download"), H("Upload")));
        for (int i = 0; i < 5; i++)
        {
            Num v = N(14), up = N(14); var r = new AppRow { Value = v, Root = null! };
            r.Name.TextWrapping = TextWrapping.NoWrap; r.Name.TextTrimming = TextTrimming.CharacterEllipsis; r.Name.Margin = new Thickness(0, 0, 10, 0); r.Bar.Margin = new Thickness(0, 0, 4, 0);
            var icon = r.Badge();
            r.Root = Cols(cols, icon, r.Name, r.Bar, v, up); c.Children.Add(r.Root); _byNet.Add((r, up));
        }
    }
    void ShowTraffic()
    {
        var all = Traffic.Last?.Where(a => Math.Max(a.Down, a.Up) >= 0.05).ToList();
        _netNote.Text = Traffic.Refused ? "Windows Isn't Sharing This" : all == null ? "Asking Windows…" : all.Count == 0 ? "Quiet for 5 Minutes" : "Last 5 Minutes";
        for (int i = 0; i < _byNet.Count; i++)
        {
            var (r, up) = _byNet[i]; r.Root.Visibility = all != null && i < all.Count ? Visibility.Visible : Visibility.Hidden; if (all == null || i >= all.Count) continue;
            var a = all[i]; r.Name.Text = a.Label; r.Name.ToolTip = $"In the last hour: {Traffic.Size(a.HourDown)} down, {Traffic.Size(a.HourUp)} up" + ((a.Label == "Windows Services" ? WindowsParts.Help("svchost") : a.Label == "Windows System" ? WindowsParts.Help("System") : null) is { } what ? "\n" + what : ""); var pic = a.Label is "Windows Services" or "Windows System" ? Icons.Part(a.Label == "Windows System" ? "System" : "svchost") : a.Icon; r.Icon.Source = pic; r.Letter.Text = pic == null ? a.Label[..1].ToUpperInvariant() : ""; ((UIElement)r.Letter.Parent).Visibility = pic == null ? Visibility.Visible : Visibility.Hidden;
            r.Bar.Set((a.Down + a.Up) / Math.Max(all[0].Down + all[0].Up, 1), GameC); foreach (var (n, mb) in new[] { (r.Value, a.Down), (up, a.Up) }) { var t = Traffic.Size(mb).Split('\u2009'); n.Set(t[0], t.Length > 1 ? t[1] : ""); }
        }
    }

    static TextBlock Caption(string s) { var t = T(s, 11.5, Dim); t.Margin = new Thickness(4, 0, 4, 8); return t; }

    (AppRow[], Num) AppList(CardFlow page, string title, Brush color)
    {
        var total = new Num(13);
        var c = Card(page, title, color, total); _appCards.Add(_tipCards[^1].body);
        var rows = new AppRow[5];
        for (int i = 0; i < rows.Length; i++)
        {
            var v = N(14);
            var r = rows[i] = new AppRow { Value = v, Root = null! };
            r.Name.TextWrapping = TextWrapping.NoWrap; r.Name.TextTrimming = TextTrimming.CharacterEllipsis; r.Name.Margin = new Thickness(0, 0, 10, 0);
            r.Bar.Margin = new Thickness(0, 0, 4, 0); r.Bar.Tag = color;
            var icon = r.Badge();
            r.Root = Cols(new[] { 30.0, 170, 0, 72 }, icon, r.Name, r.Bar, v);
            c.Children.Add(r.Root);
        }
        BuildParts(c, title); if (title == "RAM") BuildRest(c); if (title == "GPU") { _side = T("", 11.5, Dim); _side.TextWrapping = TextWrapping.Wrap; _side.Margin = new Thickness(0, 5, 0, 0); _side.Visibility = Visibility.Collapsed; c.Children.Add(_side); }
        return (rows, total);
    }

    TextBlock _side = null!;
    /// What runs on the other graphics chip, so it neither looks like load on the graphics card nor goes missing. Null on a PC with one chip.
    public static string? SideLine(IReadOnlyList<AppUse> apps, string? chip)
    {
        var l = apps.Where(a => a.Side >= 0.5).OrderByDescending(a => a.Side).Take(3).ToList(); if (chip == null) return null;
        return l.Count == 0 ? $"Nothing is using this PC's other graphics chip ({chip})." : $"On this PC's other graphics chip ({chip}): {string.Join(", ", l.Select(a => $"{a.Label} {a.Side:0}%"))}";
    }

    public void ShowApps(IReadOnlyList<AppUse> apps, Sample s)
    {
        var side = SideLine(apps, Chips.Other); _side.Text = side ?? ""; _side.Visibility = side == null ? Visibility.Collapsed : Visibility.Visible;
        double now = Environment.TickCount64 / 1000.0; var above = new List<double>();
        void Fill(AppRow[] rows, PartRow part, Func<AppUse, double> by, double max, string fmt, string unit)
        {
            double high = WindowsParts.High(part.Card); var up = apps.Where(a => WindowsParts.IsPart(a.Name) && part.Calm.Up(a.Name, by(a), high, now)).ToHashSet(); var top = Most(apps, by, rows.Length, up.Contains);
            var parts = apps.Where(a => WindowsParts.IsPart(a.Name) && !top.Contains(a)).ToList(); ShowParts(part, parts, by, fmt, unit); if (part.Card == "RAM") above.AddRange(top.Select(by).Append(Total(parts, by, false)));
            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i];
                r.Root.Visibility = i < top.Count ? Visibility.Visible : Visibility.Hidden;
                if (i >= top.Count) continue;
                var a = top[i];
                r.Name.Text = a.Label + (a.Count > 1 ? $"  ×{a.Count}" : ""); r.Name.ToolTip = WindowsParts.About(a.Name, a.Count) + (up.Contains(a) && WindowsParts.Cause(a.Name) is { } why ? "\n" + why : "");
                var pic = WindowsParts.Signed(a.Name) ? Icons.Part(a.Name) : a.Icon; r.Icon.Source = pic; r.Letter.Text = pic == null ? a.Label[..1].ToUpperInvariant() : "";
                ((UIElement)r.Letter.Parent).Visibility = pic == null ? Visibility.Visible : Visibility.Hidden;
                r.Bar.Set(by(a) / Math.Max(by(top[0]), max), (Brush)r.Bar.Tag); r.Value.Set(by(a).ToString(fmt), unit);
            }
        }
        Fill(_byCpu, _winParts[0], a => a.Cpu, 5, "0.0", "%"); Fill(_byRam, _winParts[1], a => a.Ram, 1, "0.0", "GB"); Fill(_byGpu, _winParts[2], a => a.Gpu, 5, "0.0", "%");
        double? used = (apps as AppList)?.RamUsed ?? s.RamUsed; ShowRest(apps, used, above); // of the same moment as the apps
        Traffic.Keep(); ShowTraffic(); ShowTable(apps);
        _sumCpu.Set(Math.Min(100, apps.Sum(a => a.Cpu)).ToString("0"), "% in Use"); _sumRam.Set(used?.ToString("0.0") ?? "–", $"of {s.RamTotal:0} GB in Use"); _sumGpu.Set(((apps as AppList)?.GpuUsed ?? s.GpuLoad)?.ToString("0") ?? "–", "% in Use");
    }

    // ---- updates ----

    IReadOnlyList<Sample> _all = Array.Empty<Sample>();
    void DrawCharts(IReadOnlyList<Sample> h)
    {
        if (!IsVisible || h.Count == 0) return; // drawing is only worth it while someone can see it
        if (Sees(0, "Temperature")) _temps.Fit(h, 30, false);
        if (Sees(1, "Internet Connection")) _pings.Fit(h, 10, true);
        if (!Sees(1, "Frame Time")) return;
        double top = h.Max(x => Math.Max(x.FrameMs ?? 0, x.FrameMsHigh ?? 0));
        _frames.Update(h, 0, Math.Clamp(Math.Ceiling(top / 10) * 10, 10, 100));
    }

    /// Every number that has a peak.
    double? SetStats(Sample s)
    {
        _fps.Set(s.Fps); _low.Set(s.FpsLow); _ms.Set(s.FrameMs);
        _ct.Set(s.CpuTemp, Heat(s.CpuTemp, Logic.CpuWarm, Logic.CpuHot)); _cl.Set(s.CpuLoad); _cm.Set(s.CpuCoreMax); _cc.Set(s.CpuClock); _cp.Set(s.CpuPower);
        _gt.Set(s.GpuTemp, Heat(s.GpuTemp, Logic.GpuWarm, Logic.GpuHot)); _gl.Set(s.GpuLoad); _gh.Set(s.GpuHotSpot); _gc.Set(s.GpuClock); _gp.Set(s.GpuPower);
        foreach (var (x, get) in MaybeNone) if (x(this).Now.Parent is Grid line) line.Visibility = !Customizing && (Given.Never(get) || Sensors.Alone && x(this).Peak == null) ? Visibility.Collapsed : Visibility.Visible; // only HWiNFO64 knows it on this PC
        _dA.Set(s.DiskActive); _dR.Set(s.DiskRate); var hottest = s.Drives.Count > 0 ? s.Drives.MaxBy(d => d.Value) : (KeyValuePair<string, double>?)null; var fit = Logic.LevelsFor(hottest is { } at ? "Drive " + at.Key : "Drives"); _dT.Set(hottest?.Value, Heat(hottest?.Value, fit.Warm, fit.Hot));
        _gF.Set(s.Fps); _gL1.Set(s.FpsLow); _gL01.Set(s.FpsLow01); _gMs.Set(s.FrameMs);
        var share = s.GpuBusy / s.FrameMs * 100;
        if (share > 100) share = 100;
        _bC.Set(s.CpuBusy); _bG.Set(s.GpuBusy); _bS.Set(share);
        _nP.Set(s.Ping); _nR.Set(s.Router); _nJ.Set(s.Net?.Jitter); _nL.Set(s.Loss, s.Loss >= 3 ? Colors[Level.Warn] : null);
        return share;
    }

    /// In place of Update while the panel is closed: keeps the peaks and the readings, and draws nothing.
    public void Rest(Sample s, Verdict v, IReadOnlyList<Sample> history, IReadOnlyList<Raw> raw)
    {
        _raw = raw; _last = (s, v, history, raw); _all = history; FillExtras(true); CheckHelp(s); SeeDrives(s);
        Stat.Quiet = true; try { SetStats(s); foreach (var p in _parts) p.Stat.Set(p.Get(s)); } finally { Stat.Quiet = false; }
    }
    /// Writes everything that was skipped while it was closed, right before it opens.
    public void Freshen() { if (_last is { } l) Update(l.s, l.v, l.h, l.raw, true); }

    public void Update(Sample s, Verdict v, IReadOnlyList<Sample> history, IReadOnlyList<Raw> raw, bool again = false)
    {
        if (IsVisible) OfferSharing(); _raw = raw; _last = (s, v, history, raw); FillExtras(!again); _all = history; history = _seenHistory = Reach.Cut(history); DrawGraphs();
        if (Sees(7) && IsVisible && raw.Count > 0 && !_askedRaw) ShowDevice(); // drive life comes from HWiNFO
        _dot.Fill = Colors[v.Level]; _dot.Level = v.Level; _dot.Gem = Theme.Now; _title.Text = Headline(v.Title);
        _detail.Text = v.Detail; // always there, so the panel keeps its height
        if (!again) { CheckHelp(s); _page?.Mark(); if (Scrolls) ShowOlder(); else if (Showing == View.Inspect) _deepBody.Turn(); else _body.Turn(); }

        double? share = SetStats(s);
        DrawCharts(history);
        _ram.Set(s.RamUsed?.ToString("0.0") ?? "–", $"of {s.RamTotal:0} GB"); _ramBar.Set(s.RamUsed / s.RamTotal, s.RamUsed / s.RamTotal > 0.92 ? Colors[Level.Warn] : RamC);
        _vram.Set(s.VramUsed?.ToString("0.0") ?? "–", $"of {s.VramTotal:0} GB"); _vramBar.Set(s.VramUsed / s.VramTotal, s.VramUsed / s.VramTotal > 0.95 ? Colors[Level.Warn] : GpuC);
        Put(_nD, s.NetDown, "Mbps", "0.0"); Put(_nU, s.NetUp, "Mbps", "0.0");
        Put(_oP, s.Ping, "ms"); Put(_oLow, s.Net?.Low, "ms"); Put(_oAvg, s.Net?.Average, "ms"); Put(_oHigh, s.Net?.High, "ms");
        Put(_oLost, s.Net?.Lost, $"of {s.Net?.Sent}"); Put(_oDrops, s.Net?.Dropouts, "", "0", s.Net?.Dropouts > 0 ? Colors[Level.Warn] : null);

        _explain.Text = Explain(s, share);

        UpdateHeat(s, history); ShowViews(s, history);
    }
    /// What sets the FPS, as far as it can be told.
    internal static string Explain(Sample s, double? share) => share == null ? s.Fps > 0 ? "How long the GPU works on each frame isn't read, so what sets your FPS isn't known." : "In a game, this says what sets your FPS."
            : share >= 90 ? "The GPU is setting your FPS. Lower graphics settings to go faster."
            : share < 60 && s.GpuLoad >= 90 ? "The GPU is busy, but mostly with another app. Apps shows which one."
            : "The GPU has time to spare. Your FPS is set by the CPU, a cap or V‑Sync.";

    // ---- sessions ----

    readonly StackPanel _sessions = new();
    ScrollViewer _sessionsView = null!;
    string? _sessionsShown, _playingShown;
    Border? _playing; // the game being played, the only one that changes
    const int SessionStep = 20; int _sessionsMost = SessionStep; // more are added when the list is scrolled to its end

    const string HistoryOff = "New games are not saved. To change that, right-click the taskbar numbers and choose Settings, Games, Save Game History.";
    static TextBlock OnlyNumbers() { var t = T("Only numbers and the names of your parts, saved on this PC. No video or screenshots.", 12, Dim); t.Margin = new Thickness(4, 2, 0, 0); return t; }

    public void ShowSessions(SessionLog log)
    {
        if (_sessionsView.Tag == null) { _sessionsView.Tag = log; _sessionsView.ScrollChanged += (_, e) => { if (e.VerticalChange > 0) MoreSessions(log); }; }
        StackPanel Box()
        {
            var p = new StackPanel();
            _sessions.Children.Add(new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = p });
            return p;
        }
        var all = log.Past.AsEnumerable().Reverse().ToList();
        if (log.Saving) all.Insert(0, log.Current!);
        if (_onlyGame != null) all.RemoveAll(s => s.App != _onlyGame);
        if (_managing)
        {
            string list = $"manage|{log.Keep}|{_deleting}|{_failed}|{string.Join(",", log.Never)}|{log.Past.Count}|{log.Current?.App}"; if (list == _sessionsShown) return;
            _sessionsShown = list; _playing = null; _sessions.Children.Clear(); _sessions.Children.Add(GameList(log)); return;
        }
        if (_heavy) { ShowWork(log); return; }
        // Rebuilding closes an open tooltip, so only do it when something shown has changed.
        static string Say(Session s) => $"{s.Start:s} {(s.End - s.Start).TotalMinutes:0} {s.AvgFps:0} {s.UsualLow:0} {s.WorstLow:0} {s.MaxCpu:0} {s.MaxGpu:0} {s.MainLimit} {s.Background} {s.Events.Count}";
        bool playing = log.Current != null && all.Count > 0 && all[0] == log.Current; string game = playing ? Say(all[0]) : "";
        string now = $"{_openPlay:s}|{_onlyGame}|{log.Never.Count}|{Degrees.Unit}|{log.Keep}|{playing}|{all.Count}|{_sessionsMost}|{(all.Count > 0 ? all[playing ? Math.Min(1, all.Count - 1) : 0].Start : default):s}";
        if (now == _sessionsShown && playing && game != _playingShown && _playing is { } old && _sessions.Children.IndexOf(old) is >= 0 and var at) { _sessions.Children.RemoveAt(at); _sessions.Children.Insert(at, _playing = Game(all[0], true)); _playingShown = game; return; }
        if (now == _sessionsShown) return;
        _sessionsShown = now; _playingShown = game; _playing = null; _sessions.Children.Clear(); _sessions.Children.Add(Halves(log));
        if (all.Count == 0)
        {
            var p = Box();
            p.Children.Add(T(log.Keep ? "No Games Yet" : "Game History is Off", 15, Text, true));
            p.Children.Add(T(log.Keep ? "After each game you see its FPS, temperatures and what held it back. A light game in a window may need a nudge: open it, then right-click the taskbar numbers and choose Save This Game." : HistoryOff, 12.5, Dim));
            if (log.Keep) p.Children.Add(OnlyNumbers());
            if (log.Never.Count > 0 || !log.Keep) p.Children.Add(Manage());
            return;
        }
        if (log.Past.Count > 0)
        {
            int n = log.Past.Count; var words = T(n == 1 ? "1 Session Saved" : n > 4 ? $"{n} Sessions Saved, Newest First" : $"{n} Sessions Saved", 12.5, Dim);
            var manage = Manage(); manage.Margin = new Thickness(0); DockPanel.SetDock(manage, Dock.Right);
            _sessions.Children.Add(new DockPanel { Margin = new Thickness(4, 0, 0, 8), Children = { manage, words } });
        }
        if (GamesCard(log) is { } games) _sessions.Children.Add(games);
        for (int i = 0; i < Math.Min(all.Count, _sessionsMost); i++) { var one = Game(all[i], i == 0); if (i == 0 && playing) _playing = one; _sessions.Children.Add(one); }
        _sessions.Children.Add(log.Keep ? OnlyNumbers() : T(HistoryOff, 12, Dim));

        Button Manage() { var b = SmallButton("Manage Games"); b.FontSize = 11.5; b.Padding = new Thickness(10, 4, 10, 5); b.HorizontalAlignment = System.Windows.HorizontalAlignment.Left; b.Margin = new Thickness(0, 6, 0, 0); b.ToolTip = "Choose which games are saved, and delete what was saved."; b.Click += (_, _) => ManageGames(log, true); return b; }

        Border Game(Session s, bool newest)
        {
            var p = new StackPanel();
            bool open = _openPlay == s.Start; var arrow = new TextBlock { Text = open ? "\uE70E" : "\uE70D", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 9, Foreground = Dim, Margin = new Thickness(8, 7, 0, 0) };
            p.Children.Add(Cols(new[] { 0.0, 180 }, new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Small(18, n => log.Icons.Of(s.App, n)), T(s.App, 15, Text, true), arrow } }, H(s == log.Current ? "Playing Now" : s.Start.Year == DateTime.Now.Year ? $"{s.Start:MMM d, h:mm tt}" : $"{s.Start:MMM d yyyy, h:mm tt}")));
            var g = new UniformGridPanel(5) { Margin = new Thickness(0, 4, 0, 0) };
            void Cell(string label, double? v, string unit)
            {
                var n = new Num(16) { TextAlignment = TextAlignment.Left }; var (num, u) = v is { } x ? Degrees.Write(x, "0", unit) : ("–", ""); n.Set(num, u);
                var words = T(label, 11, Dim); var tile = new StackPanel { Children = { words, n } };
                Hover.Add(tile, words, Tips.For("Sessions", label) + (label == "Slowest 1%" && s.WorstLow is { } worst ? $"\nWorst moment: {worst:0} FPS." : "")); g.Children.Add(tile);
            }
            bool old = s.UsualLow == null && s.WorstLow != null;
            Cell("Length", Math.Max(1, (s.End - s.Start).TotalMinutes), "min"); Cell("Average", s.AvgFps > 0 ? s.AvgFps : null, "FPS"); Cell(old ? "Worst Moment" : "Slowest 1%", old ? s.WorstLow : s.UsualLow, "FPS"); Cell("Hottest CPU", s.MaxCpu, "°C"); Cell("Hottest GPU", s.MaxGpu, "°C");
            p.Children.Add(g);
            var note = T($"Mostly: {(s.MainLimit == "No bottleneck" ? "Running Smoothly" : Logic.Tidy(s.MainLimit))}" + (s.Background != null ? $". Busiest in Background: {s.Background}" : ""), 12, Dim); note.Margin = new Thickness(0, 6, 0, 0);
            p.Children.Add(note);
            if (!open && s != log.Current && Normal.Of(log.Past, s).Short is { Length: > 0 } odd) { var line = T(odd, 12, Text); line.Margin = new Thickness(0, 2, 0, 0); p.Children.Add(line); }
            if (open) PlayDetails(p, s, log);
            else if (newest) // events for the newest only
            {
                foreach (var e in s.Events.TakeLast(5)) p.Children.Add(T(Degrees.Words(Logic.Tidy(e)), 12, Colors[Level.Warn]));
                if (s.Events.Count == 0) p.Children.Add(T("No overheating or big FPS drops.", 12, Dim));
                else if (s.Events.Count > 5) p.Children.Add(T($"{s.Events.Count - 5} earlier events are in the game history file.", 11, Dim));
            }
            var card = new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = p, Cursor = System.Windows.Input.Cursors.Hand };
            card.MouseLeftButtonUp += (_, _) => { if (!Customizing) OpenPlay(open ? null : s.Start, log); }; return card;
        }
    }

    void OpenPlay(DateTime? start, SessionLog log) { _openPlay = start; _sessionsShown = null; ShowSessions(log); }

    /// Adds older games once the end of the list comes into view.
    void MoreSessions(SessionLog log) { if (_sessionsView.VerticalOffset > 0 && _sessionsView.VerticalOffset >= _sessionsView.ScrollableHeight - 200 && (_heavy ? log.Work.Past.Count : log.Past.Count) + 1 > _sessionsMost) { _sessionsMost += SessionStep; ShowSessions(log); } }

    /// Raised when the readings start fresh, so the history and ping stats are cleared too.
    public event Action? ReadingsReset;
    /// Peaks, charts and ping stats start from now. Settings, the layout and game history stay.
    public void ResetReadings()
    {
        foreach (var w in Every)
        {
            foreach (var s in w._stats) s.Peak = null;
            foreach (var x in w._points.Values.SelectMany(p => p.Extras.Values)) { x.Peak = null; x.Graph?.Kept.Clear(); }
        }
        ReadingsReset?.Invoke(); Reach.Restart(_deepLog);
    }

    /// Shrinks the whole panel to fit when the screen is shorter than it is, as on many laptops.
    public IntPtr Bar; // the taskbar whose monitor to open on; none means the main monitor
    internal static bool OutOfSight; // the checks set this: their panels never come onto the screen
    public double? Room; // developer check: pretend the screen is this tall
    double _zoom = 1;

    /// Where the panel opens, see Logic.Opens.
    public string? Opens;
    /// The strip that opened the panel, in screen pixels.
    public System.Drawing.Rectangle? Near;

    /// The part of the screen the panel can use.
    Rect Area()
    {
        if (Bar == default) return SystemParameters.WorkArea;
        var w = Strips.ScreenOf(Bar).WorkingArea; double k = VisualTreeHelper.GetDpi(this).DpiScaleX; return new Rect(w.X / k, w.Y / k, w.Width / k, w.Height / k);
    }

    /// How large the user wants the panel's text: 1, or a bit more.
    double _big = 1; public double Big { get => _big; set { _big = value; if (IsLoaded) Place(); } }
    const double Short = 260; // cards are never cut shorter than this

    /// The size that fits. When the panel is too tall, its cards scroll; only when that isn't enough, or is hardly needed, everything gets smaller.
    double Fit(double height, double width, double want)
    {
        want = Math.Min(want, width / Wide); var body = _deepBody.IsVisible ? _deepBody : _body.IsVisible ? _body : null;
        double now = ActualHeight / _zoom, rest = now - (body?.ActualHeight ?? 0), all = rest + (body?.Full ?? 0), most = height / want;
        if (_page is { } set && _pageBox.IsVisible)
        {
            double other = now - _pageBox.ActualHeight, room = Math.Clamp(most - other - 23, Short, SettingsH); if (Math.Abs(set.Height - room) > 0.5) set.Height = room; // its margins are 23
            return Math.Clamp(height / (other + room + 23), 0.4, want);
        }
        if (_scroll is { IsVisible: true }) return FitScroll(now, height, want);
        if (all * 0.94 <= most || body == null) { if (body != null) body.Cap = double.PositiveInfinity; return Math.Clamp(height / all, 0.4, want); }
        body.Cap = Math.Max(_cardPicker.IsVisible ? 90 : Short, most - rest); // while someone picks a reading for a card, that list is what they look at
         return Math.Clamp(height / (rest + body.Cap), 0.4, want);
    }

    public void Place()
    {
        if (Own) { PlaceOwn(); return; }
        var a = Area();
        if (ActualHeight > 0 && Fit((Room ?? a.Height) - 24, a.Width - 24, Big) is var fit && Math.Abs(fit - _zoom) > 0.005) { Zoom(fit); return; } // resizing calls this again
        if (OutOfSight) { Left = Top = -9000; return; }
        if (Near is { } n && ActualHeight > 0)
        {
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            (Left, Top) = Logic.Opens(Opens, (a.X, a.Y, a.Width, a.Height), (n.X / k, n.Y / k, n.Width / k, n.Height / k), ActualWidth, ActualHeight); return;
        }
        Left = a.Right - ActualWidth - 12; Top = Math.Max(a.Top, a.Bottom - ActualHeight - 12);
    }
}
