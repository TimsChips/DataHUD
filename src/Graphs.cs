using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Point = System.Windows.Point;

namespace DataHUD;

/// The recent past of one reading as a small filled line.
public sealed class Spark : FrameworkElement
{
    static readonly Brush Well = Theme.Well;
    readonly System.Windows.Media.Pen _pen; readonly Brush _color;
    IReadOnlyList<double?> _v = Array.Empty<double?>(); double _min, _max = 1;
    public Spark(Brush color)
    {
        _color = color; _pen = new(color, 1.4) { LineJoin = PenLineJoin.Round }; // not frozen, so they follow the theme
        Height = 22; ClipToBounds = true;
    }

    public void Set(IReadOnlyList<double?> v, string unit)
    {
        v = Reach.Thin(v, unit == "ms"); _v = unit.StartsWith('°') || unit == "RPM" ? Logic.Smooth(v) : v; var have = v.Where(x => x != null).Select(x => x!.Value).DefaultIfEmpty(0).ToList(); (_min, _max) = Logic.Zoom(have.Min(), have.Max(), unit);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 1) return;
        d.DrawRoundedRectangle(Well, null, new Rect(0, 0, w, h), 3, 3);
        for (int i = 0; i < _v.Count;)
        {
            if (_v[i] == null) { i++; continue; }
            var p = new List<Point>();
            for (; i < _v.Count && _v[i] is { } x; i++) p.Add(new Point(w - (_v.Count - 1 - i) * w / (Reach.Points - 1), h - 2 - Math.Clamp((x - _min) / (_max - _min), 0, 1) * (h - 4)));
            var line = new StreamGeometry(); using (var c = line.Open()) { c.BeginFigure(p[0], false, false); c.PolyLineTo(p.Skip(1).ToList(), true, true); }
            var area = new StreamGeometry(); using (var c = area.Open()) { c.BeginFigure(new Point(p[0].X, h), true, true); c.PolyLineTo(p, false, false); c.LineTo(new Point(p[^1].X, h), false, false); }
            d.PushOpacity(0.16); d.DrawGeometry(_color, null, area); d.Pop(); d.DrawGeometry(null, _pen, line);
        }
    }
}

public sealed partial class Panel
{
    // ---- graphs ----

    static readonly double[] GraphCols = { 100, 0, 72, 48, 48 };
    static readonly Brush GameC = Theme.Game;

    /// One line of the Graphs tab: name, graph, now, and the lowest and highest in view.
    sealed class Graph
    {
        public required FrameworkElement El; public required Spark Line; public required Num Now, Low, High;
        public Func<Sample, double?>? Get; public string Name = "", Unit = "", Format = "0";
        public readonly List<double?> Kept = new(); // only for readings the user added

        public void Show(IReadOnlyList<double?> v, string unit, Func<double, (string n, string u)> write)
        {
            var have = v.Where(x => x != null).Select(x => x!.Value).ToList();
            void Put(Num to, double? x, bool full) { if (x == null) { to.Set("–"); return; } var (n, u) = write(x.Value); to.Set(n, full ? u : ""); }
            Put(Now, v.Count > 0 ? v[^1] : null, true); Put(Low, have.Count > 0 ? have.Min() : null, false); Put(High, have.Count > 0 ? have.Max() : null, false);
            Line.Set(v, unit);
        }
    }
    readonly List<Graph> _graphs = new();
    Points _graphSystem = null!;

    static Graph MakeGraph(TextBlock label, Brush color)
    {
        var line = new Spark(color) { Margin = new Thickness(0, 0, 4, 0) }; Num now = N(13), low = N(11.5, Dim, false), high = N(11.5, Dim, false);
        label.TextWrapping = TextWrapping.NoWrap; label.TextTrimming = TextTrimming.CharacterEllipsis; label.Margin = new Thickness(0, 0, 6, 0);
        var row = Cols(GraphCols, label, line, now, low, high); row.Margin = new Thickness(0, 1.5, 0, 1.5);
        return new Graph { El = row, Line = line, Now = now, Low = low, High = high };
    }

    static Brush ColorOf(string card) => card.EndsWith("/CPU", StringComparison.Ordinal) ? CpuC : card.EndsWith("/GPU", StringComparison.Ordinal) ? GpuC : card.EndsWith("/Game", StringComparison.Ordinal) ? GameC : RamC;

    void AddGraph(Points p, string name, string unit, string format, Func<Sample, double?> get)
    {
        var g = MakeGraph(T(name, 12.5, Text), ColorOf(p.Id)); g.Name = name; g.Get = get; g.Unit = unit; g.Format = format;
        _graphs.Add(g); p.Add(name, Kind.Row, g.El);
    }

    void BuildGraphs(CardFlow page)
    {
        Points Group(string name, Brush color)
        {
            var heads = Cols(new[] { 100.0, 48, 48 }, Spanned(H("")), H("Low"), H("High")); heads.Margin = new Thickness(0);
            return Edits(Card(page, name, color, heads), Look.Graph);
        }
        var c = Group("CPU", CpuC);
        AddGraph(c, "Temperature", "°C", "0", x => x.CpuTemp); AddGraph(c, "Load", "%", "0", x => x.CpuLoad); AddGraph(c, "Top Core", "%", "0", x => x.CpuCoreMax);
        AddGraph(c, "Speed", "GHz", "0.00", x => x.CpuClock); AddGraph(c, "Power", "W", "0", x => x.CpuPower); AddGraph(c, "CPU Fan", "RPM", "0", x => x.CpuFan);
        c = Group("GPU", GpuC);
        AddGraph(c, "Temperature", "°C", "0", x => x.GpuTemp); AddGraph(c, "Hot Spot", "°C", "0", x => x.GpuHotSpot); AddGraph(c, "Memory Temp", "°C", "0", x => x.GpuMemTemp);
        AddGraph(c, "Load", "%", "0", x => x.GpuLoad); AddGraph(c, "Speed", "GHz", "0.00", x => x.GpuClock); AddGraph(c, "Power", "W", "0", x => x.GpuPower);
        AddGraph(c, "Video Memory", "GB", "0.0", x => x.VramUsed); AddGraph(c, "GPU Fan", "RPM", "0", x => x.GpuFan);
        c = _graphSystem = Group("System", RamC);
        AddGraph(c, "RAM", "GB", "0.0", x => x.RamUsed); AddGraph(c, "RAM Temp", "°C", "0", x => x.RamTemp); AddGraph(c, "Motherboard", "°C", "0", x => x.BoardTemp);
        AddGraph(c, "Case Fan", "RPM", "0", x => x.CaseFan); AddGraph(c, "Drive Activity", "%", "0", x => x.DiskActive); AddGraph(c, "Download", "Mbps", "0.0", x => x.NetDown);
        c = Group("Game", GameC);
        AddGraph(c, "Frame Rate", "FPS", "0", x => x.Fps); AddGraph(c, "Slowest 1%", "FPS", "0", x => x.FpsLow); AddGraph(c, "Internet Ping", "ms", "0", x => x.Ping);
    }

    void AddDriveGraph(string d)
    {
        string name = "Drive " + d; AddGraph(_graphSystem, name, "°C", "0", x => x.Drives.TryGetValue(d, out var t) ? t : null);
        var row = (Grid)_graphs[^1].El; Hover.Add(row, (TextBlock)row.Children[0], Tips.For("System", name));
        if (_card == _graphSystem) FillPoints();
    }

    IReadOnlyList<Sample> _seenHistory = Array.Empty<Sample>();
    /// Drawing is only worth it while the tab is open. Readings the user added are remembered all the time.
    void DrawGraphs()
    {
        if (Shown != 6 || !IsVisible) return;
        foreach (var g in _graphs) if (g.Name is "CPU Fan" or "Hot Spot" or "Memory Temp" or "RAM Temp" or "Motherboard" or "Case Fan" or "GPU Fan" or "Power") g.El.Visibility = !Customizing && (Given.Never(g.Get!) || Sensors.Alone && _seenHistory.All(x => g.Get!(x) == null)) ? Visibility.Collapsed : Visibility.Visible;
        foreach (var g in _graphs) g.Show(_seenHistory.Select(g.Get!).ToList(), g.Unit, x => Degrees.Write(x, g.Format, g.Unit));
    }
}
