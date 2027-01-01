using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DataHUD;

/// What the numbers on the taskbar say, as texts. The strip and the Game Bar widget both take theirs from here, so they can't differ.
public static class StripText
{
    public static Dictionary<string, (string Text, string Unit)> Values(Sample s, IReadOnlyList<Raw> raw, IEnumerable<string> added)
    {
        static (string, string) P(double? x, string unit) => x is { } y ? Degrees.Write(y, "0", unit) : ("–", ""); bool right = Logic.StripFps(s).Right;
        var l = new Dictionary<string, (string, string)>
        {
            ["CPU"] = P(s.CpuTemp, "°"), ["CPU %"] = P(s.CpuLoad, "%"), ["GPU"] = P(s.GpuTemp, "°"), ["GPU %"] = P(s.GpuLoad, "%"), ["RAM"] = P(s.RamUsed / s.RamTotal * 100, "%"), ["FPS"] = P(right ? s.Fps : null, ""), ["PING"] = (Logic.StripPing(s).Value, ""),
            ["LOW"] = P(right ? s.FpsLow : null, ""), ["VRAM"] = P(s.VramUsed / s.VramTotal * 100, "%"), ["DRIVE"] = P(s.Drives.Count > 0 ? s.Drives.Values.Max() : null, "°"), ["DOWN"] = P(s.NetDown, "")
        };
        Dictionary<string, Raw>? now = null;
        foreach (var id in added)
        {
            if (now == null) { now = new(); foreach (var r in raw) now.TryAdd(AllData.IdOf(r), r); }
            l[id] = now.TryGetValue(id, out var x) ? Layout.Tiny(x.Now, x.Unit, x.Label) : ("–", "");
        }
        return l;
    }

    /// The names of the readings people added.
    public static Dictionary<string, string> Added(Layout l) => l.StripAdded.ToDictionary(a => a.Id, a => a.Name == "" ? Layout.ShortName(a.Id.Split('|', 3)[1]) : a.Name);

    /// What is switched on, in the chosen order, with the name under each.
    public static List<(string Id, string Label)> Order(Layout l, IReadOnlyDictionary<string, string> added)
    {
        var all = new List<(string, string)>(); string? before = null;
        foreach (var id in l.Sort("Strip", l.StripIds()).Where(id => l.IsOn("Strip/" + id))) { all.Add((id, added.TryGetValue(id, out var name) ? name : Layout.StripLabel(id, before))); before = id; }
        return all;
    }

    /// Left out for now: the ping when it is turned off, and FPS after ten seconds without any.
    public static bool Idle(string id, bool pings, int noFps) => id == "PING" && !pings || id is "FPS" or "LOW" && noFps >= 10;
}

/// Hands the numbers to DataHUD's widget in Windows' Game Bar, for games in true Fullscreen, where no window of DataHUD can be seen. It is a small file in the widget's own folder, there only during such a game.
/// Without the widget this does nothing, and it never makes that folder.
public sealed class GameBarFile
{
    public const int MostItems = 20, MostLetters = 24, MostBytes = 16 * 1024, Linger = 2000, Again = 60_000;
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", "DataHUD.GameBarWidget_mys2pyeh0s5t8", "LocalState");

    /// One second. Open: a game is open. Wanted: people want the numbers over games. Fills: a game is in front and covers its monitor. Bar: Game Bar itself is in front.
    public readonly record struct Moment(bool Open, bool Wanted, bool Fills, bool Bar);

    /// The widget is there; the game in front draws straight to the screen; and what the widget last said about itself.
    public bool There => _there; public bool Installed => Here(); public bool Full => _full; public WidgetStatus? Status => _status; volatile WidgetStatus? _status; long? _read; public const int Every = 5000; internal Func<long> Utc = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    readonly string _folder, _file, _new; readonly object _gate = new(); int _busy; volatile bool _closed, _left = true, _there, _full; long? _seen, _looked; // _left: there may be a file to delete, also one from before a crash
    /// For the checks.
    internal Func<long> Clock = () => Environment.TickCount64; internal Func<int> Ask = State;
    public GameBarFile(string folder) { _folder = folder; _file = Path.Combine(folder, "numbers.json"); _new = _file + ".new"; }

    /// Once a second, from the panel's thread. The work is done elsewhere, one second at a time; one that takes too long is skipped. text is only made when the widget is there.
    public void Tell(Moment m, Func<string> text)
    {
        if (_closed || !m.Open && !_left || Interlocked.Exchange(ref _busy, 1) == 1) return;
        string? words = m.Open && m.Wanted && _there ? text() : null;
        Task.Run(() => { try { lock (_gate) if (!_closed) Step(m, words); } finally { Volatile.Write(ref _busy, 0); } });
    }

    internal void Step(Moment m, string? words)
    {
        if (!m.Open) { Delete(); (_seen, _full) = (null, false); return; } // the game has ended: nothing old may stay
        long now = Clock(); if (_looked is not { } at || now - at >= Again) { _looked = now; _there = Here(); }
        if (!_there) { (_status, _full) = (null, false); return; } if (_read is not { } then || now - then >= Every) { _read = now; _status = Said(); }
        if (!m.Wanted) { Delete(); (_seen, _full) = (null, false); return; }
        _full = m.Fills ? Ask() == 3 : m.Bar && _full; // with Game Bar open, the game under it is still the same one
        if (_full) _seen = now;
        if (_seen is not { } last || now - last > Linger) Delete(); else if (words != null) Write(words); // a short flicker doesn't make the widget blink
    }

    /// When DataHUD closes, also after an error.
    public void Close() { _closed = true; if (!Monitor.TryEnter(_gate, 1000)) return; try { Delete(); } finally { Monitor.Exit(_gate); } }

    /// A link in place of the folder could lead anywhere, so then it counts as not there.
    bool Here()
    {
        try { var d = new DirectoryInfo(_folder); return d.Exists && !d.Attributes.HasFlag(FileAttributes.ReparsePoint) && d.Parent is { } p && !p.Attributes.HasFlag(FileAttributes.ReparsePoint); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    WidgetStatus? Said()
    {
        try
        {
            string f = Path.Combine(_folder, "status.json"); if (!File.Exists(f) || File.GetAttributes(f).HasFlag(FileAttributes.ReparsePoint)) return null;
            using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var b = new byte[WidgetStatus.MostBytes + 1]; int n = s.ReadAtLeast(b, b.Length, false); return WidgetStatus.Read(b.AsMemory(0, n), Utc());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return _status; } // being written: what it said before still counts
    }

    void Write(string words)
    {
        try
        {
            var b = System.Text.Encoding.UTF8.GetBytes(words); if (b.Length >= MostBytes) return; _left = true;
            File.Delete(_new); using (var f = new FileStream(_new, FileMode.CreateNew, FileAccess.Write, FileShare.None)) f.Write(b); // always a file of our own: what lies there is deleted, never followed
            File.Move(_new, _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // full, or being read: the next second tries again
    }

    void Delete()
    {
        if (!_left) return;
        try { if (Here()) { File.Delete(_file); File.Delete(_new); } _left = false; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // being read: the next second tries again
    }

    /// What Windows says about the screen: 3 is a game that draws straight to it (Direct3D's exclusive full screen).
    static int State() { try { return SHQueryUserNotificationState(out int s) == 0 ? s : 0; } catch (EntryPointNotFoundException) { return 0; } }
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    public static bool IsBar(string program) => program is "GameBar" or "GameBarFTServer";

    int _noFps;
    static readonly Dictionary<string, string> Ids = new() { ["CPU"] = "cpu", ["CPU %"] = "cpuload", ["GPU"] = "gpu", ["GPU %"] = "gpuload", ["RAM"] = "ram", ["FPS"] = "fps", ["PING"] = "ping", ["LOW"] = "low", ["VRAM"] = "vram", ["DRIVE"] = "drive", ["DOWN"] = "down" };
    /// The same numbers, names and order as on the taskbar. Nothing else goes in: no hover texts, servers, programs or sensor names.
    public string Text(Sample s, Level level, IReadOnlyList<Raw> raw, Layout l, bool colors, long at)
    {
        _noFps = Logic.ShowsFps(s.Fps, s.InGame, s.Drawing) ? 0 : _noFps + 1; var added = StripText.Added(l); var values = StripText.Values(s, raw, added.Keys); using var to = new MemoryStream();
        using (var w = new Utf8JsonWriter(to))
        {
            w.WriteStartObject(); w.WriteNumber("v", 1); w.WriteNumber("at", at); w.WriteNumber("level", level switch { Level.Hot => 2, Level.Warn or Level.High => 1, _ => 0 }); w.WriteStartArray("items"); int own = 0;
            foreach (var (id, name) in StripText.Order(l, added).Where(x => !StripText.Idle(x.Id, s.PingOn, _noFps)).Take(MostItems))
            {
                var (text, unit) = values[id]; string label = name; int? warn = null; if (id == "PING") { var (value, word, _, bad) = Logic.StripPing(s); label = word; if (bad && colors) warn = value == Logic.Offline ? 2 : 1; }
                w.WriteStartObject(); w.WriteString("id", Ids.TryGetValue(id, out var known) ? known : $"own{++own}"); w.WriteString("label", Short(label)); w.WriteString("text", Short(text + unit)); if (warn is { } x) w.WriteNumber("level", x); w.WriteEndObject();
            }
            w.WriteEndArray(); w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(to.ToArray());
    }
    static string Short(string t)
    {
        t = new string(t.Where(c => !char.IsControl(c)).ToArray()); if (t.Length <= MostLetters) return t;
        return t[..(char.IsHighSurrogate(t[MostLetters - 1]) ? MostLetters - 1 : MostLetters)];
    }
}
