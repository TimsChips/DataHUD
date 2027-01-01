using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace DataHUD;

/// The base of the Inspect charts: the chosen span from left to right, with a line and a readout under the pointer.
public abstract class Trace : FrameworkElement
{
    protected IReadOnlyList<Sample> H = Array.Empty<Sample>();
    protected virtual double Left => 0;
    protected virtual double Right => 0;
    int? _at;
    /// Raised with the reading under the pointer and how many seconds ago it was, or null when the pointer leaves.
    public event Action<(Sample s, int ago)?>? Pointed;

    protected Trace()
    {
        MouseMove += (_, e) => Point((int)Math.Round(H.Count - 1 - (ActualWidth - Right - e.GetPosition(this).X) * (Reach.Seconds - 1) / Span));
        MouseLeave += (_, _) => Point(null);
    }
    public void Point(int? i) { _at = i >= 0 && i < H.Count ? i : null; Tell(); InvalidateVisual(); }
    void Tell() => Pointed?.Invoke(_at is { } i && i < H.Count ? (H[i], H.Count - 1 - i) : null);
    public void Show(IReadOnlyList<Sample> h) { H = h; if (_at != null) Tell(); InvalidateVisual(); }

    double Span => Math.Max(1, ActualWidth - Left - Right);
    protected double X(double i) => ActualWidth - Right - (H.Count - 1 - i) * Span / (Reach.Seconds - 1);
    protected static Pen Thin(Brush b, double w = 1, bool dash = false) => new(b, w) { DashStyle = dash ? new DashStyle(new[] { 5.0, 3 }, 0) : DashStyles.Solid };

    protected FormattedText Words(string s, Brush b, double size = 10) =>
        new(s, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    protected void Say(DrawingContext d, string s, double x, double y, double align = 0, Brush? b = null)
    {
        var t = Words(s, b ?? Theme.Dim); d.DrawText(t, new Point(x - t.Width * align, y - t.Height / 2));
    }

    /// Small marks, and longer ones with the time.
    protected void Ruler(DrawingContext d, double y)
    {
        int all = Reach.Seconds, big = all switch { 60 => 15, 300 => 60, 900 => 180, _ => 600 }, small = all switch { 60 => 5, 300 => 10, 900 => 60, _ => 120 };
        for (int s = 0; s <= all; s += small)
        {
            double x = ActualWidth - Right - s * Span / all; bool named = s % big == 0; d.DrawLine(Thin(Theme.Edge, 0.8), new Point(x, y), new Point(x, y + (named ? 5 : 2.5)));
            if (named) Say(d, s == 0 ? "Now" : $"{s / 60}:{s % 60:00}", x, y + 12, s == 0 ? 1 : s == all ? 0 : 0.5);
        }
    }

    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 20) return;
        d.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(RenderSize)); // so the pointer is noticed everywhere
        Draw(d);
        if (_at is { } i && i < H.Count) d.DrawLine(Thin(Theme.Text, 0.8), new Point(X(i), 0), new Point(X(i), ActualHeight - 18));
    }
    protected abstract void Draw(DrawingContext d);
}

/// One thin row for each kind of trouble, so things that happen together line up.
public sealed class Lanes : Trace
{
    public const double Row = 15;
    public static readonly string[] Names = { "Heat", "CPU Limit", "GPU Limit", "Memory Full", "Drive Limit", "Stutter", "Slow Ping", "Busiest App" };
    public Lanes() => Height = Names.Length * Row + 24;

    protected override void Draw(DrawingContext d)
    {
        for (int r = 0; r < Names.Length; r++) { double y = r * Row + Row / 2; d.DrawLine(Thin(Theme.Line, 0.8), new Point(0, y), new Point(ActualWidth, y)); }
        var marks = Logic.Settle(Logic.Story(H), Reach.Step, Reach.Total - H.Count);
        for (int r = 0; r < Names.Length - 1; r++)
            for (int i = 0; i < marks.Count;)
            {
                var v = marks[i][r]; int from = i; while (i < marks.Count && marks[i][r] == v) i++;
                if (v == Level.Good) continue;
                double x = X(from), w = Math.Max(1.6, X(i - 1) - x + ActualWidth / (Reach.Seconds - 1));
                d.DrawRectangle(v == Level.Info ? Theme.Gpu : Theme.Status[v], null, new Rect(Math.Min(x, ActualWidth - w), r * Row + 3.5, w, Row - 7));
            }
        // Ten seconds at a time, so an app that is busiest for a moment doesn't cut the row into slivers.
        double top = (Names.Length - 1) * Row; var apps = Logic.Busiest(H.Select(s => s.App).ToList(), 10 * Reach.Step); bool odd = false;
        for (int i = 0; i < apps.Count; odd = !odd)
        {
            string? a = apps[i]; int from = i; while (i < apps.Count && apps[i] == a) i++;
            if (a == null) continue;
            var box = new Rect(new Point(Math.Max(0, X(from)), top + 1), new Point(Math.Max(1, X(i - 1) + ActualWidth / (Reach.Seconds - 1) - 1), top + Row));
            d.DrawRectangle(odd ? Theme.Track : Theme.Raised, null, box);
            var t = Words(a, Theme.Text, 9.5); if (t.Width + 6 <= box.Width) d.DrawText(t, new Point(box.X + 4, box.Y + (box.Height - t.Height) / 2));
        }
        Ruler(d, Names.Length * Row + 3);
    }
}

/// Every CPU thread over time. Brighter means busier.
public sealed class CoreMap : Trace
{
    const double Row = 11;
    public double[] Clocks = Array.Empty<double>(); // GHz of each thread, when known
    protected override double Left => 48;
    protected override double Right => Clocks.Length > 0 ? 88 : 30;
    public CoreMap() => Height = 16 * Row + 22;

    protected override void Draw(DrawingContext d)
    {
        int count = H.LastOrDefault()?.Cores?.Length ?? 0; if (count == 0) { Say(d, "Waiting for the first readings.", Left, 20); return; }
        int join = (count + 15) / 16, rows = (count + join - 1) / join; double h = 16 * Row / rows;
        double? Of(Sample s, int r) { if (s.Cores is not { } c || c.Length != count) return null; double most = 0; for (int k = r * join; k < Math.Min(count, (r + 1) * join); k++) most = Math.Max(most, c[k]); return most; }
        int step = Math.Max(1, Reach.Seconds / 100), old = Reach.Total - H.Count, start = (step - old % step) % step; var shades = new Dictionary<int, StreamGeometry>(); var open = new Dictionary<int, StreamGeometryContext>();
        for (int r = 0; r < rows; r++)
            for (int i = start; i < H.Count; i += step)
            {
                double sum = 0; int n = 0; for (int k = i; k < i + step && k < H.Count; k++) if (Of(H[k], r) is { } v) { sum += v; n++; }
                if (n == 0) continue;
                int shade = (int)Math.Round(sum / n / 10); if (!open.TryGetValue(shade, out var g)) { shades[shade] = new(); open[shade] = g = shades[shade].Open(); }
                double x = X(i) - 0.6, w = (ActualWidth - Left - Right) / (Reach.Seconds - 1) * step - 0.4, y = r * h;
                if (x < Left) continue;
                w = Math.Min(w, ActualWidth - Right - x + 0.6);
                g.BeginFigure(new Point(x, y + 0.5), true, true); g.LineTo(new Point(x + w, y + 0.5), false, false); g.LineTo(new Point(x + w, y + h - 0.5), false, false); g.LineTo(new Point(x, y + h - 0.5), false, false);
            }
        foreach (var g in open.Values) g.Close();
        foreach (var (shade, g) in shades) { d.PushOpacity(0.07 + 0.93 * Math.Pow(shade / 10.0, 1.6)); d.DrawGeometry(Theme.Cpu, null, g); d.Pop(); }
        int every = h < 11 ? 2 : 1;
        for (int r = 0; r < rows; r += every)
        {
            double y = r * h + h * every / 2; Say(d, "CPU " + r * join, 0, y);
            var now = Enumerable.Range(r, Math.Min(every, rows - r)).Select(k => Of(H[^1], k)).Max(); if (now is { } v) Say(d, $"{v:0}%", ActualWidth - (Clocks.Length > 0 ? 54 : 0), y, 1, v >= 90 ? Theme.Text : null);
            if (Clocks.Length == count) Say(d, $"{Clocks.Skip(r * join).Take(every * join).Max():0.00} GHz", ActualWidth, y, 1);
        }
        Ruler(d, 16 * Row + 2);
    }
}

/// Where the recent past sat between "the CPU is the limit" and "the GPU is the limit".
public sealed class LimitMap : FrameworkElement
{
    IReadOnlyList<Sample> _h = Array.Empty<Sample>();
    public LimitMap() { Height = 168; }
    public void Show(IReadOnlyList<Sample> h) { _h = h; InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        double l = 26, t = 4, w = ActualWidth - l - 6, h = ActualHeight - t - 28; if (w < 20) return; var seen = Reach.Cut(_h); // cut again: in the first minutes _h is the whole history itself, which goes on growing, and each second of it is a dot
        double X(double v) => l + v / 100 * w; double Y(double v) => t + h - v / 100 * h;
        void Say(string s, double x, double y, double align, Brush? b = null)
        {
            var f = new FormattedText(s, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10, b ?? Theme.Dim, VisualTreeHelper.GetDpi(this).PixelsPerDip); d.DrawText(f, new Point(x - f.Width * align, y - f.Height / 2));
        }
        d.PushOpacity(0.13); d.DrawRectangle(Theme.Cpu, null, new Rect(new Point(X(25), Y(100)), new Point(X(93), Y(90)))); d.DrawRectangle(Theme.Gpu, null, new Rect(new Point(X(93), Y(100)), new Point(X(100), Y(0)))); d.Pop();
        for (int i = 0; i <= 4; i++)
        {
            var p = new Pen(Theme.Line, 0.8); d.DrawLine(p, new Point(X(0), Y(i * 25)), new Point(X(100), Y(i * 25))); d.DrawLine(p, new Point(X(i * 25), Y(0)), new Point(X(i * 25), Y(100)));
            Say($"{i * 25}", l - 5, Y(i * 25), 1); if (i > 0) Say($"{i * 25}", X(i * 25), Y(0) + 8, i == 4 ? 1 : 0.5);
        }
        Say("GPU Load %", X(50), Y(0) + 20, 0.5); Dots();
        // On top of the dots, on a bit of card, so they stay readable in a crowd.
        void Plate(Rect r) { d.PushOpacity(0.8); d.DrawRoundedRectangle(Theme.Card, null, r, 3, 3); d.Pop(); }
        Plate(new Rect(X(27) - 3, Y(95) - 7, 62, 14)); Say("CPU limited", X(27), Y(95), 0, Theme.Cpu);
        d.PushTransform(new RotateTransform(-90, X(96.5), Y(50))); Plate(new Rect(X(96.5) - 32, Y(50) - 7, 64, 14)); Say("GPU limited", X(96.5), Y(50), 0.5, Theme.Gpu); d.Pop();
        if (seen.LastOrDefault(s => s.GpuLoad != null && s.CpuCoreMax != null) is { } now) d.DrawEllipse(Theme.Text, new Pen(Theme.Card, 2), new Point(X(now.GpuLoad!.Value), Y(now.CpuCoreMax!.Value)), 4.5, 4.5);
        void Dots()
        {
            var last = seen.Where((_, i) => (seen.Count - 1 - i) % Reach.Step == 0).Where(s => s.GpuLoad != null && s.CpuCoreMax != null).ToList(); if (last.Count == 0) return;
            for (int i = 0; i < last.Count; i++) { d.PushOpacity(0.08 + 0.5 * i / last.Count); d.DrawEllipse(Theme.Accent, null, new Point(X(last[i].GpuLoad!.Value), Y(last[i].CpuCoreMax!.Value)), 1.8, 1.8); d.Pop(); }
        }
    }
}

/// Frame times as a thin line, with how often each one came up along the right side.
public sealed class FrameTrace : Trace
{
    protected override double Left => 40;
    protected override double Right => 62;
    public FrameTrace() => Height = 134;

    protected override void Draw(DrawingContext d)
    {
        double bottom = ActualHeight - 22, end = ActualWidth - Right; var high = H.Where(s => s.FrameMsHigh != null).Select(s => s.FrameMsHigh!.Value).ToList(); var mid = H.Where(s => s.FrameMs != null).Select(s => s.FrameMs!.Value).ToList();
        double peak = high.Concat(mid).DefaultIfEmpty(10).Max(); var (_, max) = Logic.Fit(0, Math.Min(100, Logic.Ceiling(high.Concat(mid).ToList())), 4, 9, true);
        double Y(double v) => bottom - Math.Min(v, max) / max * (bottom - 6);
        for (int i = 0; i < 4; i++) { double v = max * i / 3; d.DrawLine(Thin(Theme.Line, 0.8), new Point(Left, Y(v)), new Point(end, Y(v))); Say(d, $"{v:0.#} ms", Left - 5, Y(v), 1); }
        void Line(Func<Sample, double?> get, Brush b, double w, bool spikes)
        {
            var v0 = Reach.Thin(H.Select(get).ToList(), spikes); double gap = (end - Left) / (Reach.Points - 1);
            var g = new StreamGeometry(); using (var c = g.Open()) { bool on = false; for (int i = 0; i < v0.Count; i++) { if (v0[i] is not { } v) { on = false; continue; } var p = new Point(end - (v0.Count - 1 - i) * gap, Y(v)); if (on) c.LineTo(p, true, true); else c.BeginFigure(p, false, false); on = true; } }
            d.DrawGeometry(null, Thin(b, w), g);
        }
        Line(s => s.FrameMsHigh, Theme.Cpu, 1, true); Line(s => s.FrameMs, Theme.Gpu, 1.2, false);
        if (mid.Count > 0)
        {
            double avg = mid.Average(); d.DrawLine(Thin(Theme.Dim, 1, true), new Point(Left, Y(avg)), new Point(end, Y(avg)));
            const int Bins = 24; var bins = new int[Bins]; foreach (var v in high) bins[Math.Min(Bins - 1, (int)(v / max * Bins))]++;
            double tall = (bottom - 6) / Bins, most = Math.Max(1, bins.Max());
            for (int i = 0; i < Bins; i++) if (bins[i] > 0) { d.PushOpacity(0.75); d.DrawRectangle(Theme.Cpu, null, new Rect(end + 7, bottom - (i + 1) * tall + 0.5, Math.Max(1.5, Math.Sqrt(bins[i] / most) * (Right - 8)), tall - 1)); d.Pop(); }
        }
        if (peak > max) Say(d, $"Highest {peak:0} ms", Left + 4, 8); // the scale leaves it out, so the rest stays readable
        Ruler(d, bottom + 2); Say(d, "Spread", ActualWidth, bottom + 14, 1);
    }
}
