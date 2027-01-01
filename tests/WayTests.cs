using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using DataHUD;

/// Scroll and Tabs: two ways to see the same cards. Its panels are real ones, far outside the screen. Alone: dotnet run --project tests -- <folder> --ways
static class WayTests
{
    public static void Run(string folder)
    {
        int bad = 0; void C(string n, bool ok) { if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + n); } Exception? broke = null;
        var t = new System.Threading.Thread(() => { try { Panel.OutOfSight = true; Words(C); Theme.Hold(); Places(C); Choice(C, folder); Cards(C); Tests(C); Often(C); Dots(C); } catch (Exception e) { broke = e; } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
        C("way: no crash" + (broke == null ? "" : ": " + broke.ToString().ReplaceLineEndings(" ")), broke == null); Console.WriteLine("way failures " + bad);
    }

    static Panel Open(bool scroll) { Panel.OnePage = scroll; var p = ScrollTests.Make(); p.SizeChanged += (_, _) => p.Place(); /* as the app does */ p.Show(); p.Left = p.Top = -9000; ScrollTests.Tell(p); ScrollTests.Wait(150); return p; }
    static void Settle(Panel p) { int n = 0; do ScrollTests.Wait(30); while (p.Changing && n++ < 60); ScrollTests.Tell(p); ScrollTests.Wait(30); }
    static void Go(Panel p, bool scroll) { p.PressWay(scroll); Settle(p); }
    static string At(Panel p) => p.WayState.Split(' ', 3)[2];

    /// Every section and every tab leads to the right place, and a click back ends where it began.
    static void Places(Action<string, bool> check)
    {
        var p = Open(true); string[] sections = { "Now", "Game", "Heat", "Apps", "Internet", "Past Games", "This PC" };
        foreach (var (v, tabs) in new[] { (View.Look, new[] { "Overview", "Gaming", "Heat", "Apps", "Gaming", "Sessions", "Device" }), (View.Inspect, new[] { "System", "GPU", "CPU", "Processes", "Network", "System", "Windows" }) })
        {
            p.SetView(v); Settle(p);
            for (int i = 0; i < sections.Length; i++)
            {
                p.ScrollTo(sections[i]); Settle(p); Go(p, false); string there = p.WayState; Go(p, true); check($"way: {v}, {sections[i]} opens {tabs[i]} and comes back: {there}, {p.WayState}", there == $"tabs {v} {tabs[i]}" && p.WayState == $"scroll {v} {sections[i]}");
            }
        }
        p.ScrollTo("Heat"); p.ScrollAt(p.ScrollY + 60); Settle(p); double y = p.ScrollY; Go(p, false); Go(p, true); check($"way: also how far into a section it was: {y:0} and {p.ScrollY:0}", Math.Abs(p.ScrollY - y) < 3);
        foreach (var (deep, name) in new[] { (6, "Processes"), (8, "All Data") }) { p.SelectDeep(deep); Settle(p); Go(p, false); string there = At(p); Go(p, true); check($"way: the list {name} stays open: {there}, {p.WayState}", there == name && p.ListOpen && p.WayState == "scroll Inspect list " + deep); p.PressBack(); Settle(p); }

        Go(p, false); p.SetView(View.Look); Settle(p);
        foreach (var (tab, name, section) in new[] { (0, "Overview", "Now"), (1, "Gaming", "Game"), (2, "Heat", "Heat"), (6, "Graphs", "Heat"), (3, "Apps", "Apps"), (4, "Sessions", "Past Games"), (7, "Device", "This PC") })
        { p.Select(tab); Settle(p); Go(p, true); string there = p.WayState; Go(p, false); check($"way: the tab {name} opens {section} and comes back: {there}, {p.WayState}", there == "scroll Look " + section && p.WayState == "tabs Look " + name && p.Sees(tab)); }
        p.SetView(View.Inspect); Settle(p); string[] deeps = { "System", "CPU", "GPU", "Memory", "Storage", "Network", "Processes", "Windows", "All Data", "Device" }, homes = { "Now", "Now", "Game", "Now", "Now", "Internet", "Apps", "This PC", "This PC", "This PC" };
        for (int i = 0; i < 10; i++) { p.SelectDeep(i); Settle(p); Go(p, true); string there = p.WayState; bool list = p.ListOpen; Go(p, false); check($"way: Inspect's {deeps[i]} opens {homes[i]} and comes back: {there}, {p.WayState}", !list && there == "scroll Inspect " + homes[i] && p.WayState == "tabs Inspect " + deeps[i]); }

        p.SetView(View.Glance); Settle(p); Go(p, true); check("way: Glance stays Glance: " + p.WayState, p.Showing == View.Glance && p.ScrollsNow && p.WayNow.Status[0] == "Selected"); p.SetView(View.Look); Settle(p); check("way: and Look then scrolls", At(p) is not "-" && p.WayState.StartsWith("scroll Look", StringComparison.Ordinal));
        // chosen while the panel is closed or shows Settings
        p.ScrollTo("Apps"); Settle(p); p.Hide(); p.ChooseWay(false); p.Show(); p.Left = p.Top = -9000; Settle(p); check("way: chosen while the panel was closed: " + p.WayState, p.WayState == "tabs Look Apps"); p.Hide(); p.ChooseWay(true); p.Show(); p.Left = p.Top = -9000; Settle(p); check("way: and back: " + p.WayState, p.WayState == "scroll Look Apps");
        p.OpenSettings(Topic.Look); Settle(p); p.ChooseWay(false); check("way: Settings stays open", p.InSettings && !p.ScrollsNow); p.ChooseWay(true); p.CloseSettings(); Settle(p); ScrollTests.Wait(100); check("way: and the place is kept behind it: " + p.WayState, p.WayState == "scroll Look Apps");
        // many clicks in a row: the last one counts
        for (int i = 0; i < 9; i++) p.PressWay(i % 2 == 1); Settle(p); check("way: of nine quick clicks the last one counts: " + p.WayState, p.WayState == "tabs Look Apps" && p.WayNow.Status[1] == "Selected"); for (int i = 0; i < 6; i++) { p.PressWay(i % 2 == 0); ScrollTests.Wait(20 + i * 15); } Settle(p); check("way: also with little pauses: " + p.WayState, !p.ScrollsNow && p.WayNow.Status[1] == "Selected"); p.Close();
    }

    /// It is saved, and Settings and the panel always say the same.
    static void Choice(Action<string, bool> check, string folder)
    {
        var p = Open(true); var said = new List<bool>(); p.WayChosen += said.Add; var now = p.WayNow; check("way: Scroll and Tabs, with Scroll chosen", now.Shown && now.Words.SequenceEqual(new[] { "Scroll", "Tabs" }) && now.Status.SequenceEqual(new[] { "Selected", "" })); check($"way: they stand between the views and the minutes without touching: {now.Before:0} {now.Left:0} {now.Right:0} {now.After:0}", now.Left >= now.Before + 8 && now.After >= now.Right + 8);
        double tall = p.ActualHeight; foreach (int size in new[] { 115, 130 }) { p.SetTextSize(size); Settle(p); var big = p.WayNow; check($"way: also with text of {size}%: {big.Before:0} {big.Left:0} {big.Right:0} {big.After:0}", big.Left >= big.Before + 8 && big.After >= big.Right + 8); } p.SetTextSize(100); Settle(p);
        Go(p, true); check("way: the one that is chosen does nothing", said.Count == 0); Go(p, false); check("way: a click says so once", said.SequenceEqual(new[] { false })); Go(p, true); p.Close();
        p = Open(true); foreach (var (size, room) in new[] { (100, 560.0), (130, 560), (130, 820), (100, 1040) })
        {
            p.Room = room; p.SetTextSize(size); var over = new List<string>(); foreach (bool scroll in new[] { false, true }) foreach (var v in new[] { View.Look, View.Inspect, View.Look }) { Go(p, scroll); p.SetView(v); Settle(p); if (p.ActualHeight > room - 20) over.Add($"{p.WayState} {p.ActualHeight:0}"); if (!scroll) foreach (int tab in new[] { 1, 3, 0 }) { if (v == View.Look) p.Select(tab); else p.SelectDeep(tab); Settle(p); if (p.ActualHeight > room - 20) over.Add($"{p.WayState} {p.ActualHeight:0}"); } }
            check($"way: with text of {size}% it still fits a screen {room:0} high after switching: {string.Join(", ", over)}", over.Count == 0);
        }
        p.Close();
        var own = new Panel(true); check("way: an extra window has no such buttons", !own.WayNow.Shown && !own.ScrollsNow); own.ChooseWay(true); check("way: and always has tabs", !own.ScrollsNow); own.Close();
        string file = System.IO.Path.Combine(folder, "way.json"); System.IO.File.WriteAllText(file, "{\"Strip\":false,\"Theme\":\"Slate\"}"); var s = Settings.Load(file); check("way: a file of 1.3.2 scrolls", Panel.PageAsked(Array.Empty<string>(), s.OldTabs)); Panel.OnePage = true; p = ScrollTests.Make();
        p.WayChosen += scroll => { s.OldTabs = !scroll; s.Save(); }; var row = (PickRow)Choices.All(new Does { Set = s, Save = s.Save, Way = p.ChooseWay }).First(r => r.Id == "Look/Panel View"); p.Show(); p.Left = p.Top = -9000; Settle(p);
        Go(p, false); check("way: a click in the panel shows in Settings", row.Is("tabs") && !row.Is("scroll")); check("way: and is there after a restart", Settings.Load(file) is { OldTabs: true, Theme: "Slate" }); row.Take("scroll"); Settle(p); check("way: a click in Settings shows in the panel", p.ScrollsNow && p.WayNow.Status[0] == "Selected" && row.Is("scroll") && !Settings.Load(file).OldTabs); p.Close();
    }

    /// Hidden and moved cards stay with their view.
    static void Cards(Action<string, bool> check)
    {
        { // a flow without any width: this ended DataHUD once in a stress round
            var f = new CardFlow(); foreach (string id in new[] { "a", "b", "c" }) f.Add(id, id != "c", new System.Windows.Controls.Border { Height = 20 }, null); string said = "fine"; try { foreach (double w in new[] { 0, 3, 7, 446 }) { f.InvalidateMeasure(); f.Measure(new Size(w, double.PositiveInfinity)); f.Arrange(new Rect(0, 0, w, 60)); } } catch (Exception e) { said = e.Message; } check("way: cards without any room are no error: " + said, said == "fine" && Math.Abs(f.Pieces[1].At.Width - 219) < 1);
        }
        var had = new Layout(); had.Off.Add("Heat/Fans"); had.Order["Overview"] = new() { "Drives", "CPU", "GPU", "Game", "Temperature", "Memory", "Network" };
        var p = Open(false); Layout? saved = null; p.LayoutChanged += l => saved = l; p.Arrange(had); var order = p.TabCards.ToList(); Go(p, true);
        check("way: a card hidden in the tabs is off the first time it scrolls, and that is saved", !p.TilesNow("Heat").On.Contains("Heat/Fans") && saved?.Off.Contains("Scroll/Heat/Heat/Fans") == true && saved.Off.Contains("Heat/Fans")); p.ScrollTo("Heat"); p.PressTiles(); p.PressTile("Heat", "Heat/Fans"); p.PressTiles(); check("way: turned on there", p.TilesNow("Heat").On.Contains("Heat/Fans"));
        Go(p, false); check("way: the tabs have their own order again", p.TabCards.SequenceEqual(order)); check("way: and what was hidden there", saved?.Off.Contains("Heat/Fans") == true && saved.Order.ContainsKey("Overview")); Go(p, true); check("way: and the page what was turned on there", p.TilesNow("Heat").On.Contains("Heat/Fans")); check("way: the tiles are offered only where they work", p.TilesOffered); Go(p, false); check("way: not with tabs", !p.TilesOffered);
        p.Customize(true); Go(p, true); check("way: switching ends the editing of cards", !p.Customizing); p.Close();
        foreach (bool start in new[] { true, false }) { var q = Open(start); foreach (bool to in new[] { !start, start, !start }) { Go(q, to); var lost = q.CardsPlaced.Where(c => !c.Placed).Select(c => c.Id).ToList(); check($"way: every card has a place, started with {(start ? "scroll" : "tabs")}, now {(to ? "scroll" : "tabs")}: {q.CardsPlaced.Count()} {string.Join(", ", lost)}", lost.Count == 0 && q.CardsPlaced.Count() > 40); } q.Close(); }
    }

    /// A sensor test goes on, and so does what a message says.
    static void Tests(Action<string, bool> check)
    {
        var p = Open(true); p.SayUpdated("1.3.2"); string words = p.Message.Words; check("way: the update says where the tabs are, without old or new: " + words, words.Contains("click Tabs")); Go(p, false); check("way: a message stays through a switch", p.Message.Words == words);
        var fields = typeof(Panel).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Static).Where(f => f.FieldType == typeof(SensorCheck)).ToList(); var mine = fields.Select(f => f.GetValue(p)).ToList(); Go(p, true); check("way: the sensor test belongs to the panel, not to a view", fields.Count > 0 && fields.Select(f => f.GetValue(p)).SequenceEqual(mine)); p.Close();
    }

    /// Both views at one text size, drawn out of sight, with room for a small line under the last row: dotnet run --project tests -- <folder> --way-pictures
    public static void Pictures(string folder)
    {
        var t = new System.Threading.Thread(() =>
        {
            Panel.OutOfSight = true; var p = Open(true);
            foreach (int size in new[] { 100, 130 }) foreach (var v in new[] { View.Look, View.Glance, View.Inspect }) foreach (bool scroll in new[] { true, false })
            {
                p.SetTextSize(size); p.SetView(v); Go(p, scroll); Settle(p); var line = new System.Windows.Controls.TextBlock { Text = "DataHUD 1.4.0", FontSize = 10.5, Foreground = Theme.Dim, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) }; var main = (System.Windows.Controls.StackPanel)typeof(Panel).GetField("_main", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(p)!; bool below = size == 130; if (below) main.Children.Add(line); Settle(p);
                var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)p.ActualWidth, (int)p.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(p); var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using (var f = System.IO.File.Create(System.IO.Path.Combine(folder, $"way {size} {v} {(scroll ? "scroll" : "tabs")}.png"))) e.Save(f); main.Children.Remove(line);
            }
            p.Close(); Console.WriteLine("pictures taken");
        }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
    }

    /// The Limit Map draws a dot for each second. However long DataHUD runs, that is never more than the time that was chosen. With app lists, other tabs and other themes in between.
    static void Dots(Action<string, bool> check)
    {
        var p = Open(true); var live = new List<Sample>(); var apps = new List<AppUse> { new("Sample Game", 31, 7.9, 97), new("dwm", 0.4, 0.2, 2.1), new("svchost", 0.4, 0.9, 0, 80) }; var r = new Random(5);
        void Second(int n) { for (int i = 0; i < n; i++) live.Add(new Sample { HwinfoOk = true, InGame = true, CpuTemp = 60, GpuTemp = 60, CpuLoad = 40, GpuLoad = 60 + r.Next(40), CpuCoreMax = 50 + r.Next(40), RamUsed = 18, RamTotal = 32, Fps = 100, FpsLow = 80, FrameMs = 10 }); p.Update(live[^1], new(Level.Good, "Fine", ""), live, new List<Raw>()); if (p.Sees(3)) p.ShowApps(apps, live[^1]); }
        int Accent() => Theme.InUse.First(x => x.Slot == "Accent").Users;
        Second(20); p.SetView(View.Inspect); Settle(p); p.ScrollTo("Game"); Second(1); ScrollTests.Wait(100); Second(1); p.UpdateLayout(); ScrollTests.Wait(100); p.SetView(View.Look); Settle(p); int was = Accent(), most = 0; // the map now holds the history itself
        for (int i = 0; i < 60; i++) { Second(15); p.PressWay(i % 2 == 1); if (i % 2 == 0) p.Select(new[] { 0, 1, 2, 6, 3, 4 }[i / 2 % 6]); if (i % 6 == 0) Theme.Use(i % 12 == 0 ? "Light" : "Graphite"); ScrollTests.Wait(i % 4 == 0 ? 150 : 20); most = Math.Max(most, Accent()); }
        check($"way: after {live.Count} seconds the Limit Map has no more dots than fit its {Reach.Seconds}: {was} users at first, {most} at most", live.Count > 900 && most <= was + Reach.Seconds + 10); p.Close(); Theme.Use("Graphite");
    }

    static int Listening()
    {
        var media = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext")!; var here = media.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { System.Windows.Threading.Dispatcher.CurrentDispatcher });
        return media.GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Where(f => f.FieldType == typeof(EventHandler)).Sum(f => (f.GetValue(here) as EventHandler)?.GetInvocationList().Length ?? 0);
    }
    static int Told(Signal s) { GC.Collect(); return ((System.Collections.IEnumerable)typeof(Signal).GetField("_who", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(s)!).Cast<WeakReference<object>>().Count(w => w.TryGetTarget(out _)); }
    static double Mb(bool all) { for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } using var me = System.Diagnostics.Process.GetCurrentProcess(); return (all ? me.PrivateMemorySize64 : GC.GetTotalMemory(true)) / 1048576.0; }

    /// 200 switches with readings, themes and other views in between leave nothing behind.
    static void Often(Action<string, bool> check)
    {
        var p = Open(true); (int Parts, int Frames, int Themed, Dictionary<string, int> Users, double Managed, double All) Look() { p.SetView(View.Look); Go(p, true); p.ScrollTo("Now"); Theme.Use("Graphite"); Settle(p); ScrollTests.Wait(300); return (p.PartsNow, Listening(), Told(Theme.Changed), Theme.InUse.ToDictionary(x => x.Slot, x => x.Users), Mb(false), Mb(true)); }
        void Round(int i) { p.PressWay(i % 2 == 1); if (i % 3 == 0) Theme.Use(new[] { "Aurora", "Light", "Sapphire", "Graphite", "Lava" }[i / 3 % 5]); ScrollTests.Tell(p); ScrollTests.Wait(i % 5 == 0 ? 160 : 15); if (i % 7 == 0) p.SetView(new[] { View.Inspect, View.Glance, View.Look }[i / 7 % 3]); if (i % 11 == 0) ScrollTests.Tell(p); }
        for (int i = 0; i < 30; i++) Round(i); var was = Look(); for (int i = 0; i < 50; i++) Round(i); var mid = Look(); for (int i = 0; i < 150; i++) Round(i); var now = Look();
        Console.WriteLine($"way: before, after 50, after 200 switches: parts {was.Parts}, {mid.Parts}, {now.Parts}; frame handlers {was.Frames}, {mid.Frames}, {now.Frames}; told of themes {was.Themed}, {mid.Themed}, {now.Themed}; own memory {was.Managed:0.0}, {mid.Managed:0.0}, {now.Managed:0.0} MB; all {was.All:0.0}, {mid.All:0.0}, {now.All:0.0} MB");
        check($"way: no part is left over: {was.Parts}, {now.Parts}", Math.Abs(now.Parts - was.Parts) <= 5); check("way: nor anything that is called for every picture", now.Frames <= was.Frames); check("way: nor anything that is told of a new theme", now.Themed <= was.Themed);
        for (int i = 0; i < 150; i++) Round(i); var last = Look(); int All(Dictionary<string, int> u) => u.Values.Sum(); // a label that turns from bright to dim moves from one color to another
        var more = last.Users.Where(u => u.Value > now.Users[u.Key] + 5).Select(u => $"{u.Key} {now.Users[u.Key]} to {u.Value}").ToList(); check($"way: the colors have no more users than before: {All(was.Users)}, {All(mid.Users)}, {All(now.Users)}, {All(last.Users)}" + (more.Count == 0 ? "" : ": " + string.Join(", ", more)), All(last.Users) <= All(was.Users) + 5 && more.Count == 0); check($"way: and none has too few: {now.Users.Values.Min()}", now.Users.Values.Min() > Steady.Limit); check($"way: memory stays: {was.Managed:0.0} to {now.Managed:0.0} MB", now.Managed < was.Managed + 3);
        p.Hide(); for (int i = 0; i < 50; i++) p.ChooseWay(i % 2 == 0); double closed = Mb(false); for (int i = 0; i < 50; i++) p.ChooseWay(i % 2 == 0); double after = Mb(false); check($"way: also while the panel is closed: {closed:0.0} to {after:0.0} MB", after < closed + 2);
        var one = new WeakReference(p); p.Close(); p = null!; check("way: a closed panel says nothing more", one.Target is not Panel { IsVisible: true });
    }

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string f = "") => f;
    /// No words people see call one of them old or new. What Settings finds by is left out: nobody sees it.
    static void Words(Action<string, bool> check)
    {
        string root = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Here())!, ".."); var never = new Regex(@"\b(old|new|classic)\s+(tabs?|page|panel|view|layout)\b|Panel with tabs back", RegexOptions.IgnoreCase); var bad = new List<string>();
        foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "src"), "*.cs")) foreach (string line in System.IO.File.ReadLines(f)) { string l = Regex.Replace(Regex.Replace(line, @"Find = ""[^""]*""", ""), @"^\s*//.*|\s// .*$", ""); foreach (Match m in Regex.Matches(l, @"""(?:[^""\\]|\\.)*""")) if (never.IsMatch(m.Value)) bad.Add(System.IO.Path.GetFileName(f) + ": " + m.Value); }
        foreach (string f in new[] { "README.md", "package/read-me.txt" }) foreach (string line in System.IO.File.ReadLines(System.IO.Path.Combine(root, f))) if (never.IsMatch(line)) bad.Add(f + ": " + line); check("way: nobody reads of an old or a new one: " + string.Join("; ", bad), bad.Count == 0);
        var rows = Choices.All(new Does { Set = new Settings() }); foreach (string q in new[] { "scroll", "tabs", "old tabs", "new page", "panel view" }) check($"way: Settings finds it by \"{q}\"", Choices.Search(rows, q).Any(r => r.Id == "Look/Panel View"));
    }
}
