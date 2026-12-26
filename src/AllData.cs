using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Button = System.Windows.Controls.Button;

namespace DataHUD;

/// Type is HWiNFO's own: 1 temperature, 2 voltage, 3 fan, 4 current, 5 power, 6 clock, 7 usage, 8 other.
public record struct Raw(uint Type, string Sensor, string Label, string Unit, double Now, double Min, double Max, double Avg);

/// Every HWiNFO reading in one searchable list, with the main ones first.
public sealed class AllData : DockPanel
{
    public sealed class Item : INotifyPropertyChanged
    {
        public string Name { get; init; } = "";
        public string Tip { get; init; } = "";
        public string Now { get; private set; } = "";
        public string Unit { get; private set; } = "";
        public string Min { get; private set; } = "";
        public string Avg { get; private set; } = "";
        public string Max { get; private set; } = "";
        public bool Head { get; init; }
        public int Index { get; init; }
        public string Act { get; set; } = "";
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Set(Raw r)
        {
            (Now, var u) = Nice(r.Now, r.Unit, r.Label); Unit = u == "" ? "" : "\u2009" + u;
            Min = Join(r.Min, r); Avg = Join(r.Avg, r); Max = Join(r.Max, r);
            PropertyChanged?.Invoke(this, new(null));
        }
        static string Join(double v, Raw r) { var (n, u) = Nice(v, r.Unit, r.Label); return u == "" ? n : n + "\u2009" + u; }
    }

    /// Turns HWiNFO's raw numbers into the units people use: 5225 MHz becomes 5.23 GHz.
    public static (string num, string unit) Nice(double v, string unit, string? label = null) { (v, unit) = Degrees.Of(v, unit, label); return unit switch
    {
        "Yes/No" => (v > 0 ? "Yes" : "No", ""),
        "MHz" when v >= 1000 => ((v / 1000).ToString("0.00"), "GHz"),
        "MB" when v >= 1024 => ((v / 1024).ToString("0.0"), "GB"),
        "GB" when v >= 1024 => ((v / 1024).ToString("0.0"), "TB"),
        "KB/s" when v >= 1024 => ((v / 1024).ToString("0.0"), "MB/s"),
        "V" => (v.ToString("0.00"), unit),
        "°C" or "°F" or "RPM" or "FPS" or "MHz" or "MB" or "KB/s" => (v.ToString("0"), unit),
        "T" => (v.ToString("0"), "cycles"),
        _ => (v.ToString(Math.Abs(v) >= 100 || v == Math.Floor(v) ? "0" : "0.0"), unit)
    }; }

    static readonly (string name, string sensor, string label, string unit)[] Main =
    {
        ("CPU Temperature", "", "CPU (Tctl/Tdie)", ""), ("CPU Temperature", "", "CPU Package", "°C"), ("CPU Load", "", "Total CPU Utility", ""), ("CPU Load", "", "Total CPU Usage", ""), ("CPU Speed (Core 0)", "", "Core 0 Clock", ""), ("CPU Speed (Core 0)", "", "P-core 0 Clock", ""), ("CPU Power", "", "CPU Package Power", ""),
        ("GPU Temperature", "NVIDIA", "GPU Temperature", ""), ("GPU Hot Spot", "NVIDIA", "GPU Hot Spot Temperature", ""), ("GPU Load", "NVIDIA", "GPU Core Load", ""), ("GPU Speed", "NVIDIA", "GPU Clock", ""), ("GPU Power", "NVIDIA", "GPU Power", ""),
        ("Video Memory Temperature", "NVIDIA", "GPU Memory Junction Temperature", ""), ("Video Memory Used", "NVIDIA", "GPU Memory Allocated", ""),
        ("GPU Temperature", "GPU", "GPU Temperature", ""), ("GPU Hot Spot", "GPU", "GPU Hot Spot Temperature", ""), ("GPU Load", "GPU", "GPU Utilization", ""), ("GPU Load", "GPU", "GPU D3D Usage", ""), ("GPU Speed", "GPU", "GPU Clock", ""), ("GPU Power", "GPU", "Total Board Power (TBP)", ""), ("GPU Power", "GPU", "GPU ASIC Power", ""),
        ("Video Memory Temperature", "GPU", "GPU Memory Junction Temperature", ""), ("Video Memory Used", "GPU", "GPU D3D Memory Dedicated", ""),
        ("RAM Used", "", "Physical Memory Used", ""), ("RAM Temperature", "", "SPD Hub Temperature", ""), ("RAM Temperature", "", "DIMM Temperature", ""), ("Drive C: Temperature", "[C:", "Drive Temperature", ""), ("Drive D: Temperature", "[D:", "Drive Temperature", ""), ("Drive E: Temperature", "[E:", "Drive Temperature", ""),
        ("CPU Fan", "", "CPU", "RPM"), ("CPU Fan", "", "CPU1", "RPM"), ("CPU Fan", "", "CPU Fan", "RPM"), ("Case Fan", "", "Chassis", "RPM"), ("Case Fan", "", "Chassis1", "RPM"), ("Case Fan", "", "System 1", "RPM"), ("Case Fan", "", "Chassis2", "RPM"), ("Case Fan", "", "System 2", "RPM"), ("GPU Fan", "NVIDIA", "GPU Fan1", "RPM"), ("GPU Fan", "GPU", "GPU Fan", "RPM"),
        ("Frame Rate", "PresentMon", "Framerate Presented (avg)", ""), ("Frame Rate, Slowest 1%", "PresentMon", "Framerate Presented (1% low)", ""), ("Hardware Errors", "WHEA", "Total Errors", ""),
    };
    static readonly (string name, uint type)[] Kinds = { ("All", 0), ("Temps", 1), ("Speeds", 6), ("Load", 7), ("Power", 5), ("Fans", 3), ("Volts", 2) };

    readonly System.Windows.Controls.TextBox _find;
    readonly System.Windows.Controls.ListBox _list;
    readonly TextBlock _count = new() { FontSize = 11.5, Foreground = Panel.Dim, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    readonly ObservableCollection<Item> _items = new();
    readonly List<(Item item, int index)> _map = new();
    readonly Button[] _kinds = new Button[Kinds.Length], _parts = new Button[Logic.Parts.Length + 1];
    static readonly string[] PartTips = { "Every part", "The processor: cores, temperatures, power, its fan and voltages", "The graphics card", "Memory use, speed, timings and the memory sticks", "Your drives: temperature, activity, health and totals",
        "Your network adapters", "The motherboard, case fans, voltages and anything that fits nowhere else", "Frame rate and frame times" };
    IReadOnlyList<Raw> _raw = Array.Empty<Raw>();
    string _shape = "";
    uint _kind; string _part = "";
    bool InPart(Raw r, string part) => part == "" || Logic.IsAbout(part, r.Type, r.Sensor, r.Label);
    bool Any(string part, uint kind) => _raw.Count == 0 || _raw.Any(r => (kind == 0 || r.Type == kind) && InPart(r, part));
    const string Look = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="10"/><Setter Property="MinWidth" Value="10"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
              <Track x:Name="PART_Track" IsDirectionReversed="True"><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb">
                <Border Background="{DynamicResource Edge}" CornerRadius="3" Margin="4,0,0,0"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
            </ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="Row" TargetType="ListBoxItem">
            <Setter Property="Focusable" Value="False"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><ContentPresenter/></ControlTemplate></Setter.Value></Setter>
          </Style>
          <Style x:Key="V" TargetType="TextBlock">
            <Setter Property="TextAlignment" Value="Right"/><Setter Property="VerticalAlignment" Value="Center"/>
            <Setter Property="FontSize" Value="11.5"/><Setter Property="Foreground" Value="{DynamicResource Dim}"/>
          </Style>
          <DataTemplate x:Key="Cell">
            <Border x:Name="R" CornerRadius="5" Padding="8,4,8,5" Margin="0,0,4,0" Background="Transparent">
              <Grid>
                <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="76"/><ColumnDefinition Width="62"/><ColumnDefinition Width="62"/><ColumnDefinition Width="62"/></Grid.ColumnDefinitions>
                <TextBlock x:Name="N" Text="{Binding Name}" ToolTip="{Binding Tip}" FontSize="12.5" Foreground="{DynamicResource Soft}" TextWrapping="Wrap" VerticalAlignment="Center"/>
                <TextBlock x:Name="C" Grid.Column="1" Style="{StaticResource V}"><Run Text="{Binding Now, Mode=OneWay}" FontSize="13.5" FontWeight="SemiBold" Foreground="{DynamicResource Text}"/><Run Text="{Binding Unit, Mode=OneWay}"/></TextBlock>
                <TextBlock Grid.Column="2" Text="{Binding Min}" Style="{StaticResource V}"/>
                <TextBlock Grid.Column="3" Text="{Binding Avg}" Style="{StaticResource V}"/>
                <TextBlock Grid.Column="4" Text="{Binding Max}" Style="{StaticResource V}"/>
              </Grid>
            </Border>
            <DataTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="R" Property="Background" Value="{DynamicResource Tip}"/></Trigger>
              <DataTrigger Binding="{Binding Head}" Value="True">
                <Setter TargetName="N" Property="Grid.ColumnSpan" Value="5"/><Setter TargetName="N" Property="FontWeight" Value="SemiBold"/>
                <Setter TargetName="N" Property="Foreground" Value="{DynamicResource AccentSoft}"/><Setter TargetName="R" Property="Background" Value="{DynamicResource Lit}"/>
                <Setter TargetName="R" Property="Margin" Value="0,8,4,3"/>
              </DataTrigger>
            </DataTemplate.Triggers>
          </DataTemplate>
          <DataTemplate x:Key="Pick">
            <Grid Margin="0,0,4,0">
              <Button x:Name="P" AutomationProperties.Name="{Binding Name}" ToolTip="{Binding Tip}" Cursor="Hand">
                <Button.Template><ControlTemplate TargetType="Button">
                  <Border x:Name="R" CornerRadius="5" Padding="8,4,8,5" Background="Transparent"><ContentPresenter/></Border>
                  <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="R" Property="Background" Value="{DynamicResource Raised}"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Button.Template>
                <Grid>
                  <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="90"/><ColumnDefinition Width="58"/></Grid.ColumnDefinitions>
                  <TextBlock Text="{Binding Name}" FontSize="12.5" Foreground="{DynamicResource Soft}" TextWrapping="Wrap" VerticalAlignment="Center"/>
                  <TextBlock Grid.Column="1" Style="{StaticResource V}"><Run Text="{Binding Now, Mode=OneWay}" FontSize="12.5" Foreground="{DynamicResource Text}"/><Run Text="{Binding Unit, Mode=OneWay}"/></TextBlock>
                  <TextBlock x:Name="A" Grid.Column="2" Text="{Binding Act}" Style="{StaticResource V}"/>
                </Grid>
              </Button>
              <TextBlock x:Name="H" Text="{Binding Name}" FontSize="12" FontWeight="SemiBold" Foreground="{DynamicResource AccentSoft}" Margin="8,9,8,3" TextTrimming="CharacterEllipsis" Visibility="Collapsed"/>
            </Grid>
            <DataTemplate.Triggers>
              <DataTrigger Binding="{Binding Act}" Value="Add"><Setter TargetName="A" Property="Foreground" Value="{DynamicResource Accent}"/></DataTrigger>
              <DataTrigger Binding="{Binding Head}" Value="True"><Setter TargetName="P" Property="Visibility" Value="Collapsed"/><Setter TargetName="H" Property="Visibility" Value="Visible"/></DataTrigger>
            </DataTemplate.Triggers>
          </DataTemplate>
        </ResourceDictionary>
        """;

    readonly Border _side = new() { Margin = new Thickness(8, 0, 0, 0) };
    /// A button to the right of the search box.
    public Button Side { set => _side.Child = value; }

    public AllData()
    {
        Resources = (ResourceDictionary)XamlReader.Parse(Look);
        MinHeight = 758; Margin = new Thickness(0, 0, 0, 8);
        _find = new() { FontSize = 13, Padding = new Thickness(8, 6, 8, 6), Background = Panel.CardBack, Foreground = Panel.Text, CaretBrush = Panel.Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) };
        System.Windows.Automation.AutomationProperties.SetName(_find, "Search readings");
        var hint = new TextBlock { Text = "Search, for example fan or voltage", FontSize = 13, Foreground = Panel.Dim, Margin = new Thickness(12, 7, 0, 0), IsHitTestVisible = false };
        _find.TextChanged += (_, _) => { hint.Visibility = _find.Text == "" ? Visibility.Visible : Visibility.Hidden; Rebuild(); };
        _count.Margin = new Thickness(0, 0, 12, 0); _count.IsHitTestVisible = false;
        var top = new DockPanel(); DockPanel.SetDock(_side, Dock.Right); top.Children.Add(_side); top.Children.Add(new Grid { Children = { _find, hint, _count } });

        // Two rows that work together: which part, then what kind of reading. Choosing the lit one again clears it.
        static Button Bubble(StackPanel row, string name, string? tip, Action go)
        {
            var b = new Button { Content = name, ToolTip = tip, FontSize = 12, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 4, 0), Template = Panel.Pill(), Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += (_, _) => go(); row.Children.Add(b); return b;
        }
        var parts = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var kinds = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 8) };
        for (int i = 0; i < _parts.Length; i++) { string part = i == 0 ? "" : Logic.Parts[i - 1]; _parts[i] = Bubble(parts, i == 0 ? "All" : part, PartTips[i], () => Filter(_part == part ? "" : part, Any(part, _kind) ? _kind : 0)); }
        for (int i = 0; i < Kinds.Length; i++) { var (name, type) = Kinds[i]; _kinds[i] = Bubble(kinds, name, i == 0 ? "Every kind of reading" : null, () => { uint k = _kind == type ? 0 : type; Filter(Any(_part, k) ? _part : "", k); }); }
        Paint();

        // Column titles stay put while the list scrolls under them.
        var heads = new Grid { Margin = new Thickness(8, 0, 22, 5) };
        string[] h = { "Reading", "Now", "Lowest", "Average", "Highest" };
        for (int i = 0; i < 5; i++)
        {
            heads.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(i == 1 ? 76 : 62) });
            var t = new TextBlock { Text = h[i], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Panel.Text, TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right, ToolTip = i < 2 ? null : "Since HWiNFO64 was opened, or since you last chose Reset Readings." };
            Grid.SetColumn(t, i); heads.Children.Add(t);
        }
        var rule = new Border { Height = 1, Background = Panel.Line };
        var pick = new DegreePick { Margin = new Thickness(0, 5, 0, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Right }; var second = new Grid { Children = { kinds, pick } };
        foreach (var e in new UIElement[] { top, parts, second, heads, rule }) { SetDock(e, Dock.Top); Children.Add(e); }

        _list = List(_items, "Cell");
        BuildEditor(); SetDock(_editor, Dock.Top); Children.Add(_editor);
        Children.Add(_list);
    }

    public System.Windows.Controls.ListBox List(ObservableCollection<Item> items, string look)
    {
        var list = new System.Windows.Controls.ListBox
        {
            Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), ItemsSource = items,
            ItemTemplate = (DataTemplate)Resources[look], ItemContainerStyle = (Style)Resources["Row"], HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Visible);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
        return list;
    }

    void Paint()
    {
        // Faded: nothing there together with the other row's choice.
        static void Look(Button b, bool on, bool any) { b.Background = on ? Panel.Raised : Panel.CardBack; b.Foreground = on ? Panel.Text : Panel.Dim; b.Opacity = any ? 1 : 0.45; }
        for (int i = 0; i < Kinds.Length; i++) Look(_kinds[i], Kinds[i].type == _kind, Any(_part, Kinds[i].type));
        for (int i = 0; i < _parts.Length; i++) { string part = i == 0 ? "" : Logic.Parts[i - 1]; Look(_parts[i], part == _part, Any(part, _kind)); }
    }

    void Filter(string part, uint kind) { _filtered = false; _part = part; _kind = kind; Rebuild(); if (_items.Count > 0) _list.ScrollIntoView(_items[0]); }

    /// Developer check: presses a bubble by its name.
    public void Press(string name) => (_parts.Concat(_kinds).First(b => (string)b.Content == name)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    public void Search(string text) => _find.Text = text;

    /// Scrolls to the first section a card is about, or shows one kind of reading. False if this PC has no such section.
    public bool GoTo(string card)
    {
        if (_raw.Count == 0) { _goto = card; return true; } // as soon as there is something to show
        _goto = null; _part = ""; _kind = card == "Temperature" ? 1u : 0u; _find.Text = ""; Rebuild();
        _filtered = _kind != 0; UpdateLayout();
        if (_filtered) { if (_items.Count > 0) _list.ScrollIntoView(_items[0]); return true; }
        string sensor = SectionOf(card); if (sensor == "") return false;
        var head = _items.LastOrDefault(i => i.Head && i.Name == sensor);
        if (head == null) { Show(sensor); return true; } // hidden from the list: searching still finds it
        if (FindScroll(_list) is not { } view) return true;
        view.ScrollToEnd(); _list.UpdateLayout(); _list.ScrollIntoView(head); _list.UpdateLayout(); // from below, so it lands at the top
        if (_list.ItemContainerGenerator.ContainerFromItem(head) is FrameworkElement at) { view.ScrollToVerticalOffset(view.VerticalOffset + at.TranslatePoint(new System.Windows.Point(), view).Y); _list.UpdateLayout(); }
        return true;
    }
    string? _goto; bool _filtered;

    string SectionOf(string card)
    {
        string First(Func<string, bool> f) => _layout.Sort("Sections", Sensors()).FirstOrDefault(f) ?? "";
        return card switch
        {
            "CPU" => First(s => s.StartsWith("CPU [", StringComparison.Ordinal)),
            "GPU" => MainGpu() ?? "",
            "Memory" => _raw.FirstOrDefault(r => r.Label == "Physical Memory Used").Sensor ?? "",
            "Drives" => First(s => s.StartsWith("Drive:", StringComparison.Ordinal) || s.StartsWith("S.M.A.R.T.", StringComparison.Ordinal)),
            "Network" => First(s => s.StartsWith("Network:", StringComparison.Ordinal)),
            _ => First(s => s.Contains("PresentMon"))
        };
    }

    static ScrollViewer? FindScroll(DependencyObject at)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(at, i);
            if ((c as ScrollViewer ?? FindScroll(c)) is { } v) return v;
        }
        return null;
    }

    /// Shows the readings a card is about. The search goes away again when the user leaves, unless they changed it.
    public void Show(string words) { _kind = 0; _part = ""; if (_find.Text == words) Rebuild(); else _find.Text = words; _shown = words; }
    public void Leave() { if (_shown != null && _find.Text == _shown) _find.Text = ""; _shown = null; if (_filtered && _kind == 1) { _kind = 0; Rebuild(); } _filtered = false; _goto = null; }
    string? _shown;

    public void Update(IReadOnlyList<Raw> raw)
    {
        _raw = raw;
        // Rebuilding would lose the scroll position, so only do it when the set of sensors changes.
        string shape = raw.Count + "|" + string.Join("|", raw.Select(r => r.Sensor).Distinct());
        if (shape != _shape) { _shape = shape; Rebuild(); if (_editing) Fill(); Reshaped?.Invoke(); if (_goto is { } card) GoTo(card); } else Refresh();
    }

    // ---- customizing ----

    static readonly List<string> Names = Main.Select(m => m.name).Distinct().ToList();
    List<string> Sensors() => _raw.Select(r => r.Sensor).Distinct().ToList();
    Layout _layout = new();
    readonly ChipFlow _tops = new(), _sections = new();
    ScrollViewer _editor = null!;
    bool _editing;
    public ChipFlow Tops => _tops;
    public ChipFlow Sections => _sections;
    public event Action? Changed;

    void BuildEditor()
    {
        Border Box(string title, params UIElement[] rest) => new()
        {
            Background = Panel.CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 10, 13, 4), Margin = new Thickness(0, 0, 4, 8),
            Child = Stack(rest.Prepend(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Panel.Text, Margin = new Thickness(0, 0, 0, 8) }))
        };
        static StackPanel Stack(IEnumerable<UIElement> all) { var s = new StackPanel(); foreach (var e in all) s.Children.Add(e); return s; }

        _open = Picker.Opener("+ Add to Highlights", () => Pick(_pickBox.Visibility != Visibility.Visible));
        _picker = new Picker(this, 330, InHighlights, Toggle);
        _pickBox = Box("Add a Reading", _picker); _pickBox.Visibility = Visibility.Collapsed;
        _sectionBox = Box("Sections", _sections);
        _editor = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, Content = new StackPanel { Children = { Box("Highlights", _tops, _open), _pickBox, _sectionBox } } };
        foreach (var n in Names) _tops.Add(n, n);
        _tops.Editing = _sections.Editing = true; _tops.Changed += () => Changed?.Invoke(); _sections.Changed += () => Changed?.Invoke();
    }

    // The list for adding any reading to Highlights. It takes the place of the sections while open.
    Picker _picker = null!;
    Button _open = null!;
    Border _pickBox = null!, _sectionBox = null!;
    public IReadOnlyList<Raw> Raw => _raw;
    /// Reshaped: the set of readings changed. Refreshed: only their values did.
    public event Action? Reshaped, Refreshed;

    public void Pick(bool on)
    {
        _pickBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed; _sectionBox.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        Picker.Show(_open, on);
    }

    bool InHighlights(int i) => _tops.Pieces.Any(p => p.On && p.Id == IdOf(_raw[i])) || BuiltIn().Any(b => b.Value == i && _tops.Pieces.Any(p => p.On && p.Id == b.Key));

    /// Adds a reading to Highlights, or takes it out again.
    void Toggle(int i)
    {
        string id = IdOf(_raw[i]); string? built = BuiltIn().Where(b => b.Value == i).Select(b => b.Key).FirstOrDefault();
        if (_tops.Pieces.FirstOrDefault(p => p.Id == id) is { } mine) _tops.Remove(mine);
        else if (built != null) _tops.Flip(_tops.Pieces.First(p => p.Id == built)); // it already has a place, so only switch it
        else { _tops.Add(id, NameOf(id), true); Changed?.Invoke(); }
    }

    /// Developer check.
    public void Press(string search, string name) { Pick(true); UpdateLayout(); _picker.Press(search, name); }

    /// HWiNFO's names for running totals don't say what period they cover, so these get clearer ones.
    static readonly Dictionary<string, (string name, string tip)> Clearer = new()
    {
        ["Total Host Writes"] = ("Lifetime Writes", "Everything written to this drive since it was new, not just today. Tens of TB is normal; most 1 to 2 TB drives are rated for hundreds."),
        ["Total Host Reads"] = ("Lifetime Reads", "Everything read from this drive since it was new, not just today. Reading causes next to no wear."),
        ["Drive Remaining Life"] = ("Drive Life Left", "The drive's own estimate of how much of its rated life is left. 100% is new."),
        ["Write Total"] = ("Written Since PC Started", "Everything written to this drive since the PC last started."),
        ["Read Total"] = ("Read Since PC Started", "Everything read from this drive since the PC last started."),
        ["Total DL"] = ("Downloaded Since PC Started", "Everything this adapter has received since the PC last started."),
        ["Total UP"] = ("Uploaded Since PC Started", "Everything this adapter has sent since the PC last started."),
    };
    public static string Say(string label) => Clearer.TryGetValue(label, out var c) ? c.name : label;
    public static string Explain(string label, string otherwise) => Clearer.TryGetValue(label, out var c) ? c.tip : otherwise;

    public static string IdOf(Raw r) => Layout.ReadingId(r.Type, r.Label, r.Sensor);

    /// The reading's own name, with its device when several devices have one called the same.
    public string NameOf(string id)
    {
        var a = id.Split('|', 3); if (a.Length < 3) return id;
        return _raw.Any(r => r.Label == a[1] && r.Sensor != a[2]) ? $"{Say(a[1])}, {Layout.ShortSensor(a[2])}" : Say(a[1]);
    }

    public static bool Matches(Raw r, string[] words)
    {
        // HWiNFO names some fans just "CPU" or "Chassis", so the kind of reading counts as part of the name.
        string kind = r.Type switch { 1 => "temperature", 2 => "voltage", 3 => "fan", 4 => "current", 5 => "power", 6 => "clock speed", 7 => "usage load", _ => "" };
        string text = $"{r.Label} {Say(r.Label)} {r.Sensor} {r.Unit} {kind}";
        return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    /// Swaps the list for labels that can be dragged around.
    public void Customize(bool on)
    {
        _editing = on; if (on) Fill(); else Pick(false);
        foreach (UIElement e in Children) e.Visibility = (e == _editor) == on ? Visibility.Visible : Visibility.Collapsed;
    }

    void Fill()
    {
        var now = Sensors();
        foreach (var n in now) if (_sections.Pieces.All(p => p.Id != n)) _sections.Add(n, n);
        foreach (var p in _sections.Pieces) p.Here = now.Contains(p.Id);
        foreach (var p in _tops.Pieces) p.Here = _raw.Any(r => Main.Any(m => m.name == p.Id && r.Sensor.Contains(m.sensor) && (m.label.EndsWith("ore 0 Clock") ? r.Label.StartsWith(m.label) : r.Label == m.label)));
        foreach (var p in _tops.Pieces.Where(p => p.Extra && !_layout.Added.Contains(p.Id)).ToList()) _tops.Take(p);
        var ids = new HashSet<string>(_raw.Select(IdOf));
        foreach (var id in _layout.Added) if (_tops.Pieces.All(p => p.Id != id)) _tops.Add(id, NameOf(id), true);
        foreach (var p in _tops.Pieces) if (p.Extra) p.Here = ids.Contains(p.Id);
        _tops.Apply(_layout.Sort("Highlights", AllTops()), n => _layout.IsOn("Highlights/" + n));
        _sections.Apply(_layout.Sort("Sections", now), n => _layout.IsOn("Sections/" + n));
    }

    public void Arrange(Layout l) { _layout = l; Rebuild(); if (_editing) { Fill(); _picker.Mark(); } }
    List<string> AllTops() => Names.Concat(_layout.Added).ToList();

    /// Adds this tab's part of the layout. Until it has been opened for editing, or while HWiNFO is off, the saved part is passed on as it was.
    public void Take(Layout to)
    {
        to.Added = !_editing || _raw.Count == 0 ? _layout.Added : _tops.Pieces.Where(p => p.Extra).Select(p => p.Id).ToList();
        foreach (var (group, f, standard) in new[] { ("Highlights", _tops, Names.Concat(to.Added).ToList()), ("Sections", _sections, Sensors()) })
        {
            if (!_editing || _raw.Count == 0)
            {
                if (_layout.Order.TryGetValue(group, out var o)) to.Order[group] = o;
                to.Off.AddRange(_layout.Off.Where(x => x.StartsWith(group + "/"))); continue;
            }
            var now = f.Pieces.Select(p => p.Id).ToList();
            if (!now.Where(standard.Contains).SequenceEqual(standard)) to.Order[group] = now;
            foreach (var p in f.Pieces) if (!p.On) to.Off.Add(group + "/" + p.Id);
        }
    }

    void Refresh() { foreach (var (item, i) in _map) item.Set(_raw[i]); Refreshed?.Invoke(); }

    string? MainGpu() => _raw.Where(r => DataHUD.Sensors.IsGpu(r.Sensor)).GroupBy(r => r.Sensor).OrderByDescending(g => (g.Key.StartsWith("dGPU") ? 10 : 0) + g.Count(r => r.Label.StartsWith("GPU Fan") || r.Label == "GPU Hot Spot Temperature")).FirstOrDefault()?.Key;

    /// Which reading each built-in highlight stands for on this PC.
    Dictionary<string, int> BuiltIn()
    {
        var have = new Dictionary<string, int>(); // several labels can stand for one reading; the first found wins
        // With two graphics chips, the one with a fan or hot spot sensor is the real card.
        string card = MainGpu() ?? "\0";
        foreach (var m in Main)
            for (int i = 0; i < _raw.Count && !have.ContainsKey(m.name); i++)
            {
                var r = _raw[i];
                bool label = m.label.EndsWith("ore 0 Clock") ? r.Label.StartsWith(m.label) : r.Label == m.label;
                if (label && (m.sensor == "GPU" ? r.Sensor == card : r.Sensor.Contains(m.sensor)) && !(m.name is "CPU Fan" or "Case Fan" && r.Now <= 0) && (m.unit == "" || r.Unit == m.unit)) have[m.name] = i;
            }
        return have;
    }

    void Rebuild()
    {
        _items.Clear(); _map.Clear(); Paint();
        void Add(string name, string tip, int i) { var it = new Item { Name = name, Tip = tip }; it.Set(_raw[i]); _items.Add(it); _map.Add((it, i)); }
        var words = _find.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 && _kind == 0 && _raw.Count > 0)
        {
            var head = new Item { Name = "Highlights", Head = true }; _items.Add(head);
            var built = BuiltIn();
            foreach (var id in _layout.Sort("Highlights", AllTops()).Where(n => _layout.IsOn("Highlights/" + n)))
            {
                int i = built.TryGetValue(id, out int b) ? b : id[0] == '+' ? Enumerable.Range(0, _raw.Count).FirstOrDefault(k => IdOf(_raw[k]) == id, -1) : -1;
                if (i >= 0 && InPart(_raw[i], _part)) Add(id[0] == '+' ? NameOf(id) : id, Explain(_raw[i].Label, $"{_raw[i].Label}, from {_raw[i].Sensor}"), i);
            }
            if (_items[^1] == head && _part != "") _items.Remove(head);
        }
        string group = "\0"; int shown = 0;
        // Hidden sections only stay out of the plain list; searching and filtering still find them.
        bool plain = words.Length == 0 && _kind == 0 && _part == "";
        var bySensor = Enumerable.Range(0, _raw.Count).ToLookup(i => _raw[i].Sensor);
        foreach (int i in _layout.Sort("Sections", Sensors()).Where(n => !plain || _layout.IsOn("Sections/" + n)).SelectMany(n => bySensor[n]))
        {
            var r = _raw[i];
            if (_kind != 0 && r.Type != _kind || !InPart(r, _part)) continue;
            if (!Matches(r, words)) continue;
            if (r.Sensor != group) { group = r.Sensor; _items.Add(new Item { Name = group, Head = true }); }
            Add(Say(r.Label), Explain(r.Label, r.Label), i); shown++;
        }
        _count.Text = _raw.Count == 0 ? "No Data" : $"{shown} Readings";
    }
}
