using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// The Fun part of the pencil, and the two buttons for other ways to open the panel.
public sealed partial class Panel
{
    /// Who runs over this panel. Only the main one has visitors.
    public readonly Critters Critters = new();
    public Fun? Fun { get; private set; }
    /// Raised when something was turned on or off: its name.
    public event Action<string>? FunChosen;
    Border _funBox = null!; readonly StackPanel _funRows = new(); int _funShown = -1;
    bool _silly;
    public bool Silly { get => _silly; set { _silly = value; if (_last is { } l) _title.Text = Headline(l.v.Title); } }
    string Headline(string s) => _silly ? Fun.Headline(s) : s;

    Border BuildFun() => _funBox = EditBox(T("Fun", 13, Text, true), Words("Crumbs collect while DataHUD runs, and bring out a hamster and others who run across this panel. None of it is useful, and it never costs anything."), _funRows);

    readonly StackPanel _googly = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, IsHitTestVisible = false, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-8, -4, 0, 0) };
    /// The dot keeps its color; the eyes sit on top of it and follow the mouse.
    UIElement BuildGoogly()
    {
        for (int i = 0; i < 2; i++) _googly.Children.Add(new Grid { Width = 10, Height = 10, Children = { new System.Windows.Shapes.Ellipse { Fill = System.Windows.Media.Brushes.White, Stroke = System.Windows.Media.Brushes.Black, StrokeThickness = 0.8 }, new System.Windows.Shapes.Ellipse { Width = 4.5, Height = 4.5, Fill = System.Windows.Media.Brushes.Black, RenderTransform = new TranslateTransform(1, 1) } } });
        return new Grid { Children = { _dot, _googly } };
    }
    public bool Googly { set { if (value == (_googly.Visibility == Visibility.Visible)) return; _googly.Visibility = value ? Visibility.Visible : Visibility.Collapsed; _dot.Plain = value; if (value) MouseMove += Follow; else MouseMove -= Follow; } }
    void Follow(object sender, System.Windows.Input.MouseEventArgs e)
    {
        foreach (Grid g in _googly.Children) { var m = e.GetPosition(g); double x = m.X - 5, y = m.Y - 5, far = Math.Max(1, Math.Sqrt(x * x + y * y)); var t = (TranslateTransform)((FrameworkElement)g.Children[1]).RenderTransform; t.X = x / far * 2.4; t.Y = y / far * 2.4; }
    }

    public void TakeFun(Fun f) { Fun = f; _funShown = -1; ShowFun(); }

    /// Only rebuilt when there is a new crumb and someone is looking at it.
    void ShowFun()
    {
        if (Fun is not { } f || _section != Section.Fun || !Customizing || _funShown == (int)f.Crumbs) return;
        _funShown = (int)f.Crumbs; _funRows.Children.Clear();
        if (!f.Playing)
        {
            var go = SmallButton("Turn On Fun"); go.HorizontalAlignment = System.Windows.HorizontalAlignment.Left; go.Margin = new Thickness(0, 0, 0, 6); go.Background = Theme.Button; go.ToolTip = "A hamster comes by, and now and then something odd happens. Turn anything off again here.";
            go.Click += (_, _) => FunChosen?.Invoke(Fun.Start0); _funRows.Children.Add(go); return;
        }
        var count = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Children = { T($"{_funShown:N0}", 24, Text, true), T(_funShown == 1 ? "crumb" : "crumbs", 12, Dim) } };
        ((TextBlock)count.Children[1]).Margin = new Thickness(6, 11, 0, 0); count.ToolTip = "Crumbs collect while DataHUD runs. They do nothing and can't be spent. One a minute, ten for a game you played, one for poking a visitor.";
        var g = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 0, -3, 0) };
        foreach (var (name, at, tip) in Fun.All)
        {
            bool has = f.Has(name), on = f.Uses(name); UIElement look;
            if (Fun.IsCritter(name)) { var p = Sprites.Picture(name, name == "T. Rex" ? 2.4 : 2.6); if (!has) { p.OpacityMask = null; p.Opacity = 0.12; } look = p; }
            else look = new TextBlock { Text = name switch { Fun.Silly => "“?!”", Fun.Stampede => "» » »", Fun.Antics => "? ★ !", Fun.Googly => "◉ ◉", Fun.Party => "♪ ♫ ♪", _ => "✺ ✺ ✺" }, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Theme.Accent, Opacity = has ? 1 : 0.25 };
            ((FrameworkElement)look).HorizontalAlignment = System.Windows.HorizontalAlignment.Center; ((FrameworkElement)look).VerticalAlignment = VerticalAlignment.Center;
            var title = T(has ? name : "???", 12, has ? Text : Dim, true); var state = T(!has ? $"at {at:N0}" : Fun.IsOnce(name) ? "Go" : on ? "On" : "Off", 11, on ? Theme.Accent : Dim);
            title.HorizontalAlignment = state.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            var b = new Button
            {
                Content = new StackPanel { Children = { new Grid { Height = 36, Children = { look } }, title, state } }, Background = on ? Theme.Lit : Raised, Template = Pill(), Padding = new Thickness(4, 7, 4, 7), Margin = new Thickness(3, 0, 3, 6),
                ToolTip = has ? tip : "Shows up by itself.", Cursor = has ? System.Windows.Input.Cursors.Hand : null, HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch
            };
            System.Windows.Automation.AutomationProperties.SetName(b, has ? $"{name}, {(on ? "on" : "off")}" : $"Shows up at {at} crumbs");
            if (has) b.Click += (_, _) => FunChosen?.Invoke(name); g.Children.Add(b);
        }
        var calm = SmallButton("Turn Off Fun"); calm.HorizontalAlignment = System.Windows.HorizontalAlignment.Left; calm.Margin = new Thickness(0, 0, 0, 6);
        calm.ToolTip = "Everyone leaves and crumbs stop collecting. The ones you have stay."; calm.Click += (_, _) => FunChosen?.Invoke("");
        _funRows.Children.Add(count); _funRows.Children.Add(g); _funRows.Children.Add(calm);
    }

    // ---- other ways to open the panel ----

    readonly Dictionary<string, Button> _ways = new(); public const string OnTaskbar = "Icon on the Taskbar", OnDesktop = "Desktop Shortcut";
    /// Raised with the way and whether it should be on.
    public event Action<string, bool>? WayChosen;

    UIElement BuildWays()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 2) };
        foreach (var (name, tip) in new[] { (OnTaskbar, "An icon next to your other apps, like File Explorer or your browser has. Click it to open or close the panel."), (OnDesktop, "An icon on your desktop that opens the panel.") })
        {
            var b = _ways[name] = SmallButton(name); b.FontSize = 11.5; b.Padding = new Thickness(9, 3, 9, 4); b.Margin = new Thickness(0, 0, 6, 0); b.ToolTip = tip; b.Tag = false; row.Children.Add(b);
            b.Click += (_, _) => WayChosen?.Invoke(name, !(bool)b.Tag);
        }
        return new StackPanel { Children = { T("Show DataHUD Like Your Other Apps", 13, Text, true), Words("Click the icon to open or close this panel. Ctrl+Alt+S works everywhere too, also in a game."), row, new Border { Height = 1, Background = Line, Margin = new Thickness(0, 8, 0, 10) } } };
    }
    public void SetWay(string name, bool on)
    {
        var b = _ways[name]; b.Tag = on; b.Background = on ? Theme.Button : Raised; b.Content = (on ? "✓ " : "+ ") + name;
        System.Windows.Automation.AutomationProperties.SetName(b, $"{name}, {(on ? "on" : "off")}");
    }

    // ---- readings that outlive an update ----

    /// What the peaks belong to. After an update that changed them, the old ones don't fit and are left out.
    public string PeakShape => string.Join(",", _stats.Select(s => s.Kind));
    public List<double?> Peaks { get => _stats.Select(s => s.Peak).ToList(); set { for (int i = 0; i < _stats.Count && i < value.Count; i++) if (value[i] is { } v && double.IsFinite(v)) _stats[i].Peak = v; } }
}
