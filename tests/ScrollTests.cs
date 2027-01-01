using System;
using System.Collections.Generic;
using System.Linq;
using DataHUD;

/// The one page in place of the tabs. Its panels are real ones, far outside the screen, and never take focus.
static class ScrollTests
{
    public static void Run(string folder)
    {
        int bad = 0; void C(string n, bool ok) { if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + n); } Exception? broke = null;
        var t = new System.Threading.Thread(() => { try { Panel.OutOfSight = true; Numbers(C); Titles(C); Sentences(C); Table(C); Saving(C); SteadyTests.Run(C); Window(C); Back(C); Tabs(C); } catch (Exception e) { broke = e; } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
        C("scroll: no crash" + (broke == null ? "" : ": " + broke.ToString().ReplaceLineEndings(" ")), broke == null); Console.WriteLine("scroll failures " + bad);
    }

    public static void Wait(int ms) { var f = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }

    /// Which section is awake, without a window.
    static void Numbers(Action<string, bool> check)
    {
        double[] talls = { 500, 800, 0, 700 }, tops = Naps.Tops(talls, 16);
        check("scroll: sections stand under each other with a gap, one that is left out takes no room", tops[0] == 0 && tops[1] == 516 && tops[3] == 1332);
        bool[] none = new bool[4], all = { true, true, true, true };
        check("scroll: at the top only what is in view is awake", Naps.Awake(tops, talls, 0, 400, none).SequenceEqual(new[] { true, false, false, false }));
        check("scroll: the next one wakes a little before it comes into view", Naps.Awake(tops, talls, 40, 400, none).SequenceEqual(new[] { true, true, false, false }));
        check("scroll: and goes back to sleep later than it woke, so it doesn't flicker at the edge", Naps.Awake(tops, talls, 0, 400, all)[1] && !Naps.Awake(tops, talls, 0, 300, all)[1]);
        check("scroll: far down the first one sleeps", Naps.Awake(tops, talls, 1300, 600, all).SequenceEqual(new[] { false, true, false, true }));
        check("scroll: a section that is left out never wakes", !Naps.Awake(tops, talls, 1300, 600, all)[2]);
        check("scroll: finds the section at a height", Naps.At(tops, talls, 0) == 0 && Naps.At(tops, talls, 515) == 0 && Naps.At(tops, talls, 516) == 1 && Naps.At(tops, talls, 5000) == 3);
        check("scroll: at the end of the page the last section is the one being read", Naps.Read(tops, talls, 1432, 600) == 3 && Naps.Read(tops, talls, 0, 600) == 0);
        check("scroll: one short section is still a page", Naps.Read(new double[] { 0 }, new double[] { 100 }, 0, 600) == 0);
    }

    /// The titles, without a window: 18 at the top, 39 in the middle, gone below and when the next one arrives.
    static void Titles(Action<string, bool> check)
    {
        const double tall = 800, far = 5000; double Size(double down) => TitleLook.At(down, far, tall).Scale * TitleLook.Full; var pinned = TitleLook.At(0, far, tall); var middle = TitleLook.At(400, far, tall);
        check($"titles: pinned at 18, on the left, without lines", Math.Abs(Size(0) - 18) < 0.01 && pinned is { X: 0, Y: 0, Lines: 0, Seen: 1 }); check("titles: above the top it stays pinned", TitleLook.At(-300, far, tall) == pinned);
        check("titles: 39 around the middle, with both lines drawn", Math.Abs(Size(400) - 39) < 0.01 && middle is { Lines: 1, Seen: 1, X: 34 }); check("titles: never larger than 39", Enumerable.Range(-100, 1000).All(d => Size(d) <= 39.001));
        check("titles: comes in from below, smaller and unseen at first", TitleLook.At(800, far, tall).Seen == 0 && Size(700) < Size(600) && TitleLook.At(700, far, tall).Seen is > 0 and < 1);
        check("titles: shrinks on its way to the top, line and size together", Enumerable.Range(0, 24).All(i => Size(i * 10) <= Size(i * 10 + 10) && TitleLook.At(i * 10, far, tall).Lines <= TitleLook.At(i * 10 + 10, far, tall).Lines));
        check("titles: gone before the next one takes its place", TitleLook.At(-500, 64, tall).Seen == 0 && TitleLook.At(-500, 109, tall).Seen is > 0.4 and < 0.6 && TitleLook.At(-500, 154, tall).Seen == 1);
        check("titles: 40 above each", TitleLook.Lead == 40);
    }

    /// What the page says, and above all when it says nothing.
    static void Sentences(Action<string, bool> check)
    {
        Logic.Levels cpu = Logic.LevelsFor("CPU"), gpu = Logic.LevelsFor("GPU"); double half = (cpu.Warm + cpu.Hot) / 2;
        Sample S(double? c = 50, double? g = 50) => new() { HwinfoOk = true, CpuTemp = c, GpuTemp = g, CpuLoad = 5, GpuLoad = 3, RamUsed = 10, RamTotal = 32, PingOn = true, Ping = 12, NetHealth = new("Stable", 0, 0, 60, 12) };
        void Is(string what, string? said, string? want) => check($"says: {what}: {said ?? "nothing"}", said == want);
        Is("all well", PageSays.Now(S()), "The CPU and GPU are cool, and there is plenty of free RAM."); Is("one temperature isn't read", PageSays.Now(S(null)), null); Is("nothing is read", PageSays.Now(new Sample()), null); Is("RAM isn't read", PageSays.Now(S() with { RamUsed = null }), null);
        Is("a warm CPU", PageSays.Now(S(cpu.Warm)), "The CPU is warm, which is fine for now."); Is("too hot beats warm", PageSays.Now(S(cpu.Warm, gpu.Hot)), "The GPU is too hot."); Is("RAM nearly full", PageSays.Now(S() with { RamUsed = 31 }), "The RAM is nearly full. Close some apps.");
        Is("no game", PageSays.Game(S()), "No game is open."); Is("a game whose FPS isn't read", PageSays.Game(S() with { InGame = true }), null); Is("nothing here reads FPS", PageSays.Game(S() with { HwinfoOk = false }), null); Is("something draws, no sure game", PageSays.Game(S() with { Fps = 60, FpsLow = 50 }), null);
        var play = S() with { InGame = true, Fps = 120, FpsLow = 90, FrameMs = 8, GpuBusy = 7.8 }; Is("held by the GPU", PageSays.Game(play), "Very smooth. The GPU sets the pace."); Is("not held by it", PageSays.Game(play with { GpuBusy = 4 }), "Very smooth. The CPU, a cap or V-Sync sets the pace."); Is("busy times aren't read", PageSays.Game(play with { GpuBusy = null }), "Very smooth."); Is("choppy", PageSays.Game(play with { Fps = 20, GpuBusy = null }), "Choppy.");
        Is("cool", PageSays.Heat(S()), "Nothing is close to too hot."); Is("the CPU isn't read", PageSays.Heat(S(null)), null); Is("no temperature at all", PageSays.Heat(new Sample()), null); Is("hot, with how far", PageSays.Heat(S(half + 1)), $"The CPU is hot, {Math.Round(cpu.Hot - half - 1):0}° below too hot."); Is("throttling", PageSays.Heat(S() with { CpuThrottle = true }), "The CPU slows itself down because of heat.");
        Is("quiet apps", PageSays.Apps(S()), "Nothing is working hard."); Is("a busy one", PageSays.Apps(S() with { App = "Sample", AppCpu = 31 }), "Sample uses the most, 31% of the CPU."); Is("busy, but by nobody in particular", PageSays.Apps(S() with { CpuLoad = 60 }), null); Is("load isn't read", PageSays.Apps(new Sample()), null);
        Is("fast", PageSays.Internet(S()), "Fast and steady."); Is("ping is off", PageSays.Internet(S() with { PingOn = false }), null); Is("not measured yet", PageSays.Internet(S() with { Ping = null, NetHealth = null }), null); Is("spikes", PageSays.Internet(S() with { NetHealth = new("Spikes", 0, 4, 60, 12) }), "The ping is jumping around."); Is("down", PageSays.Internet(S() with { Ping = null, NetHealth = new("Down", 3, 0, 60, null) }), "The internet doesn't answer."); Is("slower than usual", PageSays.Internet(S() with { NetHealth = new("Slow", 0, 0, 60, 12) }), "The ping is higher than usual here.");
        Is("no games saved", PageSays.Past(0), null);
        var one = PageSays.Lately(new List<Sample> { S(90), S(50), S(50), S(50), S(50) }); check("says: a single jump is evened out over five seconds", one.CpuTemp == 58); check("says: a reading that is gone now stays gone", PageSays.Lately(new List<Sample> { S(50), S(null) }).CpuTemp == null);
        var calm = new CalmWords(); check("says: the first sentence at once, a new one after three seconds", calm.Take("a", 0) == "a" && calm.Take("b", 1000) == "a" && calm.Take("b", 3900) == "a" && calm.Take("b", 4000) == "b"); calm.Take("a", 5000); check("says: one that comes and goes changes nothing", calm.Take("b", 6000) == "b" && calm.Take("a", 7000) == "b" && calm.Take("a", 9000) == "b" && calm.Take("a", 10000) == "a");
        var none = new CalmWords(); none.Take(null, 0); check("says: where nothing was said a sentence shows at once, and goes only after three seconds", none.Take("a", 10) == "a" && none.Take(null, 100) == "a" && none.Take(null, 3200) == null);
        check("dial: empty without a reading, full at the end of the scale", HalfDial.Share(null, 90) == 0 && HalfDial.Share(500, 90) == 1 && HalfDial.Share(55, 90) == 0.5); check("dial: a high limit still fits on it", HalfDial.Share(115, 115) < 1); check("dial: half way is the top of the arc", Math.Abs(HalfDial.On(0.5).X - 80) < 0.01 && Math.Abs(HalfDial.On(0.5).Y - 12) < 0.01);
        check("room: the line is where too hot begins, whatever the limit", Panel.Along(90, 90) == Panel.Along(105, 105) && Panel.Along(null, 90) == 0 && Panel.Along(200, 90) == 1);
    }

    /// The one table of apps.
    static void Table(Action<string, bool> check)
    {
        var apps = new List<AppUse> { new("game", 30, 8, 90), new("browser", 2, 3, 1, 14), new("idle", 0, 0.01, 0), new("svchost", 5, 1, 0, 40), new("Memory Compression", 0, 4, 0) }; var net = new List<AppTraffic> { new("browser", 10, 1, 50, 5, null) };
        string By(int k) => string.Join(" ", Panel.TableOf(apps, net, k).Select(l => l.Name.Split(' ')[0])); check("table: by CPU, without parts of Windows, packed memory or what does nothing", By(0) == "game browser");
        check("table: by RAM", By(2) == "game browser"); check("table: by internet, unknown last", By(3) == "browser game"); var l = Panel.TableOf(apps, net, 0); check("table: traffic only where Windows names it, never a guess", l[0].Values[3] == null && l[1].Values[3] == 11); check("table: several copies are counted", l[1].Name.EndsWith("×14", StringComparison.Ordinal)); check("table: no answer from Windows is no number", Panel.TableOf(apps, null, 0).All(x => x.Values[3] == null));
    }

    static void Saving(Action<string, bool> check)
    {
        var l = new Layout();
        check("scroll: a usual card is on until it is saved as off", Panel.IsOn(l, "Scroll/Now", "Overview/Memory") && Panel.OffMark("Scroll/Now", "Overview/Memory", true) == null);
        check("scroll: a card that starts off is off", !Panel.IsOn(l, "Scroll/Heat", "Graphs/CPU") && Panel.OffMark("Scroll/Heat", "Graphs/CPU", false) == null);
        foreach (var (group, id) in new[] { ("Scroll/Now", "Overview/Memory"), ("Scroll/Now", "Overview/CPU"), ("Scroll/Heat", "Graphs/CPU"), ("Overview", "CPU"), ("Graphs", "CPU") }) foreach (bool on in new[] { true, false })
        {
            var x = new Layout(); if (Panel.OffMark(group, id, on) is { } mark) x.Off.Add(mark); check($"scroll: {group}, {id}, {(on ? "on" : "off")}, comes back the same", Panel.IsOn(x, group, id) == on);
        }
        check("scroll: the tabs' Graphs are on as always", Panel.IsOn(l, "Graphs", "CPU"));
        var from = new Layout { Order = new() { ["Overview"] = new() { "GPU", "CPU" }, ["Scroll/Now"] = new() { "Overview/GPU" } } }; from.Off.Add("Heat/Fans"); from.Off.Add("Scroll/Heat/Heat/Fans"); from.Off.Add("Strip/FPS");
        var tabs = new Layout { Off = new() }; Panel.KeepOther(from, tabs, false); check("scroll: saving in the tabs keeps the page's choices, and only those", tabs.Order.Keys.SequenceEqual(new[] { "Scroll/Now" }) && tabs.Off.SequenceEqual(new[] { "Scroll/Heat/Heat/Fans" }));
        var page = new Layout { Off = new() }; Panel.KeepOther(from, page, true); check("scroll: saving on the page keeps the tabs' choices, and only those", page.Order.Keys.SequenceEqual(new[] { "Overview" }) && page.Off.SequenceEqual(new[] { "Heat/Fans" }));
    }

    /// Going back to the tabs, in the same program or an older one, finds them as they were.
    static void Back(Action<string, bool> check)
    {
        string[] none = Array.Empty<string>(); check("choice: the page is what everyone gets, and the tabs for whoever chose them", Panel.PageAsked(none, false) && !Panel.PageAsked(none, true)); check("choice: the checks can ask for either", Panel.PageAsked(new[] { "--scroll" }, true) && !Panel.PageAsked(new[] { "--tabs" }, false));
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "datahud-tabs-" + Guid.NewGuid().ToString("N") + ".json"); System.IO.File.WriteAllText(file, "{\"OldTabs\":true,\"Strip\":false}"); check("choice: it is still there after a restart", Settings.Load(file).OldTabs); System.IO.File.WriteAllText(file, "{\"Strip\":false}"); check("choice: a file from before means the page", !Settings.Load(file).OldTabs);
        // Written by the published 1.3.2 itself, with a card hidden, a theme and a text size.
        System.IO.File.WriteAllText(file, @"{""Strip"":true,""StripOverGames"":false,""OverGames"":null,""GameSpot"":null,""GameBack"":null,""GameInk"":null,""GameFill"":null,""EveryMonitor"":true,""OffMonitors"":null,""StripColors"":true,""DarkInGames"":false,""HeatLevels"":null,""Layout"":{""Order"":{},""Off"":[""Strip/LOW"",""Strip/VRAM"",""Strip/DRIVE"",""Strip/DOWN"",""Heat/Fans""],""Added"":[],""StripAdded"":[],""CardEdits"":{}},""StripText"":null,""TaskbarApp"":false,""WindowsParts"":0,""StripStyle"":null,""StripSpacing"":null,""Position"":null,""Positions"":null,""Opens"":null,""Theme"":""Slate"",""View"":null,""Seconds"":null,""CuteFaces"":false,""WarningColors"":null,""TextSize"":115,""Opacity"":null,""Fahrenheit"":null,""AlertHot"":true,""FpsAlways"":false,""CheckUpdates"":true,""SkipVersion"":null,""SkipStats"":null,""Ping"":true,""GroupApps"":true,""Links"":true,""SensorTest"":null,""GameHistory"":true,""NeverSave"":null,""HiddenFacts"":null,""Starts"":null,""Readings"":null,""Blur"":false,""Windows"":null}"); var old = Settings.Load(file); check("choice: a file of 1.3.2 opens the page and keeps the rest", Panel.PageAsked(none, old.OldTabs) && old is { Theme: "Slate", TextSize: 115, GameHistory: true } && old.Layout?.Off.Contains("Heat/Fans") == true);
        old.OldTabs = true; old.Save(); var later = Settings.Load(file); check("choice: the tabs stay chosen in that file, and nothing else changes", !Panel.PageAsked(none, later.OldTabs) && later is { Theme: "Slate", TextSize: 115 } && later.Layout?.Off.Contains("Heat/Fans") == true); System.IO.File.Delete(file);
        { // whoever had the tabs hears where they went, once
            string Told(bool page, string from) { Panel.OnePage = page; var u = Make(); u.SayUpdated(from); string words = u.Message.Words; u.Close(); Panel.OnePage = false; return words; }
            check("update: from 1.3.2 it says where the tabs went", Told(true, "1.3.2").Contains("click Tabs") && Told(true, "1.3.2").EndsWith("as you left them.", StringComparison.Ordinal)); check("update: not from 1.4.0 on, and not to someone who has the tabs", !Told(true, "1.4.0").Contains("Tabs") && !Told(true, "1.4.1").Contains("Tabs") && !Told(false, "1.3.2").Contains("Tabs"));
        }
        // cards hidden in 1.3.2
        Layout Hid(params string[] ids) { var x = new Layout(); x.Off.AddRange(ids); return x; }
        check("carry: nothing hidden, nothing to do", Panel.Carry(null).Count == 0 && Panel.Carry(new Layout()).Count == 0); check("carry: a hidden card is off on the page too", Panel.Carry(Hid("Heat/Fans", "Overview/Memory")).OrderBy(x => x).SequenceEqual(new[] { "Scroll/Heat/Heat/Fans", "Scroll/Now/Overview/Memory" }));
        check("carry: a hidden CPU card means no CPU dial, and the same for the others with a successor", Panel.Carry(Hid("Overview/CPU")).SequenceEqual(new[] { "Scroll/Now/Overview/CPU Dial" }) && Panel.Carry(Hid("Overview/GPU")).SequenceEqual(new[] { "Scroll/Now/Overview/GPU Dial" }) && Panel.Carry(Hid("Gaming/Frame Rate")).SequenceEqual(new[] { "Scroll/Game/Gaming/FPS over Time" }) && Panel.Carry(Hid("Heat/Temperatures")).SequenceEqual(new[] { "Scroll/Heat/Heat/Room" }));
        check("carry: the table of apps stays until all three lists were hidden", Panel.Carry(Hid("Apps/CPU", "Apps/RAM")).Count == 0 && Panel.Carry(Hid("Apps/CPU", "Apps/RAM", "Apps/GPU")).SequenceEqual(new[] { "Scroll/Apps/Apps/Table" })); check("carry: one that starts off anyway needs nothing", Panel.Carry(Hid("Graphs/CPU", "Overview/Game")).Count == 0);
        check("carry: never over choices made on the page", Panel.Carry(Hid("Heat/Fans", "Scroll/Now/Overview/Drives")).Count == 0); var turned = Hid("Heat/Fans"); turned.Order["Scroll/Now"] = new() { "Overview/Drives" }; check("carry: nor over an order made there", Panel.Carry(turned).Count == 0);
        { // the worst case, on the real panel: everything on every tab hidden
            Panel.OnePage = false; var tabbed = Make(); var every = tabbed.TabCards.ToList(); tabbed.Close(); var worst = Hid(every.ToArray()); var before = worst.Off.ToList(); worst.Off.AddRange(Panel.Carry(worst)); check("carry: the tabs' own list is untouched", worst.Off.Take(before.Count).SequenceEqual(before) && worst.Off.Skip(before.Count).All(x => x.StartsWith("Scroll/", StringComparison.Ordinal)));
            Panel.OnePage = true; var q = Make(); q.Arrange(worst); check("carry: with everything hidden the page still has Last Game, which is new, Past Games and This PC: " + q.RowState, every.Count > 15 && q.ScrollParts.Where(x => x.On.Length > 0).Select(x => x.Name).SequenceEqual(new[] { "Game", "Past Games", "This PC" }) && q.TilesNow("Game").On.SequenceEqual(new[] { "Gaming/Last Game" })); q.ResetAll(); check("carry: Reset Layout brings the page's cards back", q.TilesNow("Now").On.Length == 4); q.Close(); Panel.OnePage = false;
        }
        var mine = new Layout { Order = new() { ["Overview"] = new() { "GPU", "CPU", "Game", "Temperature", "Memory", "Drives", "Network" }, ["Scroll/Now"] = new() { "Overview/Drives" } } }; mine.Off.Add("Heat/Fans"); mine.Off.Add("Scroll/Now/Overview/Memory"); mine.StripAdded.Add(new("+1|A|B", "A"));
        var page = Panel.Fresh(mine, true); check("back: a reset on the page leaves the tabs' cards alone", page.Order.Keys.SequenceEqual(new[] { "Overview" }) && page.Off.Contains("Heat/Fans") && !page.Off.Any(x => x.StartsWith("Scroll/", StringComparison.Ordinal))); var tabs = Panel.Fresh(mine, false); check("back: and one in the tabs leaves the page's", tabs.Order.Keys.SequenceEqual(new[] { "Scroll/Now" }) && !tabs.Off.Contains("Heat/Fans"));
        check("back: after it there is nothing left to reset", Panel.Plain(page, true) && Panel.Plain(tabs, false) && !Panel.Plain(page, false) && !Panel.Plain(mine, true) && Panel.Plain(new Layout(), true));
        string json = System.Text.Json.JsonSerializer.Serialize(mine); var read = System.Text.Json.JsonSerializer.Deserialize<Layout>(json)!; read.Mend(); check("back: the file keeps both", read.Order.Count == 2 && read.Off.Contains("Scroll/Now/Overview/Memory") && read.StripAdded.Count == 1);
        // On the real panel: arrange the tabs, use and reset the page, and go back.
        Panel.OnePage = true; var p = Make(); Layout? saved = null; bool told = false; p.LayoutChanged += l => { saved = l; told = true; }; p.Arrange(read); check("back: the page starts with its own choices", !p.TilesNow("Now").On.Contains("Overview/Memory") && p.CanReset); p.ResetAll(); check("back: Reset Layout on the page keeps the order and the hidden cards of the tabs", told && saved?.Order.ContainsKey("Overview") == true && saved.Off.Contains("Heat/Fans") && p.TilesNow("Now").On.Contains("Overview/Memory")); p.ResetAll(); check("back: and can be undone", saved?.Off.Contains("Scroll/Now/Overview/Memory") == true && saved.StripAdded.Count == 1); p.Close(); Panel.OnePage = false;
    }

    public static Panel Make(string theme = "Graphite")
    {
        if (System.Windows.Application.Current == null) { _ = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); Hover.Init(); System.Windows.Application.Current!.Resources = Hover.Style(); Theme.Use(theme); Panel.NeverAsk(); SensorSetup.Pretend = SensorSetup.Newest; }
        var screens = new[] { ("A", "Left Monitor", ""), ("B", "Right Monitor", "") }; var does = new Does { Set = new Settings(), Screens = () => screens, Missing = () => true, OverNow = () => true, Starts = () => true, OwnSensors = () => true, Version = "You have 1.3.3" }; // without it Settings wouldn't open
        return Upright(new Panel { Can = does, ShowActivated = false, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -9000, Top = -9000 });
    }
    /// Show Desktop minimizes the panels of the checks too, and a minimized window keeps its old size.
    public static Panel Upright(Panel p)
    {
        p.StateChanged += (_, _) => p.Dispatcher.BeginInvoke(() => p.WindowState = System.Windows.WindowState.Normal); return p;
    }
    public static void Tell(Panel p)
    {
        var s = new Sample { HwinfoOk = true, CpuTemp = 64, GpuTemp = 61, CpuLoad = 38, GpuLoad = 97, RamUsed = 18, RamTotal = 32, Fps = 120, FpsLow = 90, FrameMs = 8.3, Ping = 9, PingOn = true };
        p.Update(s, new(Level.Good, "Running Smoothly", "Nothing is holding your PC back."), new List<Sample> { s, s, s }, new List<Raw>()); p.UpdateLayout();
    }
    static string[] Awake(Panel p) => p.ScrollParts.Where(x => x.Awake).Select(x => x.Name).ToArray();

    static void Window(Action<string, bool> check)
    {
        Panel.OnePage = true; var p = Make(); Layout? saved = null; p.LayoutChanged += l => saved = l;
        var names = p.ScrollParts.Select(x => x.Name).ToList(); check("scroll: seven sections in the order of the mock-up", names.SequenceEqual(new[] { "Now", "Game", "Heat", "Apps", "Internet", "Past Games", "This PC" }));
        p.Show(); p.Left = p.Top = -9000; Tell(p); Wait(300);
        check("scroll: opens at the top, with the first section awake", Awake(p).Contains("Now") && p.ScrollState.Contains("| 0 of"));
        check("scroll: at the top the sections far down sleep: " + p.ScrollState, !Awake(p).Contains("Internet") && !Awake(p).Contains("This PC"));
        check("scroll: a sleeping section isn't drawn", p.Sees(0, "CPU Dial") && !p.Sees(3) && !p.Sees(4) && !p.Sees(7));
        check("scroll: a card that is off isn't drawn either", !p.Sees(6));
        foreach (string name in names)
        {
            p.ScrollTo(name); Tell(p); Wait(60); check($"scroll: {name} wakes when it is gone to: {p.ScrollState}", Awake(p).Contains(name)); check($"scroll: around {name} something sleeps", Awake(p).Length < names.Count);
        }
        p.ScrollTo("Past Games"); Wait(60); check("scroll: Past Games stays awake while it is still empty, so it can be filled", p.Sees(4)); p.ScrollTo("This PC"); Wait(60);
        check("scroll: at the end Now sleeps", !Awake(p).Contains("Now")); check("scroll: at the end This PC's tab is the lit one", p.Tab == 7);
        check("titles: at the end the last title is there: " + string.Join(", ", p.TitlesNow.Where(t => t.Seen > 0).Select(t => $"{t.Name} {t.Size:0}")), p.TitlesNow.Last().Seen > 0);
        p.ScrollTo("Heat"); Wait(60); var heading = p.TitlesNow.First(t => t.Name == "Heat"); check($"titles: gone to, Heat is pinned: {heading}", Math.Abs(heading.Size - 18) < 0.6 && Math.Abs(heading.Top) < 1.5 && heading.Seen > 0.99); check("titles: and the one before it is gone", p.TitlesNow.First(t => t.Name == "Game").Seen == 0);
        check("names: the row lights Heat: " + p.RowState, p.RowState == "Now Game [Heat] Apps Internet Past PC"); p.ScrollTo("Internet"); Wait(60);
        p.Select(0); Wait(1500); check("scroll: an old tab leads back to its section: " + p.ScrollState, Awake(p).Contains("Now") && p.Tab == 0);
        double Offset() => double.Parse(p.ScrollState.Split("| ")[1].Split(' ')[0]);
        check("scroll: and to the very top", Offset() == 0);
        p.Script("wheel -120"); Wait(900); double one = Offset(); p.Script("wheel 120"); Wait(900); check($"scroll: the wheel goes down {one} and back up", one > 20 && Offset() == 0);

        // a card hidden here
        var heat = p.ScrollParts.First(x => x.Name == "Heat"); check("scroll: the graphs start off", !heat.On.Any(x => x.StartsWith("Graphs/", StringComparison.Ordinal)) && heat.On.Contains("Heat/Fans"));
        p.Customize(true); p.Script("flip Overview/Memory"); p.Customize(false); check("scroll: hiding a card is saved under the section's name", saved?.Off.Contains("Scroll/Now/Overview/Memory") == true && !p.ScrollParts.First().On.Contains("Overview/Memory"));
        var again = Make(); again.Arrange(saved); check("scroll: and is still hidden the next time", !again.ScrollParts.First().On.Contains("Overview/Memory") && again.ScrollParts.First().On.Length == 3); again.Close();
        string before = p.ScrollState; p.Customize(true); p.EditCard("Overview/CPU"); p.UpdateLayout(); string one1 = p.ScrollState; p.EditCard(null); p.Customize(false); Wait(100); check($"scroll: editing one card shows only that one, and then all sections are back: {before}, {one1}, {p.ScrollState}", one1.EndsWith(" of 0", StringComparison.Ordinal) && p.ScrollState == before);

        // the new cards
        var cool = new Sample { HwinfoOk = true, CpuTemp = 51, CpuLoad = 7, GpuTemp = null, GpuLoad = 3, RamUsed = 10, RamTotal = 32 }; cool.Drives["C:"] = 41; void Now(Sample s) { p.Update(s, new(Level.Good, "Running Smoothly", ""), new List<Sample> { s, s, s }, new List<Raw>()); p.UpdateLayout(); }
        p.ScrollTo("Now"); Now(cool); check("dials: what is read, and a dash for the rest: " + p.DialText, p.DialText == "51 7 – | – 3"); p.ScrollTo("Heat"); Now(cool); check("room: rows for what this PC tells, with a dash for the missing GPU: " + p.RoomText, p.RoomText.StartsWith("CPU 51 of ", StringComparison.Ordinal) && p.RoomText.Contains("| GPU – of ") && p.RoomText.Contains("| Drive C: 41 of ") && !p.RoomText.Contains("Motherboard"));
        p.ScrollTo("Game"); Now(cool); Wait(60); check("game: without one only the last game", p.Sees(1, "Last Game") && !p.Sees(1, "FPS over Time") && !p.Sees(1, "CPU vs GPU")); double shorter = p.ScrollParts.First(x => x.Name == "Game").Tall;
        Now(cool with { InGame = true, Fps = 120, FpsLow = 90, FrameMs = 8.3 }); Wait(60); double longer = p.ScrollParts.First(x => x.Name == "Game").Tall; check("game: with one the frame rate, and the last game goes", p.Sees(1, "FPS over Time") && p.Sees(1, "CPU vs GPU") && !p.Sees(1, "Last Game")); check($"game: the section is shorter without one: {shorter:0}, {longer:0}", shorter < longer - 80);
        Now(cool); p.Script("section 2"); Wait(1500); Now(cool); check("names: a jump to a short section keeps its name lit: " + p.RowState, p.RowState.Contains("[Game]")); p.Script("wheel -120"); Wait(900); check("names: until someone scrolls: " + p.RowState, !p.RowState.Contains("[Game]"));
        p.ScrollTo("Apps"); Now(cool); p.ShowApps(new List<AppUse> { new("game", 30, 8, 90), new("browser", 40, 3, 1), new("dwm", 1, 0.2, 2) }, cool); string first = p.TableText; p.SortTable(1); check($"table: sorts on a click: {first} / {p.TableText}", first.StartsWith("browser", StringComparison.Ordinal) && p.TableText.StartsWith("game", StringComparison.Ordinal)); check("table: Windows is always the last row", p.TableText.Split(" | ")[^1].StartsWith("Windows ", StringComparison.Ordinal)); p.SortTable(0);
        p.ScrollTo("This PC"); Now(cool); p.ScrollTo("Now"); Now(cool); Wait(3200); Now(cool); check("says: nothing under Now while the GPU isn't read: " + (p.SaidUnder("Now") ?? "nothing"), p.SaidUnder("Now") == null); Now(cool with { GpuTemp = 48 }); Wait(3200); Now(cool with { GpuTemp = 48 }); check("says: and a sentence once it is: " + (p.SaidUnder("Now") ?? "nothing"), p.SaidUnder("Now")?.StartsWith("The CPU and GPU are cool", StringComparison.Ordinal) == true); Tell(p); p.ScrollTo("Now"); Wait(60);

        // the switches
        check("tiles: hidden until asked for", !p.TilesNow("Heat").Shown); p.PressTiles(); Wait(60); check("tiles: the button shows them in every section", names.All(n => p.TilesNow(n).Shown)); check("tiles: the graphs are there to switch on", p.TilesNow("Heat").Off.Contains("Graphs/CPU"));
        p.PressTile("Heat", "Graphs/CPU"); Wait(60); check("tiles: one that starts off goes on, and that is saved", p.TilesNow("Heat").On.Contains("Graphs/CPU") && saved?.Off.Contains("Scroll/Heat/Graphs/CPU on") == true);
        p.ScrollTo("Heat"); Wait(60); check("tiles: and is drawn now", p.Sees(6)); p.PressTile("Heat", "Graphs/CPU"); check("tiles: off again leaves nothing saved", saved?.Off.Any(x => x.StartsWith("Scroll/Heat", StringComparison.Ordinal)) != true && !p.Sees(6));
        foreach (string id in p.TilesNow("Internet").On) p.PressTile("Internet", id); Wait(60); check("tiles: a section can lose its last one, and stays while the switches show", p.TilesNow("Internet").On.Length == 0 && p.RowState.Contains("Internet"));
        p.PressTiles(); Wait(60); check("tiles: without the switches it leaves the row of names: " + p.RowState, !p.RowState.Contains("Internet") && p.RowState.Split(' ').Length == 6); check("tiles: and its title is gone", p.TitlesNow.First(t => t.Name == "Internet").Seen == 0);
        p.Script("section 5"); Wait(1500); check("tiles: its key goes to the first section instead: " + p.RowState, p.RowState.Contains("[Now]")); p.ScrollTo("Apps"); p.Script("section 7"); Wait(1500); check("tiles: the others still work: " + p.RowState, p.RowState.EndsWith("[PC]", StringComparison.Ordinal));
        var next = Make(); next.Arrange(saved); check("tiles: it is still gone the next time", next.TilesNow("Internet").On.Length == 0 && !next.RowState.Contains("Internet")); next.Close();
        p.PressTiles(); foreach (string id in p.TilesNow("Internet").Off) p.PressTile("Internet", id); p.PressTiles(); Wait(60); check("tiles: and comes back with a tile", p.RowState.Contains("Internet"));
        var none = Make(); none.Show(); none.Left = none.Top = -9000; Tell(none); none.PressTiles(); foreach (string n in names) foreach (string id in none.TilesNow(n).On) none.PressTile(n, id); none.PressTiles(); check("tiles: with none at all the switches stay, so there is a way back", none.TilesNow("Now").Shown); none.Close();
        check("tiles: names that could be mixed up differ", p.ScrollParts.All(x => { var t = p.TilesNow(x.Name); var l = t.On.Concat(t.Off).Select(Panel.TileName).ToList(); return l.Distinct().Count() == l.Count; }));

        // the other views, and pages that take its place
        p.ScrollTo("Now"); Wait(60); p.SetView(View.Inspect); Wait(100); check("inspect: opens at the section Look was at: " + p.RowState, p.RowState.StartsWith("[Now]", StringComparison.Ordinal) && !p.Sees(0)); Deep(check, p, names); p.SelectDeep(9); Wait(100); p.SetView(View.Look); p.ScrollTo("This PC"); Wait(100); check("scroll: This PC comes back from Inspect", p.Sees(7) && p.ScrollParts.Last().Tall > 50);
        p.SetView(View.Glance); check("scroll: in Glance nothing of it is drawn", !p.Sees(0) && !p.Sees(7)); p.SetView(View.Look); Wait(100);
        check("tiles: the button is there on the page", p.TilesOffered); p.OpenSettings(Topic.Numbers); Wait(400); check("scroll: Settings really is open", p.InSettings); check("tiles: and not in Settings", !p.TilesOffered); p.CloseSettings(); Wait(400); check("tiles: and back after it", !p.InSettings && p.TilesOffered); check("scroll: Settings gives the page back: " + p.ScrollState, Awake(p).Length > 0);
        p.Room = 600; p.Place(); Wait(200); check($"scroll: a short screen gets a shorter page: {p.ActualHeight:0}", p.ActualHeight <= 600); p.Close();
        var small = Make(); small.Show(); small.Left = small.Top = -9000; Tell(small); small.SetView(View.Glance); Wait(100); check("names: no row in Glance", small.Showing == View.Glance); small.Script("section 3"); Wait(2500); check("names: a number key in Glance opens Look at that section: " + small.RowState, small.Showing == View.Look && Awake(small).Contains("Heat") && small.RowState.Contains("[Heat]")); small.Close();
        var own = new Panel(true); check("scroll: an extra window keeps its tabs", !own.ScrollParts.Any()); own.Close();
    }

    /// Inspect as a page of its own.
    static void Deep(Action<string, bool> check, Panel p, List<string> names)
    {
        check("inspect: the same seven sections", p.ScrollParts.Select(x => x.Name).SequenceEqual(names)); check("inspect: its switches show from the start", p.TilesNow("Now").Shown); check("inspect: with cards of its own", p.TilesNow("Now").On.Contains("CPU/CPU Threads") && p.TilesNow("Now").Off.Contains("Memory/Commit"));
        foreach (string n in names) { p.ScrollTo(n); Tell(p); Wait(40); check($"inspect: {n} wakes: {p.ScrollState}", Awake(p).Contains(n) && p.ScrollParts.First(x => x.Name == n).Tall > 20); }
        p.ScrollTo("Heat"); Sample T(double? c) => new() { HwinfoOk = true, CpuTemp = c, GpuTemp = null, RamTotal = 32 }; p.Update(T(60), new(Level.Good, "Running Smoothly", ""), new List<Sample> { T(40), T(null), T(80), T(60) }, new List<Raw>()); p.UpdateLayout();
        check("inspect: now, lowest, average and highest, and dashes for what isn't read: " + p.StatsText, p.StatsText == "CPU 60 40 60 80 | GPU – – – –"); var r = Panel.Range(new double?[] { null, 3, 5 }); check("inspect: a gap is no zero", r == (3, 4, 5)); check("inspect: nothing read is nothing said", Panel.Range(new double?[] { null }) == (null, null, null));
        p.SelectDeep(6); Wait(60); check("inspect: All Processes is a page of its own", p.ListOpen && !p.TilesOffered && !p.Sees(7)); p.PressBack(); Wait(60); check("inspect: and Back leads to the same place: " + p.RowState, !p.ListOpen && p.RowState.Contains("[Heat]")); p.Select(5); Wait(60); check("inspect: All Data too", p.ListOpen && p.Shown == 5); p.PressBack(); Wait(60);
        p.PressTile("Now", "Memory/Commit"); p.ScrollTo("Internet"); check("inspect: a window of its own opens what is being read", p.Spec.Tab == 5); p.ScrollTo("Game"); check("inspect: also at Game", p.Spec.Tab == 2); p.ScrollTo("Heat"); check("inspect: a tile goes on", p.TilesNow("Now").On.Contains("Memory/Commit")); p.PressTile("Now", "Memory/Commit");
        p.SetView(View.Look); Wait(200); check("inspect: Look opens at the same section: " + p.RowState, p.RowState.Contains("[Heat]") && p.TilesNow("Now").On.Contains("Overview/CPU Dial")); check("inspect: and Look's own switches are still hidden", !p.TilesNow("Now").Shown);
        p.Script("jump Memory"); Wait(1500); check("inspect: Memory in Look leads to memory here: " + p.ScrollState, p.Showing == View.Inspect && Awake(p).Contains("Now")); p.ScrollTo("Now"); Wait(60);

        // the numbers on the taskbar
        check("numbers: every number of the taskbar has a section", Layout.StripItems.All(i => Panel.SectionOf(i.id) >= 0)); check("numbers: one the user added has none", Panel.SectionOf("+1|CPU Package|CPU") == -1 && Panel.SectionOf(null) == -1);
        p.SetView(View.Look); Wait(200); p.ScrollTo("Now"); check("numbers: the ping goes to Internet", p.GoToNumber("PING")); Wait(1500); check("numbers: and there it is: " + p.RowState, p.RowState.Contains("[Internet]")); check("numbers: again closes the panel, as always", !p.GoToNumber("PING")); check("numbers: one without a section too", !p.GoToNumber(null));
        p.SetView(View.Inspect); Wait(200);
    }

    /// Without the switch everything is as it was.
    static void Tabs(Action<string, bool> check)
    {
        Panel.OnePage = false; var p = Make(); Layout? saved = null; p.LayoutChanged += l => saved = l; p.Show(); p.Left = p.Top = -9000; Tell(p);
        check("tabs: no page without the switch", !p.ScrollParts.Any() && p.Sees(0) && !p.Sees(1)); p.Select(6); check("tabs: only the open one is drawn", p.Sees(6) && !p.Sees(0)); check("tabs: a click on a number closes the panel, as before", !p.GoToNumber("PING")); p.SetView(View.Inspect); p.SelectDeep(3); check("tabs: Inspect has its tabs", !p.ListOpen && !p.ScrollParts.Any()); p.SetView(View.Look);
        var had = new Layout(); had.Off.Add("Scroll/Now/Overview/Memory"); p.Arrange(had); p.Select(0); p.Customize(true); p.Script("flip Memory"); p.Customize(false);
        check("tabs: hiding a card is saved as before, and the page's choice stays", saved?.Off.Contains("Overview/Memory") == true && saved.Off.Contains("Scroll/Now/Overview/Memory")); p.Close();
    }
}
