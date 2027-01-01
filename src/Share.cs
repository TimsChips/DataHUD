using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace DataHUD;

/// Small reports for people who said yes to one question. Off until then. Fixed fields only, rounded, without anything that points to a person or a PC. The format is agreed with the inbox: format 1.
public static class Share
{
    /// Where reports go. Empty means there is no inbox yet: then nothing is offered and nothing is sent.
    public static string Address = "https://inbox.datahud.workers.dev/v1/report";
    /// What a yes covers: 1 is the report of 1.3.0, 2 also says who measured the numbers and holds HWiNFO64's average FPS. Whoever agreed to 1 gets exactly that until they press OK on the new list. Raised when a later version wants to send another kind of thing.
    public const int Covers = 2; public const string KeptFor = "12 months"; const int Biggest = 8192; const string Digits = @"^[0-9.]{1,12}$";
    public static bool Offered => Address != ""; public static TimeSpan Patience = TimeSpan.FromSeconds(10);

    public sealed record Perf(int minutes, int?[] fps, string? window, int? steadyAt, int? load, string? preset = null, string? upscale = null, string? framegen = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? by = null);
    public sealed record Row(string game, int minutes, SortedDictionary<string, int> found, string word, int[]? ping, double? lost, int moves, Perf? perf);
    public sealed record Test(string result, double[]? temp, double[]? power, double[]? fps, string[] failed, string[] @long, int[] range);
    public sealed record Report(int format, string day, string app, string? sensors, int windows, int build, string? cpu, string[] gpu, string? net, List<Row> games, Test? sensorTest, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? source = null);

    // What people read, in one place so the words are easy to change. Everything a report holds has to be in About.
    public const string MoreTitle = "A Small Change to Sharing", More = "Reports now also say whether DataHUD or HWiNFO64 measured the numbers, and include average FPS from HWiNFO64.";
    public const string CardTitle = "Can I get some test data real quick? :3 – Tims Chips", Card = "I'm trying to lock down accurate benchmarks and session averages. Sends your game stats and PC parts now and then until you turn it off, never your name or files.";
    public static string About(bool full) => "At most once a day, never while you play or something fills the screen, nor within five minutes after, over a secure connection, to a small inbox Justin (Tims Chips) runs on Cloudflare:\n\n• Games on DataHUD's list: play time, ping and how it was found, FPS, steady or capped FPS, window size, GPU load" + (full ? ", and whether DataHUD's own sensors or HWiNFO64 measured the FPS" : "") + ". Any other game is only \"other game\", with its play time and ping\n• Sensor test results\n• The models of your processor and graphics card, cable or Wi-Fi, the versions of Windows, DataHUD and its sensors, and the date" + (full ? "\n• Where temperature and FPS came from: DataHUD's own sensors, HWiNFO64 or both" : "") + "\n\n"
        + "Never your name, your files or the names of other programs. The inbox doesn't read or save your IP address, though Cloudflare sees it on the way, like any website. Reports are deleted after " + KeptFor + ".\n\nTo stop: right-click the numbers, Settings, App, Share Results. That also deletes what wasn't sent yet.\n\n";
    public static Report Example()
    {
        var games = new[] { new PingGame { App = "valheim", Seconds = 5400, Found = new() { ["log"] = 5100, ["none"] = 300 }, Said = new() { ["number"] = 5100 }, Pings = new() { [35] = 100, [41] = 2000, [60] = 60 }, Sent = 2160, Lost = 11, Moves = 1 }, new PingGame { App = "", Seconds = 1800, Found = new() { ["none"] = 1800 }, Said = new() { ["Stable"] = 1800 } } }; var day = DateTime.Today;
        var played = new[] { new Session { App = "valheim", Start = day, End = day.AddMinutes(90), AvgFps = 142, UsualLow = 96, LowBy = "own", Size = "2560 × 1440", GpuUse = 93 } };
        return Make(Rows(games, played, true), new("match", new[] { 98, 0.1 }, new[] { 97, -0.3 }, null, Array.Empty<string>(), Array.Empty<string>(), new[] { 45, 80 }), day, "Example Core i5", new[] { "Example GeForce RTX" }, "cable", "own");
    }
    static readonly string[] Sizes = { "1280x720", "1280x800", "1600x900", "1920x1080", "1920x1200", "2560x1080", "2560x1440", "2560x1600", "3440x1440", "3840x1600", "3840x2160", "5120x1440" };
    static int Near(double v, int step, int low, int high) => (int)Math.Clamp(Math.Round(v / step) * step, low, high);
    /// Model names of the big makers only. Anything else could be a name someone made up.
    public static string? Model(string? name) { string n = ThisPc.Clean((name ?? "").Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "")); return Regex.IsMatch(n, @"^[A-Za-z0-9 ()\-.+@/]{3,60}$") && Regex.IsMatch(n, @"\b(AMD|Ryzen|Intel|Core|GeForce|Radeon|Arc|Snapdragon|Quadro|RTX|GTX)\b") ? n : null; }
    public static string? Window(string? size) => size == null ? null : size.Replace(" × ", "x") is var s && Sizes.Contains(s) ? s : "other";

    /// The rows for the games, most played first. Everything that isn't on our own list goes into one row without a name.
    public static List<Row> Rows(IEnumerable<PingGame> games, IEnumerable<Session> played, bool full)
    {
        var l = new List<Row>(); var all = played.ToList();
        foreach (var g in games.GroupBy(x => Titles.Of(x.App)))
        {
            double secs = g.Sum(x => x.Seconds); if (secs < 600) continue; int minutes = Near(secs / 60, 10, 10, 6000);
            var ways = g.SelectMany(x => x.Found).GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.Sum(y => y.Value)); double sum = ways.Values.Sum(); if (sum <= 0) continue;
            var found = new SortedDictionary<string, int>(ways.ToDictionary(x => x.Key, x => Near(x.Value / sum * 100, 5, 0, 100)).Where(x => x.Value > 0).ToDictionary(x => x.Key, x => x.Value), StringComparer.Ordinal); if (found.Count == 0) continue;
            var said = g.SelectMany(x => x.Said).GroupBy(x => x.Key).OrderByDescending(x => x.Sum(y => y.Value)).FirstOrDefault()?.Key; string word = said ?? "Stable";
            var one = new PingGame(); foreach (var (p, n) in g.SelectMany(x => x.Pings)) one.Pings[p] = one.Pings.GetValueOrDefault(p) + n; int[]? ping = GamePings.Range(one) is { } r ? new[] { Near(r.Low, 5, 0, 990), Near(r.Mid, 5, 0, 990), Near(r.High, 5, 0, 990) } : null;
            int sent = g.Sum(x => x.Sent), moves = g.Sum(x => x.Moves); double? lost = ping == null || sent < 20 ? null : Math.Round(Math.Clamp(100.0 * g.Sum(x => x.Lost) / sent, 0, 100) * 2) / 2;
            l.Add(new(g.Key, minutes, found, word, ping, lost, moves >= 20 ? 20 : moves >= 5 ? 5 : moves > 0 ? 1 : 0, g.Key == Titles.Other ? null : Speed(all.Where(s => Titles.Of(s.App) == g.Key), minutes, full)));
        }
        return l.OrderByDescending(x => x.minutes).Take(15).ToList();
    }
    /// FPS of the plays in the window size used longest, never a mix of two ways of measuring: the one used longest counts. HWiNFO64's average matches ours, its slowest 1% doesn't, so that stays empty.
    static Perf? Speed(IEnumerable<Session> played, int most, bool full)
    {
        static double M(Session s) => (s.End - s.Start).TotalMinutes; var good = played.Where(s => (s.LowBy == "own" || full && s.LowBy == "hwinfo" && Named(s)) && s.AvgFps is >= 1 and <= 1000 && s.UsualLow is >= 1 && M(s) >= 3).ToList();
        var kind = good.GroupBy(s => s.LowBy).OrderByDescending(g => g.Sum(M)).FirstOrDefault(); if (kind == null) return null; bool own = kind.Key == "own";
        var use = kind.GroupBy(s => Window(s.Size)).OrderByDescending(g => g.Sum(M)).First(); double all = use.Sum(M); if (all < 10) return null;
        int avg = Near(use.Sum(s => s.AvgFps * M(s)) / all, 1, 1, 1000), low = Math.Min(avg, Near(use.Sum(s => s.UsualLow!.Value * M(s)) / all, 1, 1, 1000)); var busy = use.Where(s => s.GpuUse != null).ToList();
        var steady = use.Select(s => (Cap: Normal.Cap(s), For: M(s))).GroupBy(x => x.Cap).OrderByDescending(g => g.Sum(x => x.For)).First();
        return new(Math.Min(most, Near(all, 10, 10, 6000)), new int?[] { avg, own ? low : null }, use.Key, steady.Key is >= 20 and <= 1000 && steady.Sum(x => x.For) >= all * .7 ? Near(steady.Key.Value, 5, 20, 1000) : null, busy.Count == 0 ? null : Near(busy.Sum(s => s.GpuUse!.Value * M(s)) / busy.Sum(M), 5, 0, 100), by: full ? kind.Key : null);
    }
    /// Only since 1.3.2 a play says when HWiNFO64 didn't name the program it measured. Before, it could have been another one.
    static bool Named(Session s) => System.Version.TryParse(s.Version, out var v) && v >= new System.Version(1, 3, 2);
    public static Test? Result(SensorCheck? c)
    {
        if (c == null) return null; double[]? F(SensorCheck.Finding f) => f.Count == 0 || f.Match == null && !f.Edge ? null : new[] { (double)Near(f.Near * 100, 1, 0, 100), Math.Round(Math.Clamp(f.Off, -100, 100), 1) + 0.0 }; var parts = new[] { ("temp", c.Temp), ("power", c.Power), ("fps", c.Fps) };
        return new(c.Match switch { true => "match", false => "differs", _ => "few" }, F(c.Temp), F(c.Power), F(c.Fps), parts.Where(p => p.Item2.Match == false).Select(p => p.Item1).ToArray(), c.LongParts(), new[] { Near(c.Temp.Low, 5, 0, 125), Near(c.Temp.High, 5, 0, 125) });
    }
    static string? Number(string? s) => s != null && Regex.IsMatch(s, Digits) ? s : null;
    public static Report Make(List<Row> games, Test? test, DateTime day, string? cpu, IEnumerable<string> cards, string net, string? source = null) => new(1, day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Number(SelfUpdate.Mine) ?? "0", Number(SensorSetup.Version?.Split('+')[0]),
        Environment.OSVersion.Version.Build >= 22000 ? 11 : 10, Math.Clamp(Environment.OSVersion.Version.Build, 10000, 99999), Model(cpu), cards.Select(Model).Where(m => m != null).Select(m => m!).Distinct().Take(2).ToArray(), net switch { "cable" => "cable", "Wi-Fi" => "wifi", _ => null }, games, test, source);
    /// Who gave the readings, by how long each did. A few seconds of the other don't count.
    public static string? Source(IReadOnlyDictionary<string, double> by) { double own = by.TryGetValue("own", out var a) ? a : 0, all = own + (by.TryGetValue("hwinfo", out var b) ? b : 0); return all <= 0 ? null : own / all > .98 ? "own" : own / all < .02 ? "hwinfo" : "mixed"; }

    /// Exactly what is sent, in lines for reading or packed.
    public static string Json(Report r, bool pretty) => JsonSerializer.Serialize(r, new JsonSerializerOptions { WriteIndented = pretty, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    public static bool Empty(Report r) => r.games.Count == 0 && r.sensorTest == null;

    /// One try. Taken: the inbox has it. Refused: it will never want this one. Otherwise another day. Never throws, never follows a redirect, says nothing.
    public enum Went { Taken, Refused, Later }
    public static async Task<Went> Send(string json, string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var to) || !(to.Scheme == "https" || to.Scheme == "http" && to.IsLoopback)) return Went.Later; // http only for tests on this PC
        if (System.Text.Encoding.UTF8.GetByteCount(json) > Biggest) return Went.Refused;
        try
        {
            using var h = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }; using var web = new HttpClient(h) { Timeout = Patience }; web.DefaultRequestHeaders.UserAgent.ParseAdd("DataHUD");
            using var ask = new HttpRequestMessage(HttpMethod.Post, to) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") }; using var said = await web.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            return said.StatusCode switch { HttpStatusCode.NoContent => Went.Taken, HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge => Went.Refused, _ => Went.Later };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException) { return Went.Later; }
    }
}

public sealed partial class Panel
{
    static GamePings? _shared; static Func<IReadOnlyList<Session>> _playedGames = () => Array.Empty<Session>(); static bool _askedShare; bool _noteOpen; // one question for all panels
    /// How long the question has to be on screen to count as seen. The two below are for the checks.
    internal static TimeSpan Seeing = TimeSpan.FromSeconds(3); internal static Func<bool>? InGame; internal static void AskAgain() => _askedShare = false; internal static void NeverAsk() => _askedShare = true; // pictures show it only when told to
    public void TakeShared(GamePings p, Func<IReadOnlyList<Session>> played) { _shared = p; _playedGames = played; }
    /// The first time a panel is open, in its own window too, when nothing else has something to say. Looked at every second, so it also comes after a message, a test or a game. Never over a game.
    void OfferSharing()
    {
        if (_askedShare || _shared is not { } p || !(p.ShouldAsk || p.ShouldTell) || !IsVisible || _updating || Customizing || InSettings || InTour || ToursToday || HelpNote.Open || Sensors.Check != null || _new.Visibility == Visibility.Visible || (InGame ?? Strip.GameInFront)()) return; if (p.ShouldAsk) AskSharing(); else TellMore();
        // A panel that was only open for a moment doesn't count as having seen it.
        var seen = new System.Windows.Threading.DispatcherTimer { Interval = Seeing }; seen.Tick += Seen; seen.Start();
        void Seen(object? o, EventArgs e) { seen.Stop(); if (!_noteOpen) return; if (IsVisible) { p.Seen(); IsVisibleChanged += Shut; } else { _noteOpen = _askedShare = false; _new.Visibility = Visibility.Collapsed; } }
        void Shut(object o, DependencyPropertyChangedEventArgs e) { if (IsVisible) return; IsVisibleChanged -= Shut; if (!_noteOpen) return; _noteOpen = _askedShare = false; _new.Visibility = Visibility.Collapsed; if (p.Sharing) p.StayAsIs(); else p.Closed(); }
    }
    /// Both answers look the same, and neither is chosen beforehand.
    public void AskSharing()
    {
        if (_shared is not { } p) return; void Done(bool on) { _noteOpen = false; p.Set(on); _new.Visibility = Visibility.Collapsed; }
        Say(Share.CardTitle, Share.Card, "Yes", () => Done(true), "What's Sent?", () => ShowSent(AskSharing), "No", () => Done(false));
        _newGo.Background = _newAlso.Background; _newGo.MinWidth = _newAlso.MinWidth = 72; _noteOpen = _askedShare = true;
    }
    /// For whoever said yes to the shorter list. Until OK they go on with that one, and closing this keeps it for good.
    public void TellMore()
    {
        if (_shared is not { } p) return; void Done(Action what) { _noteOpen = false; what(); _new.Visibility = Visibility.Collapsed; }
        Say(Share.MoreTitle, Share.More, "OK", () => Done(p.Agree), "What's Sent?", () => ShowSent(TellMore, true), "Turn Off Sharing", () => Done(() => p.Set(false)));
        _newGo.Background = _newAlso.Background; _newGo.MinWidth = _newAlso.MinWidth = 72; _noteOpen = _askedShare = true;
    }
    /// With the new list, before someone agreed to it, there is only the example.
    public void ShowSent(Action? back = null, bool offered = false)
    {
        if (_shared is not { } p) return; bool on = p.Sharing && !offered;
        Say("What's Sent", Share.About(p.Full || !on) + (on ? "The next report, word for word. A game appears after ten minutes of play:" : "An example with made-up numbers:") + "\n\n" + Share.Json(on ? p.Next(_playedGames()) : Share.Example(), true), "", null, back == null ? "Close" : "Back", back); if (back != null) _noteOpen = _askedShare = true;
    }
}
