using System;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace DataHUD;

/// The dot that says how things are. Its shape changes with its color, so nobody has to tell the colors apart.
/// With Cute Faces on it is larger and has a small face, and with a birthstone theme that stone stands in for it as long as nothing is wrong.
public sealed class Sign : FrameworkElement
{
    const double Small = 15, Usual = 0.6; // under Small a face is only specks; Usual is how much of a large spot the plain dot fills
    Level _level; Brush _fill = System.Windows.Media.Brushes.Transparent; Theme? _gem; bool _plain;
    public Level Level { get => _level; set { if (_level != value) { _level = value; InvalidateVisual(); } } }
    public Brush Fill { get => _fill; set { if (_fill != value) { _fill = value; InvalidateVisual(); } } } // the shared brushes recolor by themselves
    public Theme? Gem { get => _gem; set { if (_gem != value) { _gem = value; InvalidateVisual(); } } }
    /// No face of its own, for when something else is drawn on it.
    public bool Plain { set { if (_plain != value) { _plain = value; InvalidateVisual(); } } }

    protected override Size MeasureOverride(Size room) => new(0, 0); // Width and Height decide

    protected override void OnRender(DrawingContext d)
    {
        double n = Math.Min(ActualWidth, ActualHeight); if (n < 1) return;
        d.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(RenderSize)); // the tooltip and clicks work on its corners too
        bool cute = Theme.Cute && n >= Small; double k = n >= Small && !cute ? Usual : 1; d.PushTransform(new MatrixTransform(n / 32 * k, 0, 0, n / 32 * k, n * (1 - k) / 2, n * (1 - k) / 2));
        if (cute && _gem?.Group == 2 && _level < Level.Warn) Stone(d, _gem!);
        else
        {
            if (WarnColors.Corners(_level) is { } c) d.DrawGeometry(_fill, new Pen(_fill, WarnColors.Pen(_level) * 32) { LineJoin = PenLineJoin.Round }, Path(c));
            else d.DrawEllipse(_fill, null, new Point(16, 16), 16, 16);
            if (cute && !_plain) Face(d, _level >= Level.High ? 20 : 15, _level, Ink());
        }
        d.Pop();
    }

    static Geometry Path((double X, double Y)[] c)
    {
        var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(c[0].X * 32, c[0].Y * 32), true, true); foreach (var p in c) o.LineTo(new(p.X * 32, p.Y * 32), true, true); } g.Freeze(); return g;
    }

    static readonly SolidColorBrush Dark = Solid("#2B2230"), White = Solid("#FFFFFF");
    static SolidColorBrush Solid(string hex) => Solid((Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
    static SolidColorBrush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    Brush Ink() => _fill is SolidColorBrush { Color: var c } && Theme.Contrast(c, Colors.White) > 4 ? White : Dark;

    static void Face(DrawingContext d, double y, Level mood, Brush ink)
    {
        const double x = 16, s = 1.5; var pen = new Pen(ink, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        d.DrawEllipse(ink, null, new(x - 3.2 * s, y), 1.2 * s, 1.2 * s); d.DrawEllipse(ink, null, new(x + 3.2 * s, y), 1.2 * s, 1.2 * s);
        void Mouth(double at, double bend) { var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new(x - 1.8 * s, y + at * s), false, false); o.QuadraticBezierTo(new(x, y + (at + bend) * s), new(x + 1.8 * s, y + at * s), true, false); } g.Freeze(); d.DrawGeometry(null, pen, g); }
        if (mood == Level.Hot) d.DrawEllipse(ink, null, new(x, y + 3.6 * s), 1.3 * s, 1.6 * s); else if (mood == Level.High) Mouth(3.8, -2.2); else if (mood == Level.Warn) Mouth(2.9, 0); else Mouth(1.9, 2.2);
    }

    static string Cut(string stone) => stone switch
    {
        "Garnet" or "Topaz" => "M16 2 28 9V23L16 30 4 23V9Z", "Amethyst" => "M16 2C21 9 27 14 27 20A11 10 0 0 1 5 20C5 14 11 9 16 2Z", "Aquamarine" or "Emerald" => "M9 3H23L28 8V24L23 29H9L4 24V8Z",
        "Diamond" => "M8 4H24L30 12 16 29 2 12Z", "Ruby" => "M16 29C5 20 2 15 2 10.5A7 7 0 0 1 16 8 7 7 0 0 1 30 10.5C30 15 27 20 16 29Z", "Pearl" => "M16 3A13 13 0 1 1 15.99 3Z",
        "Peridot" or "Turquoise" => "M11 4H21Q28 4 28 11V21Q28 28 21 28H11Q4 28 4 21V11Q4 4 11 4Z", _ => "M16 4C25 4 30 9.5 30 16S25 28 16 28 2 22.5 2 16 7 4 16 4Z",
    };

    static void Stone(DrawingContext d, Theme t)
    {
        var s = t.Motion!.Sparks; var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1) }; // the stone's colors come after the sparkle's
        if (t.Name == "Opal") for (int i = 0; i < 4; i++) fill.GradientStops.Add(new((Color)System.Windows.Media.ColorConverter.ConvertFromString(new[] { "#BFE6F7", "#F9CFE2", "#DCCBFA", "#C6F0D6" }[i]), i / 3.0));
        else { fill.GradientStops.Add(new(s[1], 0)); fill.GradientStops.Add(new(s[2], 0.55)); }
        d.DrawGeometry(fill, new Pen(Solid(s[3]), 1.8) { LineJoin = PenLineJoin.Round }, Geometry.Parse(Cut(t.Name)));
        var blush = Solid(Color.FromArgb(190, s[4].R, s[4].G, s[4].B)); d.DrawEllipse(blush, null, new(7.9, 18.6), 1.9, 1.7); d.DrawEllipse(blush, null, new(24.1, 18.6), 1.9, 1.7);
        Face(d, 15.5, Level.Good, Dark);
    }
}

/// A card. Its corners are rounder with a birthstone theme and Cute Faces.
public sealed class Rounded : System.Windows.Controls.Border { public Rounded() => SetResourceReference(CornerRadiusProperty, "Corner"); }
