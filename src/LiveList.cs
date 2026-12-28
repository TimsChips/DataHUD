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

public abstract class LiveList : DockPanel, IScrolls { public abstract void Dress(ResourceDictionary from); public abstract void Press(string column); }

/// Rows that change every second. Click a title to sort by it, again to turn the order around; it scrolls when there is more.
public class LiveList<T> : LiveList where T : class
{
    public sealed record Column(string Name, double Width, string Tip, Func<T, IComparable> By, Func<T, string> Say, bool Quiet = false, Func<T, string>? Lead = null); // Lead: a sign in front of the text

    /// Rows are kept and refilled, so the list stays where it was scrolled to.
    sealed class Slot : INotifyPropertyChanged
    {
        T? _it; string[] _cells = Array.Empty<string>();
        public string this[int i] => i < _cells.Length ? _cells[i] : "";
        public event PropertyChangedEventHandler? PropertyChanged;
        public T? It => _it; public string Lead { get; private set; } = "";
        public void Set(T it, Column[] by) { if (it.Equals(_it)) return; _it = it; _cells = by.Select(c => c.Say(it)).ToArray(); Lead = by[0].Lead?.Invoke(it) ?? ""; PropertyChanged?.Invoke(this, new("Item[]")); PropertyChanged?.Invoke(this, new("Lead")); }
    }

    readonly Column[] _columns; readonly Button[] _heads; readonly ObservableCollection<Slot> _slots = new(); readonly System.Windows.Controls.ListBox _list;
    int _sort; bool _up; IReadOnlyList<T> _all = Array.Empty<T>();

    public LiveList(Column[] columns, int sort)
    {
        _columns = columns; _sort = sort; _heads = new Button[columns.Length]; var heads = new Grid { Margin = new Thickness(8, 0, 22, 5) };
        for (int i = 0; i < columns.Length; i++)
        {
            int n = i; var c = columns[i]; heads.ColumnDefinitions.Add(new ColumnDefinition { Width = c.Width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(c.Width) });
            var b = _heads[i] = new Button { FontSize = 12, FontWeight = FontWeights.SemiBold, Background = System.Windows.Media.Brushes.Transparent, Template = Panel.Pill(), Padding = new Thickness(c.Lead != null ? 15 : 0, 3, 0, 3), HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = c.Tip + " Click to sort." };
            b.Click += (_, _) => { if (_sort == n) _up = !_up; else { _sort = n; _up = n == 0 || c.Quiet && c.Width < 70; } Mark(); Fill(); _list!.ScrollIntoView(_slots.FirstOrDefault()); }; Grid.SetColumn(b, i); heads.Children.Add(b);
        }
        Mark(); var rule = new Border { Height = 1, Background = Panel.Line }; foreach (var e in new UIElement[] { heads, rule }) { SetDock(e, Dock.Top); Children.Add(e); }
        _list = new System.Windows.Controls.ListBox { Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), ItemsSource = _slots, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled); ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Visible); VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling); VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel); Children.Add(_list);
        _list.MouseRightButtonUp += (_, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is Slot { It: { } it }) { e.Handled = true; Ask(it); } };
        _list.PreviewMouseLeftButtonUp += (_, e) => { if ((e.OriginalSource as FrameworkElement)?.DataContext is Slot { It: { } it }) Clicked(it); };
    }

    /// Row looks and the scroll bar are shared with All Data.
    public override void Dress(ResourceDictionary from)
    {
        Resources = from; _list.ItemContainerStyle = (Style)from["Row"];
        string cells = string.Concat(_columns.Select((c, i) => $"<TextBlock Grid.Column=\"{i}\" Text=\"{{Binding [{i}]}}\" FontSize=\"12.5\" VerticalAlignment=\"Center\" TextTrimming=\"CharacterEllipsis\" Foreground=\"{{DynamicResource {(c.Quiet ? "Dim" : i == 0 ? "Soft" : "Text")}}}\" TextAlignment=\"{(i == 0 ? "Left" : "Right")}\"/>"));
        if (_columns[0].Lead != null) cells = cells.Replace("<TextBlock Grid.Column=\"0\"", "<TextBlock Text=\"{Binding Lead}\" FontSize=\"11\" Foreground=\"{DynamicResource Dim}\" VerticalAlignment=\"Center\"/><TextBlock Grid.Column=\"0\" Margin=\"15,0,0,0\"");
        string cols = string.Concat(_columns.Select(c => $"<ColumnDefinition Width=\"{(c.Width == 0 ? "*" : c.Width.ToString(CultureInfo.InvariantCulture))}\"/>"));
        _list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse($"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"><Border x:Name=\"R\" CornerRadius=\"5\" Padding=\"8,3,8,4\" Margin=\"0,0,4,0\" Background=\"Transparent\"><Grid><Grid.ColumnDefinitions>{cols}</Grid.ColumnDefinitions>{cells}</Grid></Border><DataTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"R\" Property=\"Background\" Value=\"{{DynamicResource Tip}}\"/></Trigger></DataTemplate.Triggers></DataTemplate>");
    }

    void Mark() { for (int i = 0; i < _heads.Length; i++) { _heads[i].Content = _columns[i].Name + (i == _sort ? _up ? " ↑" : " ↓" : ""); _heads[i].Foreground = i == _sort ? Panel.Text : Panel.Dim; } }
    public void Show(IReadOnlyList<T> all) { if (ReferenceEquals(all, _all)) return; _all = all; Fill(); }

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
    protected IReadOnlyList<T> Everything => _all;
    protected void Fill()
    {
        var now = Pick(_all, _columns[_sort].By, _up); Shown(now.Count, _all.Count);
        while (_slots.Count > now.Count) _slots.RemoveAt(_slots.Count - 1);
        for (int i = 0; i < now.Count; i++) { if (i == _slots.Count) _slots.Add(new Slot()); _slots[i].Set(now[i], _columns); }
    }
}

/// Every running process. The Processes tab shows all columns and a search box; other tabs show the few that fit their subject.
public sealed class ProcList : LiveList<Proc>
{
    static string Gb(double g) => g >= 1 ? $"{g:0.0}\u2009GB" : $"{g * 1024:0}\u2009MB";
    static readonly Column[] Every =
    {
        new("Process", 0, "The program's file name. An app often runs as several processes: click it to see each one.", p => p.Name.ToLowerInvariant(), p => p.Fold == Fold.Inside ? "\u2003" + p.Name : p.Count > 1 ? $"{p.Name} ({p.Count})" : p.Name, false, p => p.Count < 2 ? "" : p.Fold == Fold.Open ? "▾" : "▸"), new("PID", 56, "The number Windows gives this process while it runs.", p => p.Id, p => p.Count > 1 ? "–" : p.Id.ToString(), true), new("CPU", 58, "Share of the whole processor.", p => p.Cpu, p => p.Cpu < 0.05 ? "–" : $"{p.Cpu:0.0}%"),
        new("Private", 76, "Memory that only this process can use. Part of it can be in the page file.", p => p.Private, p => Gb(p.Private)), new("Working Set", 76, "Its memory that is in RAM now, shared parts included. For a whole app, those parts are counted once per process.", p => p.InRam, p => Gb(p.InRam)), new("GPU", 58, "Share of the graphics engine it uses most.", p => p.Gpu, p => p.Gpu < 0.05 ? "–" : $"{p.Gpu:0.0}%"), new("VRAM", 70, "Memory on the graphics card.", p => p.Vram, p => p.Vram < 0.001 ? "–" : Gb(p.Vram)),
        new("I/O MB/s", 66, "What it reads and writes: mostly files, but also the network and other programs.", p => p.Io, p => p.Io < 0.05 ? "–" : $"{p.Io:0.0}"), new("Threads", 62, "Pieces of work it can do at the same time.", p => p.Threads, p => p.Threads.ToString()), new("Handles", 66, "Files, windows and other things it holds open. A number that keeps growing can be a leak.", p => p.Handles, p => p.Handles.ToString("#,0")), new("Priority", 92, "Who goes first when the processor is full.", p => p.Priority, p => p.Priority < 0 ? "Mixed" : DeepReader.Priority(p.Priority), true)
    };
    readonly System.Windows.Controls.TextBox? _find; readonly TextBlock _count = Panel.T("", 11.5, Panel.Dim);

    public ProcList() : this(Every.Where(c => c.Name != "Working Set").Select(c => c.Name).ToArray(), 2, true, 0) { Margin = new Thickness(0, 0, 0, 8); Visibility = Visibility.Hidden; }
    public ProcList(string[] columns, int sort, bool search, double width) : base(columns.Select(n => Every.First(c => c.Name == n)).Select(c => width > 0 && c.Width > 57 ? c with { Width = width } : c).ToArray(), sort)
    {
        Regrouped.On(this, Fill); if (!search) return;
        _find = new() { FontSize = 13, Padding = new Thickness(8, 6, 8, 6), Background = Panel.CardBack, Foreground = Panel.Text, CaretBrush = Panel.Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) }; System.Windows.Automation.AutomationProperties.SetName(_find, "Search processes");
        var hint = new TextBlock { Text = "Search, for example chrome or a PID", FontSize = 13, Foreground = Panel.Dim, Margin = new Thickness(12, 7, 0, 0), IsHitTestVisible = false }; _count.HorizontalAlignment = HorizontalAlignment.Right; _count.Margin = new Thickness(0, 0, 12, 0); _count.IsHitTestVisible = false;
        _find.TextChanged += (_, _) => { hint.Visibility = _find.Text == "" ? Visibility.Visible : Visibility.Hidden; Fill(); };
        var group = Toggle(); group.Margin = new Thickness(8, 0, 0, 0); SetDock(group, Dock.Right); var top = new DockPanel { Children = { group, new Grid { Children = { _find, hint, _count } } }, Margin = new Thickness(0, 0, 0, 8) }; SetDock(top, Dock.Top); Children.Insert(0, top);
    }

    static bool _grouped = true; static readonly Signal Regrouped = new(); public static Action<bool>? GroupChosen;
    /// One row per app with its totals, or one per process. All lists follow the same choice.
    public static bool Grouped { get => _grouped; set { if (_grouped == value) return; _grouped = value; Regrouped.Fire(); } }
    public static Button Toggle()
    {
        var b = new Button { Content = "Group by App", FontSize = 11, Padding = new Thickness(9, 2, 9, 3), VerticalAlignment = VerticalAlignment.Center, Template = Panel.Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "One row per app with the total of its processes, or a row for each process." };
        void Mark() { b.Background = _grouped ? Panel.Raised : System.Windows.Media.Brushes.Transparent; b.Foreground = _grouped ? Panel.Text : Panel.Dim; }
        Mark(); Regrouped.On(b, Mark); b.Click += (_, _) => { Grouped = !Grouped; GroupChosen?.Invoke(Grouped); }; return b;
    }

    /// Adds up the processes with the same name.
    public static List<Proc> Group(IEnumerable<Proc> all) => all.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g =>
    {
        var l = g.ToList(); var big = l.MaxBy(p => p.Private)!; if (l.Count == 1) return big;
        return new Proc(big.Id, big.Name, l.Sum(p => p.Cpu), l.Sum(p => p.Private), l.Sum(p => p.InRam), Math.Min(100, l.Sum(p => p.Gpu)), l.Sum(p => p.Vram), l.Sum(p => p.Io), l.Sum(p => p.Threads), l.Sum(p => p.Handles), l.All(p => p.Priority == big.Priority) ? big.Priority : -1, l.Count);
    }).ToList();

    /// Where a process was started from. Null when Windows keeps that to itself, or when the process has ended and its number belongs to another one.
    public static string? FileOf(Proc p) => AppMonitor.PathOf(p.Id) is { } f && System.IO.Path.GetFileNameWithoutExtension(f).Equals(p.Name, StringComparison.OrdinalIgnoreCase) ? f : null;
    public static string SearchFor(Proc p) => "https://www.google.com/search?q=" + Uri.EscapeDataString($"{p.Name} Windows process");

    readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase); int _apps;
    protected override void Clicked(Proc p) { if (p.Count < 2) return; if (!_open.Remove(p.Name)) _open.Add(p.Name); Fill(); }
    /// Developer check: opens the first app with several processes.
    public void OpenBiggest() { Click(p => p.Count > 1); }

    protected override void Ask(Proc p)
    {
        if (Window.GetWindow(this) is not Panel panel) return;
        string? file = FileOf(p); panel.ShowMenu(("Open File Location", file == null ? null : () => Panel.Go("explorer.exe", $"/select,\"{file}\"")), ("Search Online", () => Panel.Go(SearchFor(p))), ("Open Task Manager", () => Panel.Go("taskmgr.exe")));
    }

    public static List<Proc> Pick(IReadOnlyList<Proc> all, string find, Func<Proc, IComparable> by, bool up)
    {
        find = find.Trim(); var some = all.Where(p => find == "" || p.Name.Contains(find, StringComparison.OrdinalIgnoreCase) || p.Id.ToString() == find); // equal ones keep still, by PID
        return (up ? some.OrderBy(by) : some.OrderByDescending(by)).ThenBy(p => p.Id).ToList();
    }
    protected override List<Proc> Pick(IReadOnlyList<Proc> all, Func<Proc, IComparable> by, bool up) => Grouped ? Unfold(all, _open, _find?.Text ?? "", by, up, out _apps) : Pick(all, _find?.Text ?? "", by, up);
    /// One row per app, and right under an open one its processes, in the same order. Searching for a PID opens the app it belongs to.
    public static List<Proc> Unfold(IReadOnlyList<Proc> all, IReadOnlySet<string> open, string find, Func<Proc, IComparable> by, bool up, out int apps)
    {
        var hit = all.FirstOrDefault(p => p.Id.ToString() == find.Trim()); var top = Pick(Group(all), hit?.Name ?? find, by, up); if (hit != null) top.RemoveAll(p => !p.Name.Equals(hit.Name, StringComparison.OrdinalIgnoreCase)); apps = top.Count;
        var rows = new List<Proc>();
        foreach (var p in top)
        {
            bool on = p.Count > 1 && (open.Contains(p.Name) || hit != null); rows.Add(on ? p with { Fold = Fold.Open } : p);
            if (on) rows.AddRange(Pick(all.Where(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)).ToList(), "", by, up).Select(x => x with { Fold = Fold.Inside }));
        }
        return rows;
    }
    protected override void Shown(int some, int all) => _count.Text = all == 0 ? "" : Grouped ? $"{_apps} Apps, {all} Processes" : some == all ? $"{some} Processes" : $"{some} of {all}";
}
