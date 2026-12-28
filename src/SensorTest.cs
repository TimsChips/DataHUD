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

    /// Both, read in the same moment. HWiNFO64 renews its numbers every few seconds, so only its new ones count. Power jumps, so the last two of ours stand against one of its.
    public void Add(double? hwTemp, double? hwPower, double? hwFps, string? hwApp, double? temp, double? power, double? fps, string? app)
    {
        lock (_lock)
        {
            if (hwTemp == null || temp == null || _looks >= Length) { _before = power; return; }
            _looks++; bool fresh = _any && _last != (hwTemp, hwPower); _any = true; _last = (hwTemp, hwPower);
            if (fresh)
            {
                if (fps is > 0 && !string.IsNullOrEmpty(app) && GameNames.IsGame(app)) { _games++; if (!string.Equals(app, hwApp, StringComparison.OrdinalIgnoreCase)) _others++; }
                _temp.Add((temp.Value, hwTemp.Value)); if (power is { } p && _before is { } b && hwPower is > 1) _power.Add(((p + b) / 2, hwPower.Value));
                if (fps is > 0 && hwFps is >= 10 && !string.IsNullOrEmpty(app) && GameNames.IsGame(app) && string.Equals(app, hwApp, StringComparison.OrdinalIgnoreCase)) _fps.Add((fps.Value, hwFps.Value));
            }
            _before = power;
        }
    }

    /// Off: the average difference. Near: how many were close, from 0 to 1. Match is null with too few to say.
    public readonly record struct Finding(int Count, double Off, double Near, double Low, double High, bool? Match);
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
    public Finding Temp { get { lock (_lock) { var f = Restless(_temp) ? Calm(_temp) : Of(_temp, (a, b) => a - b, 2, .5, .9); return f.Match == true && Still(_temp) ? f with { Match = false } : f; } } }
    /// Ours stood still for half a minute while HWiNFO64's moved by three degrees or more. On a steady PC a stuck number would otherwise pass.
    public bool Stuck { get { lock (_lock) return Still(_temp); } }
    static bool Still(List<(double Own, double Hw)> l)
    {
        for (int i = 0, from = 0; i < l.Count; i++) { if (l[i].Own != l[from].Own) from = i; if (i - from >= 14) { double low = double.MaxValue, high = 0; for (int k = from; k <= i; k++) { low = Math.Min(low, l[k].Hw); high = Math.Max(high, l[k].Hw); } if (high - low >= 3) return true; } }
        return false;
    }
    /// Power can jump just as fast, and then the same goes for it: averages of 30 seconds.
    public Finding Power { get { lock (_lock) return Leaps(_power) ? CalmPower(_power) : Of(_power, Part, 10, 3, .85); } }
    public bool PowerJumps { get { lock (_lock) return Leaps(_power); } }
    static bool Leaps(List<(double Own, double Hw)> l) { var d = l.Zip(l.Skip(1), (a, b) => Math.Abs(Part(b.Hw, a.Hw))).OrderBy(x => x).ToList(); return d.Count > 0 && d[d.Count / 2] >= 8; }
    static Finding CalmPower(List<(double Own, double Hw)> l)
    {
        const int Some = 15; var d = Enumerable.Range(0, l.Count / Some).Select(i => l.Skip(i * Some).Take(Some).ToList()).Select(b => Part(b.Average(x => x.Own), b.Average(x => x.Hw))).ToList(); double off = Part(l.Average(x => x.Own), l.Average(x => x.Hw)), near = d.Count == 0 ? 0 : d.Count(x => Math.Abs(x) <= 15) / (double)d.Count;
        return new(l.Count, off, near, l.Min(x => x.Hw), l.Max(x => x.Hw), l.Count < Few ? null : Math.Abs(off) <= 5 && near >= .8);
    }
    /// HWiNFO64 seems to look at one second of frames and DataHUD at two. When the FPS jumps, single readings differ although both are right, so then the averages decide.
    public Finding Fps { get { lock (_lock) { var f = Of(_fps, Part, 5, 2, .9); return f.Match == false && Jumps(_fps) ? f with { Match = Math.Abs(Part(_fps.Average(x => x.Own), _fps.Average(x => x.Hw))) <= 5 } : f; } } }
    static bool Jumps(List<(double Own, double Hw)> l) { var d = l.Zip(l.Skip(1), (a, b) => Math.Abs(Part(b.Hw, a.Hw))).OrderBy(x => x).ToList(); return d.Count > 0 && d[d.Count / 2] > 3; }
    /// The temperature decides. Power and FPS can be missing, but what is there has to fit.
    public bool? Match => Silent ? false : Temp.Match is not { } t ? null : t && Power.Match != false && Fps.Match != false;

    static string Sign(double x) { x = Math.Round(x, 1) + 0.0; return (x > 0 ? "+" : "") + (x == 0 ? 0 : x).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    static string Line(string name, Finding f, string close, string unit, string range) => f.Count == 0 ? $"{name}: not compared" : FormattableString.Invariant($"{name}: {f.Near * 100:0}% within {close}, {Sign(f.Off)}{unit} on average") + (f.Match == null ? ", too few to say" : "") + range;
    /// The same words in the panel and in what is copied. Celsius for everyone, so results can be put side by side.
    public string[] Lines()
    {
        Finding t = Temp, p = Power, f = Fps; return new[] { Line("CPU temperature", t, Jumpy ? "4 °C over 30 seconds because it jumps" : "2 °C", " °C", Stuck ? ", but it got stuck" : ""), Line("CPU power", p, PowerJumps ? "15% over 30 seconds because it jumps" : "10%", "%", ""), f.Count == 0 ? _games == 0 ? "FPS: not compared, no game was in front" : _others > _games / 2 ? "FPS: not compared, HWiNFO64 was watching another program" : "FPS: not compared, too few readings" : Line("FPS", f, "5%", "%", "") };
    }
    public string Text(string pc) { var t = Temp; return "DataHUD sensor test: " + (Match switch { true => "matches HWiNFO64", false => "does NOT match HWiNFO64", _ => "too few readings" }) + "\r\n" + (Silent ? "DataHUD Sensors gave no temperature\r\n" : "") + string.Join("\r\n", Lines()) + FormattableString.Invariant($"\r\n{t.Count} comparisons, {t.Low:0} to {t.High:0} °C\r\n") + pc; }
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
        if (!Sensors.HwinfoReads) { Say("The Test Needs HWiNFO64", "It compares DataHUD's own sensors with HWiNFO64, so HWiNFO64 has to be running and sharing its readings."); return; }
        if (!SensorSetup.ReadsThisCpu) { Say("Not for This Processor", "DataHUD's own sensors read AMD Ryzen from 2017 on and Intel Core."); return; }
        Say("Help Test DataHUD's Own Sensors", "For a limited time: compare them with HWiNFO64 on your PC for ten minutes. If they hold up, a later version won't need HWiNFO64. So far, on one AMD PC, 95.8% of temperatures were within 1 °C. On the first Intel PC only the averages fit." + (SensorSetup.Here ? "" : "\nThis installs a small helper and PawnIO, a signed driver. Windows asks for permission once.") + "\nYou see the result first. Nothing is sent unless you send it.",
            "Start Test", () => _ = StartTest(), "No Thanks", () => { _new.Visibility = Visibility.Collapsed; if (TestState == null) SetTest("no"); });
    }
    async System.Threading.Tasks.Task StartTest()
    {
        if (_updating) return; SetTest("running");
        if (!SensorSetup.Here && !await GetSensors(() => _ = StartTest())) { SetTest("again"); return; }
        _result = null; Sensors.Check = new(); ShowTest();
    }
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
        if (Sensors.Check is not { } c) return; bool waited = c.Waiting; c.Tick(Sensors.HwinfoReads); if (c.Waiting != waited && _newTitle.Text is ("Comparing with HWiNFO64" or "The Test is Waiting")) ShowTest(); if (!c.Done) { if (IsVisible && c.Looks % 20 == 0 && _newTitle.Text == "Comparing with HWiNFO64") ShowTest(); return; }
        Sensors.Check = null; _result = c; SetTest(AfterTestState(TestState, "kept")); ShowResult(); TestDone?.Invoke(c.Match == true ? "It matches HWiNFO64. Open DataHUD to see how close." : "Open DataHUD to see the result.");
    }
    void ShowResult()
    {
        if (_result is not { } r) return; string said = string.Join("\n", r.Lines());
        Say(r.Silent ? "No Temperature from DataHUD Sensors" : r.Match switch { true => "Your PC Matches", false => "Your PC Doesn't Match", _ => "Too Few Readings to Say" }, said + (r.Match == false ? "\n\nThis is the most useful kind of result, so please send it." : "\n\nPlease send it to the person who gave you DataHUD, or on GitHub.") + "\nIt holds only this, your processor, graphics card and versions.",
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
        var c = new SensorCheck(); var r = new Random(4); for (int i = 0; i < SensorCheck.Length + 5; i++) { double t = 60 + 15 * Math.Sin(i / 40.0), p = 80 + 20 * Math.Sin(i / 30.0); c.Add(t + i * 1e-6, p, 144, "Game", t + (what == "bad" ? 9 : 0) + r.NextDouble() - .5, p, 143.8, what == "bad" ? "" : "game"); }
        if (what == "run") { Sensors.Check = new(); ShowTest(); } else { _result = c; ShowResult(); }
    }
}
