using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace DataHUD;

/// Compares DataHUD Sensors with HWiNFO64 on this PC, one look a second. Nothing is saved or sent: the result stands in the panel until it is closed.
public sealed class SensorCheck
{
    public const int Length = 600; // looks with both programs reading: ten minutes
    const int Few = 60;
    readonly List<(double Own, double Hw)> _temp = new(), _power = new(), _fps = new(); (double?, double?) _last; double? _before; bool _any; readonly object _lock = new();
    /// Which programs count: only real games. An app draws when something changes, and while it rests HWiNFO64 can go on with its last number.
    public Func<string, bool> Real { get; init; } = Playing.Sure;
    /// Below this a program barely draws, as in a menu that stands still or while it is loading.
    const double Draws = 15; const int Steady = 5; readonly Dictionary<string, int> _named = new(StringComparer.OrdinalIgnoreCase); int _drew; double? _lastFps; readonly List<bool> _again = new();
    /// HWiNFO64 can keep its last number for half a minute while the drawing changes. Those that came again to the last digit are left out, unless most did: then the FPS really stood still.
    List<(double Own, double Hw)> Told() => _again.Count(a => a) * 2 >= _again.Count ? _fps : _fps.Where((_, i) => !_again[i]).ToList();
    /// Whose FPS was compared. It is in the result people see and copy, and never in a shared report.
    public string? Game { get { lock (_lock) return _named.Count == 0 ? null : _named.OrderByDescending(x => x.Value).First().Key; } }
    int _open, _even; // looks since a game was first in front, without those in which another program was, and those in which it had drawn steadily for a while
    /// A card game or a page in an app draws when something moves, and rests in between. Two programs never count the same stretch of that, so it says nothing about the sensors, even where most numbers fit.
    bool Uneven => _open >= Few && _even * 3 < _open * 2;
    int _games, _others; // looks with a game in front, and those where HWiNFO64 was watching another program
    int _looks; public int Looks { get { lock (_lock) return _looks; } }
    public bool Done => Looks >= Length || Silent;
    /// Our sensors gave no temperature for two minutes although HWiNFO64 did. That ends the test: it is a result too.
    public bool Silent { get; private set; }
    /// HWiNFO64 has been quiet for half a minute. The test waits for it.
    public bool Waiting { get; private set; }
    int _was = -1, _noOwn, _noHw;
    /// Once a second, whether or not there was something to compare.
    public void Tick(bool hwinfo)
    {
        int now = Looks; if (now != _was) { _was = now; _noOwn = _noHw = 0; Waiting = false; return; }
        if (hwinfo) { _noHw = 0; Waiting = false; if (++_noOwn >= 120) Silent = true; } else if (++_noHw >= 30) Waiting = true;
    }

    /// Both, read in the same moment. low is our slowest 1%. HWiNFO64 renews its numbers every few seconds, so only its new ones count. Power jumps, so the last two of ours stand against one of its.
    public void Add(double? hwTemp, double? hwPower, double? hwFps, string? hwApp, double? temp, double? power, double? fps, string? app, double? low = null)
    {
        lock (_lock)
        {
            if (hwTemp == null || temp == null || _looks >= Length) { _before = power; return; }
            bool real = !string.IsNullOrEmpty(app) && Real(app); _drew = fps is >= Draws && !(low < fps * .1) ? _drew + 1 : 0; // low: its slowest frames. Hardly a tenth of the average means it stopped drawing in between, even where the average looks steady
             if (real || string.IsNullOrEmpty(app) && _open > 0) { _open++; if (real && _drew >= Steady) _even++; } _looks++; bool fresh = _any && _last != (hwTemp, hwPower); _any = true; _last = (hwTemp, hwPower);
            if (fresh)
            {
                if (fps is > 0 && !string.IsNullOrEmpty(app) && Real(app)) { _games++; if (!string.Equals(app, hwApp, StringComparison.OrdinalIgnoreCase)) _others++; }
                _temp.Add((temp.Value, hwTemp.Value));  if (power is { } p && _before is { } b && hwPower is > 1) _power.Add(((p + b) / 2, hwPower.Value));
                if (_drew >= Steady && hwFps is >= 10 && fps is { } mine && !string.IsNullOrEmpty(app) && Real(app) && string.Equals(app, hwApp, StringComparison.OrdinalIgnoreCase)) { _fps.Add((mine, hwFps.Value)); _again.Add(hwFps == _lastFps); _named[app] = (_named.TryGetValue(app, out int had) ? had : 0) + 1; }
                _lastFps = hwFps;
            }
            _before = power;
        }
    }

    /// Off: the average difference. Near: how many were close, from 0 to 1. Match is null with too few to say.
    public readonly record struct Finding(int Count, double Off, double Near, double Low, double High, bool? Match, By How = By.One, string Wrong = "", bool Edge = false);
    /// Edge: right at a limit. The verdict would be another one without a third of the readings, so the next test on the same PC could say the opposite. Then nothing is said for sure.
    static Finding Sure(List<(double Own, double Hw)> l, Func<List<(double Own, double Hw)>, Finding> judge)
    {
        var f = judge(l); int third = l.Count / 3; if (f.Match == null || l.Count - third < Few) return f;
        for (int k = 0; k < 3; k++) if (judge(l.Take(k * third).Concat(l.Skip((k + 1) * third)).ToList()).Match != f.Match) return f with { Match = null, Edge = true };
        return f;
    }
    /// One: single readings side by side. Near: averages of 30 seconds, because too many single readings differed although the average fits. Jumpy: the same with wider limits, because the reading jumps.
    public enum By { One, Near, Jumpy }
    static Finding Of(List<(double Own, double Hw)> l, Func<double, double, double> gap, double close, double most, double least)
    {
        if (l.Count == 0) return new(0, 0, 0, 0, 0, null); var d = l.Select(x => gap(x.Own, x.Hw)).ToList(); double off = d.Average(), near = d.Count(x => Math.Abs(x) <= close) / (double)d.Count;
        return new(l.Count, off, near, l.Min(x => x.Hw), l.Max(x => x.Hw), l.Count < Few ? null : Math.Abs(off) <= most && near >= least);
    }
    static double Part(double own, double hw) => (own - hw) / hw * 100;
    // The limits come from 35 stretches of ten minutes on one PC: there at least 97% of temperatures were within 2 degrees, and the average at most 0.1 off. Readings from 30 seconds earlier fail them most of the time.
    /// Some sensors jump by several degrees within a moment, as on many Intel processors. Two programs then never catch the same instant, so averages of 30 seconds are compared.
    public bool Jumpy { get { lock (_lock) return Restless(_temp); } }
    static bool Restless(List<(double Own, double Hw)> l) { var d = l.Zip(l.Skip(1), (a, b) => Math.Abs(b.Hw - a.Hw)).OrderBy(x => x).ToList(); return d.Count > 0 && d[d.Count / 2] >= 2; }
    static Finding Calm(List<(double Own, double Hw)> l)
    {
        const int Part = 15; var d = Enumerable.Range(0, l.Count / Part).Select(i => l.Skip(i * Part).Take(Part).Average(x => x.Own - x.Hw)).ToList(); double off = l.Average(x => x.Own - x.Hw), near = d.Count == 0 ? 0 : d.Count(x => Math.Abs(x) <= 4) / (double)d.Count;
        return new(l.Count, off, near, l.Min(x => x.Hw), l.Max(x => x.Hw), l.Count < Few ? null : Math.Abs(off) <= 2.5 && near >= .8);
    }
    public Finding Temp { get { lock (_lock) { var f = Sure(_temp, l => Restless(l) ? Calm(l) : Degree(l)); return f.Match != false && f.Count >= Few && Still(_temp) ? f with { Match = false, Edge = false, Wrong = "it got stuck" } : f; } } }
    /// Single readings first, as for power: when too many differ although the average is within the same strict limit, averages of 30 seconds decide, to one degree. A laptop's temperature moves two degrees within a second, and then it is luck which moment each program catches.
    static Finding Degree(List<(double Own, double Hw)> l)
    {
        var f = Of(l, (a, b) => a - b, 2, .5, .9); if (f.Match != false || Math.Abs(f.Off) > .5) return f; if (Late(l)) return f with { Wrong = "it comes too late" };
        const int Some = 15; var d = Enumerable.Range(0, l.Count / Some).Select(i => l.Skip(i * Some).Take(Some).Average(x => x.Own - x.Hw)).ToList(); double near = d.Count(x => Math.Abs(x) <= 1) / (double)d.Count; return f with { Near = near, Match = near >= .8, How = By.Near };
    }
    /// Ours stood still for half a minute while HWiNFO64's moved by three degrees or more. On a steady PC a stuck number would otherwise pass.
    public bool Stuck { get { lock (_lock) return Still(_temp); } }
    static bool Still(List<(double Own, double Hw)> l)
    {
        for (int i = 0, from = 0; i < l.Count; i++) { if (l[i].Own != l[from].Own) from = i; if (i - from >= 14) { double low = double.MaxValue, high = 0; for (int k = from; k <= i; k++) { low = Math.Min(low, l[k].Hw); high = Math.Max(high, l[k].Hw); } if (high - low >= 3) return true; } }
        return false;
    }
    /// Power can jump just as fast, and then the same goes for it: averages of 30 seconds.
    public Finding Power { get { lock (_lock) return Sure(_power, l => Judge(l, 10, 3, .85, Step(l) >= 8, 5, 15, 4)); } }
    /// HWiNFO64 seems to look at one second of frames and DataHUD at two. When the FPS jumps, single readings differ although both are right.
    public Finding Fps { get { lock (_lock) { var f = Sure(Told(), l => Judge(l, 5, 2, .9, Step(l) > 3, 4, 10, 4)); return Uneven ? f with { Match = null, Edge = false, Wrong = "" } : f; } } }

    /// How far HWiNFO64's number usually moves from one reading to the next, in percent.
    static double Step(List<(double Own, double Hw)> l) { var d = l.Zip(l.Skip(1), (a, b) => Math.Abs(Part(b.Hw, a.Hw))).OrderBy(x => x).ToList(); return d.Count == 0 ? 0 : d[d.Count / 2]; }
    /// Single readings first. When too many of them differ although the average is within the same strict limit, averages of 30 seconds decide, with a limit much closer than for a reading that jumps.
    /// Otherwise a PC that jumps just too little for the wider rule would fail with healthy sensors, as an i7-10700K did. The limits come from recordings of one PC, made up to three times as jumpy, and from made-up FPS.
    static Finding Judge(List<(double Own, double Hw)> l, double close, double most, double least, bool jumps, double near, double wide, double wideMost)
    {
        var f = Of(l, Part, close, most, least); if (f.Match == null) return f;
        if (f.Match == false) { if (jumps) f = Averages(l, wide, wideMost) with { How = By.Jumpy }; else if (Math.Abs(f.Off) <= most) f = Averages(l, near, most) with { How = By.Near }; }
        string wrong = Frozen(l) ? "it got stuck" : Late(l) ? "it comes too late" : ""; return wrong == "" ? f : f with { Match = false, Wrong = wrong };
    }
    static Finding Averages(List<(double Own, double Hw)> l, double close, double most)
    {
        const int Some = 15; var d = Enumerable.Range(0, l.Count / Some).Select(i => l.Skip(i * Some).Take(Some).ToList()).Select(b => Part(b.Average(x => x.Own), b.Average(x => x.Hw))).ToList(); double off = Part(l.Average(x => x.Own), l.Average(x => x.Hw)), near = d.Count(x => Math.Abs(x) <= close) / (double)d.Count;
        return new(l.Count, off, near, l.Min(x => x.Hw), l.Max(x => x.Hw), Math.Abs(off) <= most && near >= .8);
    }
    /// Ours stood still for half a minute while HWiNFO64's moved by 5% or more. Averages alone would let a number pass that is stuck in the middle.
    static bool Frozen(List<(double Own, double Hw)> l)
    {
        for (int i = 1, from = 0; i < l.Count; i++) { if (l[i].Own != l[from].Own) { from = i; continue; } if (i - from < 14) continue; var run = l.GetRange(from, i - from + 1); if (Part(run.Max(x => x.Hw), run.Min(x => x.Hw)) >= 5) return true; }
        return false;
    }
    /// Ours fits clearly better when it is moved back by 6 seconds or more, up to a minute. Healthy sensors always fit best, or nearly so, without that. Under 1% apart there is nothing to tell.
    static bool Late(List<(double Own, double Hw)> l)
    {
        double Apart(int by) { double d = 0; for (int i = by; i < l.Count; i++) d += Math.Abs(l[i].Own - l[i - by].Hw); return d / (l.Count - by); }
        double now = Apart(0); return now >= l.Average(x => x.Hw) * .01 && Enumerable.Range(3, Math.Min(30, l.Count / 3) - 2).Any(by => Apart(by) < now * .8);
    }
    /// For the parts that were judged. One that differs is enough for a no; one right at its limit leaves it open.
    public bool? Match { get { if (Silent) return false; Finding t = Temp, p = Power, f = Fps; return t.Match == false || t.Count >= Few && (p.Match == false || f.Match == false) ? false : t.Match == null || p.Edge || f.Edge ? null : true; } }
    public bool Edge { get { Finding t = Temp, p = Power, f = Fps; return Match == null && (t.Edge || p.Edge || f.Edge); } }
    /// What was found, in one sentence that names the parts it is about.
    public string Headline()
    {
        if (Silent) return "DataHUD Sensors gave no temperature"; var all = new[] { (Name: "CPU temperature", Is: Temp), (Name: "power", Is: Power), (Name: "FPS", Is: Fps) };
        string And(IEnumerable<string> x) { var l = x.ToList(); string s = l.Count < 2 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[l.Count - 1]; return s.StartsWith("power", StringComparison.Ordinal) ? "CPU " + s : s; }
        var good = all.Where(x => x.Is.Match == true).Select(x => x.Name).ToList(); var bad = all.Where(x => x.Is.Match == false).Select(x => x.Name).ToList(); var edge = all.Where(x => x.Is.Edge).Select(x => x.Name).ToList(); var none = all.Where(x => x.Is.Match == null && !x.Is.Edge).Select(x => x.Name).ToList(); var o = new List<string>();
        if (good.Count > 0) o.Add(And(good) + (good.Count > 1 || good[0] == "FPS" ? " match HWiNFO64" : " matches HWiNFO64")); if (bad.Count > 0) o.Add(And(bad) + (bad.Count > 1 || bad[0] == "FPS" ? " do" : " does") + " NOT match HWiNFO64");
        if (edge.Count > 0) o.Add(And(edge) + " came out too close to call"); if (none.Count > 0) o.Add(And(none) + (none.Count > 1 ? " weren't judged" : " wasn't judged")); return string.Join(". ", o);
    }

    static string Sign(double x) { x = Math.Round(x, 1) + 0.0; return (x > 0 ? "+" : "") + (x == 0 ? 0 : x).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    static string Line(string name, Finding f, string close, string unit) => f.Count == 0 ? $"{name}: not judged, no readings" : f.Match == null && !f.Edge ? $"{name}: not judged, too few readings ({f.Count} of at least {Few})" : name + ": " + (f.Edge ? "too close to call, please test again" : f.Match == true ? "matches" : "differs" + (f.Wrong == "" ? "" : ", " + f.Wrong)) + FormattableString.Invariant($". {f.Near * 100:0}% within {close}, {Sign(f.Off)}{unit} on average, {f.Count} readings");
    static string Close(Finding f, int one, int near, int jumpy) => f.How switch { By.Near => $"{near}% over 30 seconds because single readings differ", By.Jumpy => $"{jumpy}% over 30 seconds because it jumps", _ => $"{one}%" };
    /// The same words in the panel and in what is copied. Celsius for everyone, so results can be put side by side.
    public string[] Lines()
    {
        Finding t = Temp, p = Power, f = Fps; return new[] { Line("CPU temperature", t, Jumpy ? "4 °C over 30 seconds because it jumps" : t.How == By.Near ? "1 °C over 30 seconds because single readings differ" : "2 °C", " °C"), Line("CPU power", p, Close(p, 10, 5, 15), "%"), f.Count < Few && _games == 0 ? "FPS: not judged, no real game was in front" : f.Count >= Few && Uneven ? "FPS: not judged, the game didn't draw steadily" : f.Count < Few && _others > _games / 2 ? "FPS: not judged, HWiNFO64 was watching another program" : Line(Game is { } g && f.Count >= Few ? $"FPS in {g}" : "FPS", f, Close(f, 5, 4, 10), "%") };
    }
    /// Which parts failed, and how each was compared. Only in what is copied; the panel says it line by line.
    string Summary()
    {
        var all = new[] { (Name: "CPU temperature", Is: Temp, Long: Jumpy || Temp.How != By.One), (Name: "CPU power", Is: Power, Long: Power.How != By.One), (Name: "FPS", Is: Fps, Long: Fps.How != By.One) }; string List(IEnumerable<string> x) => string.Join(", ", x.DefaultIfEmpty("none"));
        return $"Not compared: slowest 1%\r\nFailed: {(Silent ? "CPU temperature" : List(all.Where(x => x.Is.Match == false).Select(x => x.Name)))}\r\nCompared over 30 seconds: {List(all.Where(x => x.Is.Count > 0 && x.Long).Select(x => x.Name))}\r\n";
    }
    public string[] LongParts() => new[] { ("temp", Temp.Count > 0 && (Jumpy || Temp.How != By.One)), ("power", Power.Count > 0 && Power.How != By.One), ("fps", Fps.Count > 0 && Fps.How != By.One) }.Where(x => x.Item2).Select(x => x.Item1).ToArray();
    public string Text(string pc) { var t = Temp; return "DataHUD sensor test: " + Headline() + "\r\n" + string.Join("\r\n", Lines()) + "\r\n" + Summary() + FormattableString.Invariant($"{t.Count} comparisons, {t.Low:0} to {t.High:0} °C\r\n") + pc; }
}

public sealed partial class Panel
{
    /// What became of the test, as kept in the settings: null when nobody was asked yet, "no", "again" after an interruption, "running", "kept" when HWiNFO64 stays the main one, "own" when DataHUD Sensors does.
    public static string? TestState { get; private set; }
    public static event Action<string?>? TestStateChanged; public event Action<string>? TestDone;
    /// Loads it. Then HWiNFO64 stays in charge until someone decides otherwise.
    public static void TakeTest(string? state) { TestState = state == "running" ? "again" : state; Sensors.KeepHwinfo = TestState is "again" or "kept"; }
    static void SetTest(string state) { TestState = state; Sensors.KeepHwinfo = state is "again" or "running" or "kept"; TestStateChanged?.Invoke(state); }

    /// The state after a test. Someone who chose DataHUD Sensors in the meantime keeps them.
    public static string AfterTestState(string? now, string then) => now == "own" ? "own" : then;

    static bool _asked; static SensorCheck? _result;
    /// Once, quietly, when the panel is opened: only for people with HWiNFO64 running and a processor DataHUD Sensors knows.
    void OfferTest()
    {
        if (_asked || Own || _updating || Sensors.Check != null || _new.Visibility == Visibility.Visible || !Sensors.HwinfoReads || !SensorSetup.ReadsThisCpu || !(TestState == "again" || TestState == null && !SensorSetup.Here)) return;
        _asked = true; AskTest();
    }
    public void AskTest()
    {
        if (Sensors.Check != null) { ShowTest(); return; }
        if (_updating) { Say("One Moment", "DataHUD is still busy with something else, such as an update or setting up HWiNFO64. Try the test again when that is done."); return; }
        if (!SensorSetup.ReadsThisCpu) { Say("Not for This Processor", "DataHUD's own sensors read AMD Ryzen from 2017 on and Intel Core."); return; }
        if (!Sensors.HwinfoReads) { NeedHwinfo(); return; }
        Say("Help Test DataHUD's Own Sensors", "For a limited time: compare them with HWiNFO64 on your PC for ten minutes. If they hold up, a later version won't need HWiNFO64. So far one AMD PC and three Intel PCs match. More laptops and PCs with AMD graphics would help most." + (SensorSetup.Outdated ? $"\nIt first updates DataHUD Sensors from {SensorSetup.Version?.Split('+')[0]} to {SensorSetup.Newest}. Windows asks for permission once." : SensorSetup.Here ? "" : "\nThis installs a small helper and PawnIO, a signed driver. Windows asks for permission once.") + "\nYou see the result first. Nothing is sent unless you send it.",
            "Start Test", () => _ = StartTest(), "No Thanks", () => { _new.Visibility = Visibility.Collapsed; if (TestState == null) SetTest("no"); else if (TestState == "again") SetTest("kept"); }); // either way it doesn't ask again by itself
    }
    /// Only in tests: how HWiNFO64 is, and what trying to get it going led to.
    internal static Func<Hwinfo.State>? PretendState; internal static Func<Hwinfo.State, bool>? PretendGo; internal static TimeSpan Patient = TimeSpan.FromSeconds(60);
    /// The test can't start without the other program. Says exactly what is missing, with a button that gets it going, and then goes on with the test by itself.
    void NeedHwinfo(string? wrong = null)
    {
        var now = PretendState?.Invoke() ?? Hwinfo.Check(Sensors.HwinfoShares, false); var ran = PretendRan ?? Hwinfo.Ran; const string then = " Then the test starts by itself.";
        string off = ran is { TotalHours: >= 11.9 } t ? $"It has been open for {t.TotalHours:0} hours, and the free version stops sharing after 12." : "It is open, but its sharing is off. That can happen when it is closed and opened by hand.";
        var (title, words, go) = now switch
        {
            Hwinfo.State.NotSharing => ("HWiNFO64 isn't Sharing Its Readings", $"{off} It has to be restarted for that. DataHUD can do it: it closes HWiNFO64, turns sharing on and opens it again, minimized. Windows asks for permission.{then}", "Restart HWiNFO64"),
            Hwinfo.State.Closed => ("HWiNFO64 isn't Running", $"The test compares DataHUD's own sensors with it. DataHUD can start it, minimized, with its sharing on. Windows asks for permission.{then}", "Start HWiNFO64"),
            Hwinfo.State.NoCpuTemp => ("HWiNFO64 Gives No CPU Temperature", "It shares its readings, but none of them is a CPU temperature, and the test needs one. If it was only just opened, wait a few seconds. Otherwise a newer version may know your processor.", "Check for Updates"),
            _ => ("HWiNFO64 isn't Installed", $"The test compares DataHUD's own sensors with it. It is a free app. DataHUD can install it with Windows' own installer, which can take a minute or two. Windows asks for permission once.{then}", "Install HWiNFO64")
        };
        Say(title, wrong ?? words, go, () => { if (now == Hwinfo.State.NoCpuTemp) _ = CheckUpdates(true, null); else _ = GetGoing(now); }, "Not Now"); _needs = title; _pressed = false;
    }
    string? _needs; bool _pressed; internal static TimeSpan? PretendRan;
    async System.Threading.Tasks.Task GetGoing(Hwinfo.State was)
    {
        const string hand = "right-click its icon by the clock, choose Settings, tick Shared Memory Support and choose OK, then close HWiNFO64 and open it again.", refused = "Windows needs your permission first. Try again and choose Yes when it asks.", failed = "That didn't work. Try again, or do it yourself: " + hand;
        static string? Said(int code) => code == HwinfoSetup.Done ? null : code == HwinfoSetup.NoPermission ? refused : failed;
        if (_updating) { AskTest(); return; } _updating = true; string? wrong = null;
        try
        {
            Say(was == Hwinfo.State.NotSharing ? "Restarting HWiNFO64…" : was == Hwinfo.State.Closed ? "Starting HWiNFO64…" : "Installing HWiNFO64…", "Choose Yes when Windows asks for permission.", skip: "");
            if (PretendGo != null) { await System.Threading.Tasks.Task.Yield(); wrong = PretendGo(was) ? null : refused; }
            else if (was is Hwinfo.State.NotSharing or Hwinfo.State.Closed) wrong = Said(await HwinfoSetup.Ask(false, was == Hwinfo.State.NotSharing));
            else
            {
                var (got, code) = await HwinfoSetup.Get(); if (got == null) { Say("HWiNFO64 Needs a Manual Install", "Windows' own installer is missing on this PC. Get the installer, not the portable version, from its maker's page, and start the test again after that.", "Open Download Page", OpenPage, "Not Now"); return; }
                wrong = got == false && code == HwinfoSetup.Done ? failed : Said(code);
            }
            if (wrong == null)
            {
                _fresh = false; _startedAt = DateTime.Now; Say("Waiting for HWiNFO64…", "Its first readings take a few seconds. The test starts by itself then. You can close this panel.", skip: ""); var since = System.Diagnostics.Stopwatch.StartNew();
                while (!Sensors.HwinfoReads && since.Elapsed < Patient) await System.Threading.Tasks.Task.Delay(PretendGo != null ? 10 : 500);
                if (!Sensors.HwinfoReads) wrong = "It was started, but no CPU temperature from it has arrived. Try again, or do it yourself: " + hand;
            }
        }
        finally { _updating = false; }
        if (wrong == null) await StartTest(); else NeedHwinfo(wrong);
    }
    async System.Threading.Tasks.Task StartTest()
    {
        if (_updating) { AskTest(); return; } if (!Sensors.HwinfoReads) { NeedHwinfo(); _pressed = true; return; } SetTest("running");
        // An older one is updated first: the test is about the newest, and this message takes the place of the one that offers the update.
        if ((!SensorSetup.Here || SensorSetup.Outdated) && !await GetSensors(() => _ = StartTest(), SensorSetup.Here ? Compare : null)) { SetTest("again"); return; }
        Compare();
    }
    void Compare() { SetTest("running"); _result = null; Sensors.Check = new(); ShowTest(); }
    void ShowTest()
    {
        if (Sensors.Check is not { } c) return; void Stop() { Sensors.Check = null; SetTest(AfterTestState(TestState, "again")); _asked = true; _new.Visibility = Visibility.Collapsed; }
        if (c.Waiting) { Say("The Test is Waiting", "HWiNFO64 stopped sharing its readings. The test goes on by itself when it is back.", skip: "Stop", onSkip: Stop); return; }
        int left = Math.Max(1, (int)Math.Ceiling((SensorCheck.Length - c.Looks) / 60.0));
        Say("Comparing with HWiNFO64", $"About {left} more minute{(left == 1 ? "" : "s")}. Use your PC as usual, and play something if you can. You can close this panel.", skip: "Stop", onSkip: Stop);
    }
    /// Every second, also while the panel is closed.
    public void WatchTest()
    {
        if (_needs != null && (_needs != _newTitle.Text || _new.Visibility != Visibility.Visible)) _needs = null; else if (_needs != null && Sensors.HwinfoReads && !_updating) { _needs = null; if (_pressed) _ = StartTest(); else AskTest(); } // someone got it going by hand, or it was away for a moment: no need to press anything again
        if (Sensors.Check is not { } c) return; bool waited = c.Waiting; c.Tick(Sensors.HwinfoReads); if (c.Waiting != waited && _newTitle.Text is ("Comparing with HWiNFO64" or "The Test is Waiting")) ShowTest(); if (!c.Done) { if (IsVisible && c.Looks % 20 == 0 && _newTitle.Text == "Comparing with HWiNFO64") ShowTest(); return; }
        Sensors.Check = null; _result = c; _shared?.Tested(c); SetTest(AfterTestState(TestState, "kept")); ShowResult(); TestDone?.Invoke(c.Headline() + ".");
    }
    void ShowResult()
    {
        if (_result is not { } r) return; string said = string.Join("\n", r.Lines());
        Say(r.Silent ? "No Temperature from DataHUD Sensors" : r.Match switch { true => r.Fps.Match == true ? "Your PC Matches" : "Temperature" + (r.Power.Match == true ? " and Power Match" : " Matches"), false => "Your PC Doesn't Match", _ => r.Edge ? "Too Close to Call" : "Too Few Readings to Say" }, said + (r.Match == false ? "\n\nThis is the most useful kind of result, so please send it." : "\n\nPlease send it to the person who gave you DataHUD, or on GitHub.") + "\nIt holds only this, your processor, graphics card and versions.",
            "Copy Result", () => { try { System.Windows.Clipboard.SetText(r.Text(TestPc())); _newGo.Content = "Copied"; } catch (COMException) { _newGo.Content = "Try Again"; } }, "Done", AfterTest); // another app can hold the clipboard
    }
    void AfterTest() => Say("Keep DataHUD Sensors?", TestState == "own" ? "DataHUD uses them now, as you chose." : "DataHUD goes on using HWiNFO64. The sensors step in when it stops sharing, such as after its 12 hours.", "Keep", () => _new.Visibility = Visibility.Collapsed, "Remove", () => _ = TurnOffSensors());
    static string TestPc()
    {
        string Name(string key, string value) => (Microsoft.Win32.Registry.GetValue(key, value, "") as string ?? "").Trim();
        var cards = Device.Cards(); return $"{Name(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString")}\r\n{(cards == "" ? "graphics card unknown" : cards)}\r\nWindows {(Environment.OSVersion.Version.Build >= 22000 ? "11" : "10")} build {Environment.OSVersion.Version.Build}, DataHUD {SelfUpdate.Mine}, sensors {SensorSetup.Version?.Split('+')[0]}";
    }
    /// From the menu: no longer HWiNFO64's numbers.
    public void UseOwn() { SetTest("own"); Say("DataHUD Uses Its Own Sensors", "CPU temperature, power and FPS don't need HWiNFO64 anymore. If you keep it running, it still adds fans, voltages and more."); }
    /// Developer check: --sensor-test result shows a made-up result, or ask, or run.
    public void PretendTest(string what)
    {
        if (what == "ask") { Say("Help Test DataHUD's Own Sensors", ""); _asked = false; Sensors.HwinfoReads = true; AskTest(); return; }
        var c = new SensorCheck { Real = _ => true }; var r = new Random(4); for (int i = 0; i < SensorCheck.Length + 5; i++) { double t = 60 + 15 * Math.Sin(i / 40.0), p = 80 + 20 * Math.Sin(i / 30.0); c.Add(t + i * 1e-6, p, 144, "Game", t + (what == "bad" ? 9 : 0) + r.NextDouble() - .5, p, 143.8, what == "bad" ? "" : "game"); }
        if (what == "run") { Sensors.Check = new(); ShowTest(); } else { _result = c; ShowResult(); }
    }
}
