using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace DataHUD;

/// How a section's title looks at each height of the page, from plain numbers, so the tests can check it without a window.
public static class TitleLook
{
    public const double Full = 39, Pinned = 18, Lead = 40, Row = 42; // font sizes, the room above a title, and the height of its row

    /// Lines is how far the lines are drawn, 0 to 1.
    public readonly record struct Look(double Scale, double X, double Y, double Lines, double Seen);

    static double Ease(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    /// Down is how far the title is below its pinned place, next the same for the title after it, tall the height of the window it moves in.
    /// It is small as it comes in, largest around the middle and small again at the top. The lines go with it and are gone once it rests.
    public static Look At(double down, double next, double tall)
    {
        const double least = Pinned / Full; double shown = Ease((tall * 0.98 - down) / (tall * 0.3)), near = Ease(down / (tall * 0.3)), big = shown * near, gone = Math.Clamp((next - 64) / 90, 0, 1);
        return new(near < 1 ? least + (1 - least) * near : 0.6 + 0.4 * shown, 34 * big, -9 * big + Math.Max(0, down), big, shown * gone);
    }
}

public sealed partial class Panel
{
    /// The names in the row above the page. Two are shorter than their titles.
    static readonly string[] RowNames = { "Now", "Game", "Heat", "Apps", "Internet", "Past", "PC" };

    /// One title with its two lines, on a layer over the page. It only moves, grows and fades, which takes no layout.
    sealed class Heading
    {
        public readonly Canvas El = new() { IsHitTestVisible = false, Opacity = 0 };
        readonly TextBlock _words; readonly ScaleTransform _size = new(TitleLook.Pinned / TitleLook.Full, TitleLook.Pinned / TitleLook.Full), _left = new(0, 1), _right = new(0, 1); readonly TranslateTransform _at = new();
        readonly Rectangle _before = new() { Width = 22, Height = 2, RadiusX = 1, RadiusY = 1, Fill = Theme.Accent }, _after = new() { Height = 2, RadiusX = 1, RadiusY = 1 };
        readonly GradientStop _from = new(default, 0), _to = new(default, 1);
        public Heading(string name)
        {
            _words = new TextBlock { Text = name, FontSize = TitleLook.Full, FontWeight = FontWeights.SemiBold, Foreground = Text }; _after.Fill = new LinearGradientBrush(new GradientStopCollection { _from, _to }, new Point(0, 0), new Point(1, 0));
            _before.RenderTransform = _left; _before.RenderTransformOrigin = new Point(1, 0.5); _after.RenderTransform = _right; _after.RenderTransformOrigin = new Point(0, 0.5); // both are drawn outward from the name
            Canvas.SetLeft(_before, -34); foreach (var l in new[] { _before, _after }) Canvas.SetTop(l, 2);
            El.Children.Add(_words); El.Children.Add(_before); El.Children.Add(_after); El.RenderTransform = new TransformGroup { Children = { _size, _at } };
            _words.SizeChanged += (_, _) => { Canvas.SetTop(_words, -_words.ActualHeight / 2); Canvas.SetLeft(_after, _words.ActualWidth + 16); Stretch(_room); };
            Tint();
        }
        double _room;
        /// The second line ends before the edge of the cards, also when the title is largest.
        public void Stretch(double room) { _room = room; _after.Width = Math.Max(20, room - _words.ActualWidth * 46 / TitleLook.Full - 50); }
        public void Tint() { var c = ((SolidColorBrush)Theme.Accent).Color; _from.Color = c; _to.Color = Color.FromArgb(0, c.R, c.G, c.B); }
        public void Take(TitleLook.Look l)
        {
            El.Opacity = l.Seen; if (l.Seen <= 0) return;
            _size.ScaleX = _size.ScaleY = l.Scale; _at.X = l.X; _at.Y = l.Y + TitleLook.Row / 2; _left.ScaleX = _right.ScaleX = l.Lines; _before.Opacity = _after.Opacity = l.Lines;
        }
    }

    List<Heading> _titles => _sheet?.Titles ?? NoTitles;
    readonly Grid _nameRow = new() { Margin = new Thickness(0, 13, 0, 8), Visibility = Visibility.Collapsed }; readonly List<Button> _rowNames = new();
    readonly Border _pill = new() { HorizontalAlignment = HorizontalAlignment.Left, Background = Raised }; readonly TranslateTransform _pillAt = new();
    int _reading { get => _sheet?.Reading ?? -1; set { if (_sheet != null) _sheet.Reading = value; } } // the section being read
    int _next = -1; // and the one to go to once the view is open

    /// The page itself, with the row its pinned title stands in above it.
    Grid BuildTitles(Sheet s)
    {
        var (page, layer) = (s.Scroll, s.Layer); foreach (var p in s.Sections) { var t = new Heading(p.Name); s.Titles.Add(t); layer.Children.Add(t.El); }
        layer.SizeChanged += (_, _) => { foreach (var t in s.Titles) t.Stretch(layer.ActualWidth); PlaceTitles(); };
        Theme.Changed.On(layer, () => { foreach (var t in s.Titles) t.Tint(); });
        var box = new Grid { Visibility = Visibility.Collapsed, RowDefinitions = { new RowDefinition { Height = new GridLength(TitleLook.Row) }, new RowDefinition { Height = GridLength.Auto } }, Children = { page, layer } };
        Grid.SetRow(page, 1); Grid.SetRowSpan(layer, 2); return box;
    }

    void BuildNames()
    {
        _pill.SetResourceReference(Border.CornerRadiusProperty, "Chip"); _pill.RenderTransform = _pillAt; Grid.SetColumnSpan(_pill, RowNames.Length); _nameRow.Children.Add(_pill);
        for (int i = 0; i < RowNames.Length; i++)
        {
            int n = i; _nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RowNames[i].Length + 4, GridUnitType.Star) });
            var b = new Button { Content = RowNames[i], FontSize = 12.5, Padding = new Thickness(2, 6, 2, 7), Template = Pill(), Background = Brushes.Transparent, Foreground = Dim, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = $"{PartList[i].Name}. Key {i + 1} goes here too." };
            b.Click += (_, _) => GoToSection(n); Grid.SetColumn(b, i); _nameRow.Children.Add(b); _rowNames.Add(b);
        }
        _nameRow.SizeChanged += (_, _) => { LightNames(false); Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => LightNames(false)); }; // again once the names have their places
        _main.Children.Insert(_main.Children.IndexOf(_tabBar) + 1, _nameRow);
        KeyDown += Keys17;
    }

    /// Lights the name of the section being read. The pill behind it slides there.
    void LightNames(bool slide)
    {
        for (int i = 0; i < _rowNames.Count; i++) _rowNames[i].Foreground = i == _reading ? Text : Dim;
        if (_reading < 0 || _rowNames.Count == 0) return; var b = _rowNames[_reading]; if (b.ActualWidth <= 0) return;
        double x = b.TranslatePoint(default, _nameRow).X, w = b.ActualWidth; slide &= SystemParameters.ClientAreaAnimation && _pill.ActualWidth > 0;
        void Go(IAnimatable on, DependencyProperty what, double to)
        {
            if (slide) { on.BeginAnimation(what, new DoubleAnimation(to, TimeSpan.FromMilliseconds(280)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); return; }
            on.BeginAnimation(what, null); ((DependencyObject)on).SetValue(what, to);
        }
        Go(_pillAt, TranslateTransform.XProperty, x); Go(_pill, WidthProperty, w);
    }

    /// Puts every title where it belongs at this height of the page.
    void PlaceTitles()
    {
        if (_scroll is not { ViewportHeight: > 0 } s || _titles.Count == 0) return;
        double[] talls = Talls(), tops = Naps.Tops(talls, PartGap); double tall = s.ViewportHeight + TitleLook.Row, next = double.MaxValue;
        for (int i = _titles.Count - 1; i >= 0; i--)
        {
            if (talls[i] <= 0) { _titles[i].Take(default); continue; }
            double down = tops[i] - s.VerticalOffset; _titles[i].Take(TitleLook.At(down, next, tall)); next = down; // its row ends where its section begins, so it is pinned exactly when that reaches the top
        }
    }

    // ---- jumps ----

    /// To a section, also from Glance. One that has left the scroll sends to the first that is there.
    void GoToSection(int i)
    {
        if (!Scrolls || _scroll == null) return;
        if (Showing == View.Glance) { _next = i; ChooseView(View.Look); return; }
        if (!Scrolling || _alone) return; CameFrom(-1);
        double[] talls = Talls(); if (talls[i] <= 0) i = Array.FindIndex(talls, t => t > 0); if (i >= 0) Roam((i, 0));
    }

    /// The number keys, not while someone types.
    void Keys17(object sender, KeyEventArgs e)
    {
        int n = e.Key is >= Key.D1 and <= Key.D7 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad7 ? e.Key - Key.NumPad1 : -1;
        if (n < 0 || Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase || InSettings || InTour || Showing == View.Inspect && !Scrolling || _alone) return;
        if (!Scrolls) return; e.Handled = true; GoToSection(n);
    }

    /// Developer check: the titles as they are now.
    internal IEnumerable<(string Name, double Size, double Left, double Top, double Seen)> TitlesNow => _titles.Select((t, i) =>
    {
        var m = t.El.RenderTransform.Value; return (PartList[i].Name, m.M11 * TitleLook.Full, m.OffsetX, m.OffsetY - TitleLook.Row / 2, t.El.Opacity);
    });
    internal string RowState => string.Join(" ", _rowNames.Where(b => b.Visibility == Visibility.Visible).Select((b, _) => _reading >= 0 && b == _rowNames[_reading] ? $"[{b.Content}]" : $"{b.Content}"));
}
