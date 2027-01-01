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

/// Settings: a page of the panel that takes the place of the tabs. It is made when it opens and dropped when it closes, so it costs no memory in between.
public sealed partial class Panel
{
    const double SettingsW = 620, SettingsH = 590;
    /// What the page can do. Only the main panel gets it.
    public Does? Can;
    (Topic At, string? Row) _wanted; // the latest wish: the page takes a moment to appear
    SettingsView? _page; readonly Border _pageBox = new() { Visibility = Visibility.Collapsed }; StackPanel _main = null!;
    public bool InSettings => _page != null;

    /// Opens the page at a section, and at a row of it.
    public void OpenSettings(Topic at = Topic.Numbers, string? row = null)
    {
        if (Own || Can is not { } d) return; _wanted = (at, row); if (_page is { } open) { open.Go(at, row); return; }
        EndTour(); Customize(false); CameFrom(-1); var p = _page = new SettingsView(this, d); Hint();
        Swap(() => { if (_page != p) return; _pageBox.Child = p; _pageBox.Visibility = Visibility.Visible; _main.Visibility = Visibility.Collapsed; Width = Wide * _zoom; p.Go(_wanted.At, _wanted.Row); });
    }
    public void CloseSettings()
    {
        if (_page is not { } p) return; _page = null; p.Leave();
        Swap(() => { if (_page != null || _tour != null) return; _pageBox.Child = null; _pageBox.Visibility = Visibility.Collapsed; _main.Visibility = Visibility.Visible; _levels.Clear(); _between.Clear(); _levelReset = null; _levelWords = null; _funRows = null; _solid = null; Width = Wide * _zoom; Hint(); Redraw(); Arrive(); });
    }

    /// Changes what the panel shows behind a still picture of it, like changing between the views does.
    async void Swap(Action what)
    {
        if (_switching || !IsVisible || !SystemParameters.ClientAreaAnimation) { what(); if (IsVisible) { UpdateLayout(); Place(); } return; }
        _switching = true; var all = (FrameworkElement)Content; bool done = false;
        try
        {
            ShowStill(); await Drawn(); all.Opacity = 0; done = true; what(); UpdateLayout(); Place(); UpdateLayout(); Place(); await Drawn(); if (!IsVisible) return;
            _ = Fade(all, 0, 1, Melt / 2); if (Opacity > 0.995) await Rest(Melt / 3); await Fade(_photo, 1, 0, Melt);
        }
        finally
        {
            if (!done) what(); all.BeginAnimation(OpacityProperty, null); all.Opacity = 1; _still?.Hide(); _photo.Source = null; _switching = false;
            if (_nextView is { } n) { _nextView = null; if (n != Showing) Change(n); else LightViews(n); }
        }
    }

    /// The page, for the checks.
    public string SettingsShown => _page?.Shown ?? "";
    public WeakReference SettingsAlive => new(_page);
    public void SearchSettings(string text) => _page?.Seek(text);

    sealed class SettingsView : DockPanel
    {
        readonly Panel _p; readonly List<Row> _rows; readonly Dictionary<Row, (FrameworkElement Line, TextBlock Where, Action Mark)> _made = new();
        readonly StackPanel _list = new(); readonly ScrollViewer _roll; readonly System.Windows.Controls.TextBox _seek; readonly Dictionary<Topic, Button> _nav = new(); readonly TextBlock _none;
        Topic _at; PickRow? _pointed; List<Row> _now = new();

        public SettingsView(Panel p, Does d)
        {
            _p = p; _rows = Choices.All(d); Margin = new Thickness(0, 13, 0, 10); Height = SettingsH; if (p.All.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) is Style bar) Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bar;
            _seek = new() { FontSize = 13, Padding = new Thickness(8, 5, 8, 6), Background = CardBack, Foreground = Text, CaretBrush = Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) }; System.Windows.Automation.AutomationProperties.SetName(_seek, "Search Settings");
            var hint = T("Search, for example celsius, ping or theme", 12.5, Dim); hint.Margin = new Thickness(11, 0, 0, 1); hint.IsHitTestVisible = false; _seek.TextChanged += (_, _) => { hint.Visibility = _seek.Text == "" ? Visibility.Visible : Visibility.Hidden; Fill(); };
            var title = T("Settings", 16, Text, true); title.Width = 112; var done = SmallButton("Done"); done.Background = Theme.Button; done.Margin = new Thickness(10, 0, 0, 0); done.Click += (_, _) => p.CloseSettings();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; SetDock(title, Dock.Left); SetDock(done, Dock.Right); top.Children.Add(title); top.Children.Add(done); top.Children.Add(new Grid { Children = { _seek, hint } }); SetDock(top, Dock.Top); Children.Add(top);
            var nav = new StackPanel { Width = 104, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var (part, glyph, tip) in Choices.Parts)
            {
                var sign = new TextBlock { Text = glyph, FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Width = 24, VerticalAlignment = VerticalAlignment.Center };
                var b = _nav[part] = new Button { Content = new StackPanel { Width = 88, Orientation = Orientation.Horizontal, Children = { sign, new TextBlock { Text = part.ToString(), FontSize = 13, VerticalAlignment = VerticalAlignment.Center } } }, Padding = new Thickness(8, 7, 8, 8), Margin = new Thickness(0, 0, 0, 2), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tip };
                System.Windows.Automation.AutomationProperties.SetName(b, part.ToString()); b.Click += (_, _) => Go(part, null); nav.Children.Add(b);
            }
            SetDock(nav, Dock.Left); Children.Add(nav); _none = T("Nothing matches. Try another word.", 12.5, Dim); _none.Margin = new Thickness(0, 6, 0, 6);
            _roll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _list }; Children.Add(new Rounded { Background = CardBack, Padding = new Thickness(14, 6, 6, 6), Child = _roll });
        }

        /// A section, and a row of it to look at.
        public void Go(Topic at, string? row)
        {
            _at = at; if (_seek.Text != "") _seek.Text = ""; else Fill(); _roll.ScrollToTop();
            if (row != null && _now.FirstOrDefault(r => r.Name == row) is { } r) { UpdateLayout(); _made[r].Line.BringIntoView(); }
        }
        public void Seek(string text) => _seek.Text = text;
        /// Clears the search first. False when there was nothing to clear.
        public bool Back() { if (_seek.Text == "") return false; _seek.Text = ""; return true; }
        public string Shown => string.Join("|", _now.Select(r => r.Id));

        void Fill()
        {
            Unsee(); bool search = _seek.Text.Trim() != ""; _now = search ? Choices.Search(_rows, _seek.Text) : _rows.Where(r => r.In == _at && r.When()).ToList(); _list.Children.Clear();
            foreach (var (part, b) in _nav) { bool on = !search && part == _at; b.Foreground = on ? Text : Dim; b.Background = on ? Raised : System.Windows.Media.Brushes.Transparent; }
            if (_now.Count == 0) _list.Children.Add(_none);
            foreach (var r in _now) { if (!_made.TryGetValue(r, out var m)) m = _made[r] = Make(r); m.Where.Visibility = search ? Visibility.Visible : Visibility.Collapsed; if (_list.Children.Count > 0) _list.Children.Add(new Border { Height = 1, Background = Line, Opacity = 0.6, Margin = new Thickness(0, 0, 10, 0) }); _list.Children.Add(m.Line); }
            Mark(); if (search) _roll.ScrollToTop();
        }

        /// Shows what is chosen now. Once a second too, because much of it can also be changed elsewhere.
        public void Mark()
        {
            if (_seek.Text.Trim() == "" && !_rows.Where(r => r.In == _at && r.When()).SequenceEqual(_now)) { Fill(); return; } // a monitor was plugged in
            foreach (var r in _now) _made[r].Mark();
        }

        void Unsee() { var was = _pointed; _pointed = null; was?.See?.Invoke(null); }
        /// Puts back what was only pointed at, and lets go of what the panel keeps.
        public void Leave() { Unsee(); if (_p.Picking) _p.Pick(false); foreach (var e in new FrameworkElement[] { _p._chips, _p._open, _p._picker, _p._names }) (e.Parent as System.Windows.Controls.Panel)?.Children.Remove(e); }

        // ---- the rows ----

        (FrameworkElement, TextBlock, Action) Make(Row r)
        {
            var name = T(r.Name, 12.5, Text); var where = T(r.In.ToString(), 11, Dim); var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, where } };
            var (what, mark) = r switch { SwitchRow s => Switch(s), PickRow p => Pick(p), PressRow b => Press(b), OwnRow o => _p.OwnPart(o.Name), _ => throw new InvalidOperationException(r.Id) };
            what.VerticalAlignment = VerticalAlignment.Center; /* no key for the hover texts below: that list would keep the closed page in memory */ System.Windows.Controls.Panel line;
            if (r is OwnRow { Tall: true }) { what.Margin = new Thickness(0, 6, 8, 0); line = new StackPanel { Margin = new Thickness(0, 8, 0, 8), Children = { label, what } }; Hover.Add(name, name, r.Tip); }
            else { line = Cols(new[] { 166.0, 0 }, label, what); line.Margin = new Thickness(0, 5, 0, 5); line.MinHeight = 26; Hover.Add(line, name, r.Tip); }
            return (line, where, mark);
        }

        static Button Small(string text, string tip) { var b = SmallButton(text); b.FontSize = 11.5; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(0, 2, 6, 2); if (tip != "") b.ToolTip = tip; return b; }

        (FrameworkElement, Action) Switch(SwitchRow r)
        {
            var knob = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center }; var track = new Border { Width = 34, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1.2), Child = knob }; var says = T("", 12, Dim); says.Margin = new Thickness(8, 0, 0, 1);
            var b = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { track, says } }, Background = System.Windows.Media.Brushes.Transparent, Template = Pill(), Padding = new Thickness(4, 3, 8, 3), Margin = new Thickness(-4, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(b, r.Name); b.Click += (_, _) => { r.Set(!r.Now()); _p._page?.Mark(); };
            return (b, () =>
            {
                bool on = r.Now(); says.Text = on ? "On" : "Off"; track.Background = on ? Theme.Accent : System.Windows.Media.Brushes.Transparent; track.BorderBrush = on ? Theme.Accent : Dim; knob.Fill = on ? CardBack : Dim; knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                System.Windows.Automation.AutomationProperties.SetItemStatus(b, says.Text);
            });
        }

        (FrameworkElement, Action) Pick(PickRow r)
        {
            var all = new WrapPanel(); string shape = "\0"; var buttons = new List<(Button B, Option O)>(); Button? more = null; if (r.More is { } m) { more = Small(m.Name, m.Tip); more.Click += (_, _) => { r.Press?.Invoke(); _p._page?.Mark(); }; }
            return (all, () =>
            {
                var options = r.Options(); string now = string.Join("\n", options.Select(o => o.Id + "\t" + o.Name));
                if (now != shape)
                {
                    shape = now; all.Children.Clear(); buttons.Clear();
                    foreach (var o in options)
                    {
                        var b = Small(o.Name, o.Tip); if (o.Full != null) { b.FontSize = 15; b.Padding = new Thickness(8, 0, 8, 2); } /* a sign has to be larger than words */ b.Click += (_, _) => { r.Take(o.Id); _p._page?.Mark(); }; buttons.Add((b, o)); all.Children.Add(b);
                        if (r.See != null) { b.MouseEnter += (_, _) => { _pointed = r; r.See(o.Id); }; b.MouseLeave += (_, _) => Unsee(); }
                    }
                    if (more != null) all.Children.Add(more);
                }
                foreach (var (b, o) in buttons)
                {
                    bool on = r.Is(o.Id); b.Background = on ? Theme.Button : Raised; if (r.Many) b.Content = (on ? "✓ " : "+ ") + o.Name;
                    System.Windows.Automation.AutomationProperties.SetName(b, $"{r.Name}, {o.Words}"); System.Windows.Automation.AutomationProperties.SetItemStatus(b, on ? "Selected" : "");
                }
                if (more != null) more.Visibility = r.MoreWhen?.Invoke() != false ? Visibility.Visible : Visibility.Collapsed;
            });
        }

        (FrameworkElement, Action) Press(PressRow r)
        {
            var all = new WrapPanel(); var note = T("", 12, Dim); note.Margin = new Thickness(4, 0, 0, 1); var buttons = new List<Button>();
            foreach (var (o, _) in r.Buttons()) { int n = buttons.Count; var b = Small(o.Name, o.Tip); System.Windows.Automation.AutomationProperties.SetName(b, $"{r.Name}, {o.Name}"); b.Click += (_, _) => { r.Buttons()[n].Go(); _p._page?.Mark(); }; buttons.Add(b); all.Children.Add(b); }
            if (r.Note != null) all.Children.Add(note);
            return (all, () => { var now = r.Buttons(); for (int i = 0; i < buttons.Count; i++) { var (o, _) = now[i]; buttons[i].Content = o.Name; buttons[i].IsEnabled = o.On; buttons[i].Opacity = o.On ? 1 : 0.4; } note.Text = r.Note?.Invoke() ?? ""; });
        }
    }

    // ---- the parts the panel draws itself ----

    (FrameworkElement, Action) OwnPart(string name)
    {
        static void Nothing() { }
        switch (name)
        {
            case "Readings": _open.Margin = new Thickness(0, 4, 0, 4); FillChips(true); return (new StackPanel { Children = { _chips, _open, _picker, _names } }, Nothing);
            case "Position": return BuildSpots();
            case "Theme": return (BuildThemes(), Nothing);
            case "Opacity": return (BuildOpacity(), Nothing);
            case "Warning Palette": return (BuildPalette(), Nothing);
            case "Heat Levels": return (BuildLevels(), Nothing);
            case "Reset Readings": var fresh = BuildFresh("Reset"); fresh.Margin = default; fresh.HorizontalAlignment = HorizontalAlignment.Left; return (fresh, Nothing);
            case "Fun": _funRows = new(); _funShown = -1; ShowFun(); return (_funRows, ShowFun);
            default: throw new InvalidOperationException(name);
        }
    }
}
