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
            Hover.Add(g.El, words, from.Length == 3 ? $"{AllData.Say(from[1])}, from {from[2]}. You added this." : null);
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
        Hover.Add(el, label, a.Length == 3 ? $"{AllData.Say(a[1])}, from {a[2]}. You added this." : null);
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
        string n = All.NameOf(id), part = p.Id.EndsWith("/CPU") ? "CPU " : p.Id.EndsWith("/GPU") ? "GPU " : "";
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
                    if (Shown == 6 && IsVisible) g.Show(Reach.Cut(g.Kept), r.Unit ?? "", v => AllData.Nice(v, r.Unit ?? "", r.Label));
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

    readonly StackPanel _inks = new() { Orientation = Orientation.Horizontal };
    /// "" follows the taskbar; otherwise a color such as #FFFFFF.
    public string TextColor { get; private set; } = "";
    public event Action<string>? TextColorChanged;

    UIElement BuildInk()
    {
        foreach (var (name, color) in new[] { ("Automatic", ""), ("White", "#FFFFFF"), ("Black", "#000000"), ("Pick a Color", "?") })
        {
            var b = SmallButton(name); b.Tag = color; b.FontSize = 11.5; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(0, 0, 6, 0);
            b.Click += (_, _) => { if (color != "?") { PickInk(color); return; } if (AskColor() is { } c) PickInk(c); };
            _inks.Children.Add(b);
        }
        SetInk("");
        var label = T("Text Color", 13, Text, true); var words = Words("Automatic picks light or dark text to suit your taskbar.");
        return new StackPanel { Children = { new Border { Height = 1, Background = Line, Margin = new Thickness(0, 4, 0, 10) }, label, words, _inks }, Margin = new Thickness(0, 0, 0, 6) };
    }

    // ---- where the panel opens ----

    readonly StackPanel _opens = new() { Orientation = Orientation.Horizontal };
    public event Action<string?>? OpensChosen;
    UIElement BuildOpens()
    {
        foreach (var (id, name) in Logic.Corners)
        {
            var b = SmallButton(name); b.Tag = id ?? ""; b.FontSize = 11.5; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(0, 0, 6, 0);
            b.Click += (_, _) => { SetOpens(id); OpensChosen?.Invoke(id); }; _opens.Children.Add(b);
        }
        SetOpens(null);
        return new StackPanel { Children = { new Border { Height = 1, Background = Line, Margin = new Thickness(0, 4, 0, 10) }, T("Where the Panel Opens", 13, Text, true), Words("On the monitor you click on. The panel moves there right away."), _opens }, Margin = new Thickness(0, 0, 0, 10) };
    }
    public void SetOpens(string? id) { foreach (Button b in _opens.Children) b.Background = (string)b.Tag == (id ?? "") ? Theme.Button : Raised; }

    // ---- where the numbers are ----

    public event Action<Spot>? SpotChosen;
    Spot Now = Spot.Clock;
    readonly List<(Button b, Spot at)> _spots = new();
    readonly Border _ownSpot = new() { Width = 42, Height = 12, CornerRadius = new CornerRadius(3), Background = Theme.Accent, IsHitTestVisible = false };
    TextBlock _spotName = null!;
    const double MapW = 236, MapH = 122, BarH = 20;

    /// A small picture of the monitor with the usual spots to click.
    UIElement BuildSpots()
    {
        var map = new Canvas { Width = MapW, Height = MapH };
        var bar = new Border { Width = MapW, Height = BarH, Background = Theme.Raised, CornerRadius = new CornerRadius(0, 0, 5, 5) }; Canvas.SetTop(bar, MapH - BarH); map.Children.Add(bar);
        foreach (var (name, at) in Spot.Named)
        {
            var b = new Button { Width = 42, Height = 12, Template = Pill(), ToolTip = name, Cursor = System.Windows.Input.Cursors.Hand, Padding = new Thickness(0), Content = "" };
            System.Windows.Automation.AutomationProperties.SetName(b, name); PutSpot(b, at); map.Children.Add(b); _spots.Add((b, at));
            b.Click += (_, _) => { SetSpot(at); SpotChosen?.Invoke(at); };
        }
        map.Children.Add(_ownSpot);
        var frame = new Border { Child = map, Background = Theme.Back, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 14, 0), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _spotName = T("", 12, Text, true); var tip = Words("Click a spot, or drag the numbers there yourself. They work anywhere on the taskbar or the screen. A click here moves them on every monitor, a drag only on that one."); tip.TextWrapping = TextWrapping.Wrap;
        var row = Cols(new[] { MapW + 16, 0 }, frame, new StackPanel { Children = { _spotName, tip } }); row.Margin = new Thickness(0, 6, 0, 8); SetSpot(Spot.Clock);
        return new StackPanel { Children = { new Border { Height = 1, Background = Line, Margin = new Thickness(0, 4, 0, 10) }, T("Position", 13, Text, true), row }, Margin = new Thickness(0, 0, 0, 2) };
    }

    static void PutSpot(FrameworkElement e, Spot at)
    {
        Canvas.SetLeft(e, 6 + at.X * (MapW - 12 - e.Width));
        Canvas.SetTop(e, at.OnBar ? MapH - BarH + (BarH - e.Height) / 2 : 6 + at.Y * (MapH - BarH - 12 - e.Height));
    }

    public void SetSpot(Spot at)
    {
        Now = at; _spotName.Text = at.Name; bool own = true;
        foreach (var (b, s) in _spots) { bool on = s == at; own &= !on; b.Background = on ? Theme.Accent : Theme.Edge; }
        _ownSpot.Visibility = own ? Visibility.Visible : Visibility.Collapsed; if (own) PutSpot(_ownSpot, at);
    }

    // ---- themes ----

    public event Action<string>? ThemeChosen;
    public event Action<int>? OpacityChosen;
    System.Windows.Controls.Slider _solid = null!;

    /// How solid the panel is, in percent. The taskbar numbers don't change.
    public int Solid { get => (int)Math.Round(_solid.Value); set => _solid.Value = Logic.Solid(value); }

    UIElement BuildOpacity()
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
        _solid = new() { Minimum = Logic.LeastSolid, Maximum = 100, Value = 100, SmallChange = 1, LargeChange = 10, IsMoveToPointEnabled = true, Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(look), Cursor = System.Windows.Input.Cursors.Hand, FocusVisualStyle = null, ToolTip = "How see-through this panel is. The numbers on the taskbar stay as they are." };
        System.Windows.Automation.AutomationProperties.SetName(_solid, "Opacity");
        var shown = T("100%", 12, Dim); shown.TextAlignment = TextAlignment.Right; var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        later.Tick += (_, _) => { later.Stop(); OpacityChosen?.Invoke(Solid); }; // saved once the dragging has stopped
        _solid.ValueChanged += (_, _) => { Opacity = Solid / 100.0; shown.Text = Solid + "%"; later.Stop(); later.Start(); };
        var row = Cols(new[] { 62.0, 0, 44 }, T("Opacity", 13, Text, true), _solid, shown); row.Margin = new Thickness(0, 8, 0, 2); return row;
    }

    public event Action<int>? TextSizeChosen;
    readonly StackPanel _textSizes = new() { Orientation = Orientation.Horizontal };
    /// Bigger words and numbers, here and on the taskbar, in percent.
    UIElement BuildTextSize()
    {
        foreach (var (name, size) in Logic.TextSizes)
        {
            var b = SmallButton(name); b.Tag = size; b.FontSize = 11.5; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(0, 0, 6, 0); b.ToolTip = "Changes this panel and the numbers on the taskbar.";
            b.Click += (_, _) => TextSizeChosen?.Invoke(size); _textSizes.Children.Add(b);
        }
        SetTextSize(100); var row = Cols(new[] { 70.0, 0 }, T("Text Size", 13, Text, true), _textSizes); row.Margin = new Thickness(0, 8, 0, 4); return row;
    }

    public event Action<string>? WarnChosen;
    /// What makes DataHUD easier to see. Each warning choice shows its own four signs.
    UIElement BuildAccess()
    {
        var sets = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-2, 6, -4, 0) }; var all = new List<(Border box, string name, List<Sign> signs)>();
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
        Mark(); Theme.Changed.On(sets, Mark); var head = T("Warning Colors", 13, Text, true); head.Margin = new Thickness(0, 6, 0, 0); var top = T("Accessibility", 13, Dim, true); top.Margin = new Thickness(0, 10, 0, 0);
        return new StackPanel { Children = { top, BuildTextSize(), head, sets } };
    }
    public void SetTextSize(int size)
    {
        foreach (Button b in _textSizes.Children) b.Background = (int)b.Tag == size ? Theme.Button : Raised;
        Big = size / 100.0;
    }

    /// Each button wears its own theme.
    UIElement BuildThemes()
    {
        System.Windows.Controls.Primitives.UniformGrid Rows() => new() { Columns = 4, Margin = new Thickness(-2, 8, -4, 0) };
        var still = Rows(); var moving = Rows(); var stones = Rows(); var boxes = new List<(Border box, string name)>();
        SolidColorBrush F(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        var gems = new List<Sign>();
        void Mark() { foreach (var g in gems) g.Visibility = Theme.Cute ? Visibility.Visible : Visibility.Collapsed; foreach (var (box, name) in boxes) box.BorderBrush = Theme.Now.Name == name ? Theme.Accent : Theme.Track; }
        foreach (var t in Theme.All)
        {
            var words = T(t.Name, 11.5, F(t["Text"])); var dots = new StackPanel { Orientation = Orientation.Horizontal, Children = { words } };
            if (t.Group == 2) { gems.Add(new Sign { Width = 16, Height = 16, Gem = t, Margin = new Thickness(6, 0, 0, 0) }); dots.Children.Add(gems[^1]); } else foreach (var slot in new[] { "Accent", "Cpu", "Gpu" }) dots.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = F(t[slot]), Margin = new Thickness(slot == "Accent" ? 7 : 3, 1, 0, 0) });
            var b = new Button { Content = dots, Background = t.Motion != null ? Scene.SkyOf(t.Motion) : F(t["Back"]), Template = Pill(), Padding = new Thickness(4, 5, 4, 6), ToolTip = t.Tip, Cursor = System.Windows.Input.Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(b, t.Name + " theme");
            var box = new Border { Child = b, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => ThemeChosen?.Invoke(t.Name); boxes.Add((box, t.Name)); (t.Group switch { 0 => still, 1 => moving, _ => stones }).Children.Add(box);
        }
        Mark(); Theme.Changed.On(still, Mark);
        return new StackPanel { Children = { still, new StackPanel { Margin = new Thickness(0, 4, 0, 0), Children = { T("Animated", 13, Text, true), moving } }, new StackPanel { Margin = new Thickness(0, 4, 0, 0), Children = { T("Birthstones", 13, Text, true), stones } } } };
    }

    public event Action<bool>? CuteChosen;
    UIElement BuildCute()
    {
        var both = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (bool on in new[] { false, true })
        {
            var b = SmallButton(on ? "On" : "Off"); b.Tag = on; b.FontSize = 11.5; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(0, 0, 6, 0); b.Click += (_, _) => CuteChosen?.Invoke(on); both.Children.Add(b);
            b.ToolTip = "A small face on the dot in this panel. Birthstones also get a little gem, sparkles and rounder cards.";
        }
        void Mark() { foreach (Button b in both.Children) b.Background = (bool)b.Tag == Theme.Cute ? Theme.Button : Raised; }
        Mark(); Theme.Changed.On(both, Mark); var row = Cols(new[] { 78.0, 0 }, T("Cute Faces", 13, Text, true), both); row.Margin = new Thickness(0, 6, 0, 0); return row;
    }

    /// Windows' own color wheel.
    string? AskColor()
    {
        using var d = new System.Windows.Forms.ColorDialog { FullOpen = true }; if (TextColor != "") d.Color = System.Drawing.ColorTranslator.FromHtml(TextColor);
        var owner = new System.Windows.Forms.NativeWindow(); owner.AssignHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        try { return d.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK ? $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}" : null; } finally { owner.ReleaseHandle(); }
    }

    void PickInk(string color) { SetInk(color); if (CanUndoAll) _undo = null; Hint(); }

    /// Loads or changes the color.
    public void SetInk(string? color)
    {
        color = color != null && System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$") ? color.ToUpperInvariant() : "";
        bool changed = color != TextColor; TextColor = color;
        foreach (Button b in _inks.Children)
        {
            bool custom = (string)b.Tag == "?", on = custom ? color is not ("" or "#FFFFFF" or "#000000") : (string)b.Tag == color;
            b.Background = on ? Theme.Button : Raised; if (custom) b.Content = on ? "Color " + color : "Pick a Color";
        }
        if (changed) TextColorChanged?.Invoke(color);
    }

    // ---- from an overview card to its detail ----

    /// The tab each Overview card opens.
    static readonly Dictionary<string, int> Details = new() { ["Game"] = 1, ["Network"] = 1, ["CPU"] = 2, ["GPU"] = 2, ["Temperature"] = 2, ["Memory"] = 5, ["Drives"] = 5 };

    void Jump(string card) { if (Details[card] == 5) { Raws(card); return; } int from = Tab; Select(Details[card]); CameFrom(from); }

    /// Opens the list of apps with the most traffic.
    void WhoUsesIt() { if (Customizing) return; int from = Tab; Select(3); CameFrom(from); if (_byNet[0].row.Root.Parent is FrameworkElement c) Dispatcher.BeginInvoke(() => c.BringIntoView()); }

    /// Opens All Data at the section a card is about.
    void Raws(string card) { int from = Tab; Select(5); UpdateLayout(); All.GoTo(card); CameFrom(from); }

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
        _from = tab; _backBox.BeginAnimation(OpacityProperty, null); _backBox.Visibility = tab >= 0 ? Visibility.Visible : Visibility.Collapsed;
        if (tab < 0) return;
        _back.Content = "‹  Back to " + TabNames[tab];
        _backBox.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    void GoBack() { if (_from >= 0) Select(_from); }

    /// Makes a whole card clickable, with a small arrow by its title, and returns its title row notes with a link to All Data.
    UIElement Leads(Border card, DockPanel head, string title, UIElement? note)
    {
        var arrow = new Path { Data = Geometry.Parse("M0,0 L3.5,3.5 L0,7"), Stroke = Dim, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Margin = new Thickness(7, 2, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(arrow);
        var link = new Button { Content = "All Data", FontSize = 11, Foreground = Dim, Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(8, -3, -7, -3), Template = Pill(), VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "The raw numbers behind this card." };
        System.Windows.Automation.AutomationProperties.SetName(link, $"{title}, open All Data");
        link.MouseEnter += (_, _) => link.Background = Raised; link.MouseLeave += (_, _) => link.Background = System.Windows.Media.Brushes.Transparent;
        link.Click += (_, _) => { if (!Customizing) Raws(title); };
        void Light(bool on) { card.Background = on ? Theme.Lit : CardBack; arrow.Stroke = on ? Theme.AccentSoft : Dim; card.Cursor = on ? System.Windows.Input.Cursors.Hand : null; }
        bool down = false;
        card.MouseEnter += (_, _) => Light(!Customizing); card.MouseLeave += (_, _) => { down = false; Light(false); };
        card.MouseLeftButtonDown += (_, _) => down = !Customizing;
        card.MouseLeftButtonUp += (_, _) => { if (!down) return; down = false; Light(false); Jump(title); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (note != null) row.Children.Add(note);
        if (title == "Network")
        {
            var who = new Button { Content = "Apps Using It", FontSize = 11, Foreground = Text, Background = Raised, Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(8, -3, 0, -3), Template = Pill(), VerticalAlignment = VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Shows which apps are downloading and uploading." };
            who.Click += (_, _) => WhoUsesIt(); row.Children.Add(who);
        }
        row.Children.Add(link); return row;
    }

    // ---- heat levels ----

    Border _levelBox = null!;
    readonly TextBlock _levelWords = Words("");
    readonly Dictionary<string, (System.Windows.Controls.TextBox warm, System.Windows.Controls.TextBox hot)> _levels = new();
    readonly Dictionary<string, TextBlock> _between = new();
    readonly Button _levelReset = SmallButton("Reset Levels");
    bool _levelScript;
    /// Raised when the user changes what counts as warm or too hot.
    public event Action? LevelsChanged;

    Border BuildLevels()
    {
        _levelReset.Click += (_, _) => AutoLevels();
        var top = new DockPanel { LastChildFill = false }; DockPanel.SetDock(_levelReset, Dock.Right); top.Children.Add(_levelReset); top.Children.Add(T("Heat Levels", 13, Text, true));
        var widths = new[] { 0.0, 76, 76, 76 };
        TextBlock Title(string s, Level l) => T(s, 11.5, Colors[l], true, TextAlignment.Center);
        var parts = new List<UIElement> { top, _levelWords, Cols(widths, new TextBlock(), Title("Warm", Level.Warn), Title("Hot", Level.High), Title("Too Hot", Level.Hot)) };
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
            parts.Add(Cols(widths, T(name, 12.5, Text), w, _between[name] = T("", 12.5, Dim, false, TextAlignment.Center), h));
        }
        _levelBox = EditBox(parts.ToArray()); FillLevels(); return _levelBox;
    }

    void ShowLevels() => _levelBox.Visibility = Shown == 2 && _card == null && _section == Section.Cards ? Visibility.Visible : Visibility.Collapsed;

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
    public void TakeLevels(Dictionary<string, Logic.Levels>? saved) { Logic.Own = saved?.Where(l => l.Value != null).ToDictionary(l => l.Key, l => l.Value) ?? new(); FillLevels(); }

    void AutoLevels() { Logic.Own = new(); FillLevels(); LevelsChanged?.Invoke(); if (CanUndoAll) _undo = null; Hint(); }

    /// Shows the levels in use, here and on the Heat tab. The row being typed in is left alone.
    void FillLevels(string? typing = null)
    {
        _levelWords.Text = $"Where colors and warnings change, in {Degrees.Unit}. Hot is always halfway. The pop-up at Too Hot is Overheating Alert, under Settings when you right-click the strip.";
        foreach (var (name, (w, h)) in _levels)
        {
            var l = Logic.LevelsFor(name); _between[name].Text = Degrees.Level(Logic.Halfway(l.Warm, l.Hot));
            if (name == typing) continue;
            w.Text = Degrees.Level(l.Warm); h.Text = Degrees.Level(l.Hot); w.BorderBrush = h.BorderBrush = Theme.Edge;
        }
        foreach (var p in _parts) if (p.Name != null) { (p.Warm, p.Hot) = Logic.LevelsFor(p.Name); p.Limit!.Set($"{Degrees.Show(p.Hot):0}", Degrees.Unit); }
        _levelReset.Visibility = Logic.Own.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The CPU told us its real limit.
    public void LimitChanged() { FillLevels(); if (_cpuRow != null) _cpuRow.ToolTip = Tips.For("Temperatures", "CPU"); }
    FrameworkElement? _cpuRow;

    /// Opens the editor on the Heat tab, where the levels are.
    public void EditLevels() { if (Showing == View.Glance) SetView(View.Look); Select(2); Customize(true); }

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
    void ShowPages() { _reachBox.Visibility = HasCharts ? Visibility.Visible : Visibility.Hidden; for (int i = 0; i < 8; i++) _pages[i].Visibility = Showing == View.Glance ? Visibility.Collapsed : Showing == View.Inspect && i == 5 ? _pages[i].Visibility : i == Tab ? Visibility.Visible : Customizing ? Visibility.Collapsed : Visibility.Hidden; ShowDeepPages(); }

    void OpenCardPicker(bool on) { _cardPicker.Visibility = on ? Visibility.Visible : Visibility.Collapsed; Picker.Show(_cardOpen, on); }

    /// Shows one card on its own with its editor underneath; null goes back to all of them.
    public void EditCard(string? id)
    {
        if (id != null && Picking) Pick(false);
        _card = id == null ? null : _points[id];
        OpenCardPicker(false);
        bool one = _card != null;
        _cardEditor.Visibility = one ? Visibility.Visible : Visibility.Collapsed; ShowLevels();
        ShowPages();
        foreach (int i in CardTabs) _flows[i].Only = one && i == Tab ? _flows[i].Pieces.First(p => TabNames[i] + "/" + p.Id == id) : null;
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
        _undo = before; _undoCard = id; Hint(); FillPoints(); _flows[Array.IndexOf(TabNames, id.Split('/')[0])].Redraw();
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
