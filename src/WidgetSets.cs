using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DataHUD;

/// One reading of a widget. Chart is how much of it a Board draws: S is the number only, L a large chart, null a small line.
public sealed record WidgetRow(string? Track, string? Chart = null)
{
    [JsonIgnore] public Gauge Gauge => Gauge.Find(Track);
    [JsonIgnore] public string Drawn => Chart is "S" or "L" ? Chart : "M";
}

/// A widget as kept in the settings. X and Y are its middle in screen pixels, so it stays put when its size changes.
public sealed record WidgetSpec
{
    public string? Shape { get; set; } // a Figure; null is the Dial
    public List<WidgetRow>? Rows { get; set; } // never changed in place, always a new list. Null is the first reading
    public string? Label { get; set; } // null is the reading's own name, and none on a shape with several readings
    public bool NoLabel { get; set; }
    public string? Detail { get; set; } // Glance, Look or Inspect; null is Look
    public string? Size { get; set; } // Small, Large, or a number such as 1.15 after dragging an edge; null is medium
    public int X { get; set; } public int Y { get; set; }
    /// What a newer version added stays in the file when an older one is run for a while.
    [JsonExtensionData] public Dictionary<string, System.Text.Json.JsonElement>? Other { get; set; }

    [JsonIgnore] public Figure Figure => Figure.Of(Shape);
    static readonly List<WidgetRow> First = new() { new(null) };
    /// All its readings, also those its shape has no room for. They come back with a larger shape.
    [JsonIgnore] public IReadOnlyList<WidgetRow> Every => Rows is { Count: > 0 } r ? r : First;
    [JsonIgnore] public IEnumerable<WidgetRow> Here => Every.Take(Figure.Most);
    [JsonIgnore] public View Shows => Enum.TryParse<View>(Detail, out var v) && Enum.IsDefined(v) ? v : View.Look;
    [JsonIgnore] public string OwnLabel => NoLabel || string.IsNullOrWhiteSpace(Label) ? "" : Label.Trim();
    public string Words(Gauge g) => NoLabel ? "" : OwnLabel != "" ? OwnLabel : g.Short;
    public static readonly (string? Id, string Name, double Scale)[] Sizes = { ("Small", "Small", 0.8), (null, "Medium", 1), ("Large", "Large", 1.3) };
    public const double Smallest = 0.8, Largest = 2;
    /// An unknown size is the medium one.
    [JsonIgnore] public double Scale { get { var me = Size; foreach (var s in Sizes) if (s.Id == me) return s.Scale; return double.TryParse(me, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, Smallest, Largest) : 1; } }
    public WidgetSpec Sized(double scale) { double to = Math.Round(Math.Clamp(scale, Smallest, Largest), 3); foreach (var s in Sizes) if (s.Scale == to) return this with { Size = s.Id }; return this with { Size = to.ToString(CultureInfo.InvariantCulture) }; }

    /// Another reading in place of the first, for a shape that shows one. What a larger shape had besides stays.
    public WidgetSpec Following(string id) => this with { Rows = Every.Skip(1).Where(r => r.Gauge.Id != id).Prepend(new(id, Every[0].Chart)).ToList() };
    /// Adds a reading, or takes it away. The last one stays, and no more than its shape has room for.
    public WidgetSpec Turned(string id)
    {
        var here = Here.ToList(); if (here.FindIndex(r => r.Gauge.Id == id) is >= 0 and var at) { if (here.Count > 1) here.RemoveAt(at); } else if (here.Count < Figure.Most) here.Add(new(id)); return this with { Rows = here };
    }
    public WidgetSpec Charted(string id, string? chart) => this with { Rows = Every.Select(r => r.Gauge.Id == id ? r with { Chart = chart } : r).ToList() };

    // Two are the same when they would be saved the same.
    string Json => System.Text.Json.JsonSerializer.Serialize(this);
    public bool Equals(WidgetSpec? o) => ReferenceEquals(this, o) || o != null && X == o.X && Y == o.Y && Json == o.Json;
    public override int GetHashCode() => HashCode.Combine(X, Y);
}

/// Which widgets are open when: the desktop has a few sets to choose from, and a game can have its own. Kept in the settings.
/// During a game nothing changes by itself. Only when someone moves, changes, adds or closes a widget there, that game gets a copy with the change, and the desktop's set stays as it was.
public sealed class WidgetSets
{
    public const string Basics = "Basics", Performance = "Performance", Custom = "Custom";
    public static readonly (string Name, string Tip)[] Named = { (Basics, "CPU and GPU temperature, and FPS in a game or RAM on the desktop."), (Performance, "FPS, ping, video memory, load and temperatures."), (Custom, "Your own widgets.") };

    public string? Slot { get; set; } // the one on the desktop; null is Custom
    public Dictionary<string, List<WidgetSpec>>? Slots { get; set; }
    public Dictionary<string, List<WidgetSpec>>? Games { get; set; } // by the name the game is saved under. An empty list means no widgets there
    [JsonExtensionData] public Dictionary<string, System.Text.Json.JsonElement>? Other { get; set; }

    [JsonIgnore] public string At => Named.Any(n => n.Name == Slot) ? Slot! : Custom;
    [JsonIgnore] public bool Empty => Slot == null && Slots == null && Games == null && Other == null;
    public void Mend()
    {
        foreach (var all in new[] { Slots, Games }) if (all != null) foreach (var (k, l) in all.ToList()) { if (l == null) { all.Remove(k); continue; } l.RemoveAll(w => w is null); foreach (var w in l) w.Rows?.RemoveAll(r => r is null); }
    }

    public List<WidgetSpec> In(string slot) => Slots?.GetValueOrDefault(slot)?.ToList() ?? new();
    public bool Has(string game) => Games?.ContainsKey(game) == true;
    /// What is open during a game, or on the desktop without one.
    public List<WidgetSpec> For(string? game) => game != null && Has(game) ? Games![game].ToList() : In(At);

    public void Fill(string slot, List<WidgetSpec> now)
    {
        if (now.Count > 0) (Slots ??= new())[slot] = now.ToList(); else if (Slots?.Remove(slot) == true && Slots.Count == 0) Slots = null;
    }
    /// Keeps what is open now. True when a game just got a set of its own.
    public bool Put(string? game, List<WidgetSpec> now)
    {
        if (game == null) { Fill(At, now); return false; } bool had = Has(game); if (!had && now.SequenceEqual(In(At))) return false;
        (Games ??= new())[game] = now.ToList(); return !had;
    }
    /// The game goes with the desktop again. Null is every game.
    public bool Forget(string? game)
    {
        bool had = game == null ? Games != null : Games?.Remove(game) == true; if (game == null || Games?.Count == 0) Games = null; return had;
    }

    /// New ones start small, so they cover little of a game. Those that are saved keep their size.
    const string New = "Small";
    /// What a set starts with, from the readings this PC has. The places come when it opens.
    public static List<WidgetSpec> Start(string slot, IReadOnlyList<Sample> h)
    {
        var have = Gauge.Offered(h).Select(g => g.Id).ToHashSet(); List<WidgetRow> R(params string[] ids) => ids.Where(have.Contains).Select(i => new WidgetRow(i)).ToList(); var l = new List<WidgetSpec>();
        if (slot == Basics) { foreach (var r in R("CpuTemp", "GpuTemp")) l.Add(new() { Rows = new() { r } }); l.Add(new() { Rows = new() { new(Gauge.GameOrRam.Id) } }); }
        else if (slot == Performance)
        {
            var board = R("Fps", "FpsLow", "Ping", "Vram"); if (board.Count > 0) { if (board[0].Track == "Fps") board[0] = board[0] with { Chart = "L" }; l.Add(new() { Shape = Figure.Board.Name, Rows = board }); }
            var blade = R("CpuTemp", "GpuTemp", "CpuLoad", "GpuLoad"); if (blade.Count > 0) l.Add(new() { Shape = Figure.Blade.Name, Rows = blade });
        }
        else l.Add(Next(Array.Empty<WidgetSpec>(), h));
        return l.Select(w => w with { Size = New }).ToList();
    }
    /// A new widget follows a reading no other one has yet.
    public static WidgetSpec Next(IReadOnlyList<WidgetSpec> open, IReadOnlyList<Sample> h) { var all = Gauge.Offered(h); var g = all.FirstOrDefault(g => !open.Any(o => o.Here.Any(r => r.Gauge.As(h) == g))) ?? all[0]; return new() { Size = New, Rows = new() { new(g.Id) } }; }
}
