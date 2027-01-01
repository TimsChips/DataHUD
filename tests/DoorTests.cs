using System;
using System.Collections.Generic;
using System.Linq;
using DataHUD;

/// The visible way to Settings: the button in the panel's header, and what the numbers say when they are pointed at.
static class DoorTests
{
    static void Wait(int ms) { var f = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }
    static void Tell(Panel p, string title = "Running Smoothly") { var s = new Sample { HwinfoOk = true, CpuTemp = 64, GpuTemp = 61, CpuLoad = 38, GpuLoad = 97, RamUsed = 18, RamTotal = 32, Ping = 9, PingOn = true }; p.Update(s, new(Level.Good, title, "A line below it."), new List<Sample> { s, s, s }, new List<Raw>()); p.UpdateLayout(); }

    /// Runs with the other checks of Settings, on their thread and out of sight.
    public static void Window(Action<string, bool> check)
    {
        bool was = Panel.OnePage;
        try { foreach (bool page in new[] { true, false }) { Panel.OnePage = page; Door(check, page); } } finally { Panel.OnePage = was; }
        var own = new Panel(true); check("door: an extra window has none", !own.HasDoor && !own.HeaderNow.Contains("Settings")); own.PressDoor(); check("door: and can't open Settings", !own.InSettings); own.Close();
        Numbers(check);
    }

    static void Door(Action<string, bool> check, bool page)
    {
        string how = page ? "on the one page" : "with tabs"; var p = ScrollTests.Make(); p.Show(); p.Left = p.Top = -9000; Tell(p); Wait(200);
        foreach (var v in new[] { View.Look, View.Inspect, View.Glance })
        {
            p.SetView(v); Tell(p); Wait(150); if (page && v != View.Glance) { p.ScrollAt(320); Wait(100); }
            string head = p.HeaderNow; check($"door: {v} {how} has it at the far right, after the pencil: {head}", head.EndsWith("Edit Cards|Settings", StringComparison.Ordinal) && !p.DoorPressed); double y = p.ScrollY;
            p.PressDoor(); Wait(400); check($"door: {v} {how}: one click opens Settings, and the button looks pressed", p.InSettings && p.DoorPressed && p.SettingsShown.StartsWith("Numbers/", StringComparison.Ordinal)); check($"door: {v} {how}: it is still there in Settings", p.HeaderNow.EndsWith("|Settings", StringComparison.Ordinal));
            p.PressDoor(); Wait(400); check($"door: {v} {how}: a second click goes back to the same view and place: {y:0}, {p.ScrollY:0}", !p.InSettings && !p.DoorPressed && p.Showing == v && Math.Abs(p.ScrollY - y) < 2);
        }
        p.SetView(View.Look); Wait(100); if (page) check("door: Tiles, extra window, pencil, Settings: " + p.HeaderNow, p.HeaderNow == "Tiles|Opens this in a window of its own|Edit Cards|Settings");
        p.Customize(true); p.PressDoor(); Wait(400); check($"door: from the pencil {how} it leads to Settings too", p.InSettings && !p.Customizing); p.PressDoor(); Wait(400);
        p.StartTour(); Wait(300); p.PressDoor(); Wait(400); check($"door: and out of the tour {how}", p.InSettings && !p.InTour); p.PressDoor(); Wait(400);

        // The headline beside the buttons. Everything grows together with Text Size, so what fits once fits always.
        foreach (int size in new[] { 100, 130 })
        {
            p.SetTextSize(size); Wait(150);
            foreach (string title in new[] { "Running Smoothly", "Some Readings are Missing", Logic.AtLimit, Logic.NoRoom, "RAM is Nearly Full", "Video Memory is Full", "Drive C: is Running Hot", "Drive C:, D: is Running Hot", "Video Memory is Overheating", Fun.Headline(Logic.AtLimit), Fun.Headline("Video Memory is Overheating"), Fun.Headline("Video Memory is Full"), Fun.Headline(Logic.NoRoom) }) { Tell(p, title); var (room, needs) = p.HeadlineNow; check($"door: \"{title}\" fits beside the buttons {how}, text {size}%: {needs:0} of {room:0}", needs <= room + 0.5); }
            Tell(p, "Drive C:, D:, E:, F: is Running Hot"); check($"door: one that is too long keeps most of its words {how}, text {size}%: {p.HeadlineNow.Needs:0} of {p.HeadlineNow.Room:0}", p.HeadlineNow.Room > 200 && p.HeaderNow.EndsWith("|Settings", StringComparison.Ordinal));
        }
        p.SetTextSize(100); p.Close();
    }

    static void Numbers(Action<string, bool> check)
    {
        check("tips: what stands at the right stays beside its own line", Asides.Of("FPS\nMonitor: 60 Hz\tmax 144 Hz\n\nClick") == "max 144 Hz\n\n" && Asides.Of("a\tb\nc\td") == "b\nd" && Asides.Of("nothing") == "");
        var good = new Sample { HwinfoOk = true, CpuTemp = 64, GpuTemp = 61, CpuLoad = 38, GpuLoad = 97, RamUsed = 18, RamTotal = 32, Fps = 120, InGame = true, Ping = 9, PingOn = true }; var v = new Verdict(Level.Good, "", ""); var none = new List<Raw>();
        var s = new Strip(IntPtr.Zero, false) { Wanted = false }; s.Update(good, v, none); var tips = s.TipsNow;
        check("tips: every number says what the two buttons do: " + string.Join(", ", tips.Where(t => t.Value?.EndsWith(Strip.Ways, StringComparison.Ordinal) != true).Select(t => t.Key)), tips.Count >= 7 && tips.Values.All(t => t?.EndsWith(Strip.Ways, StringComparison.Ordinal) == true));
        check("tips: and still what they said before", tips["CPU"]!.StartsWith("CPU temperature: 64", StringComparison.Ordinal) && tips["PING"]!.StartsWith("Game ping", StringComparison.Ordinal));
        s.Update(good, v, none); check("tips: the line comes once", s.TipsNow.Values.All(t => t!.Split(Strip.Ways).Length == 2));
        var here = Strip.HwinfoHere; Strip.HwinfoHere = () => true; for (int i = 0; i < 5; i++) s.Update(new Sample { Ping = 9, PingOn = true }, v, none); check("tips: with HWiNFO64 stopped, a click on the CPU says what it does there: " + s.TipsNow["CPU"], s.TipsNow["CPU"] is { } stopped && stopped.Contains("Click to start it again") && stopped.EndsWith("Right-click for Settings.", StringComparison.Ordinal) && !stopped.Contains(Strip.Ways));
        var had = SensorSetup.Pretend; SensorSetup.Pretend = "1.1.2"; bool Asks(bool own, bool installed) { Strip.HwinfoHere = () => installed; s.Update(new Sample { HwinfoOk = true, CpuTemp = 60, OwnHeat = own, Ping = 9, PingOn = true }, v, none); for (int i = 0; i < 5; i++) s.Update(new Sample { Ping = 9, PingOn = true }, v, none); return s.TipsNow["CPU"]?.Contains("Click to start it again") == true; }
        check("tips: the own sensors stopped, so nobody is asked to restart HWiNFO64", !Asks(true, true)); check("tips: HWiNFO64 gave the last temperature", Asks(false, true)); check("tips: HWiNFO64 was removed", !Asks(false, false)); SensorSetup.Pretend = ""; check("tips: the own sensors were removed, so HWiNFO64 is asked for again", Asks(true, true)); SensorSetup.Pretend = "1.1.2"; Strip.HwinfoHere = here; SensorSetup.Pretend = had;
        s.Update(good, v, none); check("tips: and once it is back, the usual one", s.TipsNow["CPU"]?.EndsWith(Strip.Ways, StringComparison.Ordinal) == true); s.Close();
        var shown = new Strip(IntPtr.Zero, false, true) { Wanted = false }; shown.Update(good, v, none); check("tips: the preview over games promises nothing, because a click does nothing there", shown.TipsNow.Values.All(t => t?.Contains(Strip.Ways) != true)); shown.Close();
        // The ping over a game: no internet at all, and a game's own ping with losses.
        var gone = good with { Ping = null, GamePing = null, Loss = 100, InGame = false, NetHealth = new("Down", 30, 0, 30, null) }; var loss = good with { GamePing = 38, Server = "s", ServerOf = "Sample Game", Played = true, GameHealth = new("Drops", 6, 0, 30, 38) }; bool bad = Logic.StripPing(gone) is { Bad: true, Value: Logic.Offline } && Logic.StripPing(loss) is { Bad: true, Value: "38" };
        bool Colored(bool over, string back, Sample? of = null) { var x = new Strip(IntPtr.Zero, false, over) { Wanted = false, Colors = true, GameBack = back }; x.Update(of ?? gone, v, none); bool c = x.PingColored; x.Close(); return c; }
        check($"ping: no warning color over a game on the faint background or none ({Logic.StripPing(gone).Value}, {Logic.StripPing(loss).Label})", bad && !Colored(true, "") && !Colored(true, "", loss) && !Colored(true, "None") && !Colored(true, "None", loss)); check("ping: colored everywhere else as before", Colored(false, "") && Colored(false, "", loss) && Colored(true, "Dark") && Colored(true, "Custom"));
    }
}
