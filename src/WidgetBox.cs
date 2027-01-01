using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace DataHUD;

/// The options of one widget, beside it. Every choice works at once. It is made when it opens and dropped when it closes.
public sealed class WidgetBox : Window
{
    public Widget For { get; }
    readonly IReadOnlyList<Sample> _h; readonly List<Gauge> _apps; readonly StackPanel _all = new(); readonly List<Action> _marks = new(); System.Windows.Controls.TextBox _label = null!; bool _closing; readonly bool _game; string _built = "";

    public WidgetBox(Widget w, IReadOnlyList<Sample> h, bool game = false)
    {
        For = w; _game = game; _h = h; _apps = Gauge.Apps(); Title = "DataHUD widget options"; System.Windows.Automation.AutomationProperties.SetName(this, "Widget Options"); WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = System.Windows.Media.Brushes.Transparent; ShowInTaskbar = false; Topmost = true; Width = 336; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = -9000; FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); UseLayoutRounding = true;
        if (Panel.Every.FirstOrDefault()?.All.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) is Style bar) Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bar;
        Content = new Border { Background = Panel.Back, BorderBrush = Theme.Frame, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 11, 14, 12), Child = new ScrollViewer { Content = _all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } }; Mark();
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); }; Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_closing) Dispatcher.BeginInvoke(() => { if (!_closing && !IsActive) Close(); }); }; // a click elsewhere
        For.SizeChanged += Moved; Closed += (_, _) => For.SizeChanged -= Moved; SizeChanged += (_, _) => Place(); DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        SetWindowLongPtr(Handle, -20, GetWindowLongPtr(Handle, -20) | 0x80); // not in Alt+Tab
    }
    void Moved(object _, SizeChangedEventArgs __) => Dispatcher.BeginInvoke(Place);

    sealed record Pick(string Name, string Tip, Func<WidgetSpec, bool> Is, Func<WidgetSpec, WidgetSpec> Take, string? Icon = null, bool Many = false, Func<WidgetSpec, bool>? Can = null);

    /// What there is to choose depends on the shape, and for the Board on its readings.
    void Build()
    {
        var s = For.Spec; var figure = s.Figure; bool lists = figure.Lists; _marks.Clear(); _all.Children.Clear();
        var done = Panel.SmallButton("Done"); done.Background = Theme.Button; done.Padding = new Thickness(10, 3, 10, 4); done.Click += (_, _) => Close();
        var head = new DockPanel(); DockPanel.SetDock(done, Dock.Right); head.Children.Add(done); var first = Caption("Shape"); first.VerticalAlignment = VerticalAlignment.Bottom; head.Children.Add(first); _all.Children.Add(head);

        _all.Children.Add(Wrap("Shape", Figure.All.Select(f => new Pick(f.Name, f.Lists ? $"Up to {f.Most} readings." : "", x => x.Figure == f, x => x with { Shape = f == Figure.Dial ? null : f.Name }, f.Icon))));
        Pick Reading(Gauge g) => lists ? new(g.Name, "", x => x.Here.Any(r => r.Gauge.Id == g.Id), x => x.Turned(g.Id), Many: true, Can: x => x.Here.Any(r => r.Gauge.Id == g.Id) ? x.Here.Count() > 1 : x.Here.Count() < figure.Most) : new(g.Name, "", x => x.Every[0].Gauge.Id == g.Id, x => x.Following(g.Id));
        var chosen = s.Here.Select(r => r.Gauge).ToList(); var readings = Gauge.Offered(_h).Concat(chosen.Where(g => !g.IsApp)).DistinctBy(g => g.Id).ToList(); var apps = _apps.Concat(chosen.Where(g => g.IsApp)).DistinctBy(g => g.Id).ToList();
        Row(lists ? $"Track, up to {figure.Most}" : "Track", readings.Select(Reading));
        if (apps.Count > 0) { var list = Wrap("App", apps.Select(Reading)); _all.Children.Add(Caption("CPU Use of an App")); _all.Children.Add(new ScrollViewer { Content = list, MaxHeight = 86, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); }
        if (figure == Figure.Board) Charts(s);

        _label = new() { Width = 200, FontSize = 12, Padding = new Thickness(7, 3, 7, 4), Background = Panel.Raised, Foreground = Panel.Text, BorderThickness = new Thickness(0), CaretBrush = Panel.Text, MaxLength = 24, Text = s.Label ?? "" }; var label = _label; System.Windows.Automation.AutomationProperties.SetName(label, lists ? "Title" : "Label");
        var hint = Panel.T("", 12, Panel.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(10, 0, 0, 1);
        label.TextChanged += (_, _) => Set(x => x with { Label = label.Text.Trim() == "" ? null : label.Text.Trim() });
        var hide = Small("Hide", "Shows the widget without it."); hide.Margin = new Thickness(6, 0, 0, 0); hide.Click += (_, _) => Set(x => x with { NoLabel = !x.NoLabel }); if (lists) hide.Visibility = Visibility.Collapsed; // an empty title is none
        _marks.Add(() => { bool off = For.Spec.NoLabel && !lists; Light(hide, off); label.Opacity = off ? 0.4 : 1; hint.Text = lists ? "None" : For.Spec.Every[0].Gauge.As(_h).Short; hint.Visibility = label.Text == "" ? Visibility.Visible : Visibility.Hidden; });
        _all.Children.Add(Caption(lists ? "Title" : "Label")); _all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { new Grid { Children = { label, hint } }, hide } });

        var details = figure == Figure.Board ? new[] { (View.Look, "The large charts as they are."), (View.Inspect, "Also the lowest and highest below each large chart.") } : figure == Figure.Blade ? new[] { (View.Glance, "Only the numbers."), (View.Look, "Also a small line. It goes back as far as the charts in the panel."), (View.Inspect, "Also the lowest and highest in that line.") }
            : new[] { (View.Glance, "The number and a word."), (View.Look, "Also a small chart. It goes back as far as the charts in the panel."), (View.Inspect, "Also the lowest, average and highest in that chart.") };
        Row("Detail", details.Select(x => new Pick(x.Item1.ToString(), x.Item2, y => y.Shows == x.Item1 || figure == Figure.Board && x.Item1 == View.Look && y.Shows == View.Glance, y => y with { Detail = x.Item1 == View.Look ? null : x.Item1.ToString() })));
        Row("Size", WidgetSpec.Sizes.Select(x => new Pick(x.Name, "", y => y.Scale == x.Scale, y => y with { Size = x.Id })));
    }
    /// The chart of each reading on a Board.
    void Charts(WidgetSpec s)
    {
        _all.Children.Add(Caption("Charts")); foreach (var r in s.Here)
        {
            string id = r.Gauge.Id; var name = Panel.T(r.Gauge.Name, 12, Panel.Text); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; var picks = Wrap(r.Gauge.Name, new[] { ("S", "The number only."), ("M", "A small line."), ("L", "A larger chart.") }.Select(x => new Pick(x.Item1, x.Item2, y => y.Every.Any(q => q.Gauge.Id == id && q.Drawn == x.Item1), y => y.Charted(id, x.Item1 == "M" ? null : x.Item1))));
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 1) }; DockPanel.SetDock(picks, Dock.Right); line.Children.Add(picks); line.Children.Add(name); _all.Children.Add(line);
        }
    }

    static TextBlock Caption(string s) { var t = Panel.T(s, 11.5, Panel.Dim); t.Margin = new Thickness(0, 9, 0, 4); return t; }
    static Button Small(string text, string tip) { var b = Panel.SmallButton(text); b.FontSize = 11.5; b.Padding = new Thickness(8, 3, 8, 4); b.Margin = new Thickness(0, 0, 5, 5); if (tip != "") b.ToolTip = tip; return b; }
    static void Light(Button b, bool on) { b.Background = on ? Theme.Button : Panel.Raised; System.Windows.Automation.AutomationProperties.SetItemStatus(b, on ? "Selected" : ""); }
    void Row(string name, IEnumerable<Pick> choices) { _all.Children.Add(Caption(name)); _all.Children.Add(Wrap(name, choices)); }
    WrapPanel Wrap(string name, IEnumerable<Pick> choices)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 0, -5, -5) };
        foreach (var c in choices)
        {
            string text = c.Name.Length > 28 ? c.Name[..27].TrimEnd() + "…" : c.Name; var b = Small(text, c.Tip); System.Windows.Automation.AutomationProperties.SetName(b, $"{name}, {c.Name}"); b.Tag = c.Name; b.Click += (_, _) => Set(c.Take);
            if (c.Icon != null) b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse(c.Icon), Width = 16, Height = 16, Stroke = Panel.Text, StrokeThickness = 1.3, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
            _marks.Add(() => { bool on = c.Is(For.Spec); Light(b, on); if (c.Many) b.Content = (on ? "✓ " : "+ ") + text; bool can = c.Can?.Invoke(For.Spec) != false; b.IsEnabled = can; b.Opacity = can || on ? 1 : 0.4; }); row.Children.Add(b);
        }
        return row;
    }
    void Set(Func<WidgetSpec, WidgetSpec> how) { For.Spec = how(For.Spec); Mark(); }
    void Mark()
    {
        var s = For.Spec; string now = s.Figure.Name + (s.Figure == Figure.Board ? string.Join("|", s.Here.Select(r => r.Gauge.Id)) : ""); if (now != _built) { _built = now; Build(); }
        foreach (var m in _marks) m();
    }
    /// For the checks: presses a button by its name.
    public void Press(string name) { IEnumerable<Button> In(DependencyObject o) => LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().SelectMany(c => c is Button b ? new[] { b } : In(c)); In(this).First(b => b.IsEnabled && (b.Tag as string ?? b.Content as string) == name).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
    public void Type(string text) => _label.Text = text;

    // ---- where it opens ----

    IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();
    public void Open(bool activate) { var w = For.Pixels; if (!Panel.OutOfSight) SetWindowPos(Handle, IntPtr.Zero, w.X, w.Y, 0, 0, 0x15); /* on its monitor first, whose scaling may differ */ ShowActivated = activate && !Panel.OutOfSight; Show(); UpdateLayout(); Place(); if (ShowActivated) Activate(); }
    /// To the right of the widget, or to its left, below or above it, or in a corner: the first of them that is whole on the screen and covers least of its middle, where a game needs the room.
    public static (int X, int Y) Beside(Rectangle w, System.Drawing.Size box, Rectangle area, int gap = 8)
    {
        int X(int x) => Math.Max(area.Left, Math.Min(x, area.Right - box.Width)); int right = w.Right + gap, left = w.Left - gap - box.Width, y = Math.Max(area.Top, Math.Min(w.Top, area.Bottom - box.Height)), far = area.Right - gap - box.Width, low = area.Bottom - gap - box.Height;
        var middle = new Rectangle(area.X + area.Width / 3, area.Y + area.Height / 3, area.Width / 3, area.Height / 3); long Covers((int X, int Y) p) { var c = Rectangle.Intersect(new(new(p.X, p.Y), box), middle); return (long)c.Width * c.Height; }
        var corners = new[] { (area.Left + gap, area.Top + gap), (far, area.Top + gap), (area.Left + gap, low), (far, low) }.OrderBy(p => Math.Abs(p.Item1 - w.X) + Math.Abs(p.Item2 - w.Y));
        var good = new[] { (right, y), (left, y), (X(w.Left), w.Bottom + gap), (X(w.Left), w.Top - gap - box.Height) }.Concat(corners).Where(p => new Rectangle(new(p.Item1, p.Item2), box) is var r && area.Contains(r) && !r.IntersectsWith(w)).OrderBy(Covers).ToList();
        return good.Count > 0 ? good[0] : (X(right), y);
    }
    /// On a small screen with a large scale the options scroll, and in a game they stay small.
    public static double Tallest(int area, double scale, bool game = false) => Math.Min(game ? 360 : double.MaxValue, Math.Max(200, area / scale - 16));
    void Place()
    {
        if (!IsVisible || Panel.OutOfSight) return; var w = For.Pixels; MaxHeight = Tallest(Screen.FromRectangle(w).WorkingArea.Height, VisualTreeHelper.GetDpi(this).DpiScaleY, _game); GetWindowRect(Handle, out var r); var (x, y) = Beside(w, new(r.R - r.L, r.B - r.T), Screen.FromRectangle(w).WorkingArea); SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x15);
    }
    /// Over a game the box may never have been the active window, and then Windows doesn't tell of a click elsewhere. So it closes once the mouse has been away from it and its widget for a while, unless someone is typing.
    public static bool Leaves(bool game, bool typing, long awayMs) => game && !typing && awayMs >= 5000;
    long _near = Environment.TickCount64;
    /// Once a second.
    public void Look(bool game)
    {
        var mouse = System.Windows.Forms.Cursor.Position; GetWindowRect(Handle, out var r); if (Widget.Near(For.Pixels, mouse) || Rectangle.FromLTRB(r.L, r.T, r.R, r.B).Contains(mouse)) _near = Environment.TickCount64;
        if (!_closing && Leaves(game, IsActive && _label.IsKeyboardFocused, Environment.TickCount64 - _near)) Close();
    }
    public void Rise() => SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);

    struct Box4 { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box4 r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll")] static extern long GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll")] static extern long SetWindowLongPtr(IntPtr h, int i, long v);
}
