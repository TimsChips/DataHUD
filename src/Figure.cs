using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FlowDirection = System.Windows.FlowDirection;
using FontFamily = System.Windows.Media.FontFamily;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace DataHUD;

/// One reading of a widget as it is drawn.
public sealed class Strand
{
    public required WidgetRow Row; public required Gauge Gauge; public Shown Shown; public readonly List<double?> Line = new();
    public Brush Color => Shown.Level is null or Level.Good ? Gauge.Color : Theme.Status[Shown.Level.Value];
    public Brush WordColor => Shown.Level is { } l ? Clear(l) : Theme.Dim;
    public Brush NumberColor => Shown.Text == "–" ? Theme.Dim : Shown.Level is null or Level.Good or Level.Info ? Theme.Text : Clear(Shown.Level.Value);

    static readonly Dictionary<(string, string, Level), Brush> Made = new();
    /// The color of a level, moved a little towards the color of the text where it needs that to be read on a widget, whatever window is behind it. Most need hardly any.
    public static Brush Clear(Level l)
    {
        var key = (Theme.Now.Name, WarnColors.Now, l); if (Made.TryGetValue(key, out var had)) return had; Color own = Theme.Now[l.ToString()], text = Theme.Now["Text"], best = own;
        for (double f = 0; f <= 1 && Grounds().Min(g => Theme.Contrast(best = Mix(text, own, f), g)) < 4.55; f += 0.02) { } // as on the cards
        var b = new SolidColorBrush(best); b.Freeze(); if (Made.Count > 200) Made.Clear(); return Made[key] = b;
    }
    /// What the card looks like over a black, a gray and a white window.
    internal static IEnumerable<Color> Grounds() => new byte[] { 0, 128, 255 }.Select(d => Mix(Theme.Now["Card"], System.Windows.Media.Color.FromRgb(d, d, d), Widget.Solid / 255.0));
    static Color Mix(Color a, Color b, double f) { byte M(byte x, byte y) => (byte)Math.Round(y + (x - y) * f); return System.Windows.Media.Color.FromRgb(M(a.R, b.R), M(a.G, b.G), M(a.B, b.B)); }
}

/// The shape of a widget. It only draws, and knows how large it is. Everything is measured at medium size.
public abstract class Figure
{
    /// Also what is saved, so it never changes.
    public abstract string Name { get; }
    /// A small picture of it for the options, in a square of 16.
    public abstract string Icon { get; }
    /// How many readings it has room for.
    public virtual int Most => 1;
    public bool Lists => Most > 1;
    public abstract Size Area(WidgetSpec s);
    /// The middle of the X.
    public abstract Point Cross(Size area);
    /// How much of a reading has to be read for it.
    public virtual View Needs(WidgetSpec s, WidgetRow r) => s.Shows;
    /// The reading at a point.
    public virtual int RowAt(WidgetSpec s, Point p) => 0;
    public abstract void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots);

    public static readonly Dial Dial = new(); public static readonly Blade Blade = new(); public static readonly Tablet Board = new();
    public static readonly Figure[] All = { Dial, new Hex(), new Arc(), new Tank(), Blade, Board };
    /// An unknown shape, such as one from a newer version, is drawn as the first one.
    public static Figure Of(string? name) => All.FirstOrDefault(f => f.Name == name) ?? Dial;

    // ---- what they have in common ----

    static readonly Typeface Plain = new("Segoe UI Variable Text, Segoe UI"), Bold = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// A line of words around, after or before x (side 0, 1 or -1). When it is too long it gets smaller, and is cut only when it would become too small to read. Gives back how wide it is.
    protected static double Text(DrawingContext d, string s, double x, double middle, double size, Brush color, bool bold, double wide, double dots, string unit = "", int side = 0)
    {
        if (s == "" || wide <= 0) return 0; string all = s + (unit is "" or "%" ? unit : "\u2009" + unit);
        var t = new FormattedText(all, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? Bold : Plain, size, color, dots); if (all.Length > s.Length) { t.SetFontSize(size * 0.45 + 1, s.Length, all.Length - s.Length); t.SetForegroundBrush(Theme.Dim, s.Length, all.Length - s.Length); t.SetFontWeight(FontWeights.Normal, s.Length, all.Length - s.Length); }
        double k = t.Width > wide ? Math.Max(0.72, wide / t.Width) : 1; if (t.Width * k > wide + 0.5) { t.MaxTextWidth = wide / k; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; }
        double w = t.Width * k; d.PushTransform(new MatrixTransform(k, 0, 0, k, side == 0 ? x - w / 2 : side > 0 ? x : x - w, middle - t.Height * k / 2)); d.DrawText(t, new Point()); d.Pop(); return w;
    }
    /// The number. A word in its place, such as Stable, is smaller. poured: it stands on the faint color of its own warning, so it keeps the color of the text; the sign and the fill say the rest.
    protected static double Number(DrawingContext d, Strand r, double x, double middle, double size, double wide, double dots, int side = 0, bool poured = false) => Text(d, r.Shown.Text, x, middle, r.Shown.Text.Length > 1 && !char.IsDigit(r.Shown.Text[0]) ? size * 0.55 : size, poured && Warns(r) ? Theme.Text : r.NumberColor, true, wide, dots, r.Shown.Unit, side);

    protected static bool Warns(Strand r) => r.Shown.Level >= Level.Warn;
    /// A warning also has its shape, so nobody has to tell the colors apart.
    protected static void Sign(DrawingContext d, Strand r, double x, double middle, double size = 9)
    {
        if (!Warns(r)) return; var c = WarnColors.Corners(r.Shown.Level!.Value)!; var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(c[0].X, c[0].Y), true, true); foreach (var p in c.Skip(1)) o.LineTo(new(p.X, p.Y), true, true); } g.Freeze();
        d.PushTransform(new MatrixTransform(size, 0, 0, size, x - size / 2, middle - size / 2)); d.DrawGeometry(r.Color, new Pen(r.Color, WarnColors.Pen(r.Shown.Level.Value)) { LineJoin = PenLineJoin.Round }, g); d.Pop();
    }
    /// The word, and below it the shape of a warning.
    protected static void Word(DrawingContext d, Strand r, double x, double middle, double size, double wide, double dots, bool poured = false) { Text(d, r.Shown.Word, x, middle, size, poured && Warns(r) ? Theme.Text : r.WordColor, true, wide, dots); /* red on red can't be read */ Sign(d, r, x, middle + 13.5); }
    protected static void Three(DrawingContext d, Shown s, double x, double top, double apart, double dots, double big = 10.5, Brush? quiet = null)
    {
        foreach (var (what, v, at) in new[] { ("Low", s.Low, x - apart), ("Avg", s.Average, x), ("High", s.High, x + apart) }) { Text(d, what, at, top, 7.5, quiet ?? Theme.Dim, false, apart - 2, dots); Text(d, v, at, top + 10, big, Theme.Text, true, apart - 2, dots); }
    }

    protected static Geometry Shape(params Point[] p) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p[0], true, true); foreach (var q in p.Skip(1)) c.LineTo(q, true, true); } g.Freeze(); return g; }
    /// The surface of a shape, with a quiet edge.
    protected static void Body(DrawingContext d, Brush back, Geometry shape) => d.DrawGeometry(back, new Pen(Theme.Edge, 0.8) { LineJoin = PenLineJoin.Round }, shape);

    /// The same line as on the Graphs tab: smoothed only for heat, on the same scale.
    protected static void Line(DrawingContext d, Strand r, Rect at, bool well = true)
    {
        var v = r.Gauge.Unit == "°C" ? Logic.Smooth(r.Line) : (IReadOnlyList<double?>)r.Line; double low = double.MaxValue, high = double.MinValue; foreach (var x in v) if (x is { } y) { low = Math.Min(low, y); high = Math.Max(high, y); }
        if (well) d.DrawRoundedRectangle(Theme.Well, null, at, 3, 3); if (low > high) return; var (min, max) = Logic.Zoom(low, high, r.Gauge.Unit);
        Point P(int i) => new(at.Right - (v.Count - 1 - i) * at.Width / (Reach.Points - 1), at.Bottom - 2 - Math.Clamp((v[i]!.Value - min) / (max - min), 0, 1) * (at.Height - 4));
        StreamGeometry line = new(), area = new();
        using (var a = line.Open()) using (var b = area.Open())
            for (int i = 0; i < v.Count;)
            {
                if (v[i] == null) { i++; continue; }
                var p = P(i); a.BeginFigure(p, false, false); b.BeginFigure(new(p.X, at.Bottom), true, true); b.LineTo(p, false, false);
                for (i++; i < v.Count && v[i] != null; i++) { p = P(i); a.LineTo(p, true, true); b.LineTo(p, false, false); }
                b.LineTo(new(p.X, at.Bottom), false, false);
            }
        line.Freeze(); area.Freeze(); d.PushOpacity(0.16); d.DrawGeometry(r.Color, null, area); d.Pop(); d.DrawGeometry(null, new Pen(r.Color, 1.3) { LineJoin = PenLineJoin.Round }, line);
    }

    protected static Geometry Round(Point middle, double r, double from, double turn)
    {
        Point At(double degrees) { double a = degrees * Math.PI / 180; return new(middle.X + Math.Cos(a) * r, middle.Y + Math.Sin(a) * r); }
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(At(from), false, false); c.ArcTo(At(from + turn), new Size(r, r), 0, turn > 180, SweepDirection.Clockwise, true, false); } g.Freeze(); return g;
    }
    /// The ring of the Dial and the Arc, filled as far as the value goes.
    protected static void Ring(DrawingContext d, Strand r, Point middle, double radius, double thick, double from, double turn, Geometry full)
    {
        Pen P(Brush b) => new(b, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        d.DrawGeometry(null, P(Theme.Track), full); if (r.Shown.Share > 0.004) d.DrawGeometry(null, P(r.Color), r.Shown.Share >= 1 ? full : Round(middle, radius, from, turn * r.Shown.Share));
    }
    /// Fills a shape from the bottom, faintly, so the words on it can still be read. wave: how high the top of it swings.
    protected static void Pour(DrawingContext d, Strand r, Geometry shape, double top, double bottom, double left, double right, double wave)
    {
        if (r.Shown.Share <= 0.004) return; double y = bottom - (bottom - top) * r.Shown.Share, w = (right - left) / 2; StreamGeometry line = new(), full = new();
        void Top(StreamGeometryContext c, bool drawn) { for (int i = 0; i < 2; i++) { double x = left + i * w, up = i == 0 ? -wave : wave; c.BezierTo(new(x + w / 3, y + up), new(x + w * 2 / 3, y + up), new(x + w, y), drawn, true); } }
        using (var c = line.Open()) { c.BeginFigure(new(left, y), false, false); Top(c, true); } using (var c = full.Open()) { c.BeginFigure(new(left, y), true, true); Top(c, false); c.LineTo(new(right, bottom), false, false); c.LineTo(new(left, bottom), false, false); }
        line.Freeze(); full.Freeze(); d.PushClip(shape); d.PushOpacity(0.17); d.DrawGeometry(r.Color, null, full); d.Pop(); d.PushOpacity(0.45); d.DrawGeometry(null, new Pen(r.Color, 1.6), line); d.Pop(); d.Pop(); // the line can run behind small words
    }
}
