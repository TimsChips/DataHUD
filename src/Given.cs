using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// Which readings this PC has ever given. A laptop often has no fan or RAM temperature to read, and rows that can never hold a number only look broken.
/// One that worked before and stopped is something else: it stays, with a dash.
public static class Given
{
    static readonly (string Key, Sample Only)[] Known =
    {
        ("CpuTemp", new() { CpuTemp = 1 }), ("CpuPower", new() { CpuPower = 1 }), ("CpuFan", new() { CpuFan = 1 }), ("CaseFan", new() { CaseFan = 1 }), ("GpuFan", new() { GpuFan = 1 }), ("GpuTemp", new() { GpuTemp = 1 }), ("GpuLoad", new() { GpuLoad = 1 }), ("GpuClock", new() { GpuClock = 1 }),
        ("GpuPower", new() { GpuPower = 1 }), ("GpuHotSpot", new() { GpuHotSpot = 1 }), ("GpuMemTemp", new() { GpuMemTemp = 1 }), ("RamTemp", new() { RamTemp = 1 }), ("BoardTemp", new() { BoardTemp = 1 }), ("VramUsed", new() { VramUsed = 1 })
    };
    static readonly Dictionary<Func<Sample, double?>, string?> Keys = new();
    static readonly HashSet<string> Got = new(); static int _seconds; static bool _looked;
    public const int Long = 60;
    /// What was learned, for the settings. Null until the sensors have worked for a minute.
    public static List<string>? Kept => _looked ? Got.OrderBy(k => k, StringComparer.Ordinal).ToList() : null;
    public static void Take(List<string>? kept) { Got.Clear(); _seconds = 0; _looked = kept != null; foreach (var k in kept ?? new()) if (Known.Any(x => x.Key == k)) Got.Add(k); }

    /// Once a second. True when there is something new to keep. A second without the CPU temperature doesn't count: then the sensors may only be starting.
    public static bool See(Sample s)
    {
        bool news = false; foreach (var (key, only) in Known) if (!Got.Contains(key) && Value(key, s) != null) { Got.Add(key); news = _looked; }
        if (_looked || !s.HwinfoOk || s.CpuTemp == null || ++_seconds < Long) return news; return _looked = true;
    }
    /// Whether this PC has ever given it, also before this start.
    public static bool Had(string key) => Got.Contains(key);
    static double? Value(string key, Sample s) => key switch { "CpuTemp" => s.CpuTemp, "CpuPower" => s.CpuPower, "CpuFan" => s.CpuFan, "CaseFan" => s.CaseFan, "GpuFan" => s.GpuFan, "GpuTemp" => s.GpuTemp, "GpuLoad" => s.GpuLoad, "GpuClock" => s.GpuClock, "GpuPower" => s.GpuPower, "GpuHotSpot" => s.GpuHotSpot, "GpuMemTemp" => s.GpuMemTemp, "RamTemp" => s.RamTemp, "VramUsed" => s.VramUsed, _ => s.BoardTemp };

    /// Whether a row that shows this reading can go. Never for one that isn't on the list above.
    public static bool Never(Func<Sample, double?> get)
    {
        if (!_looked) return false; if (!Keys.TryGetValue(get, out var key)) Keys[get] = key = Known.FirstOrDefault(k => get(k.Only) != null).Key; return key != null && !Got.Contains(key);
    }
}
