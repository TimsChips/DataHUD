using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Point = System.Windows.Point;

namespace DataHUD;

/// A number with a quiet unit after it.
public sealed class Num : TextBlock
{
    readonly Run _value = new(), _unit = new();
    Brush _base, _quiet = Panel.Dim;
    (string v, string u, Brush? c) _last = ("–", "", null);

    public Num(double size, Brush? color = null, bool bold = true)
    {
        _base = color ?? Panel.Text;
        FontSize = size; TextAlignment = TextAlignment.Right; VerticalAlignment = VerticalAlignment.Center;
        _value.FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal;
        _unit.FontSize = Math.Max(10, size * 0.62 + 2); _unit.Foreground = Panel.Dim;
        Inlines.Add(_value); Inlines.Add(_unit);
        Apply();
    }

    /// Other colors, for a taskbar of any color.
    public void Paint(Brush text, Brush quiet) { _base = text; _quiet = quiet; _unit.Foreground = quiet; Apply(); }

    /// Lighter and quieter than a number, for a word that says all is well.
    public bool Soft { set { if (_soft == value) return; _soft = value; _value.FontWeight = value ? FontWeights.Normal : FontWeights.SemiBold; Apply(); } }
    bool _soft;

    public bool IsSoft => _soft; public (string Text, string Unit) Shown => (_last.v, _last.u);
    public double Size { set { if (FontSize == value) return; FontSize = value; _unit.FontSize = Math.Max(10, value * 0.62 + 2); } }

    public void Set(string value, string unit = "", Brush? color = null)
    {
        if (_last == (value, unit, color)) return; _last = (value, unit, color);
        Apply();
    }

    void Apply()
    {
        _value.Text = _last.v; _value.Foreground = _last.v == "–" || _soft && _last.c == null ? _quiet : _last.c ?? _base;
        _unit.Text = _last.u is "" or "%" or "°" ? _last.u : "\u2009" + _last.u;
    }

}

/// A live number plus the highest value seen since the last reset.
public sealed class Stat
{
    public readonly Num Now, Top;
    readonly string _fmt, _unit, _prefix;
    public double? Peak;
    public string Kind => _fmt + _unit;
    public Stat(double size, string fmt, string unit, string prefix = "")
    {
        Now = new Num(size); Top = new Num(12, Panel.Dim, false); _fmt = fmt; _unit = unit; _prefix = prefix;
    }
    /// While this is on, only the peaks are kept and nothing is written: for a panel nobody sees.
    public static bool Quiet;
    public void Set(double? v, Brush? color = null)
    {
        if (v != null && (Peak == null || v > Peak)) Peak = v;
        if (Quiet) return;
        var (n, u) = v is { } x ? Degrees.Write(x, _fmt, _unit) : ("–", ""); Now.Set(n, u, color);
        (n, u) = Peak is { } p ? Degrees.Write(p, _fmt, _unit) : ("–", ""); Top.Set(Peak == null ? n : _prefix + n, u);
    }
}

/// A stretch of history with labelled lines.
public sealed class Chart : Canvas
{
    const double Left0 = 44;
    readonly double _w, _h;
    readonly string _unit;
    readonly TextBlock[] _labels;
    readonly TextBlock _start;
    readonly (Polyline line, Polygon area, Ellipse now, Func<Sample, double?> get)[] _series;
    /// Heat drifts, so it is drawn smoothly. Frame times and pings are not, because there the spikes are the point.
    public bool Calm { get; init; }

    public Chart(double w, double h, string unit, int lines, params (Brush color, Func<Sample, double?> get)[] series)
    {
        _w = w; _h = h; _unit = unit; Width = w; Height = h + 18;
        _labels = new TextBlock[lines];
        for (int i = 0; i < lines; i++)
        {
            double y = 7 + (h - 14) * i / (lines - 1);
            Children.Add(new Line { X1 = Left0, X2 = w, Y1 = y, Y2 = y, Stroke = Panel.Line, StrokeThickness = 1 });
            var t = _labels[i] = new TextBlock { FontSize = 10, Foreground = Panel.Dim, Width = Left0 - 7, TextAlignment = TextAlignment.Right };
            SetTop(t, y - 7); Children.Add(t);
        }
        var a = _start = new TextBlock { Text = Reach.Start, FontSize = 10, Foreground = Panel.Dim };
        var b = new TextBlock { Text = "Now", FontSize = 10, Foreground = Panel.Dim, Width = 40, TextAlignment = TextAlignment.Right };
        SetLeft(a, Left0); SetTop(a, h + 3); SetLeft(b, w - 40); SetTop(b, h + 3);
        Children.Add(a); Children.Add(b);
        var fade = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(80, 0, 0, 0), System.Windows.Media.Color.FromArgb(6, 0, 0, 0), 90); fade.Freeze();
        _series = series.Select(s => (new Polyline { Stroke = s.color, StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round }, new Polygon { Fill = s.color, OpacityMask = fade }, new Ellipse { Width = 6, Height = 6, Fill = s.color }, s.get)).ToArray();
        foreach (var s in _series) Children.Add(s.area);
        foreach (var s in _series) { Children.Add(s.line); Children.Add(s.now); }
    }

    double? Shown(double? v) => v is { } x && _unit == "°C" ? Degrees.Show(x) : v;
    /// The scale is in the unit shown, so its lines fall on round numbers.
    public void Update(IReadOnlyList<Sample> h, double min, double max)
    {
        _start.Text = Reach.Start;
        for (int i = 0; i < _labels.Length; i++) _labels[i].Text = $"{max - (max - min) * i / (_labels.Length - 1):0}{(_unit == "°C" ? Degrees.Unit : _unit)}";
        foreach (var (line, area, now, get) in _series)
        {
            var v = h.Select(s => Shown(get(s))).ToList();
            var p = line.Points = Trace(Calm ? Logic.Smooth(Reach.Thin(v)) : Reach.Thin(v, true), Left0, _w - 3, 7, _h - 7, min, max);
            now.Visibility = p.Count > 0 ? Visibility.Visible : Visibility.Hidden; if (p.Count == 0) { area.Points = new(); continue; }
            SetLeft(now, p[^1].X - 3); SetTop(now, p[^1].Y - 3);
            if (Calm || _series.Length == 1) area.Points = new(p.Prepend(new Point(p[0].X, _h - 7)).Append(new Point(p[^1].X, _h - 7)));
        }
    }

    /// Picks a scale that fits what is in view.
    public void Fit(IReadOnlyList<Sample> h, double least, bool zero)
    {
        var have = _series.SelectMany(s => h.Select(x => Shown(s.get(x)))).Where(v => v != null).Select(v => v!.Value).DefaultIfEmpty(zero ? 0 : 50).ToList();
        var (min, max) = Logic.Fit(have.Min(), have.Max(), _labels.Length, _unit == "°C" && Degrees.F ? least * 1.8 : least, zero); Update(h, min, max);
    }

    public static PointCollection Trace(IReadOnlyList<double?> h, double x0, double x1, double top, double bottom, double min, double max)
    {
        var p = new PointCollection();
        for (int i = 0; i < h.Count; i++)
            if (h[i] is { } v) p.Add(new Point(x1 - (h.Count - 1 - i) * (x1 - x0) / (Reach.Points - 1), bottom - Math.Clamp((v - min) / (max - min), 0, 1) * (bottom - top)));
        return p;
    }
}

/// A rounded track with a fill, and an optional mark showing where "hot" begins.
public sealed class Meter : Grid
{
    readonly Border _fill = new() { CornerRadius = new CornerRadius(3), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
    readonly double? _mark;
    double _v;
    public Meter(double height = 6, double? mark = null)
    {
        _mark = mark; Height = height + (mark == null ? 0 : 6); VerticalAlignment = VerticalAlignment.Center; ClipToBounds = false;
        _fill.Height = height;
        Children.Add(new Border { Height = height, Background = Panel.Track, CornerRadius = new CornerRadius(3) });
        Children.Add(_fill);
        if (mark != null)
        {
            var m = new Border { Width = 2, Background = Panel.Dim, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            Children.Add(m);
            SizeChanged += (_, _) => m.Margin = new Thickness(ActualWidth * mark.Value, 0, 0, 0);
        }
        SizeChanged += (_, _) => Fit();
    }
    public void Set(double? fraction, Brush color) { _v = Math.Clamp(fraction ?? 0, 0, 1); _fill.Background = color; Fit(); }
    void Fit() => _fill.Width = _v <= 0 ? 0 : Math.Max(4, ActualWidth * _v);
}
