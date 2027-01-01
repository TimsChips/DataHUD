using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// What a card shows, and the editor for it.
public sealed partial class Panel
{
    enum Kind { Tile, Row, Block }
    enum Look { Tiles, Part, Plain, Heat, Graph } // how a reading the user adds is drawn, to match the rest of the card

    sealed class Extra { public required FrameworkElement El; public required Num Now; public required string Name; public Num? Top; public double? Peak; public Graph? Graph; }

    /// The parts of one card that can be shown, hidden, moved and added to.
    sealed class Points
    {
        public required string Id; // "Overview/CPU"
        public Look Look;
        public int Columns = 4;
        public double Size = 16;
        public FrameworkElement? Heads; // column titles, kept above the first row
        public readonly StackPanel Area = new();
        public readonly List<(string id, Kind kind, FrameworkElement el)> Own = new();
        public readonly Dictionary<string, Extra> Extras = new();
        public CardEdit Edit = new();

        public void Add(string id, Kind kind, FrameworkElement el) { Own.Add((id, kind, el)); Lay(); }
        public List<string> Standard => Own.Select(o => o.id).Concat(Edit.Added.Select(a => a.Id)).ToList();

        /// Puts everything that is on into the card, in order. Tiles share a line until it is full.
        public void Lay()
        {
            foreach (var g in Area.Children.OfType<UniformGridPanel>()) g.Children.Clear();
            Area.Children.Clear();
            UniformGridPanel? line = null; bool heads = false;
            foreach (var id in Layout.Merge(Edit.Order, Standard).Where(i => !Edit.Off.Contains(i)))
            {
                var (_, kind, el) = Extras.TryGetValue(id, out var x) ? (id, Look == Look.Tiles ? Kind.Tile : Kind.Row, x.El) : Own.First(o => o.id == id);
                if (kind != Kind.Tile) line = null;
                else if (line == null || line.Children.Count == Columns) Area.Children.Add(line = new UniformGridPanel(Columns) { Margin = new Thickness(0, Area.Children.Count == 0 ? 0 : 7, 0, 0) });
                if (kind == Kind.Tile) { line!.Children.Add(el); continue; }
                if (kind == Kind.Row && !heads && Heads != null) { Area.Children.Add(Heads); heads = true; }
                Area.Children.Add(el);
            }
        }
    }

    readonly Dictionary<string, Points> _points = new();

    /// Makes a card's content editable.
    Points Edits(StackPanel body, Look look, int columns = 4, double size = 16, FrameworkElement? heads = null)
    {
        var p = new Points { Id = _cardIds[body], Look = look, Columns = columns, Size = size, Heads = heads };
        body.Children.Add(p.Area); _points[p.Id] = p; return p;
    }
    readonly Dictionary<StackPanel, string> _cardIds = new();

    Extra MakeExtra(Points p, string id, string name)
    {
        if (p.Look == Look.Graph)
        {
            var words = T(name, 12.5, Text); var g = MakeGraph(words, ColorOf(p.Id)); var from = id.Split('|', 3);
            Hover.Add(g.El, words, from.Length == 3 ? $"{AllData.Say(from[1])}, from {Layout.Shown(from[2])}. You added this." : null);
            return new Extra { El = g.El, Now = g.Now, Name = name, Graph = g };
        }
        var now = N(p.Look == Look.Tiles ? p.Size : 14); var label = T(name, p.Look == Look.Tiles ? 11.5 : p.Look == Look.Heat ? 13 : 12.5, p.Look == Look.Heat ? Text : Dim);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        Num? top = p.Look is Look.Part or Look.Heat ? N(12, Dim, false) : null;
        FrameworkElement el;
        if (p.Look == Look.Tiles)
        {
            now.TextAlignment = TextAlignment.Left; label.TextWrapping = TextWrapping.NoWrap; label.Margin = new Thickness(0, 0, 8, 0);
            el = new StackPanel { Children = { label, now } };
        }
        else
        {
            label.MaxHeight = 36; // two lines
            el = p.Look == Look.Part ? Cols(new[] { 0.0, 72, 64 }, label, now, top!) : p.Look == Look.Heat ? Cols(new[] { 0.0, 72, 64, 64 }, label, now, top!, new TextBlock()) : Cols(new[] { 0.0, 90 }, label, now);
        }
        var a = id.Split('|', 3);
        Hover.Add(el, label, a.Length == 3 ? $"{AllData.Say(a[1])}, from {Layout.Shown(a[2])}. You added this." : null);
        return new Extra { El = el, Now = now, Top = top, Name = name };
    }

    void ApplyCard(Points p, CardEdit? edit)
    {
        p.Edit = edit ?? new();
        foreach (var gone in p.Extras.Keys.Where(k => p.Edit.Added.All(a => a.Id != k)).ToList()) p.Extras.Remove(gone);
        foreach (var a in p.Edit.Added)
        {
            string name = a.Name == "" ? CardName(p, a.Id) : a.Name;
            if (!p.Extras.TryGetValue(a.Id, out var x) || x.Name != name) { var fresh = MakeExtra(p, a.Id, name); fresh.Peak = x?.Peak; if (x?.Graph != null) fresh.Graph!.Kept.AddRange(x.Graph.Kept); p.Extras[a.Id] = fresh; }
        }
        p.Lay(); FillExtras();
    }

    /// The reading's own name, without "CPU" on the CPU card or "GPU" on the GPU card.
    string CardName(Points p, string id)
    {
        string n = All.NameOf(id), part = p.Id.EndsWith("/CPU", StringComparison.Ordinal) ? "CPU " : p.Id.EndsWith("/GPU", StringComparison.Ordinal) ? "GPU " : "";
        if (part != "" && n.StartsWith(part, StringComparison.Ordinal)) n = n[part.Length..];
        return n.Length > 28 ? n[..28].Trim() : n;
    }

    IReadOnlyList<Raw> _raw = Array.Empty<Raw>();
    void FillExtras(bool tick = false)
    {
        if (_points.Values.All(p => p.Extras.Count == 0)) return;
        var now = new Dictionary<string, Raw>(); foreach (var r in _raw) now.TryAdd(AllData.IdOf(r), r);
        foreach (var p in _points.Values)
            foreach (var (id, x) in p.Extras)
            {
                bool have = now.TryGetValue(id, out var r);
                if (x.Graph is { } g)
                {
                    if (tick) { g.Kept.Add(have ? r.Now : null); if (g.Kept.Count > Reach.Longest) g.Kept.RemoveAt(0); }
                    if (Sees(6) && IsVisible) g.Show(Reach.Cut(g.Kept), r.Unit ?? "", v => AllData.Nice(v, r.Unit ?? "", r.Label));
                    continue;
                }
                if (!have) { x.Now.Set("–"); continue; }
                var (n, u) = AllData.Nice(r.Now, r.Unit, r.Label); x.Now.Set(n, u);
                if (x.Top == null) continue;
                if (x.Peak == null || r.Now > x.Peak) x.Peak = r.Now;
                (n, u) = AllData.Nice(x.Peak.Value, r.Unit, r.Label); x.Top.Set(n, u);
            }
    }

    // ---- text color on the taskbar ----

    /// "" follows the taskbar; otherwise a color such as #FFFFFF.
    public string TextColor { get; private set; } = "";
    public event Action<string>? TextColorChanged;

    /// Asks for one of the user's own, with Windows' color wheel.
    public void AskInk() { if (AskColor() is { } c) PickInk(c); }

    // ---- where the numbers are ----

    public event Action<Spot>? SpotChosen;
    Spot Now = Spot.Clock;
    const double MapW = 236, MapH = 122, BarH = 20;

    /// A small picture of the monitor with the usual spots to click.
    (FrameworkElement, Action) BuildSpots()
    {
        var spots = new List<(Button b, Spot at)>(); var mine = new Border { Width = 42, Height = 12, CornerRadius = new CornerRadius(3), Background = Theme.Accent, IsHitTestVisible = false };
        var map = new Canvas { Width = MapW, Height = MapH };
        var bar = new Border { Width = MapW, Height = BarH, Background = Theme.Raised, CornerRadius = new CornerRadius(0, 0, 5, 5) }; Canvas.SetTop(bar, MapH - BarH); map.Children.Add(bar);
        foreach (var (name, at) in Spot.Named)
        {
            var b = new Button { Width = 42, Height = 12, Template = Pill(), ToolTip = name, Cursor = System.Windows.Input.Cursors.Hand, Padding = new Thickness(0), Content = "" };
            System.Windows.Automation.AutomationProperties.SetName(b, name); PutSpot(b, at); map.Children.Add(b); spots.Add((b, at));
            b.Click += (_, _) => { SetSpot(at); SpotChosen?.Invoke(at); };
        }
        map.Children.Add(mine);
        var frame = new Border { Child = map, Background = Theme.Back, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 14, 0), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var name0 = T("", 12, Text, true); var tip = Words("Click a spot, or drag the numbers anywhere."); tip.TextWrapping = TextWrapping.Wrap;
        void Mark()
        {
            name0.Text = Now.Name; bool own = true; foreach (var (b, at) in spots) { bool on = at == Now; own &= !on; b.Background = on ? Theme.Accent : Theme.Edge; }
            mine.Visibility = own ? Visibility.Visible : Visibility.Collapsed; if (own) PutSpot(mine, Now);
        }
        return (Cols(new[] { MapW + 16, 0 }, frame, new StackPanel { Children = { name0, tip } }), Mark);
    }

    static void PutSpot(FrameworkElement e, Spot at)
    {
        Canvas.SetLeft(e, 6 + at.X * (MapW - 12 - e.Width));
        Canvas.SetTop(e, at.OnBar ? MapH - BarH + (BarH - e.Height) / 2 : 6 + at.Y * (MapH - BarH - 12 - e.Height));
    }

    public void SetSpot(Spot at) { Now = at; _page?.Mark(); }

    // ---- themes ----

    public event Action<string>? ThemeChosen;
    public event Action<int>? OpacityChosen;
    System.Windows.Controls.Slider? _solid; int _solidity = 100; System.Windows.Threading.DispatcherTimer? _solidLater;

    /// How solid the panel is, in percent. The taskbar numbers don't change.
    public int Solid
    {
        get => _solidity;
        set
        {
            int v = Logic.Solid(value); if (v == _solidity) return; _solidity = v; Opacity = v / 100.0; if (_solid != null) _solid.Value = v;
            if (_solidLater == null) { _solidLater = new() { Interval = TimeSpan.FromMilliseconds(400) }; _solidLater.Tick += (_, _) => { _solidLater.Stop(); OpacityChosen?.Invoke(Solid); }; } // saved once the dragging has stopped
            _solidLater.Stop(); _solidLater.Start();
        }
    }

    /// A slider from a lowest percentage to 100.
    internal static System.Windows.Controls.Slider Slide(string name, int least)
    {
        const string look = """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
              <Grid Background="Transparent" Height="22">
                <Border Height="4" CornerRadius="2" Background="{DynamicResource Track}" Margin="7,0"/>
                <Track x:Name="PART_Track">
                  <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton">
                    <Grid Background="Transparent"><Border Height="4" CornerRadius="2" Background="{DynamicResource Accent}" Margin="7,0,-7,0"/></Grid></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton">
                    <Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                  <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Ellipse Width="14" Height="14" Fill="{DynamicResource Accent}"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
            """;
        var s = new System.Windows.Controls.Slider { Minimum = least, Maximum = 100, Value = 100, SmallChange = 1, LargeChange = 10, IsMoveToPointEnabled = true, Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(look), Cursor = System.Windows.Input.Cursors.Hand, FocusVisualStyle = null };
        System.Windows.Automation.AutomationProperties.SetName(s, name); return s;
    }

    FrameworkElement BuildOpacity()
    {
        var slide = _solid = Slide("Opacity", Logic.LeastSolid); slide.Value = Solid; var shown = T(Solid + "%", 12, Dim); shown.TextAlignment = TextAlignment.Right;
        slide.ValueChanged += (_, _) => { Solid = (int)Math.Round(slide.Value); shown.Text = Solid + "%"; };
        var row = Cols(new[] { 0.0, 48 }, slide, shown); row.Margin = new Thickness(-7, 0, 10, 0); return row;
    }

    public event Action<string>? WarnChosen;
    /// Each warning choice shows its own four signs.
    FrameworkElement BuildPalette()
    {
        var sets = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -6, 0) }; var all = new List<(Border box, string name, List<Sign> signs)>();
        foreach (var (name, tip) in WarnColors.Sets)
        {
            var signs = new[] { Level.Good, Level.Warn, Level.High, Level.Hot }.Select(l => new Sign { Level = l, Width = 10, Height = 10, Margin = new Thickness(l == Level.Good ? 9 : 5, 1, 0, 0) }).ToList();
            var line = new StackPanel { Orientation = Orientation.Horizontal, Children = { T(name, 11.5, Text) } }; foreach (var s in signs) line.Children.Add(s);
            var b = new Button { Content = line, Background = Raised, Template = Pill(), Padding = new Thickness(4, 5, 4, 6), ToolTip = tip + " Good, warm, hot and too hot also have their own shapes.", Cursor = System.Windows.Input.Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(b, name + " warning colors"); b.Click += (_, _) => WarnChosen?.Invoke(name);
            var box = new Border { Child = b, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Margin = new Thickness(0, 0, 6, 6) }; sets.Children.Add(box); all.Add((box, name, signs));
        }
        void Mark()
        {
            string now = WarnColors.Now;
            foreach (var (box, name, signs) in all) { box.BorderBrush = name == now ? Theme.Accent : Theme.Track; WarnColors.Use(name); foreach (var s in signs) s.Fill = (Theme.Now.Light ? Theme.OnLight : Theme.OnDark)[s.Level]; }
            WarnColors.Use(now);
        }
        Mark(); Theme.Changed.On(sets, Mark); return sets;
    }
    public void SetTextSize(int size) => Big = size / 100.0;

    /// The ones that show first: some of every kind.
    static readonly string[] Dozen = { "Graphite", "Blackout", "Slate", "Midnight", "Light", "Sage", "Ocean", "Lavender", "Juniper", "Aurora", "Galaxy", "Sapphire" };
    /// Each button wears its own theme.
    FrameworkElement BuildThemes()
    {
        System.Windows.Controls.Primitives.UniformGrid Rows() => new() { Columns = 4, Margin = new Thickness(0, 0, -6, 0) };
        var few = Rows(); var still = Rows(); var moving = Rows(); var stones = Rows(); var page = new StackPanel(); var boxes = new List<(Border box, string name)>();
        SolidColorBrush F(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        var gems = new List<Sign>();
        void Mark() { foreach (var g in gems) g.Visibility = Theme.Cute ? Visibility.Visible : Visibility.Collapsed; foreach (var (box, name) in boxes) box.BorderBrush = Theme.Now.Name == name ? Theme.Accent : Theme.Track; }
        Border Make(Theme t)
        {
            var words = T(t.Name, 11.5, F(t["Text"])); var dots = new StackPanel { Orientation = Orientation.Horizontal, Children = { words } };
            if (t.Group == 2) { gems.Add(new Sign { Width = 16, Height = 16, Gem = t, Margin = new Thickness(6, 0, 0, 0) }); dots.Children.Add(gems[^1]); } else foreach (var slot in new[] { "Accent", "Cpu", "Gpu" }) dots.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = F(t[slot]), Margin = new Thickness(slot == "Accent" ? 7 : 3, 1, 0, 0) });
            var b = new Button { Content = dots, Background = t.Motion != null ? Scene.SkyOf(t.Motion) : F(t["Back"]), Template = Pill(), Padding = new Thickness(4, 5, 4, 6), ToolTip = t.Tip, Cursor = System.Windows.Input.Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(b, t.Name + " theme");
            var box = new Border { Child = b, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => ThemeChosen?.Invoke(t.Name); boxes.Add((box, t.Name)); return box;
        }
        var first = Dozen.Select(n => Theme.All.First(t => t.Name == n)).ToList(); if (first.All(t => t.Name != Theme.Now.Name) && Theme.All.FirstOrDefault(t => t.Name == Theme.Now.Name) is { } mine) first[^1] = mine; // the chosen one is always there
        foreach (var t in first) few.Children.Add(Make(t));
        var more = SmallButton($"All {Theme.All.Length}"); more.FontSize = 11.5; more.Margin = new Thickness(0, 2, 0, 0); more.HorizontalAlignment = HorizontalAlignment.Left; page.Children.Add(few); page.Children.Add(more);
        more.Click += (_, _) =>
        {
            page.Children.Clear(); boxes.Clear(); gems.Clear(); foreach (var t in Theme.All) (t.Group switch { 0 => still, 1 => moving, _ => stones }).Children.Add(Make(t));
            page.Children.Add(still); foreach (var (name, l) in new[] { ("Animated", moving), ("Birthstones", stones) }) { var head = T(name, 12, Dim, true); head.Margin = new Thickness(0, 4, 0, 6); page.Children.Add(head); page.Children.Add(l); }
            Mark();
        };
        Mark(); Theme.Changed.On(page, Mark); return page;
    }

    /// Windows' own color wheel.
    string? AskColor()
    {
        using var d = new System.Windows.Forms.ColorDialog { FullOpen = true }; if (TextColor != "") d.Color = System.Drawing.ColorTranslator.FromHtml(TextColor);
        var owner = new System.Windows.Forms.NativeWindow(); owner.AssignHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        try { return d.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK ? $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}" : null; } finally { owner.ReleaseHandle(); }
    }

    public void PickInk(string color) { SetInk(color); if (CanUndoAll) _undo = null; Hint(); }

    /// A color that was saved, or "" for automatic.
    public static string Ink(string? color) => color != null && System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$") ? color.ToUpperInvariant() : "";

    /// Loads or changes the color.
    public void SetInk(string? color)
    {
        color = Ink(color); bool changed = color != TextColor; TextColor = color;
        if (changed) TextColorChanged?.Invoke(color);
    }

    // ---- from an overview card to its detail ----

    /// The tab each Overview card opens.
    static readonly Dictionary<string, int> Details = new() { ["Game"] = 1, ["Network"] = 1, ["CPU"] = 2, ["GPU"] = 2, ["Temperature"] = 2 };
    /// The two that open a tab of Inspect, which knows more about them than any tab of Look.
    static readonly Dictionary<string, int> Deeper = new() { ["Memory"] = 3, ["Drives"] = 4 };
    int? _deepNext; // the tab of Inspect a jump goes to

    void Jump(string card) { if (Deeper.TryGetValue(card, out int deep)) { _deepNext = deep; Morph(View.Inspect); return; } int from = Tab; Select(Details[card]); CameFrom(from); }

    /// Opens the list of apps with the most traffic.
    void WhoUsesIt() { if (Customizing) return; int from = Tab; Select(3); CameFrom(from); if (!Scrolls && _byNet[0].row.Root.Parent is FrameworkElement c) Dispatcher.BeginInvoke(() => c.BringIntoView()); }

    int _from = -1; // the tab a jump started on
    readonly Button _back = new() { FontSize = 12.5, Padding = new Thickness(14, 6, 16, 7), Background = Theme.Button, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand };
    Border _backBox = null!;

    /// A small button floating over the bottom of the page, only after a jump.
    UIElement BuildBack()
    {
        _back.Click += (_, _) => GoBack();
        MouseDown += (_, e) => { if (e.ChangedButton == System.Windows.Input.MouseButton.XButton1) GoBack(); }; // the back button on a mouse
        return _backBox = new Border
        {
            Child = _back, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 16), CornerRadius = new CornerRadius(6),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.55 }
        };
    }

    void CameFrom(int tab)
    {
        if (Scrolls && Showing == View.Look) tab = -1; // on one page, back is only a turn of the wheel
        _from = tab; _backBox.BeginAnimation(OpacityProperty, null); _backBox.Visibility = tab >= 0 ? Visibility.Visible : Visibility.Collapsed;
        if (tab < 0) return;
        _back.Content = "‹  Back to " + (Scrolls ? PartList[Home(tab)].Name : TabNames[tab]);
        _backBox.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    void GoBack() { if (_from < 0) return; if (Showing == View.Inspect) Morph(View.Look); else Select(_from); }

    /// Makes a whole card clickable, with a small arrow by its title, and returns what goes at the right end of its title row.
    UIElement Leads(Border card, DockPanel head, string title, UIElement? note)
    {
        var arrow = new Path { Data = Geometry.Parse("M0,0 L3.5,3.5 L0,7"), Stroke = Dim, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Margin = new Thickness(7, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(arrow); bool Goes() => !Scrolls || Deeper.ContainsKey(title) || title is "CPU" or "GPU"; _leadsOf.Add(() => arrow.Visibility = Goes() ? Visibility.Visible : Visibility.Collapsed);
        void Light(bool on) { card.Background = on ? Theme.Lit : CardBack; arrow.Stroke = on ? Theme.AccentSoft : Dim; card.Cursor = on ? System.Windows.Input.Cursors.Hand : null; }
        bool down = false;
        card.MouseEnter += (_, _) => Light(!Customizing && Goes()); card.MouseLeave += (_, _) => { down = false; Light(false); };
        card.MouseLeftButtonDown += (_, _) => down = !Customizing && Goes();
        card.MouseLeftButtonUp += (_, _) => { if (!down) return; down = false; Light(false); Jump(title); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (note != null) row.Children.Add(note);
        if (title == "Network")
        {
            var who = new Button { Content = "Apps Using It", FontSize = 11, Foreground = Text, Background = Raised, Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(8, -3, 0, -3), Template = Pill(), VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Shows which apps are downloading and uploading." };
            who.Click += (_, _) => WhoUsesIt(); row.Children.Add(who); _leadsOf.Add(() => who.Visibility = Goes() ? Visibility.Visible : Visibility.Collapsed);
        }
        return row;
    }

    // ---- heat levels ----

    TextBlock? _levelWords; Button? _levelReset; // only while Settings is open
    readonly Dictionary<string, (System.Windows.Controls.TextBox warm, System.Windows.Controls.TextBox hot)> _levels = new();
    readonly Dictionary<string, TextBlock> _between = new();
    bool _levelScript;
    /// Raised when the user changes what counts as warm or too hot.
    public event Action? LevelsChanged;

    FrameworkElement BuildLevels()
    {
        _levels.Clear(); _between.Clear(); _levelWords = Words(""); _levelReset = SmallButton("Reset Levels"); _levelReset.Click += (_, _) => AutoLevels();
        var top = new DockPanel(); DockPanel.SetDock(_levelReset, Dock.Right); top.Children.Add(_levelReset); top.Children.Add(_levelWords);
        var widths = new[] { 0.0, 76, 76, 76 };
        TextBlock Title(string s, Level l) => T(s, 11.5, Colors[l], true, TextAlignment.Center);
        var parts = new StackPanel { Children = { top, Cols(widths, new TextBlock(), Title("Warm", Level.Warn), Title("Hot", Level.High), Title("Too Hot", Level.Hot)) } };
        foreach (var name in Logic.LevelNames)
        {
            System.Windows.Controls.TextBox Box(string what)
            {
                var b = new System.Windows.Controls.TextBox { MaxLength = 3, Width = 52, FontSize = 12.5, TextAlignment = TextAlignment.Center, Padding = new Thickness(4, 2, 4, 3), Background = Raised, Foreground = Text, CaretBrush = Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) };
                System.Windows.Automation.AutomationProperties.SetName(b, $"{name}, {what}");
                b.TextChanged += (_, _) => { if (b.IsKeyboardFocused || _levelScript) ReadLevel(name); };
                b.LostKeyboardFocus += (_, _) => FillLevels(); // puts back the last good value
                return b;
            }
            var (w, h) = _levels[name] = (Box("warm"), Box("too hot"));
            parts.Children.Add(Cols(widths, T(name, 12.5, Text), w, _between[name] = T("", 12.5, Dim, false, TextAlignment.Center), h));
        }
        FillLevels(); return parts;
    }

    void ReadLevel(string name)
    {
        var (w, h) = _levels[name];
        var (auto, was) = (Logic.Automatic(name), Logic.LevelsFor(name)); double warm = Degrees.Typed(w.Text, auto.Warm, was.Warm) ?? 0, hot = Degrees.Typed(h.Text, auto.Hot, was.Hot) ?? 0;
        bool ok = Logic.Sane(warm, hot);
        w.BorderBrush = h.BorderBrush = ok ? Theme.Edge : Colors[Level.Hot];
        if (!ok) return;
        var own = new Dictionary<string, Logic.Levels>(Logic.Own); var l = new Logic.Levels(warm, hot);
        if (l == auto) own.Remove(name); else own[name] = l;
        Logic.Own = own; FillLevels(name); LevelsChanged?.Invoke(); if (CanUndoAll) _undo = null; Hint();
    }

    /// Loads saved levels.
    public void TakeLevels(Dictionary<string, Logic.Levels>? saved) { Logic.Own = Sound(saved); FillLevels(); }
    public static Dictionary<string, Logic.Levels> Sound(Dictionary<string, Logic.Levels>? saved) => saved?.Where(l => l.Value != null).ToDictionary(l => l.Key, l => l.Value) ?? new();

    void AutoLevels() { Logic.Own = new(); FillLevels(); LevelsChanged?.Invoke(); if (CanUndoAll) _undo = null; Hint(); }

    /// Shows the levels in use, here and on the Heat tab. The row being typed in is left alone.
    void FillLevels(string? typing = null)
    {
        if (_levelWords != null) _levelWords.Text = $"In {Degrees.Unit}. Hot is always halfway.";
        foreach (var (name, (w, h)) in _levels)
        {
            var l = Logic.LevelsFor(name); _between[name].Text = Degrees.Level(Logic.Halfway(l.Warm, l.Hot));
            if (name == typing) continue;
            w.Text = Degrees.Level(l.Warm); h.Text = Degrees.Level(l.Hot); w.BorderBrush = h.BorderBrush = Theme.Edge;
        }
        foreach (var p in _parts) if (p.Name != null) { (p.Warm, p.Hot) = Logic.LevelsFor(p.Name); p.Limit!.Set($"{Degrees.Show(p.Hot):0}", Degrees.Unit); }
        if (_levelReset != null) _levelReset.Visibility = Logic.Own.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The CPU told us its real limit.
    public void LimitChanged() { FillLevels(); if (_cpuRow != null) _cpuRow.ToolTip = Tips.For("Temperatures", "CPU"); }
    FrameworkElement? _cpuRow;

    // ---- the editor for one card ----

    readonly ChipFlow _pointChips = new();
    readonly TextBlock _cardTitle = T("", 13, Text, true);
    readonly Button _cardReset = SmallButton("Reset Card"), _cardBack = SmallButton("Back");
    NameRows _cardNames = null!;
    Picker _cardPicker = null!;
    Button _cardOpen = null!;
    Border _cardEditor = null!;
    Points? _card; // the one being edited
    string? _undoCard;

    internal static Button SmallButton(string text) => new() { Content = text, FontSize = 12, Padding = new Thickness(12, 5, 12, 6), Margin = new Thickness(6, 0, 0, 0), Background = Raised, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand };
    static Border EditBox(params UIElement[] parts)
    {
        var s = new StackPanel(); foreach (var p in parts) s.Children.Add(p);
        return new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 6), Margin = new Thickness(0, 0, 0, 10), Child = s };
    }
    static TextBlock Words(string s) { var t = T(s, 11.5, Dim); t.Margin = new Thickness(0, 3, 0, 8); return t; }

    Border BuildCardEditor()
    {
        _pointChips.Editing = true; _pointChips.Changed += SaveCard;
        _cardNames = new NameRows("Names on This Card", "Rename the readings you added, or leave them as they are.", 28, 150, SaveCard);
        _cardPicker = new Picker(All, 260, i => _pointChips.Pieces.Any(p => p.Id == AllData.IdOf(All.Raw[i])), i =>
        {
            string id = AllData.IdOf(All.Raw[i]);
            if (_pointChips.Pieces.FirstOrDefault(p => p.Id == id) is { } mine) { _pointChips.Remove(mine); return; }
            _pointChips.Add(id, All.NameOf(id), true); SaveCard();
        }) { Visibility = Visibility.Collapsed };
        _cardOpen = Picker.Opener("+ Add to This Card", () => OpenCardPicker(_cardPicker.Visibility != Visibility.Visible));
        _cardReset.Click += (_, _) => { if (_card is { } c) { if (_undoCard == c.Id) UndoCard(); else ResetCard(c.Id); } };
        _cardBack.Click += (_, _) => EditCard(null);
        var top = new DockPanel { LastChildFill = false }; var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _cardReset, _cardBack } };
        DockPanel.SetDock(right, Dock.Right); top.Children.Add(right); top.Children.Add(_cardTitle);
        _cardEditor = EditBox(top, Words("Click to show or hide, drag to reorder. The card above updates as you go."), _pointChips, _cardOpen, _cardPicker, _cardNames);
        _cardEditor.Visibility = Visibility.Collapsed;
        return _cardEditor;
    }

    /// Other tabs are hidden, not collapsed: the panel keeps one height, so the tabs stay under the mouse. The editors need that room.
    void ShowPages() { _reachBox.Visibility = HasCharts ? Visibility.Visible : Visibility.Hidden; foreach (int i in TabOrder) Pages.Place(_pages[i], Showing == View.Glance ? Visibility.Collapsed : i == Tab ? Visibility.Visible : Customizing ? Visibility.Collapsed : Visibility.Hidden); ShowDeepPages(); }

    void OpenCardPicker(bool on) { _cardPicker.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Picker.Show(_cardOpen, on); }

    /// Shows one card on its own with its editor underneath; null goes back to all of them.
    public void EditCard(string? id)
    {
        if (id != null && Picking) Pick(false);
        _card = id == null ? null : _points[id];
        OpenCardPicker(false);
        bool one = _card != null;
        _cardEditor.Visibility = one ? Visibility.Visible : Visibility.Collapsed;
        ShowPages();
        if (Scrolls) OnlyCard(id); else foreach (int i in CardTabs) _flows[i].Only = one && i == Tab ? _flows[i].Pieces.First(p => TabNames[i] + "/" + p.Id == id) : null;
        if (one) { _cardTitle.Text = "Edit the " + id!.Split('/')[1] + " Card"; FillPoints(true); }
        Hint();
    }

    void FillPoints(bool fresh = false)
    {
        if (_card is not { } c) return;
        foreach (var p in _pointChips.Pieces.ToList()) if (fresh || p.Extra && c.Edit.Added.All(a => a.Id != p.Id)) _pointChips.Take(p);
        foreach (var o in c.Own) if (_pointChips.Pieces.All(p => p.Id != o.id)) _pointChips.Add(o.id, o.id);
        foreach (var a in c.Edit.Added) if (_pointChips.Pieces.All(p => p.Id != a.Id)) _pointChips.Add(a.Id, All.NameOf(a.Id), true);
        _pointChips.Apply(Layout.Merge(c.Edit.Order, c.Standard), i => !c.Edit.Off.Contains(i));
        FillCardNames(); CardButtons(); _cardPicker.Mark();
    }
    void FillCardNames() => _cardNames.Fill(_pointChips.Pieces.Where(p => p.Extra).Select(p => (p.Id, All.NameOf(p.Id), _card!.Edit.Added.FirstOrDefault(a => a.Id == p.Id)?.Name is { Length: > 0 } n ? n : CardName(_card!, p.Id))).ToList());
    void CardButtons()
    {
        if (_card is not { } c) return;
        bool undo = _undoCard == c.Id;
        _cardReset.Content = undo ? "Undo Reset" : "Reset Card"; _cardReset.Visibility = undo || !c.Edit.Empty ? Visibility.Visible : Visibility.Collapsed;
    }

    void SaveCard()
    {
        if (_card is not { } c) return;
        FillCardNames();
        var e = new CardEdit { Added = _pointChips.Pieces.Where(p => p.Extra).Select(p => new Layout.StripReading(p.Id, _cardNames.Boxes[p.Id].Text.Trim())).ToList(), Off = _pointChips.Pieces.Where(p => !p.On).Select(p => p.Id).ToList() };
        var now = _pointChips.Pieces.Select(p => p.Id).ToList();
        if (!now.SequenceEqual(c.Own.Select(o => o.id).Concat(e.Added.Select(a => a.Id)))) e.Order = now;
        ApplyCard(c, e); Save(); CardButtons(); _cardPicker.Mark();
    }

    /// Puts one card back to how it came. UndoCard brings it back.
    public void ResetCard(string id)
    {
        var before = _layout; ApplyCard(_points[id], null); Save();
        _undo = before; _undoCard = id; Hint(); FillPoints(); foreach (var f in Flows) f.Redraw();
    }
    void UndoCard()
    {
        if (_undoCard == null) return;
        var back = _undo; _undo = null; _undoCard = null;
        Arrange(back); LayoutChanged?.Invoke(back);
    }
}

/// The names the user gives readings, in their own part of the editor below a line.
public sealed class NameRows : StackPanel
{
    public readonly Dictionary<string, System.Windows.Controls.TextBox> Boxes = new();
    readonly StackPanel _rows = new();
    readonly int _max; readonly double _width; readonly Action _changed;
    public bool Scripted;

    public NameRows(string title, string words, int max, double width, Action changed)
    {
        _max = max; _width = width; _changed = changed; Visibility = Visibility.Collapsed;
        Children.Add(new Border { Height = 1, Background = Panel.Line, Margin = new Thickness(0, 4, 0, 10) });
        Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Panel.Text });
        Children.Add(new TextBlock { Text = words, FontSize = 11.5, Foreground = Panel.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8) });
        Children.Add(_rows);
    }

    public void Fill(IReadOnlyList<(string id, string label, string name)> rows)
    {
        foreach (var gone in Boxes.Keys.Except(rows.Select(r => r.id)).ToList()) { _rows.Children.Remove((UIElement)Boxes[gone].Parent); Boxes.Remove(gone); }
        foreach (var (id, label, name) in rows)
        {
            if (Boxes.TryGetValue(id, out var old)) { if (!old.IsKeyboardFocused && !Scripted && old.Text != name) old.Text = name; continue; }
            var box = Boxes[id] = new() { Text = name, MaxLength = _max, Width = _width, FontSize = 12, Padding = new Thickness(6, 3, 6, 3), Background = Panel.Raised, Foreground = Panel.Text, CaretBrush = Panel.Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) };
            System.Windows.Automation.AutomationProperties.SetName(box, "Name for " + label);
            box.TextChanged += (_, _) => { if (box.IsKeyboardFocused || Scripted) _changed(); };
            TextBlock Word(string s, System.Windows.Media.Brush c) => new() { Text = s, FontSize = 12, Foreground = c, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var shows = Word("shows as", Panel.Dim); shows.Margin = new Thickness(10, 0, 8, 0);
            DockPanel.SetDock(box, Dock.Right); DockPanel.SetDock(shows, Dock.Right);
            _rows.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { box, shows, Word(label, Panel.Text) } });
        }
        Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
