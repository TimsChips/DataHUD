using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// Something that scrolls, so it takes the height it is given instead of asking for its own.
public interface IScrolls { void Dress(ResourceDictionary from); void Press(string column); }

public abstract class LiveList : DockPanel, IScrolls { public abstract void Dress(ResourceDictionary from); public abstract void Press(string column); /** The panel closed a while ago: the rows go, and come back when the list shows again. */ public abstract void LetGo(); public abstract int Rows { get; } }

/// Rows that change every second. Click a title to sort by it, again to turn the order around; it scrolls when there is more.
public class LiveList<T> : LiveList where T : class
{
    public sealed record Column(string Name, double Width, string Tip, Func<T, IComparable> By, Func<T, string> Say, bool Quiet = false, Func<T, string>? Lead = null); // Lead: a sign in front of the text
    /// Lists whose rows can lie inside another one, with a picture. Picture gives the program to show, or null for a row that goes without.
    protected virtual int Depth(T it) => 0; protected bool Pictured { get; } protected virtual (string Name, long Id)? Picture(T it) => null;
    /// What a row says when it is pointed at, and whether its name goes on a second line rather than being cut.
    protected virtual string? Help(T it) => null; protected virtual bool Whole(T it) => false;

    /// Rows are kept and refilled, so the list stays where it was scrolled to.
    sealed class Slot(LiveList<T> on) : INotifyPropertyChanged
    {
        (string Name, long Id)? _of;
        // Asked only for rows that are drawn, because the list makes no others.
        public System.Windows.Media.ImageSource? Icon => _of is { } o ? WindowsParts.Signed(o.Name) ? Icons.Part(o.Name) : Icons.Of(o.Name, o.Id, on._dots) ?? Icons.Sign : null;
        public Thickness Indent { get; private set; }
        public void Look() { if (_of != null) PropertyChanged?.Invoke(this, new("Icon")); }
        T? _it; string[] _cells = Array.Empty<string>();
        public string this[int i] => i < _cells.Length ? _cells[i] : "";
        public event PropertyChangedEventHandler? PropertyChanged;
        public T? It => _it; public string Lead { get; private set; } = ""; public string? Help { get; private set; } public TextWrapping Wrap { get; private set; } = TextWrapping.NoWrap;
        public void Set(T it, Column[] by) { if (it.Equals(_it)) return; _it = it; _cells = by.Select(c => c.Say(it)).ToArray(); Lead = by[0].Lead?.Invoke(it) ?? ""; PropertyChanged?.Invoke(this, new("Item[]")); PropertyChanged?.Invoke(this, new("Lead"));
            var help = on.Help(it); if (help != Help) { Help = help; PropertyChanged?.Invoke(this, new("Help")); } var wrap = on.Whole(it) ? TextWrapping.Wrap : TextWrapping.NoWrap; if (wrap != Wrap) { Wrap = wrap; PropertyChanged?.Invoke(this, new("Wrap")); }
            if (!on.Pictured) return;
            var indent = new Thickness(14 * on.Depth(it), 0, 0, 0); if (indent != Indent) { Indent = indent; PropertyChanged?.Invoke(this, new("Indent")); }
            var now = on.Picture(it); if (now?.Name == _of?.Name) return; _of = now; PropertyChanged?.Invoke(this, new("Icon")); }
    }

    readonly Column[] _columns; readonly Button[] _heads; readonly ObservableCollection<Slot> _slots = new(); readonly System.Windows.Controls.ListBox _list;
    int _sort, _dots = 16; bool _up; IReadOnlyList<T> _all = Array.Empty<T>();

    public LiveList(Column[] columns, int sort, bool pictured = false)
    {
        Pictured = pictured;
        _columns = columns; _sort = sort; _heads = new Button[columns.Length]; var heads = new Grid { Margin = new Thickness(8, 0, 22, 5) };
        for (int i = 0; i < columns.Length; i++)
        {
            int n = i; var c = columns[i]; heads.ColumnDefinitions.Add(new ColumnDefinition { Width = c.Width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(c.Width) });
            var b = _heads[i] = new Button { FontSize = 12, FontWeight = FontWeights.SemiBold, Background = System.Windows.Media.Brushes.Transparent, Template = Panel.Pill(), Padding = new Thickness(c.Lead != null ? Pictured ? 37 : 15 : 0, 3, 0, 3), HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = c.Tip + " Click to sort." };
            b.Click += (_, _) => { if (_sort == n) _up = !_up; else { _sort = n; _up = n == 0 || c.Quiet && c.Width < 70; } Mark(); Fill(); _list!.ScrollIntoView(_slots.FirstOrDefault()); }; Grid.SetColumn(b, i); heads.Children.Add(b);
        }
        Mark(); var rule = new Border { Height = 1, Background = Panel.Line }; foreach (var e in new UIElement[] { heads, rule }) { SetDock(e, Dock.Top); Children.Add(e); }
        _list = new System.Windows.Controls.ListBox { Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), ItemsSource = _slots, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled); ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Visible); VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling); VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel); Children.Add(_list);
        _list.MouseRightButtonUp += (_, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is Slot { It: { } it }) { e.Handled = true; Ask(it); } };
        IsVisibleChanged += (_, _) => Back(); if (Pictured) Icons.Ready.On(this, () => { if (IsVisible) foreach (var s in _slots) s.Look(); });
        _list.PreviewMouseLeftButtonUp += (_, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is Slot { It: { } it }) Clicked(it); };
    }

    /// Row looks and the scroll bar are shared with All Data.
    public override void Dress(ResourceDictionary from)
    {
        Resources = from; _list.ItemContainerStyle = (Style)from["Row"];
        string cells = string.Concat(_columns.Select((c, i) => $"<TextBlock Grid.Column=\"{i}\"{(i > 0 ? $" Width=\"{c.Width.ToString(CultureInfo.InvariantCulture)}\" Height=\"17\"" : "")} Text=\"{{Binding [{i}]}}\" FontSize=\"12.5\" VerticalAlignment=\"Center\" TextTrimming=\"CharacterEllipsis\"{(i == 0 ? " TextWrapping=\"{Binding Wrap}\"" : "")} Foreground=\"{{DynamicResource {(c.Quiet ? "Dim" : i == 0 ? "Soft" : "Text")}}}\" TextAlignment=\"{(i == 0 ? "Left" : "Right")}\"/>"));
        if (_columns[0].Lead != null) cells = cells.Replace("<TextBlock Grid.Column=\"0\"", "<TextBlock Text=\"{Binding Lead}\" FontSize=\"11\" Foreground=\"{DynamicResource Dim}\" VerticalAlignment=\"Center\"/><TextBlock Grid.Column=\"0\" Margin=\"15,0,0,0\"");
        if (Pictured)
        {
            int end = cells.IndexOf("<TextBlock Grid.Column=\"1\"", StringComparison.Ordinal); string name = "<TextBlock Text=\"{Binding [0]}\" FontSize=\"12.5\" VerticalAlignment=\"Center\" TextTrimming=\"CharacterEllipsis\" TextWrapping=\"{Binding Wrap}\" Foreground=\"{DynamicResource Soft}\"/>";
            cells = "<DockPanel Margin=\"{Binding Indent}\"><TextBlock Width=\"15\" Text=\"{Binding Lead}\" FontSize=\"11\" Foreground=\"{DynamicResource Dim}\" VerticalAlignment=\"Center\"/><Image Width=\"16\" Height=\"16\" Margin=\"0,-1,6,-1\" VerticalAlignment=\"Center\" Source=\"{Binding Icon}\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" + name + "</DockPanel>" + cells[end..];
        }
        string cols = string.Concat(_columns.Select(c => $"<ColumnDefinition Width=\"{(c.Width == 0 ? "*" : c.Width.ToString(CultureInfo.InvariantCulture))}\"/>"));
        _list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse($"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Border x:Name=\"R\" CornerRadius=\"5\" Padding=\"8,3,8,4\" Margin=\"0,0,4,0\" Background=\"Transparent\" ToolTip=\"{{Binding Help}}\"><Grid><Grid.ColumnDefinitions>{cols}</Grid.ColumnDefinitions>{cells}</Grid></Border><DataTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"R\" Property=\"Background\" Value=\"{{DynamicResource Tip}}\"/></Trigger></DataTemplate.Triggers></DataTemplate>");
    }

    void Mark() { for (int i = 0; i < _heads.Length; i++) { _heads[i].Content = _columns[i].Name + (i == _sort ? _up ? " ↑" : " ↓" : ""); _heads[i].Foreground = i == _sort ? Panel.Text : Panel.Dim; } }
    public void Show(IReadOnlyList<T> all) { if (ReferenceEquals(all, _all)) return; _all = all; if (Pictured) _dots = Icons.Pixels(this, 16); Fill(); }

    /// Developer check: sorts by a column.
    public override void Press(string column) => _heads[Array.FindIndex(_columns, c => c.Name.StartsWith(column, StringComparison.Ordinal))].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    protected virtual List<T> Pick(IReadOnlyList<T> all, Func<T, IComparable> by, bool up) => (up ? all.OrderBy(by) : all.OrderByDescending(by)).ThenBy(_columns[0].By).ToList();
    protected virtual void Shown(int some, int all) { }
    protected virtual void Ask(T it) { } // right-clicked
    protected virtual void Clicked(T it) { }
    /// Developer check: a click on a row, the way the mouse does it.
    protected void Click(Func<T, bool> which)
    {
        var slot = _slots.FirstOrDefault(s => s.It is { } it && which(it)); if (slot == null) return; _list.ScrollIntoView(slot); _list.UpdateLayout();
        if (_list.ItemContainerGenerator.ContainerFromItem(slot) is UIElement row) row.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.InputManager.Current.PrimaryMouseDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseUpEvent, Source = row });
    }
    double? _was; public override int Rows => _slots.Count;
    public override void LetGo() { if (IsVisible || _slots.Count == 0) return; _was = AllData.FindScroll(_list)?.VerticalOffset ?? 0; _slots.Clear(); }
    void Back() { if (!IsVisible || _was is not { } at) return; _was = null; Fill(); if (at > 0) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => AllData.FindScroll(_list)?.ScrollToVerticalOffset(at)); }
    protected IReadOnlyList<T> Everything => _all;
    protected void Fill()
    {
        if (_was != null) return; // nobody looks
        var now = Pick(_all, _columns[_sort].By, _up); Shown(now.Count, _all.Count);
        while (_slots.Count > now.Count) _slots.RemoveAt(_slots.Count - 1);
        for (int i = 0; i < now.Count; i++) { if (i == _slots.Count) _slots.Add(new Slot(this)); _slots[i].Set(now[i], _columns); }
    }
}

/// Every running process. The Processes tab shows all columns, a search box and apps with what they started; other tabs show the few that fit their subject.
public sealed class ProcList : LiveList<Proc>
{
    protected override int Depth(Proc p) => p.Depth;
    protected override string? Help(Proc p) => WindowsParts.Help(p.Name); protected override bool Whole(Proc p) => WindowsParts.IsPacked(p.Name);
    /// Each process of a program that is opened goes without: they would all be the same.
    protected override (string, long)? Picture(Proc p) => p.Depth > 0 && p.Key == "" ? null : (p.Name, p.Id);
    static double Slim(string column, double width) => column switch { "PID" => 50, "CPU" or "GPU" => 54, "Memory" => 70, "VRAM" => 66, "I/O MB/s" => 64, "Threads" => 60, "Priority" => 86, _ => width }; // room for the names
    static string Gb(double g) => g >= 1 ? $"{g:0.0}\u2009GB" : $"{g * 1024:0}\u2009MB";
    static readonly Column[] Every =
    {
        new("Process", 0, "The program's file name, and how many processes it has. Click one with an arrow to see what is inside.", p => WindowsParts.Title(p.Name).ToLowerInvariant(), p => (p.Fold == Fold.Inside ? "\u2003" : "") + WindowsParts.Title(p.Name) + (p.Count > 1 ? $" ({p.Count})" : ""), false, p => p.Count < 2 ? "" : p.Fold == Fold.Open ? "▾" : "▸"), new("PID", 56, "The number Windows gives this process while it runs.", p => p.Id, p => p.Count > 1 ? "–" : p.Id.ToString(), true), new("CPU", 58, "Share of the whole processor.", p => p.Cpu, p => p.Cpu < 0.05 ? "–" : $"{p.Cpu:0.0}%"),
        new("Memory", 76, "Its own memory that is in RAM now, without the parts it shares. Task Manager shows this one too.", p => p.Memory, p => Gb(p.Memory)), new("Committed", 76, "Memory that Windows has promised to it. Part of it can be in the page file or not used yet, so all apps together can have more than your RAM.", p => p.Committed, p => Gb(p.Committed)), new("Working Set", 76, "Its memory that is in RAM now, shared parts included. For a whole app, those parts are counted once per process.", p => p.InRam, p => Gb(p.InRam)), new("GPU", 58, "Share of the part of the graphics card it uses most. The rows don't add up to the card's load. \"2nd\" means it works on this PC's other graphics chip.", p => p.Gpu + Side(p) / 1000, p => Side(p) >= 0.5 && p.Gpu < 0.5 ? $"2nd {Side(p):0}%" : p.Gpu < 0.05 ? "–" : $"{p.Gpu:0.0}%"), new("VRAM", 70, "Memory on the graphics card.", p => p.Vram, p => p.Vram < 0.001 ? "–" : Gb(p.Vram)),
        new("I/O MB/s", 66, "Everything it reads and writes: files, network and traffic between programs. Not only the disk, so it can be far more than your drives do.", p => p.Io, p => p.Io < 0.05 ? "–" : $"{p.Io:0.0}"), new("Threads", 62, "Pieces of work it can do at the same time.", p => p.Threads, p => p.Threads.ToString("#,0")), new("Handles", 66, "Files, windows and other things it holds open. A number that keeps growing can be a leak.", p => p.Handles, p => p.Handles.ToString("#,0")), new("Priority", 92, "Who goes first when the processor is full.", p => p.Priority, p => p.Priority < 0 ? "Mixed" : DeepReader.Priority(p.Priority), true)
    };
    readonly System.Windows.Controls.TextBox? _find; readonly TextBlock _count = Panel.T("", 11.5, Panel.Dim);

    public ProcList() : this(Every.Where(c => c.Name is not ("Working Set" or "Committed")).Select(c => c.Name).ToArray(), 2, true, 0) { Margin = new Thickness(0, 0, 0, 8); Visibility = Visibility.Hidden; }
    public ProcList(string[] columns, int sort, bool search, double width) : base(columns.Select(n => Every.First(c => c.Name == n)).Select(c => search ? c with { Width = Slim(c.Name, c.Width) } : width > 0 && c.Width > 57 ? c with { Width = width } : c).ToArray(), sort, search)
    {
        Regrouped.On(this, Fill); if (!search) return;
        _find = new() { FontSize = 13, Padding = new Thickness(8, 6, 8, 6), Background = Panel.CardBack, Foreground = Panel.Text, CaretBrush = Panel.Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) }; System.Windows.Automation.AutomationProperties.SetName(_find, "Search processes");
        var hint = new TextBlock { Text = "Search, for example chrome or a PID", FontSize = 13, Foreground = Panel.Dim, Margin = new Thickness(12, 7, 0, 0), IsHitTestVisible = false }; _count.HorizontalAlignment = HorizontalAlignment.Right; _count.Margin = new Thickness(0, 0, 12, 0); _count.IsHitTestVisible = false;
        _find.TextChanged += (_, _) => { hint.Visibility = _find.Text == "" ? Visibility.Visible : Visibility.Hidden; _shut.Clear(); Fill(); };
        var group = Toggle("One row per app with everything it started, much like Task Manager, or a row for each process."); group.Margin = new Thickness(8, 0, 0, 0); SetDock(group, Dock.Right); var top = new DockPanel { Children = { group, new Grid { Children = { _find, hint, _count } } }, Margin = new Thickness(0, 0, 0, 8) }; SetDock(top, Dock.Top); Children.Insert(0, top);
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) }; SetDock(row, Dock.Top); Children.Insert(1, row);
        foreach (var (name, kind, tip) in Kinds)
        {
            var b = new Button { Content = name, ToolTip = tip, FontSize = 12, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 4, 0), Template = Panel.Pill(), Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += (_, _) => { _only = _only == kind ? null : kind; Paint(); Fill(); }; row.Children.Add(b); _kinds.Add((b, kind));
        }
        Paint(); void Paint() { foreach (var (b, kind) in _kinds) { b.Background = _only == kind ? Panel.Raised : System.Windows.Media.Brushes.Transparent; b.Foreground = _only == kind ? Panel.Text : Panel.Dim; } }
    }

    static readonly (string, AppKind?, string)[] Kinds = { ("All", null, "Everything that runs"), ("Apps", AppKind.App, "Programs with a window open, and what they started"), ("Background", AppKind.Background, "Programs without a window"), ("Windows", AppKind.Windows, "The core of Windows itself") };
    readonly List<(Button, AppKind?)> _kinds = new(); AppKind? _only;
    /// Developer check: chooses a section, types a search, or clicks the row with this name.
    public void Choose(string kind) => _kinds.First(k => (string)k.Item1.Content == kind).Item1.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    public void Find(string text) => _find!.Text = text;
    public void Unfold(string name) => Click(p => p.Count > 1 && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Fold != Fold.Open);

    static bool _grouped = true; static readonly Signal Regrouped = new(); public static Action<bool>? GroupChosen;
    /// One row per app with its totals, or one per process. All lists follow the same choice.
    public static bool Grouped { get => _grouped; set { if (_grouped == value) return; _grouped = value; Regrouped.Fire(); } }
    public static Button Toggle(string tip = "One row per program with the total of its processes, or a row for each process.")
    {
        var b = new Button { Content = "Group by App", FontSize = 11, Padding = new Thickness(9, 2, 9, 3), VerticalAlignment = VerticalAlignment.Center, Template = Panel.Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tip };
        void Mark() { b.Background = _grouped ? Panel.Raised : System.Windows.Media.Brushes.Transparent; b.Foreground = _grouped ? Panel.Text : Panel.Dim; }
        Mark(); Regrouped.On(b, Mark); b.Click += (_, _) => { Grouped = !Grouped; GroupChosen?.Invoke(Grouped); }; return b;
    }

    /// Adds up the processes with the same name.
    public static List<Proc> Group(IEnumerable<Proc> all) => all.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g =>
    {
        var l = g.ToList(); return Total(l, l.MaxBy(p => p.Memory)!);
    }).ToList();

    /// Several processes as one, under the name of "big".
    public static Proc Total(List<Proc> l, Proc big) => l.Count == 1 ? l[0] :
        new Proc(big.Id, big.Name, l.Sum(p => p.Cpu), l.Sum(p => p.Memory), l.Sum(p => p.Committed), l.Sum(p => p.InRam), Busiest(l), l.Sum(p => p.Vram), l.Sum(p => p.Io), l.Sum(p => p.Threads), l.Sum(p => p.Handles), l.All(p => p.Priority == big.Priority) ? big.Priority : -1, l.Count, Born: big.Born, App: big.App, Kind: big.Kind);

    /// The part of the graphics card an app uses most: its processes add up within one part, never across parts.
    static double Busiest(List<Proc> l) => Math.Min(100, l.SelectMany(p => p.Engines ?? new Dictionary<string, double> { [""] = p.Gpu }).Where(e => Chips.IsMain(e.Key)).GroupBy(e => e.Key).Select(g => g.Sum(e => e.Value)).DefaultIfEmpty(0).Max());
    /// The same for another graphics chip.
    static double Side(Proc p) => p.Engines == null ? 0 : Math.Min(100, p.Engines.Where(e => !Chips.IsMain(e.Key)).Select(e => e.Value).DefaultIfEmpty(0).Max());

    /// Where a process was started from. Null when Windows keeps that to itself, or when the process has ended and its number belongs to another one.
    public static string? FileOf(Proc p) => AppMonitor.PathOf(p.Id) is { } f && System.IO.Path.GetFileNameWithoutExtension(f).Equals(p.Name, StringComparison.OrdinalIgnoreCase) ? f : null;
    public static string SearchFor(Proc p) => "https://www.google.com/search?q=" + Uri.EscapeDataString(WindowsParts.IsPacked(p.Name) ? WindowsParts.Packed : $"{p.Name} Windows process");

    readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase), _shut = new(StringComparer.OrdinalIgnoreCase); (int Apps, int Processes) _found;
    protected override void Clicked(Proc p) { if (p.Count < 2) return; string key = p.Key == "" ? p.Name : p.Key; if (p.Fold == Fold.Open) { _open.Remove(key); _shut.Add(key); } else { _open.Add(key); _shut.Remove(key); } Fill(); }
    /// Developer check: opens the first app with several processes.
    public void OpenBiggest() { Click(p => p.Count > 1); }

    protected override void Ask(Proc p)
    {
        if (Window.GetWindow(this) is not Panel panel) return; if (WindowsParts.IsPacked(p.Name)) { panel.ShowMenu(("Search Online", () => Panel.Go(SearchFor(p)))); return; } // no file, and nothing to do about it in Task Manager
        string? file = FileOf(p); panel.ShowMenu(("Open File Location", file == null ? null : () => Panel.Go("explorer.exe", $"/select,\"{file}\"")), ("Search Online", () => Panel.Go(SearchFor(p))), ("Open Task Manager", () => Panel.Go("taskmgr.exe")));
    }

    public static List<Proc> Pick(IReadOnlyList<Proc> all, string find, Func<Proc, IComparable> by, bool up)
    {
        find = find.Trim(); var some = all.Where(p => find == "" || WindowsParts.Named(p.Name, find) || p.Id.ToString() == find); // equal ones keep still, by PID
        return (up ? some.OrderBy(by) : some.OrderByDescending(by)).ThenBy(p => p.Id).ToList();
    }
    protected override List<Proc> Pick(IReadOnlyList<Proc> all, Func<Proc, IComparable> by, bool up) => _find == null ? Grouped ? Unfold(all, _open, "", by, up, out _found) : Pick(all, "", by, up) :
        Grouped ? AppTree.Nest(all, _only, _find.Text, (key, wanted) => _open.Contains(key) || wanted && !_shut.Contains(key), by, up, out _found) : Pick(all.Where(p => _only == null || p.Kind == _only).ToList(), _find.Text, by, up);
    /// The short lists on other tabs, by program: one row for each, and right under an open one its processes, in the same order. Searching for a PID opens the app it belongs to.
    public static List<Proc> Unfold(IReadOnlyList<Proc> all, IReadOnlySet<string> open, string find, Func<Proc, IComparable> by, bool up, out (int Apps, int Processes) found)
    {
        var hit = all.FirstOrDefault(p => p.Id.ToString() == find.Trim()); var top = Pick(Group(all), hit?.Name ?? find, by, up); if (hit != null) top.RemoveAll(p => !p.Name.Equals(hit.Name, StringComparison.OrdinalIgnoreCase)); found = (top.Count, top.Sum(p => p.Count));
        var rows = new List<Proc>();
        foreach (var p in top)
        {
            bool on = p.Count > 1 && (open.Contains(p.Name) || hit != null); rows.Add(on ? p with { Fold = Fold.Open } : p);
            if (on) rows.AddRange(Pick(all.Where(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)).ToList(), "", by, up).Select(x => x with { Fold = Fold.Inside, Depth = 1 }));
        }
        return rows;
    }
    protected override void Shown(int some, int all) => _count.Text = all == 0 ? "" : Grouped ? Counted(_found.Apps, _found.Processes) : Counted(null, some);
    /// "1 App, 17 Processes": only what the search found.
    public static string Counted(int? apps, int processes) => (apps is { } a ? $"{a} {(a == 1 ? "App" : "Apps")}, " : "") + $"{processes} {(processes == 1 ? "Process" : "Processes")}";
}
