using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// What the user changed inside one card.
public sealed class CardEdit
{
    public List<string>? Order { get; set; } // null is the standard order
    public List<string> Off { get; set => field = value ?? new(); } = new();
    public List<Layout.StripReading> Added { get; set => field = value ?? new(); } = new();
    [System.Text.Json.Serialization.JsonIgnore] public bool Empty => Order == null && Off.Count == 0 && Added.Count == 0;
}

/// What the user moved or hid. Ids look like "Overview/CPU" and "Strip/FPS".
public sealed class Layout
{
    public Dictionary<string, List<string>> Order { get; set => field = value ?? new(); } = new(); // a damaged settings file can hold null anywhere
    public List<string> Off { get; set => field = value ?? new(); } = StripItems.Where(i => !i.on).Select(i => "Strip/" + i.id).ToList();

    /// Readings the user added to Highlights, as made by ReadingId.
    public List<string> Added { get; set => field = value ?? new(); } = new();

    /// Readings the user added to the taskbar strip, with the short names they gave them.
    public List<StripReading> StripAdded { get; set => field = value ?? new(); } = new();
    public sealed record StripReading(string Id, string Name);

    /// Cards whose contents the user changed, by ids such as "Overview/CPU".
    public Dictionary<string, CardEdit> CardEdits { get; set => field = value ?? new(); } = new();

    /// Takes out what a damaged settings file can leave behind.
    public void Mend()
    {
        static bool Bad(StripReading? a) => a is not { Id.Length: > 0, Name: not null } || a.Id.Count(c => c == '|') < 2;
        foreach (var k in Order.Where(o => o.Value == null).Select(o => o.Key).ToList()) Order.Remove(k);
        foreach (var k in CardEdits.Where(o => o.Value == null).Select(o => o.Key).ToList()) CardEdits.Remove(k);
        foreach (var l in Order.Values.Append(Off).Append(Added).Concat(CardEdits.Values.Select(c => c.Off))) l.RemoveAll(x => x == null);
        StripAdded.RemoveAll(Bad); StripAdded = StripAdded.DistinctBy(a => a.Id).ToList();
        foreach (var c in CardEdits.Values) c.Added.RemoveAll(Bad);
    }

    /// Whether raw readings are needed even while the panel is closed.
    [System.Text.Json.Serialization.JsonIgnore] public bool NeedsRaw => StripAdded.Count > 0 || CardEdits.Values.Any(c => c.Added.Count > 0);

    /// Every id the strip knows, in the standard order: its own, then the user's.
    public List<string> StripIds() => StripItems.Select(i => i.id).Concat(StripAdded.Select(a => a.Id)).ToList();

    /// A first guess at a name short enough for the strip: "GPU Fan2" becomes "FAN2".
    public static string ShortName(string label)
    {
        int p = label.IndexOf('('); if (p > 0) label = label[..p];
        string[] plain = { "TEMPERATURE", "VOLTAGE", "CLOCK", "POWER", "USAGE", "RATE", "SPEED", "CURRENT" };
        var words = label.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Any(char.IsLetter)).ToList();
        string s = words.LastOrDefault(w => !plain.Contains(w)) ?? words.FirstOrDefault() ?? label.Trim();
        return s.Length > 5 ? s[..5] : s;
    }

    /// A value in about four characters, which is what a column on the strip holds.
    public static (string num, string unit) Tiny(double v, string unit, string? label = null)
    {
        (v, unit) = Degrees.Of(v, unit, label);
        if (unit == "Yes/No") return (v > 0 ? "Yes" : "No", "");
        if (unit is "°C" or "°F") return (v.ToString("0"), "°");
        if (unit == "%") return (v.ToString("0"), "%");
        if (unit == "MHz" && v >= 1000) v /= 1000; else if (unit is "MB" or "GB" or "KB/s" && v >= 1024) v /= 1024;
        double a = Math.Abs(v);
        return (a >= 9999.5 ? (v / 1000).ToString("0") + "k" : v == Math.Floor(v) || a >= 99.95 ? v.ToString("0") : v.ToString(a >= 9.995 ? "0.0" : "0.00"), "");
    }

    /// Names a reading by what stays the same between runs. The + keeps it apart from the built-in highlights.
    public static string ReadingId(uint type, string label, string sensor) => $"+{type}|{label}|{sensor}";

    /// The part of a sensor's name that tells two alike readings apart: "C:" for a drive, else the device.
    /// A device's name as people see it. HWiNFO64 puts a drive's serial number behind its model, and that doesn't belong in a picture or a stream. Ids keep the whole name, or readings people added would be lost.
    public static string Shown(string sensor) => sensor.StartsWith("S.M.A.R.T.", StringComparison.Ordinal) || sensor.StartsWith("Drive:", StringComparison.Ordinal) ? System.Text.RegularExpressions.Regex.Replace(sensor, @"\s*\([^()]*\)", "") : sensor;
    public static string ShortSensor(string sensor)
    {
        if (sensor.EndsWith(":]", StringComparison.Ordinal) && sensor.LastIndexOf('[') is >= 0 and var b) return sensor[(b + 1)..^1];
        int c = sensor.IndexOf(": ", StringComparison.Ordinal); string s = c >= 0 ? sensor[(c + 2)..] : sensor;
        int p = s.IndexOf(" (", StringComparison.Ordinal); return (p > 0 ? s[..p] : s).Trim();
    }

    /// Every number the taskbar strip can show, in the standard order.
    public static readonly (string id, string name, bool on)[] StripItems =
    {
        ("CPU", "CPU Temp", true), ("CPU %", "CPU Load", true), ("GPU", "GPU Temp", true), ("GPU %", "GPU Load", true), ("RAM", "RAM", true), ("FPS", "FPS", true), ("PING", "Ping", true),
        ("LOW", "Slowest 1%", false), ("VRAM", "Video Memory", false), ("DRIVE", "Hottest Drive", false), ("DOWN", "Download", false),
    };

    /// The saved order. Names no longer known are dropped; new ones go after the neighbor they normally follow.
    public List<string> Sort(string group, IReadOnlyList<string> standard) => Merge(Order.TryGetValue(group, out var saved) ? saved : null, standard);
    public static List<string> Merge(List<string>? saved, IReadOnlyList<string> standard)
    {
        var l = saved != null ? saved.Where(standard.Contains).Distinct().ToList() : new List<string>();
        for (int i = 0; i < standard.Count; i++)
            if (!l.Contains(standard[i])) l.Insert(i == 0 ? 0 : l.IndexOf(standard[i - 1]) + 1, standard[i]);
        return l;
    }

    [System.Text.Json.Serialization.JsonIgnore] public bool IsStandard => Order.Count == 0 && Added.Count == 0 && StripAdded.Count == 0 && CardEdits.Count == 0 && new HashSet<string>(Off).SetEquals(new Layout().Off);

    public bool IsOn(string id) => !Off.Contains(id);

    /// "UTIL" only makes sense right after its own temperature; elsewhere the label says whose it is.
    public static string StripLabel(string id, string? before) => id switch
    {
        "CPU %" => before == "CPU" ? "UTIL" : id, "GPU %" => before == "GPU" ? "UTIL" : id, _ => id
    };

    // ---- geometry, kept apart from the drawing so it can be tested ----

    /// Cards run top to bottom; two half-width cards in a row share a line, and a lone one takes the full width.
    public static (double x, double y, double w, double h)[] Cards(IReadOnlyList<(bool half, double h)> c, double width, double gap)
    {
        var r = new (double, double, double, double)[c.Count]; double y = 0;
        for (int i = 0; i < c.Count; i++)
        {
            if (c[i].half && i + 1 < c.Count && c[i + 1].half)
            {
                double w = (width - gap) / 2, h = Math.Max(c[i].h, c[i + 1].h);
                r[i] = (0, y, w, h); r[i + 1] = (w + gap, y, w, h); i++; y += h + gap;
            }
            else { r[i] = (0, y, width, c[i].h); y += c[i].h + gap; }
        }
        return r;
    }

    public static (double x, double y, double w, double h)[] Chips(IReadOnlyList<(double w, double h)> c, double width, double gap)
    {
        var r = new (double, double, double, double)[c.Count]; double x = 0, y = 0;
        for (int i = 0; i < c.Count; i++)
        {
            if (x > 0 && x + c[i].w > width) { x = 0; y += c[i].h + gap; }
            r[i] = (x, y, c[i].w, c[i].h); x += c[i].w + gap;
        }
        return r;
    }

    /// Where a dragged item belongs: tries every place and takes the one whose slot is closest to it.
    /// It only moves when clearly closer than now, so it never flickers between two places.
    public static int Best<T>(IReadOnlyList<T> order, int from, double cx, double cy, Func<IReadOnlyList<T>, (double x, double y, double w, double h)[]> slots)
    {
        double Away(int to)
        {
            var l = order.ToList(); var it = l[from]; l.RemoveAt(from); l.Insert(to, it);
            var s = slots(l)[to]; double dx = s.x + s.w / 2 - cx, dy = s.y + s.h / 2 - cy;
            return Math.Sqrt(dx * dx + dy * dy);
        }
        int best = from; double d = Away(from) - 10;
        for (int i = 0; i < order.Count; i++) if (i != from && Away(i) is var a && a < d) { d = a; best = i; }
        return best;
    }
}
