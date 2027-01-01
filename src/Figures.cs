using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace DataHUD;

/// Fills from the bottom with the value.
public sealed class Hex : Figure
{
    public override string Name => "Hex"; public override string Icon => "M8,1.5 L14,4.8 L14,11.2 L8,14.5 L2,11.2 L2,4.8 Z";
    static readonly Geometry Full = Shape(new(75, 1), new(147, 42), new(147, 124), new(75, 165), new(3, 124), new(3, 42));
    public override Size Area(WidgetSpec s) => new(150, 166);
    public override Point Cross(Size area) => new(128, 19);
    public override void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots)
    {
        var r = rows[0]; bool chart = s.Shows != View.Glance, all = s.Shows == View.Inspect; d.DrawGeometry(back, null, Full); Pour(d, r, Full, 1, 165, 3, 147, 0); d.DrawGeometry(null, new Pen(Theme.Track, 2) { LineJoin = PenLineJoin.Round }, Full);
        Text(d, s.Words(r.Gauge), 75, all ? 35 : 40, 11, Theme.Words, false, all ? 84 : 98, dots); Number(d, r, 75, all ? 57 : chart ? 66 : 80, all ? 27 : chart ? 33 : 44, 126, dots, poured: true);
        if (chart) Line(d, r, all ? new(29, 73, 92, 18) : new(28, 87, 94, 24)); if (all) Three(d, r.Shown, 75, 99, 34, dots, quiet: Theme.Words); Word(d, r, 75, all ? 127 : 126, 11.5, 112, dots, true);
    }
}

/// Half a circle with a thick ring, for a large number.
public sealed class Arc : Figure
{
    public override string Name => "Arc"; public override string Icon => "M1.5,11.5 A6.5,6.5 0 0 1 14.5,11.5";
    const double Wide = 236, Mid = Wide / 2; static readonly Point Middle = new(Mid, Mid); static readonly Geometry Full = Round(Middle, 103, 180, 180), Short = Under(152), Long = Under(174);
    static Geometry Under(double h)
    {
        var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(1, Mid), true, true); c.ArcTo(new(Wide - 1, Mid), new Size(Mid - 1, Mid - 1), 0, false, SweepDirection.Clockwise, true, true); c.LineTo(new(Wide - 1, h - 17), true, true); c.ArcTo(new(Wide - 17, h - 1), new Size(16, 16), 0, false, SweepDirection.Clockwise, true, true); c.LineTo(new(17, h - 1), true, true); c.ArcTo(new(1, h - 17), new Size(16, 16), 0, false, SweepDirection.Clockwise, true, true); } g.Freeze(); return g;
    }
    public override Size Area(WidgetSpec s) => new(Wide, s.Shows == View.Inspect ? 174 : 152);
    public override Point Cross(Size area) => new(206, 27);
    public override void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots)
    {
        var r = rows[0]; bool chart = s.Shows != View.Glance, all = s.Shows == View.Inspect; Body(d, back, all ? Long : Short); Ring(d, r, Middle, 103, 14, 180, 180, Full);
        Number(d, r, Mid, chart ? 67 : 80, chart ? 46 : 56, 140, dots); if (chart) Line(d, r, new(Mid - 66, 95, 132, 25)); if (all) Three(d, r.Shown, Mid, 129, 44, dots, 11);
        double low = Area(s).Height - 14, word = Text(d, r.Shown.Word, Wide - 16, low, 12, r.WordColor, true, 112, dots, side: -1); if (Warns(r)) { Sign(d, r, Wide - 16 - word - 10, low); word += 16; }
        Text(d, s.Words(r.Gauge), 16, low, 12, Theme.Dim, false, Wide - 40 - word, dots, side: 1);
    }
}

/// An upright capsule that fills like a liquid. The wave on top stands still.
public sealed class Tank : Figure
{
    public override string Name => "Tank"; public override string Icon => "M4,5.5 A4,4 0 0 1 12,5.5 L12,10.5 A4,4 0 0 1 4,10.5 Z M4,9 C6,7.5 10,10.5 12,9";
    static Geometry Capsule(double h) { var g = new RectangleGeometry(new(1, 1, 82, h - 2), 41, 41); g.Freeze(); return g; }
    static readonly Geometry Short = Capsule(192), Long = Capsule(214);
    public override Size Area(WidgetSpec s) => new(84, s.Shows == View.Inspect ? 214 : 192);
    public override Point Cross(Size area) => new(71, 13);
    public override void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots)
    {
        var r = rows[0]; bool chart = s.Shows != View.Glance, all = s.Shows == View.Inspect; var full = all ? Long : Short; double h = Area(s).Height; d.DrawGeometry(back, null, full); Pour(d, r, full, 1, h - 1, 1, 83, 5); d.DrawGeometry(null, new Pen(Theme.Track, 2), full);
        Text(d, s.Words(r.Gauge), 42, 38, 10.5, Theme.Words, false, 68, dots); Number(d, r, 42, chart ? 63 : 84, 27, 72, dots, poured: true); if (chart) Line(d, r, new(10, 82, 64, 28)); if (all) Three(d, r.Shown, 42, 121, 23, dots, 10, Theme.Words);
        Word(d, r, 42, all ? 152 : chart ? 130 : 118, 10.5, 72, dots, true);
    }
}

/// A slanted strip with up to four readings side by side.
public sealed class Blade : Figure
{
    public override string Name => "Blade"; public override string Icon => "M4,4.5 L15,4.5 L12,11.5 L1,11.5 Z M8,4.5 L5,11.5 M11.7,4.5 L8.7,11.5"; public override int Most => 4;
    const double Cell = 88, Slant = 16, End = 18; // the X has the end for itself
    static double Head(WidgetSpec s) => s.OwnLabel == "" ? 0 : 15;
    public override Size Area(WidgetSpec s) => new(s.Here.Count() * Cell + Slant + End, Head(s) + (s.Shows == View.Glance ? 46 : s.Shows == View.Look ? 64 : 77));
    public override Point Cross(Size area) => new(area.Width - 12.5, 12.5);
    public override int RowAt(WidgetSpec s, Point p) => Math.Clamp((int)((p.X - Slant / 2) / Cell), 0, s.Here.Count() - 1);
    public override void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots)
    {
        var a = Area(s); double top = Head(s); double Lean(double y) => Slant * (1 - y / a.Height); Body(d, back, Shape(new(Slant, 1), new(a.Width - 1, 1), new(a.Width - 1 - Slant, a.Height - 1), new(1, a.Height - 1)));
        if (top > 0) Text(d, s.OwnLabel, Lean(10) + 10, 11, 10.5, Theme.Dim, true, a.Width - 60, dots, side: 1);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i]; double x = i * Cell, y = top; double At(double h) => x + Lean(y + h) + Cell / 2;
            if (i > 0) d.DrawLine(new Pen(Theme.Track, 1), new(x + Lean(y + 7), y + 7), new(x + Lean(a.Height - 7), a.Height - 7));
            Text(d, r.Gauge.Short, At(12), y + 12, 10, Theme.Dim, false, Cell - (Warns(r) ? 30 : 14), dots); Sign(d, r, At(12) + Cell / 2 - 11, y + 12, 8); Number(d, r, At(30), y + 30, 22, Cell - 12, dots);
            if (s.Shows != View.Glance) Line(d, r, new(At(51) - Cell / 2 + 9, y + 43, Cell - 18, 15), false); if (s.Shows == View.Inspect) Text(d, r.Shown.High == "–" ? "–" : $"{r.Shown.Low} – {r.Shown.High}", At(67), y + 67, 9, Theme.Dim, false, Cell - 16, dots);
        }
    }
}

/// A panel with two cut corners and up to five readings below each other, each with a chart as large as chosen.
public sealed class Tablet : Figure // the sensors have a Board already
{
    public override string Name => "Board"; public override string Icon => "M1.5,2.5 L11.5,2.5 L14.5,5.5 L14.5,13.5 L4.5,13.5 L1.5,10.5 Z M4,6.5 L11,6.5 M4,9.5 L11,9.5"; public override int Most => 5;
    const double Wide = 214, Cut = 18, In = 14;
    static double Head(WidgetSpec s) => s.OwnLabel == "" ? 23 : 31; // below the X either way
    static double Tall(WidgetSpec s, WidgetRow r) => r.Drawn == "S" ? 22 : r.Drawn == "M" ? 27 : s.Shows == View.Inspect ? 70 : 57;
    public override Size Area(WidgetSpec s) => new(Wide, Head(s) + s.Here.Sum(r => Tall(s, r)) + 11);
    public override Point Cross(Size area) => new(area.Width - 12.5, 12.5);
    public override View Needs(WidgetSpec s, WidgetRow r) => r.Drawn == "S" ? View.Glance : r.Drawn == "L" && s.Shows == View.Inspect ? View.Inspect : View.Look;
    public override int RowAt(WidgetSpec s, Point p) { double y = Head(s); int i = 0; foreach (var r in s.Here) { y += Tall(s, r); if (p.Y < y) return i; i++; } return i - 1; }
    public override void Draw(DrawingContext d, WidgetSpec s, IReadOnlyList<Strand> rows, Brush back, double dots)
    {
        var a = Area(s); Body(d, back, Shape(new(1, 1), new(Wide - 1 - Cut, 1), new(Wide - 1, 1 + Cut), new(Wide - 1, a.Height - 1), new(1 + Cut, a.Height - 1), new(1, a.Height - 1 - Cut)));
        if (s.OwnLabel != "") Text(d, s.OwnLabel, In, 17, 12, Theme.Text, true, Wide - In - 34, dots, side: 1); double y = Head(s);
        foreach (var r in rows)
        {
            bool large = r.Row.Drawn == "L", small = r.Row.Drawn == "S"; double tall = Tall(s, r.Row), mid = y + (large ? 13 : tall / 2); if (y > Head(s)) d.DrawLine(new Pen(Theme.Line, 1), new(In, y), new(Wide - In, y));
            d.DrawRoundedRectangle(r.Color, null, new(In, mid - 5, 2.5, 10), 1.2, 1.2); double n = Number(d, r, Wide - In, mid, large ? 19 : 16, 74, dots, -1); Sign(d, r, Wide - In - n - 9, mid, 8);
            Text(d, r.Gauge.Short, In + 8, mid, 11.5, Theme.Dim, false, large || small ? 92 : 70, dots, side: 1); if (!large && !small) Line(d, r, new(95, y + 5, 46, tall - 10), false);
            if (large) { Line(d, r, new(In, y + 25, Wide - 2 * In, 27)); if (s.Shows == View.Inspect) { Text(d, $"Low {r.Shown.Low}", In, y + 60, 9.5, Theme.Dim, false, 80, dots, side: 1); Text(d, $"High {r.Shown.High}", Wide - In, y + 60, 9.5, Theme.Dim, false, 80, dots, side: -1); } }
            y += tall;
        }
    }
}
