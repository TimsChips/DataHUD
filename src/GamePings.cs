using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace DataHUD;

/// How the ping of one game was found, over all the time it was played. Kinds and numbers only: no address, server name, player, place or path is ever in it.
public sealed class PingGame
{
    public string App { get; set; } = "";
    public const int Now = 2; public int V { get; set; } = Now; // of this record: raise it when a field changes its meaning. Until 1.3.1 (1) an ordinary app could be in here as a game
    public double Seconds { get; set; }
    public Dictionary<string, double> Found { get; set; } = new(); // how it was found, and for how many seconds
    public Dictionary<string, double> Said { get; set; } = new(); // what the taskbar said
    public Dictionary<int, int> Pings { get; set; } = new(); // how often each ping was seen, above 100 in steps of ten
    public int Sent { get; set; }
    public int Lost { get; set; }
    public int Moves { get; set; } // changes of server
}

/// What waits to be sent, only for people who said yes, from then on. For everyone else nothing is written down but the answer. See Share.cs.
public sealed class GamePings
{
    public const string FileName = "shared results.json"; public const int Most = 40;
    /// The answer (null: none yet), how a no came about ("no" pressed or "closed" twice; 1.3.0 didn't say), when the question was closed without an answer, what a yes covered, whether the longer list was shown, since when it was agreed to, what waits, from when, and when it may go.
    public sealed class Kept { public bool? Shares { get; set; } public int Covers { get; set; } public string? How { get; set; } public DateTime? ClosedOn { get; set; } public bool Told { get; set; } public DateTime? FullFrom { get; set; } public List<PingGame> Waiting { get; set; } = new(); public Share.Test? Test { get; set; } public Dictionary<string, double> By { get; set; } = new(); public DateTime? From { get; set; } public DateTime? Next { get; set; } }

    /// The words for how a ping was found. Anything else is left out, so nothing private can slip in here.
    static readonly HashSet<string> Ways = new() { "own", "log", "photon", "near", "list", "host", "silent", "none" };

    readonly string _file; Kept _k = new(); bool _unread, _changed; long _at, _wrote; string _of = ""; int _sent, _lost, _moves; readonly object _lock = new(); Task? _sending;
    public static Func<long> Clock = () => Environment.TickCount64; public static Func<DateTime> Today = () => DateTime.Now; static readonly Random Dice = new();
    /// Milliseconds since someone last touched the keyboard, mouse or a controller. A game left open on its own doesn't count as played.
    public static Func<long> Quiet = Presence.Quiet; const long Away = 300_000;

    public GamePings(string folder)
    {
        _file = Path.Combine(folder, FileName);
        try { if (File.Exists(_file)) _k = JsonSerializer.Deserialize<Kept>(File.ReadAllText(_file)) ?? new(); }
        catch (JsonException) { } // broken: it starts again, and asks again
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _unread = true; } // in use: leave it alone, and don't ask
        _k.By = (_k.By ?? new()).Where(x => x.Key is "own" or "hwinfo" && x.Value is > 0 and < 1e9).ToDictionary(x => x.Key, x => x.Value);
        _k.Waiting = (_k.Waiting ?? new()).Where(g => g is { App: { Length: > 0 and < 100 }, Seconds: > 0 and < 1e9 } && (g.V >= PingGame.Now || Titles.Of(g.App) != Titles.Other)).ToList(); // an older version couldn't tell an unknown game from an app, so that stays here
        foreach (var g in _k.Waiting) { g.Found = (g.Found ?? new()).Where(x => Ways.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value); g.Said ??= new(); g.Pings ??= new(); }
    }

    public IReadOnlyList<PingGame> Waiting => _k.Waiting; public bool Answered => _k.Shares != null;
    public bool Sharing => _k.Shares == true; public bool Full => Sharing && _k.Covers >= Share.Covers;
    /// One question. No is final. Closed without an answer, it comes once more on another day. A yes to the shorter list is shown the longer one, once.
    public bool ShouldAsk => Share.Offered && !_unread && (OldNo || _k.Shares == null) && !(_k.ClosedOn is { } d && d.Date == Today().Date); public bool ShouldTell => Share.Offered && !_unread && Sharing && !Full && !_k.Told;
    /// OK to the longer list, from now on: nothing from before goes into it.
    public void Agree() { if (!Sharing || Full) return; lock (_lock) { _k.Covers = Share.Covers; _k.Told = true; _k.FullFrom = Today(); _k.By = new(); _changed = true; } Save(true); }
    /// A no that 1.3.0 saved. It wrote the same when the panel was only closed, and people lost the question without noticing, so it comes once more. Later versions say how a no came about, and those are never asked again.
    bool OldNo => _k.Shares == false && _k.How == null;
    /// The question has been on screen long enough to be seen. For an old no that was the last time, whatever happens next, also if DataHUD is stopped now.
    public void Seen() { if (!OldNo || _unread) return; lock (_lock) { _k.How = "asked again"; _changed = true; } Save(true); }
    /// The question was on screen and went away without an answer. Nothing is shared, and the second time that is a no.
    public void Closed() { if (_k.Shares != null || _unread) return; lock (_lock) { _k = _k.ClosedOn == null ? new() { ClosedOn = Today() } : new() { Shares = false, Covers = Share.Covers, How = "closed", ClosedOn = Today() }; _changed = true; } Save(true); }
    /// Closed without an answer: the shorter report stays, and nobody asks again.
    public void StayAsIs() { if (!ShouldTell) return; lock (_lock) { _k.Told = true; _changed = true; } Save(true); }

    /// Off deletes what was waiting.
    public void Set(bool on) { lock (_lock) { _k = on ? new() { Shares = true, Covers = Share.Covers, From = Today(), Next = Today().AddHours(1).AddMinutes(Dice.Next(0, 720)) } : new() { Shares = false, Covers = Share.Covers, How = "no" }; _of = ""; _changed = true; } Save(true); }
    public void Tested(SensorCheck c) { if (!Sharing) return; lock (_lock) { _k.Test = Share.Result(c); _changed = true; } Save(true); }

    /// Once a second. Only while the game is in front, someone is there and the PC is awake.
    public void Add(Sample s, string front)
    {
        long now = Clock(), gap = now - _at; _at = now; if (Full && s.From != null) lock (_lock) foreach (string by in new[] { "own", "hwinfo" }) if (s.From == by || s.From == "mixed") _k.By[by] = _k.By.GetValueOrDefault(by) + 1; // written down with the next change, not for its own sake
        if (!Sharing || !s.PingOn || !s.Played || front == "" || !front.Equals(s.ServerOf, StringComparison.OrdinalIgnoreCase) || !Ways.Contains(s.Way) || Quiet() > Away) { _of = ""; return; }
        double secs = gap is > 0 and <= 3000 ? gap / 1000.0 : 1;
        lock (_lock)
        {
            var g = _k.Waiting.FirstOrDefault(x => x.App.Equals(front, StringComparison.OrdinalIgnoreCase)); if (g == null) { if (_k.Waiting.Count >= Most) _k.Waiting.Remove(_k.Waiting.MinBy(x => x.Seconds)!); _k.Waiting.Add(g = new() { App = front }); }
            g.Seconds += secs; g.Found[s.Way] = g.Found.GetValueOrDefault(s.Way) + secs; string word = s.GamePing != null ? "number" : s.Hosting ? "HOST" : Logic.StripPing(s).Value; if (word is "number" or "HOST" or "Stable" or "Slow" or "Spikes" or "Drops" or Logic.Offline) g.Said[word] = g.Said.GetValueOrDefault(word) + secs;
            // The counters go on from the start of the game. After a switch or a restart of DataHUD the first look only sets them.
            if (_of == front && s.WaySent >= _sent) { if (s.WaySent > _sent && s.GamePing is { } p) { int b = p < 100 ? (int)Math.Round(p) : (int)Math.Min(990, Math.Round(p / 10) * 10); g.Pings[b] = g.Pings.GetValueOrDefault(b) + 1; } g.Sent += s.WaySent - _sent; g.Lost += Math.Max(0, s.WayLost - _lost); g.Moves += Math.Max(0, s.WayMoves - _moves); }
            (_of, _sent, _lost, _moves, _changed) = (front, s.WaySent, s.WayLost, s.WayMoves, true);
        }
        Save(false);
    }

    /// Every five minutes at most, and when DataHUD closes.
    public void Save(bool now)
    {
        if (!_changed || _unread || !now && Clock() - _wrote < 300_000) return; _wrote = Clock();
        try { string text; lock (_lock) { text = JsonSerializer.Serialize(_k); _changed = false; } File.WriteAllText(_file + ".new", text); File.Move(_file + ".new", _file, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _changed = true; }
    }

    /// The report as it stands now.
    public Share.Report Next(IEnumerable<Session> played) { var pc = ThisPc.Read(); string net; try { net = Adapters.Kind(); } catch (System.Net.NetworkInformation.NetworkInformationException) { net = ""; } string cards = Device.Cards(); lock (_lock) { var from = _k.From ?? Today(); return Share.Make(Share.Rows(_k.Waiting, played.Where(s => s.Start >= from && (s.LowBy == "own" || s.Start >= (_k.FullFrom ?? from))), Full), _k.Test, Today(), pc.Cpu, cards.Split(", ", StringSplitOptions.RemoveEmptyEntries), net, Full ? Share.Source(_k.By) : null); } }

    long _playedAt = Clock();
    /// Once a second. playing: a game is in front, or something fills a screen. True after five minutes without either. A game that is only open somewhere behind, as many leave RuneLite all day, doesn't hold a report back.
    public bool Free(bool playing) { long now = Clock(); if (playing) _playedAt = now; return now - _playedAt >= 300_000; }

    /// Looks every minute whether it is time. At most one report a day, not during a game, and not at the same time for everyone.
    public Task? Mail(bool game, IReadOnlyList<Session> played)
    {
        if (!Share.Offered || !Sharing || game || _sending is { IsCompleted: false } || _k.Next is not { } at || Today() < at) return null; lock (_lock) { _k.Next = Today().AddHours(24).AddMinutes(Dice.Next(0, 720)); _changed = true; } Save(true); // first, so a crash can't make it try again and again
        var list = played.ToList(); string to = Share.Address; return _sending = Task.Run(async () =>
        {
            DateTime now = Today(); var mine = _k; List<PingGame> sent; lock (_lock) sent = JsonSerializer.Deserialize<List<PingGame>>(JsonSerializer.Serialize(_k.Waiting))!; var r = Next(list); if (Share.Empty(r)) return;
            var went = await Share.Send(Share.Json(r, false), to).ConfigureAwait(false); if (went == Share.Went.Later) return;
            lock (_lock) { if (_k != mine) return; Less(_k.Waiting, sent); _k.Test = null; _k.By = new(); _k.From = now; _changed = true; } Save(true); // turned off meanwhile: nothing is left to change
        });
    }
    /// Takes off what was sent. What was played meanwhile stays for the next one.
    static void Less(List<PingGame> all, List<PingGame> sent)
    {
        foreach (var s in sent)
        {
            if (all.FirstOrDefault(x => x.App == s.App) is not { } g) continue; if (g.Seconds - s.Seconds < 1) { all.Remove(g); continue; }
            g.Seconds -= s.Seconds; g.Sent -= s.Sent; g.Lost -= s.Lost; g.Moves -= s.Moves; foreach (var (k, v) in s.Found) g.Found[k] = Math.Max(0, g.Found.GetValueOrDefault(k) - v); foreach (var (k, v) in s.Said) g.Said[k] = Math.Max(0, g.Said.GetValueOrDefault(k) - v); foreach (var (k, v) in s.Pings) { g.Pings[k] = g.Pings.GetValueOrDefault(k) - v; if (g.Pings[k] <= 0) g.Pings.Remove(k); }
        }
    }
    public static (int Low, int Mid, int High)? Range(PingGame g)
    {
        int all = g.Pings.Values.Sum(); if (all < 5) return null; int seen = 0, low = 0, mid = 0, high = 0; bool a = false, b = false, c = false;
        foreach (var (p, n) in g.Pings.OrderBy(x => x.Key)) { seen += n; if (!a && seen >= all * .02) { low = p; a = true; } if (!b && seen >= all * .5) { mid = p; b = true; } if (!c && seen >= all * .98) { high = p; c = true; } } return (low, mid, high);
    }
}

/// Whether someone is at the PC. Only when, never what.
public static class Presence
{
    static readonly uint[] _packs = new uint[4]; static long _pad, _asked, _listedAt; static int _found = -1, _listed;
    /// A controller that is there but can't be read, such as a PlayStation one, may be in use: then the time counts. Better too much than nothing for those who play that way.
    public static long Judge(long key, long? pad, int listed, int readable) => listed > readable ? 0 : pad is { } p ? Math.Min(key, p) : key;
    public static long Quiet()
    {
        long now = Environment.TickCount64, key = 0; var l = new LAST { Size = 8 }; if (GetLastInputInfo(ref l)) key = unchecked((uint)now - l.Time);
        try
        {
            // Looking for a controller that isn't there is slow, so that is done once in ten seconds.
            if (_found >= 0 || now - _asked > 10_000) { _asked = now; int was = _found; _found = -1; for (uint i = 0; i < 4; i++) if ((was < 0 || i == was) && XInputGetState(i, out var x) == 0) { _found = (int)i; if (_packs[i] != x.Packet) { _packs[i] = x.Packet; _pad = now; } break; } }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        if (_listedAt == 0 || now - _listedAt > 60_000) { _listedAt = now; _listed = Pads(); }
        return Judge(key, _pad == 0 ? null : now - _pad, _listed, _found >= 0 ? 1 : 0);
    }
    /// How many gamepads and joysticks Windows knows about. Asks for their kind only.
    static int Pads()
    {
        uint n = 0, size = (uint)Marshal.SizeOf<DEVICE>(); if (GetRawInputDeviceList(null, ref n, size) != 0 || n == 0) return 0; var l = new DEVICE[n]; uint got = GetRawInputDeviceList(l, ref n, size); if (got == uint.MaxValue) return 0; int pads = 0;
        for (int i = 0; i < got; i++) { if (l[i].Type != 2) continue; var about = new uint[8]; about[0] = 32; uint bytes = 32; if (GetRawInputDeviceInfo(l[i].Handle, 0x2000000b, about, ref bytes) is not (uint.MaxValue or 0) && about[5] is 0x00040001 or 0x00050001) pads++; }
        return pads;
    }
    [StructLayout(LayoutKind.Sequential)] struct DEVICE { public IntPtr Handle; public uint Type; }
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] DEVICE[]? list, ref uint count, uint size);
    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern uint GetRawInputDeviceInfo(IntPtr device, uint what, [Out] uint[] about, ref uint bytes);
    [StructLayout(LayoutKind.Sequential)] struct LAST { public uint Size, Time; }
    [StructLayout(LayoutKind.Sequential)] struct PAD { public uint Packet; public ushort Buttons; public byte Left, Right; public short A, B, C, D; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LAST l);
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint i, out PAD p);
}
