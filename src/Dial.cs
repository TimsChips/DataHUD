using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace DataHUD;

/// The round widget: a disc, a ring that fills with the value, the number and, when asked, a small chart and the lowest, average and highest.
public sealed class Dial : Figure
{
    public override string Name => "Dial"; public override string Icon => "M3.8,12.2 A6,6 0 1 1 12.2,12.2";
    const double Side = 150, Mid = Side / 2, Radius = 68, From = 135, Turn = 270, Room = 55;
    static readonly Point Middle = new(Mid, Mid); static readonly Geometry Full = Round(Middle, Radius, From, Turn), Ticks = Marks();
    public override Size Area(WidgetSpec s) => new(Side, Side);
    public override Point Cross(Size area) => new(132, 18);

    static Geometry Marks()
    {
        Point At(double degrees, double r) { double a = degrees * Math.PI / 180; return new(Mid + Math.Cos(a) * r, Mid + Math.Sin(a) * r); }
        var g = new StreamGeometry(); using (var c = g.Open()) /* not at the ends, where the word is */ for (int i = 1; i < 20; i++) { double a = From + Turn * i / 20; c.BeginFigure(At(a, 61), false, false); c.LineTo(At(a, i % 5 == 0 ? 55.5 : 57.5), true, false); } g.Freeze(); return g;
    }
    /// How wide a line of text can be between two heights without touching the ticks.
    public static double Wide(double top, double bottom) { double d = Math.Max(Math.Abs(top - Mid), Math.Abs(bottom - Mid)); return d >= Room ? 0 : 2 * Math.Sqrt(Room * Room - d * d); }

    public override void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots)
    {
        var r = rows[0]; bool chart = s.Shows != View.Glance, all = s.Shows == View.Inspect; d.DrawEllipse(back, new Pen(Theme.Edge, 0.8), Middle, Mid - 0.8, Mid - 0.8);
        Ring(d, r, Middle, Radius, 7, From, Turn, Full); d.DrawGeometry(null, new Pen(Theme.Edge, 1), Ticks);
        double name = all ? 34 : 37, number = all ? 55 : chart ? 61 : 73, size = all ? 25 : chart ? 32 : 42;
        Text(d, s.Words(r.Gauge), Mid, name, all ? 10 : 11, Theme.Dim, false, Wide(name - 6, name + 6), dots); Number(d, r, Mid, number, size, Wide(number - size * 0.4, number + size * 0.4), dots);
        if (chart) Line(d, r, all ? new(Mid - 42, 69, 84, 16) : new(Mid - 41, 79, 82, 22)); if (all) Three(d, r.Shown, Mid, 92.5, 30, dots);
        Word(d, r, Mid, all ? 121 : chart ? 119 : 117, all ? 10.5 : 11.5, Warns(r) ? 72 : 80, dots); // the gap in the ring is its place
    }
}
