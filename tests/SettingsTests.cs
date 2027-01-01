using System;
using System.Collections.Generic;
using System.Linq;
using DataHUD;

/// Nothing may get lost when settings move. The first list holds every property of settings.json, the second every line of the menu and every part of the pencil of 1.3.2, each with its new place.
/// "Numbers/Style" is a row of the Settings page, "menu/Exit" a line of the right-click menu, "panel/..." stays where it was in the panel, "kept/..." is remembered by itself and was never a choice. "removed/..." was taken out on purpose.
static class SettingsTests
{
    public static readonly (string Property, string Place)[] Saved =
    {
        ("Strip", "Numbers/Show"), ("Blur", "Numbers/Show"), ("OldTabs", "Look/Panel View"), ("CardsCarried", "kept/hidden cards were carried over to the page"), ("EveryMonitor", "Numbers/Monitors"), ("OffMonitors", "Numbers/Monitors"), ("Layout", "Numbers/Readings"), ("Position", "Numbers/Position"), ("Positions", "Numbers/Position"),
        ("StripStyle", "Numbers/Style"), ("StripSpacing", "Numbers/Spacing"), ("StripText", "Numbers/Text Color"), ("StripColors", "Numbers/Warning Colors"),
        ("OverGames", "Games/Over Full-Screen Games"), ("GameSpot", "Games/Spot in Games"), ("GameBack", "Games/Background in Games"), ("GameInk", "Games/Background in Games"), ("GameFill", "Games/Background in Games"), ("DarkInGames", "Games/Dark on Taskbar"),
        ("FpsAlways", "removed/FPS Only in Games"), ("Ping", "Games/Ping"), ("GameHistory", "Games/Save Game History"), ("NeverSave", "Games/Saved Games"),
        ("Theme", "Look/Theme"), ("Opacity", "Look/Opacity"), ("TextSize", "Look/Text Size"), ("WarningColors", "Look/Warning Palette"), ("CuteFaces", "Look/Cute Faces"),
        ("Fahrenheit", "Heat/Unit"), ("AlertHot", "Heat/Overheating Alert"), ("HeatLevels", "Heat/Heat Levels"),
        ("Opens", "App/Panel Opens"), ("TaskbarApp", "App/Icons"), ("SensorTest", "App/Sensors"), ("Links", "removed/Links to Windows Settings"), ("CheckUpdates", "App/Automatic Updates Check"),
        ("Windows", "menu/Extra Windows"), ("Widgets", "menu/Extra Windows"), ("View", "panel/Glance, Look, Inspect"), ("Seconds", "panel/how far back the charts go"), ("GroupApps", "panel/Group by App"), ("WindowsParts", "panel/the row Windows on Apps"), ("HiddenFacts", "panel/facts under a game"),
        ("SkipVersion", "kept/Skip This Version"), ("SkipStats", "kept/Skip This Version"), ("Starts", "kept/BIOS times"), ("TourDay", "kept/the day of the tour"), ("GameBarHelp", "kept/notes about Game Bar that were seen"), ("Readings", "kept/readings this PC gives"), ("StripOverGames", "kept/from older versions"), ("Other", "kept/from newer versions"), ("Over", "kept/worked out, not saved"),
    };

    public static readonly (string Was, string Place)[] Before =
    {
        // the menu itself
        ("name and version at the top", "App/Check for Updates"), ("Open DataHUD", "menu/Open DataHUD"), ("Extra Windows", "menu/Extra Windows"), ("Extra Windows, Keep Panel Open", "removed/Keep Panel Open"), ("Customize", "Look/Edit Cards"), ("Fun", "Fun/Fun"), ("Set Heat Levels", "Heat/Heat Levels"), ("Reset Readings", "Heat/Reset Readings"),
        ("Save This Game", "menu/Save This Game"), ("Never Save This Game", "Games/Saved Games"), ("Manage Games", "Games/Saved Games"), ("Open Game History Folder", "Games/Saved Games"), ("Show App Icon on Taskbar", "App/Icons"), ("Where the Panel Opens", "App/Panel Opens"),
        ("Check for Updates", "App/Check for Updates"), ("Switch to DataHUD Lite", "App/Switch to Lite"), ("Exit", "menu/Exit"),
        // Taskbar Settings
        ("Show Numbers", "Numbers/Show"), ("Show Numbers On", "Numbers/Monitors"), ("Hide Everywhere", "Numbers/Show"), ("Missing a Monitor?", "Numbers/Monitors"), ("Taskbar Style, Style", "Numbers/Style"), ("Taskbar Style, Spacing", "Numbers/Spacing"), ("Hide Until I Point at Them", "Numbers/Show"), ("Show Warning Colors", "Numbers/Warning Colors"),
        ("Show FPS Only in Games", "removed/FPS Only in Games"), ("Dark on the Taskbar in Games", "Games/Dark on Taskbar"), ("Show over Full-Screen Games", "Games/Over Full-Screen Games"), ("Spot in Games", "Games/Spot in Games"), ("Background in Games", "Games/Background in Games"), ("Custom…", "Games/Background in Games"), ("Bring Numbers Back", "Numbers/Lost the Numbers?"),
        // Settings
        ("Start with Windows", "App/Start with Windows"), ("Desktop Shortcut", "App/Icons"), ("Work without HWiNFO64", "App/Sensors"), ("Test DataHUD's Own Sensors", "App/Sensors"), ("Share Results", "App/Share Results"), ("What's Sent?", "App/What's Sent?"), ("Check for Updates at Start", "App/Automatic Updates Check"),
        ("Overheating Alert", "Heat/Overheating Alert"), ("Save Game History", "Games/Save Game History"), ("Show Ping", "Games/Ping"), ("Show Links to Windows Settings", "removed/Links to Windows Settings"),
        // the pencil
        ("pencil, Cards", "panel/the pencil"), ("pencil, Cards, Heat Levels", "Heat/Heat Levels"), ("pencil, Reset Readings", "Heat/Reset Readings"), ("pencil, Reset Layout", "App/Reset Layout"), ("pencil, Theme", "Look/Theme"), ("pencil, Cute Faces", "Look/Cute Faces"), ("pencil, Opacity", "Look/Opacity"), ("pencil, Text Size", "Look/Text Size"), ("pencil, Warning Colors", "Look/Warning Palette"),
        ("pencil, Icon on the Taskbar", "App/Icons"), ("pencil, Desktop Shortcut", "App/Icons"), ("pencil, Taskbar Strip", "Numbers/Readings"), ("pencil, Add to Taskbar", "Numbers/Readings"), ("pencil, Names on the Taskbar", "Numbers/Readings"), ("pencil, Position", "Numbers/Position"), ("pencil, Where the Panel Opens", "App/Panel Opens"), ("pencil, Text Color", "Numbers/Text Color"), ("pencil, Fun", "Fun/Fun"),
        ("°C or °F on Heat", "Heat/Unit"),
    };

    /// What is new and has no old place.
    public static readonly string[] New = { "App/Tour", "Games/Numbers in Fullscreen" };

    /// The right-click menu, in order. Hide Numbers says Show Numbers while they are hidden.
    public static readonly string[] Menu = { "Open DataHUD", "Settings", "Extra Windows", "-", "Save This Game", "Hide Numbers", "-", "Exit" };

    public static void Lists(Action<string, bool> check)
    {
        var real = typeof(Settings).GetProperties().Select(p => p.Name).ToHashSet(); var listed = Saved.Select(s => s.Property).ToList();
        check("settings: each one saved has a place: " + string.Join(", ", real.Except(listed)), real.IsSubsetOf(listed)); check("settings: the list names nothing that is gone: " + string.Join(", ", listed.Except(real)), listed.All(real.Contains)); check("settings: each one once", listed.Distinct().Count() == listed.Count);
        check("settings: every place is of a known kind", Places.All(p => p.Split('/')[0] is "Numbers" or "Games" or "Look" or "Heat" or "Fun" or "App" or "menu" or "panel" or "kept" or "removed"));
        var menu = Places.Where(p => p.StartsWith("menu/", StringComparison.Ordinal)).Select(p => p[5..]).ToList(); check("settings: what stays in the menu is in it", menu.All(Menu.Contains));
    }
    public static IEnumerable<string> Places => Saved.Select(s => s.Place).Concat(Before.Select(b => b.Place)).Concat(New).Distinct();
    /// The rows the page has to have.
    public static List<string> Rows => Places.Where(p => p.Split('/')[0] is not ("menu" or "panel" or "kept" or "removed")).ToList();

    /// A program of its own, because real windows have to stay on one thread. Also alone: dotnet run --project tests -- <folder> --settings
    public static void Run(string folder)
    {
        int bad = 0; void C(string n, bool ok) { if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + n); } Exception? broke = null;
        var t = new System.Threading.Thread(() => { try { Panel.OutOfSight = true; Lists(C); Data(C, folder); Page(C, folder); Tour(C, folder); DoorTests.Window(C); Question(C, folder); GameHelpTests.Window(C); OwnPlaceTests.Window(C); } catch (Exception e) { broke = e; } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
        C("settings: no crash" + (broke == null ? "" : ": " + broke.ToString().ReplaceLineEndings(" ")), broke == null); Console.WriteLine("settings failures " + bad);
    }

    static string Json(Settings s) => System.Text.Json.JsonSerializer.Serialize(s);
    static Does Two(Settings s, List<string>? said = null)
    {
        bool start = false, desk = false, own = false, share = false; void Say(string x) => said?.Add(x);
        return new() { Set = s, Save = () => Say("save"), Screens = () => new[] { ("A", "Left", ""), ("B", "Right", "") }, OverNow = () => s.Over ?? true, Try = (a, b) => Say($"try {a ?? "-"} {b ?? "-"}"), Starts = () => start, Start = x => start = x, Desktop = () => desk, DesktopIcon = x => desk = x, OwnSensors = () => own, UseSensors = () => own = !own, Sharing = () => share, Share = x => share = x, Fahrenheit = Degrees.Use, InGames = x => Say("games " + x), CustomLook = () => Say("custom"), Hidden = x => Say("hidden " + x), Monitors = () => Say("monitors"), Demo = x => Say("demo " + x) };
    }

    /// The rows without a window.
    static void Data(Action<string, bool> check, string folder)
    {
        var set = new Settings(); var said = new List<string>(); var rows = Choices.All(Two(set, said)); var ids = rows.Select(r => r.Id).ToList(); Row Of(string id) => rows.First(r => r.Id == id);
        check("page: every row of the list is there: " + string.Join(", ", Rows.Except(ids)), !Rows.Except(ids).Any()); check("page: and no row that isn't in the list: " + string.Join(", ", ids.Except(Rows)), !ids.Except(Rows).Any()); check("page: each row once, in a section, with an explanation", ids.Distinct().Count() == ids.Count && rows.All(r => r.Tip != "") && rows.Select(r => r.In).Distinct().SequenceEqual(Enum.GetValues<Topic>()));
        // Pressing everything: each switch goes there and back, each choice shows as chosen, and what is saved is what the list says.
        foreach (var r in rows.OfType<SwitchRow>()) { string was = Json(set); bool on = r.Now(); r.Set(!on); bool moved = r.Now() == !on; r.Set(on); if (r.Name == "Over Full-Screen Games") set.OverGames = null; check($"page: {r.Id} goes on and off", moved && r.Now() == on && Json(set) == was); }
        foreach (var r in rows.OfType<PickRow>().Where(r => !r.Many)) { foreach (var o in r.Options().Where(o => o.Id != "?").Reverse().ToList()) { r.Take(o.Id); if (r.Name != "Text Color") check($"page: {r.Id}, {o.Name}, is the one chosen", r.Options().Where(x => r.Is(x.Id)).Select(x => x.Id).SequenceEqual(new[] { o.Id })); } }
        Degrees.Use(false);
        foreach (var (property, place) in Saved)
        {
            if (rows.FirstOrDefault(r => r.Id == place) is not { } r || r is OwnRow or PressRow || property is "GameInk" or "GameFill" or "SensorTest" or "StripText") continue; // those go through the panel or a window of their own
            var one = new Settings(); var mine = Choices.All(Two(one)).First(x => x.Id == place); var p = typeof(Settings).GetProperty(property)!; string first = System.Text.Json.JsonSerializer.Serialize(p.GetValue(one)); bool changed = false; void Look() => changed |= System.Text.Json.JsonSerializer.Serialize(p.GetValue(one)) != first;
            if (property == "EveryMonitor") { one.EveryMonitor = false; first = "false"; } if (mine is SwitchRow s) { s.Set(!s.Now()); Look(); } else if (mine is PickRow k) foreach (var o in k.Options()) { k.Take(o.Id); Look(); }
            check($"page: {place} changes {property}", changed);
        }
        Degrees.Use(false);
        { // what the old menu did, one by one
            var s = new Settings { Blur = true }; var l = new List<string>(); var all = Choices.All(Two(s, l)); PickRow P(string id) => (PickRow)all.First(r => r.Id == id);
            var show = P("Numbers/Show"); check("page: On Hover is the arrow's glow", show.Is("hover")); show.Take("off"); check("page: Off keeps the way they were shown", !s.Strip && s.Blur && show.Is("off")); show.Take("on"); check("page: Always shows them", s.Strip && !s.Blur && l.Contains("hidden False") && l.Contains("monitors"));
            var where = P("Numbers/Monitors"); where.Take("B"); check("page: one monitor off", s.OffMonitors?.SequenceEqual(new[] { "B" }) == true && where.Is("A") && !where.Is("B")); where.Take("B"); check("page: and on again is nothing saved", s.OffMonitors == null && where.Is("B"));
            var spot = P("Games/Spot in Games"); l.Clear(); spot.Take(Spot.Named.First(n => n.Name == "Top Left").At.Write()); check("page: a corner in games is the padded spot, on, and shown", s.GameSpot == "screen 0 0" && s.OverGames == true && l.Contains("games True") && s.Position == null); spot.Take(""); check("page: Same as Usual is nothing saved", s.GameSpot == null);
            check("page: each corner in games has an arrow of its own and its name in words", spot.Options().Skip(1).Select(o => o.Name).Distinct().Count() == 6 && spot.Options().Skip(1).All(o => o.Full == Spot.Read(o.Id).Name));
            var back = P("Games/Background in Games"); l.Clear(); back.Take("Custom"); check("page: Custom opens the color wheel", s.GameBack == "Custom" && l.Contains("custom") && !l.Contains("games True")); back.Take(""); check("page: Faint is nothing saved", s.GameBack == null);
            var style = P("Numbers/Style"); l.Clear(); style.See!("Line"); check("page: pointing at a style shows it and saves nothing", l.SequenceEqual(new[] { "try Line -" }) && s.StripStyle == null); style.See(null); check("page: leaving puts the chosen one back", l[^1] == "try - -"); style.Take("Bare"); P("Numbers/Spacing").See!("Tight"); check("page: a spacing is shown in the chosen style", l[^1] == "try Bare Tight");
            s.GameSpot = "screen 2 0.5"; check("page: a dragged spot is none of the buttons", !spot.Options().Any(o => spot.Is(o.Id)));
        }
        { // the file: every value survives a round, and what isn't known here too
            string file = System.IO.Path.Combine(folder, "settings-page.json"); const string old = "{\"Strip\":false,\"OverGames\":true,\"GameSpot\":\"screen 1 0\",\"StripStyle\":\"Line\",\"StripText\":\"#112233\",\"Position\":\"taskbar 0.3\",\"TextSize\":115,\"Opens\":\"Left\",\"Blur\":true,\"FpsAlways\":true,\"Links\":false,\"SomethingNew\":7}"; System.IO.File.WriteAllText(file, old); var s = Settings.Load(file); _ = Choices.All(Two(s)).Select(r => r.Words.Count()).ToList(); s.Save(); var again = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file)).RootElement;
            check("page: a file of 1.3.2 keeps every value", System.Text.Json.JsonDocument.Parse(old).RootElement.EnumerateObject().All(p => again.TryGetProperty(p.Name, out var v) && v.GetRawText() == p.Value.GetRawText()));
        }
        var gone = Places.Where(p => p.StartsWith("removed/", StringComparison.Ordinal)).Select(p => p[8..]).ToList(); check("page: the three that were removed are gone, and only those", gone.OrderBy(x => x).SequenceEqual(new[] { "FPS Only in Games", "Keep Panel Open", "Links to Windows Settings" }) && !rows.Any(r => gone.Contains(r.Name)) && gone.All(g => Choices.Search(rows, g).All(r => r.Name != g)));
        // the search
        List<string> Hits(string text) => Choices.Search(rows, text).Select(r => r.Id).ToList();
        foreach (var (words, place) in new[] { ("celsius", "Heat/Unit"), ("Fahrenheit", "Heat/Unit"), ("hamster", "Fun/Fun"), ("fullscreen", "Games/Over Full-Screen Games"), ("full-screen", "Games/Spot in Games"), ("aurora", "Look/Theme"), ("dark mode", "Look/Theme"), ("color blind", "Look/Warning Palette"), ("bigger", "Look/Text Size"), ("never save", "Games/Saved Games"), ("latency", "Games/Ping"), ("tutorial", "App/Tour"), ("autostart", "App/Start with Windows"), ("second screen", "Numbers/Monitors"), ("privacy", "App/Share Results"), ("hwinfo", "App/Sensors"), ("vram", "Numbers/Readings"), ("compact", "Numbers/Style") }) check($"search: {words} finds {place}", Hits(words).Contains(place));
        check("search: a name comes first", Hits("theme")[0] == "Look/Theme" && Hits("ping")[0] == "Games/Ping"); check("search: nothing for nonsense or nothing", Hits("xyzzy").Count == 0 && Hits("  ").Count == 0);
        // whoever remembers a name from the old menu types it and finds the row
        var lost = Before.Where(b => ids.Contains(b.Place) && !b.Was.StartsWith("name and", StringComparison.Ordinal) && b.Was != "Bring Numbers Back").Select(b => (b.Was, b.Place, Text: b.Was.Split(", ")[^1].TrimEnd('…', '?').Replace("°C or °F on Heat", "°F"))).Where(b => !Hits(b.Text).Contains(b.Place)).Select(b => b.Was).ToList(); check("search: old names lead to the new places: " + string.Join("; ", lost), lost.Count == 0);
    }

    static void Wait(int ms) { var f = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }

    /// The page on a real panel, out of sight.
    static void Page(Action<string, bool> check, string folder)
    {
        if (System.Windows.Application.Current == null) _ = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); Panel.NeverAsk();
        var set = new Settings(); var p = new Panel { Can = Two(set), ShowActivated = false, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -9000, Top = -9000 }; ScrollTests.Upright(p); p.TakeFun(Fun.Load(folder)); p.Show(); p.Left = p.Top = -9000; Wait(100);
        var rows = Choices.All(Two(set)); string Want(Topic t) => string.Join("|", rows.Where(r => r.In == t).Select(r => r.Id));
        foreach (var t in Enum.GetValues<Topic>()) { p.OpenSettings(t); Wait(250); p.UpdateLayout(); check($"page: {t} shows its rows", p.InSettings && p.SettingsShown == Want(t)); }
        check("page: the checks stay off the screen", p.Left == -9000 && p.Top == -9000); double wide = p.ActualWidth; p.SearchSettings("celsius"); p.UpdateLayout(); check("page: a search shows rows of other sections", p.SettingsShown.Contains("Heat/Unit")); p.OpenSettings(Topic.Heat, "Heat Levels"); check("page: opening a section ends the search", p.SettingsShown == Want(Topic.Heat));
        p.CloseSettings(); Wait(200); foreach (var t in Enum.GetValues<Topic>()) p.OpenSettings(t); Wait(300); check("page: opened quickly at one section after another, the last one shows", p.SettingsShown == Want(Topic.App));
        p.OpenSettings(Topic.Numbers); p.Customize(false); p.CloseSettings(); Wait(250); check("page: closing brings the tabs back", !p.InSettings && p.SettingsShown == "" && p.ActualWidth < wide);
        // The chips are the panel's own: they have to work again after each visit, and keep the taskbar's layout.
        Layout? saved = new(); p.LayoutChanged += l => saved = l; p.OpenSettings(Topic.Numbers); Wait(150); p.Script("flipchip RAM"); check("page: a number is hidden from the page", saved?.Off.Contains("Strip/RAM") == true); p.CloseSettings(); Wait(150); p.OpenSettings(Topic.Numbers); Wait(150); p.Script("flipchip RAM"); check("page: and shown again on the next visit", saved == null || !saved.Off.Contains("Strip/RAM"));
        p.OpenSettings(Topic.Heat); Wait(100); p.Script("level CPU 70 91"); check("page: heat levels are taken", Logic.LevelsFor("CPU") == new Logic.Levels(70, 91)); p.ResetAll(); check("page: Reset Layout puts them back and offers to undo", Logic.Own.Count == 0 && p.ResetSays.Name == "Undo Reset"); p.ResetAll(); check("page: Undo Reset brings them back", Logic.LevelsFor("CPU") == new Logic.Levels(70, 91)); p.ResetAll();
        p.Customize(true); check("page: the pencil has only cards", p.Customizing); p.Customize(false);
        // While it is open the sharing question waits, and hiding the panel closes it.
        p.Hide(); p.CloseSettings(); check("page: gone when the panel closes", !p.InSettings);
        var gone = Weak(p); for (int i = 0; i < 6 && gone.IsAlive; i++) { Wait(60); GC.Collect(); GC.WaitForPendingFinalizers(); } check("page: its memory is given back", !gone.IsAlive);
        long Held() { for (int i = 0; i < 3; i++) { Wait(40); GC.Collect(); GC.WaitForPendingFinalizers(); } return GC.GetTotalMemory(true) / 1024; }
        p.Show(); p.Left = p.Top = -9000; p.UpdateLayout(); long none = Held(); foreach (var t in Enum.GetValues<Topic>()) { p.OpenSettings(t); Wait(120); } long open = Held(); p.CloseSettings(); Wait(300); long after = Held(); Console.WriteLine($"memory of the page: {none} KB without, {open} KB with every section open, {after} KB after closing"); check("page: closing gives back most of its memory", after - none < 400 && open > after);
        p.Close();
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference Weak(Panel p) { foreach (var t in Enum.GetValues<Topic>()) p.OpenSettings(t); var w = p.SettingsAlive; p.CloseSettings(); return w; }

    static Panel Hidden(Does d) { var p = new Panel { Can = d, ShowActivated = false, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -9000, Top = -9000 }; ScrollTests.Upright(p); p.Show(); p.Left = p.Top = -9000; return p; }

    /// The tour, step by step on a real panel, out of sight.
    static void Tour(Action<string, bool> check, string folder)
    {
        var real = new Sample { CpuTemp = 55, GpuTemp = 44, CpuLoad = 10 }; string before = real.ToString(); // what the demo is made from has to stay as it is: that one goes to the history, the alert and the reports
        foreach (var level in new[] { Level.Good, Level.Warn, Level.High, Level.Hot }) foreach (bool cpu in new[] { true, false })
        {
            var (s, v) = Strips.Act(real, level, cpu); var l = Logic.LevelsFor(cpu ? "CPU" : "GPU"); check($"tour: the demo of {level} on the {(cpu ? "CPU" : "GPU")} has that level's temperature", Logic.HeatLevel(cpu ? s.CpuTemp : s.GpuTemp, l.Warm, l.Hot) == level && v.Level == level && !ReferenceEquals(s, real) && (cpu ? s.GpuTemp == 44 : s.CpuTemp == 55));
        }
        check("tour: the real reading is untouched", real.ToString() == before);
        var set = new Settings { StripStyle = "Line" }; var said = new List<string>(); var p = Hidden(Two(set, said)); Layout? saved = null; int times = 0; p.LayoutChanged += l => { saved = l; times++; }; Wait(100);
        p.StartTour(); Wait(250); check("tour: starts with the numbers", p.InTour && p.TourShown == "Choose Your Numbers"); p.Script("flipchip RAM"); check("tour: a click changes the real layout", saved?.Off.Contains("Strip/RAM") == true);
        said.Clear(); p.PressTour("Next"); check("tour: then the warning", p.TourShown == "See What Too Hot Looks Like"); string json = Json(set); foreach (string b in new[] { "Fine", "Warm", "Hot", "Too Hot" }) p.PressTour(b); check("tour: each level is shown, and nothing is saved", said.Where(x => x.StartsWith("demo ", StringComparison.Ordinal) && x != "demo ").SequenceEqual(new[] { "demo Good", "demo Warn", "demo High", "demo Hot" }) && !said.Contains("save") && Json(set) == json);
        p.PressTour("Next"); check("tour: the demo ends with its step", p.TourShown == "Try a Style" && said.Last(x => x.StartsWith("demo", StringComparison.Ordinal)) == "demo "); p.PressTour("Grouped"); check("tour: a style is chosen", set.StripStyle == "Grouped" && said[^1] == "try Grouped -");
        p.PressTour("Next"); check("tour: the end offers both", p.TourShown == "That's It"); p.PressTour("Undo My Changes"); Wait(250); check("tour: Undo puts everything back", !p.InTour && set.StripStyle == "Line" && saved == null && said[^1].StartsWith("try Line", StringComparison.Ordinal));
        p.StartTour(); Wait(200); p.PressTour("Skip Tour"); Wait(200); check("tour: skipping without a change just closes it", !p.InTour); times = 0;
        p.StartTour(); Wait(200); p.Script("flipchip RAM"); p.PressTour("Skip Tour"); check("tour: skipping after a change can still undo it", p.InTour && p.TourShown == "That's It"); p.PressTour("Keep Them"); Wait(200); check("tour: Keep Them keeps it", !p.InTour && saved?.Off.Contains("Strip/RAM") == true);
        p.StartTour(); Wait(200); p.PressTour("Next"); p.PressTour("Too Hot"); said.Clear(); p.EndTour(); check("tour: closing the panel in the middle ends the demo", said.Contains("demo ")); Wait(200); p.OpenSettings(Topic.Numbers); Wait(200); p.Script("flipchip RAM"); check("tour: the numbers still work in Settings afterwards", saved == null); p.CloseSettings(); p.Close();
    }

    /// The tour holds the sharing question back on its own day. After that the rules for each answer are the same as ever.
    static void Question(Action<string, bool> check, string folder)
    {
        string wasA = Share.Address; var wasT = GamePings.Today; Share.Address = "http://127.0.0.1:9/r"; Panel.InGame = () => false; Panel.Seeing = TimeSpan.FromMilliseconds(60); SensorSetup.Pretend = SensorSetup.Newest; int n = 0; var today = new DateTime(2030, 5, 6, 12, 0, 0); GamePings.Today = () => today;
        try
        {
            // Opens the panel the way people do, looks whether it asks, and closes it without an answer.
            (bool Asked, string File) Open(string dir) { Panel.AskAgain(); var g = new GamePings(dir); var p = new Panel { ShowActivated = false, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -9000, Top = -9000 }; p.TakeShared(g, () => Array.Empty<Session>()); p.Show(); p.Left = p.Top = -9000; p.Update(new Sample { HwinfoOk = true, CpuTemp = 50 }, new(Level.Good, "", ""), new List<Sample> { new() }, new List<Raw>()); bool asks = p.Message.Title == Share.CardTitle; Wait(150); p.Hide(); p.Close(); string f = System.IO.Path.Combine(dir, GamePings.FileName); return (asks, System.IO.File.Exists(f) ? System.IO.File.ReadAllText(f) : ""); }
            string Dir(string? had) { string d = System.IO.Path.Combine(folder, "tour" + n++); System.IO.Directory.CreateDirectory(d); if (had != null) System.IO.File.WriteAllText(System.IO.Path.Combine(d, GamePings.FileName), had); return d; }
            foreach (var (name, had, later) in new[] { ("nobody was asked yet", (string?)null, true), ("an old No from 1.3.0", "{\"Shares\":false,\"Covers\":1}", true), ("a question closed the day before", "{\"ClosedOn\":\"2030-05-05T10:00:00\"}", true), ("a question closed the same day", "{\"ClosedOn\":\"2030-05-06T10:00:00\"}", true), ("a pressed No", "{\"Shares\":false,\"Covers\":2,\"How\":\"no\"}", false), ("closed twice", "{\"Shares\":false,\"Covers\":2,\"How\":\"closed\"}", false) })
            {
                today = new(2030, 5, 6, 12, 0, 0); string d = Dir(had); Panel.TourDay = today.Date; var first = Open(d); check($"tour day, {name}: no question, and nothing written down", !first.Asked && first.File == (had ?? ""));
                today = today.AddDays(1); var next = Open(d); check($"tour day, {name}: {(later ? "asked on the next day" : "never asked again")}", next.Asked == later); if (!later) { check($"tour day, {name}: the answer is untouched", next.File == had); continue; }
                bool lastTime = had != null && !had.Contains("2030-05-06") || had?.Contains("ClosedOn") == true; today = today.AddDays(1); var third = Open(d); check($"tour day, {name}: then as without a tour", third.Asked == !lastTime);
                Panel.TourDay = null; today = new(2030, 5, 7, 12, 0, 0); string plain = Dir(had); check($"no tour, {name}: the same question", Open(plain).Asked == later); today = today.AddDays(1); check($"no tour, {name}: and the same afterwards", Open(plain).Asked == !lastTime);
            }
        }
        finally { Share.Address = wasA; GamePings.Today = wasT; Panel.InGame = null; Panel.Seeing = TimeSpan.FromSeconds(3); SensorSetup.Pretend = null; Panel.TourDay = null; }
    }
}
