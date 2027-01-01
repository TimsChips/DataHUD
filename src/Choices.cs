using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// The sections of the Settings page.
public enum Topic { Numbers, Games, Look, Heat, Fun, App }

/// One button of a row. Id is what is saved, "" for the usual one. Full is its name in words when the button only shows a sign.
public sealed record Option(string Id, string Name, string Tip = "", bool On = true, string? Full = null) { public string Words => Full ?? Name; }

/// A row of the Settings page: a short name, an explanation to point at, and words people may search for.
public abstract class Row
{
    public required Topic In { get; init; } public required string Name { get; init; }
    public string Tip { get; init; } = ""; public string Find { get; init; } = "";
    /// Whether it makes sense on this PC right now.
    public Func<bool> When { get; init; } = () => true;
    /// Small gray words beside the buttons, such as the version.
    public Func<string>? Note { get; init; }
    /// A plain button after the choices.
    public Option? More { get; init; } public Action? Press { get; init; } public Func<bool>? MoreWhen { get; init; }
    public string Id => In + "/" + Name;
    /// Everything that can be read in it, for the search.
    public virtual IEnumerable<string> Words => new[] { Name, Find, More?.Name ?? "" };
}
/// On or off.
public sealed class SwitchRow : Row { public required Func<bool> Now { get; init; } public required Action<bool> Set { get; init; } }
/// One of a few, or several of them with Many. See shows one while it is pointed at, and null puts the chosen one back.
public sealed class PickRow : Row
{
    public required Func<IReadOnlyList<Option>> Options { get; init; } public required Func<string, bool> Is { get; init; } public required Action<string> Take { get; init; }
    public Action<string?>? See { get; init; } public bool Many { get; init; }
    public override IEnumerable<string> Words => base.Words.Concat(Options().Select(o => o.Words));
}
/// Buttons that do something.
public sealed class PressRow : Row
{
    public required Func<IReadOnlyList<(Option Button, Action Go)>> Buttons { get; init; }
    public override IEnumerable<string> Words => base.Words.Concat(Buttons().Select(b => b.Button.Name));
}
/// Something the panel draws itself: a picture, a slider, a table. Tall ones stand under their name.
public sealed class OwnRow : Row { public bool Tall { get; init; } = true; }

/// What the page can do beyond writing down a choice. Program fills it in; without that, as in the checks, nothing happens but the choice itself.
public sealed class Does
{
    public required Settings Set { get; init; }
    public Action Save { get; init; } = () => { };
    /// The strip follows Strip, EveryMonitor and OffMonitors.
    public Action Monitors { get; init; } = () => { };
    public Action<bool> Hidden { get; init; } = _ => { };
    /// Every monitor with a taskbar, in the order people see them, and whether one has none.
    public Func<IReadOnlyList<(string Id, string Name, string About)>> Screens { get; init; } = () => Array.Empty<(string, string, string)>();
    public Func<bool> Missing { get; init; } = () => false;
    /// Shows a style and spacing on the taskbar, without choosing it.
    public Action<string?, string?> Try { get; init; } = (_, _) => { };
    public Func<string> Ink { get; init; } = () => ""; public Action<string> PickInk { get; init; } = _ => { }; public Action AskInk { get; init; } = () => { };
    public Action<bool> Colors { get; init; } = _ => { }; public Action<bool> DarkInGames { get; init; } = _ => { };
    public Action BringBack { get; init; } = () => { };
    public Func<bool> OverNow { get; init; } = () => false;
    /// The strip follows OverGames, GameSpot and GameBack. With true it also shows for a few seconds how that looks.
    public Action<bool> InGames { get; init; } = _ => { }; public Action CustomLook { get; init; } = () => { };
    public Action<bool> Ping { get; init; } = _ => { }; public Action<bool> Keep { get; init; } = _ => { };
    public Action ManageGames { get; init; } = () => { }; public Action OpenFolder { get; init; } = () => { };
    public Action<int> TextSize { get; init; } = _ => { }; public Action<bool> Cute { get; init; } = _ => { }; public Action EditCards { get; init; } = () => { };
    public Action<bool> Fahrenheit { get; init; } = _ => { };
    /// Scroll or tabs, at once.
    public Action<bool> Way { get; init; } = _ => { };
    public Action<string?> Opens { get; init; } = _ => { };
    public Func<bool> Starts { get; init; } = () => false; public Action<bool> Start { get; init; } = _ => { };
    public Action<bool> TaskbarIcon { get; init; } = _ => { }; public Func<bool> Desktop { get; init; } = () => false; public Action<bool> DesktopIcon { get; init; } = _ => { };
    public Func<bool> OwnSensors { get; init; } = () => false; public Action UseSensors { get; init; } = () => { }; public Action TestSensors { get; init; } = () => { };
    public Func<bool> CanShare { get; init; } = () => true; public Func<bool> Sharing { get; init; } = () => false; public Action<bool> Share { get; init; } = _ => { }; public Action ShowSent { get; init; } = () => { };
    public string Version { get; init; } = ""; public Action Updates { get; init; } = () => { }; public Action Lite { get; init; } = () => { }; public Action Tour { get; init; } = () => { };
    /// Whether DataHUD's widget for Game Bar is on this PC, and the steps to pin it.
    public Func<bool> HasWidget { get; init; } = () => true; public Action WidgetHelp { get; init; } = () => { };
    /// Shows on the taskbar what a warning looks like, without a real one. Null ends it.
    public Action<Level?> Demo { get; init; } = _ => { };
    public Func<(string Name, bool On)> ResetSays { get; init; } = () => ("Reset", true); public Action Reset { get; init; } = () => { };
}

/// Every row of the Settings page, in order.
public static class Choices
{
    public static readonly (Topic In, string Glyph, string Tip)[] Parts =
    {
        (Topic.Numbers, "\uE90E", "Which numbers show on the taskbar, where, and how they look."), (Topic.Games, "\uE7FC", "What the numbers do in a game, and which games are saved."), (Topic.Look, "\uE790", "Colors, text size and cards."),
        (Topic.Heat, "\uE9CA", "What counts as warm and too hot, and when to warn you."), (Topic.Fun, "\uE76E", "Not useful at all."), (Topic.App, "\uE713", "Starting, icons, sensors, sharing and updates."),
    };

    /// A corner or an edge as an arrow, so all of them fit on one line.
    public static string Arrow(Spot at) => (at.X, at.Y) switch { (0, 0) => "↖", (0.5, 0) => "↑", (1, 0) => "↗", (0, 1) => "↙", (0.5, 1) => "↓", _ => "↘" };
    static string? Or(string id) => id == "" ? null : id;

    public static List<Row> All(Does d)
    {
        var s = d.Set; void Saved(Action change) { change(); d.Save(); }
        return new()
        {
            // ---- the numbers on the taskbar ----
            new PickRow
            {
                In = Topic.Numbers, Name = "Show", Tip = "Whether the numbers are on your taskbar. The DataHUD icon by the clock always stays.", Find = "hide everywhere until point them taskbar strip visible numbers glow",
                Options = () => new Option[] { new("on", "Always"), new("hover", "On Hover", "Hides them until you point at them. Leaves a soft glow in their place, like the small arrow beside the numbers does."), new("off", "Off", "Hides them everywhere. They come back where they were.") },
                Is = x => x == (!s.Strip ? "off" : s.Blur ? "hover" : "on"), Take = x => { if (x != "off") { s.Blur = x == "hover"; d.Hidden(s.Blur); } s.Strip = x != "off"; d.Monitors(); d.Save(); }
            },
            new PickRow
            {
                In = Topic.Numbers, Name = "Monitors", Tip = "Tick each monitor that should show the numbers.", Find = "screen display second hide", Many = true, When = () => d.Screens().Count > 1 || d.Missing(),
                Options = () => d.Screens().Select(m => new Option(m.Id, m.Name, m.About)).ToList(), Is = x => s.Strip && Logic.ShowOn(d.Screens().Select(m => m.Id).ToList(), s.EveryMonitor, (ICollection<string>?)s.OffMonitors ?? Array.Empty<string>()).Contains(x),
                Take = x => { var (show, off) = Logic.PickMonitor(d.Screens().Select(m => m.Id).ToList(), s.Strip, s.EveryMonitor, (ICollection<string>?)s.OffMonitors ?? Array.Empty<string>(), x); s.Strip = show; s.EveryMonitor = true; s.OffMonitors = off.Count > 0 ? off : null; d.Monitors(); d.Save(); },
                More = new("missing", "Missing a Monitor?", "The numbers need a taskbar there. This opens Windows Settings: under Taskbar Behaviors, turn on Show My Taskbar on All Displays."), MoreWhen = d.Missing, Press = () => Go("ms-settings:taskbar")
            },
            new OwnRow { In = Topic.Numbers, Name = "Readings", Tip = "The numbers on your Windows taskbar. Click to show or hide, drag to reorder.", Find = "choose add taskbar cpu gpu ram fps ping temperature load slowest vram video memory drive download voltage fan names rename order strip" },
            new PickRow
            {
                In = Topic.Numbers, Name = "Style", Tip = "How the numbers are laid out. Point at one to see it on your taskbar.", Find = "taskbar style layout stacked compact",
                Options = () => Strip.Styles.Select(x => new Option(x.Id ?? "", x.Name, x.Tip)).ToList(), Is = x => Or(x) == Strip.Known(s.StripStyle), Take = x => { Saved(() => s.StripStyle = Or(x)); d.Try(s.StripStyle, s.StripSpacing); }, See = x => d.Try(x == null ? s.StripStyle : Or(x), s.StripSpacing)
            },
            new PickRow
            {
                In = Topic.Numbers, Name = "Spacing", Tip = "The room between the numbers. Point at one to see it on your taskbar.", Find = "taskbar gap wide narrow",
                Options = () => Strip.Spaces.Select(x => new Option(x.Id ?? "", x.Name)).ToList(), Is = x => Or(x) == Strip.Known(s.StripSpacing, true), Take = x => { Saved(() => s.StripSpacing = Or(x)); d.Try(s.StripStyle, s.StripSpacing); }, See = x => d.Try(s.StripStyle, x == null ? s.StripSpacing : Or(x))
            },
            new OwnRow { In = Topic.Numbers, Name = "Position", Tip = "Click a spot, or drag the numbers there yourself. They work anywhere on the taskbar or the screen. A click here moves them on every monitor, a drag only on that one.", Find = "place spot where move corner clock left right top bottom center" },
            new PickRow
            {
                In = Topic.Numbers, Name = "Text Color", Tip = "Automatic picks light or dark text to suit your taskbar.", Find = "colour white black font ink",
                Options = () => { string c = d.Ink(); bool own = c is not ("" or "#FFFFFF" or "#000000"); return new Option[] { new("", "Automatic"), new("#FFFFFF", "White"), new("#000000", "Black"), new("?", own ? "Color " + c : "Pick a Color") }; },
                Is = x => x == "?" ? d.Ink() is not ("" or "#FFFFFF" or "#000000") : x == d.Ink(), Take = x => { if (x == "?") d.AskInk(); else d.PickInk(x); }
            },
            new SwitchRow { In = Topic.Numbers, Name = "Warning Colors", Tip = "Colors a number on the taskbar when it is warm or too hot.", Find = "red yellow orange hot colour", Now = () => s.StripColors, Set = x => { Saved(() => s.StripColors = x); d.Colors(x); } },
            new PressRow { In = Topic.Numbers, Name = "Lost the Numbers?", Tip = "Shows them by the clock again, on every monitor you ticked.", Find = "gone missing find reset", Buttons = () => new (Option, Action)[] { (new("back", "Bring Back"), d.BringBack) } },

            // ---- games ----
            new SwitchRow
            {
                In = Topic.Games, Name = "Over Full-Screen Games", Tip = "Until you choose, this is on for a PC with one monitor.\nA few games cover the numbers anyway. Borderless or windowed full screen in the game's settings helps.", Find = "fullscreen overlay on top borderless",
                Now = d.OverNow, Set = x => { Saved(() => s.OverGames = x); d.InGames(false); }
            },
            new PickRow
            {
                In = Topic.Games, Name = "Spot in Games", Tip = "For full-screen games only. Shows you for a few seconds.\nIn a game, you can also drag them anywhere.", Find = "fullscreen corner position place where overlay",
                Options = () => Spot.Named.Where(n => !n.At.OnBar).Select(n => new Option(n.At.Write(), Arrow(n.At), n.Name, Full: n.Name)).Prepend(new("", "Usual", "Same as Usual: where the numbers are on that monitor anyway.")).ToList(),
                Is = x => x == (s.GameSpot ?? ""), Take = x => { Saved(() => { s.GameSpot = Or(x); s.OverGames = true; }); d.InGames(true); }
            },
            new PickRow
            {
                In = Topic.Games, Name = "Background in Games", Tip = "What is behind the numbers. For full-screen games only. Shows you for a few seconds.", Find = "fullscreen shade transparent see-through colour custom color",
                Options = () => new Option[] { new("Dark", "Dark"), new("", "Faint"), new("None", "None"), new("Custom", "Custom…", "Pick your own colors for the text and the background, and how see-through they are.") },
                Is = x => x == (s.GameBack ?? ""), Take = x => { Saved(() => { s.GameBack = Or(x); s.OverGames = true; }); if (x == "Custom") { d.InGames(false); d.CustomLook(); } else d.InGames(true); }
            },
            new SwitchRow { In = Topic.Games, Name = "Dark on Taskbar", Tip = "Gives the numbers a dark background while a game is open. It goes away when you close the game.", Find = "background", Now = () => s.DarkInGames, Set = x => { Saved(() => s.DarkInGames = x); d.DarkInGames(x); } },
            new SwitchRow
            {
                In = Topic.Games, Name = "Ping", Tip = "In a game, the taskbar shows the ping to the game's own server.\nIf a game's ping can't be read, as in Valorant and many other shooters, it says how your internet is doing instead: Stable, Slow, Spikes, Drops or Offline.\nWhile pings get lost or jump around, it says PING LOSS or PING SPIKES.",
                Find = "internet network lag latency connection server", Now = () => s.Ping, Set = x => { Saved(() => s.Ping = x); d.Ping(x); }
            },
            new SwitchRow
            {
                In = Topic.Games, Name = "Save Game History", Tip = "Saves FPS, temperatures, playing time and the models of your parts for each game on this PC, for Past Games. Other apps that work your PC hard are saved there too, under Heavy Apps.\nOnly numbers: no video, sound or screenshots. Turning it off keeps what is already saved.",
                Find = "sessions record log heavy apps", Now = () => s.GameHistory, Set = x => { Saved(() => s.GameHistory = x); d.Keep(x); }
            },
            new PressRow
            {
                In = Topic.Games, Name = "Saved Games", Tip = "Choose which games are saved, and delete what was saved.", Find = "never save this game history sessions delete forget files folder",
                Buttons = () => new (Option, Action)[] { (new("manage", "Manage", "Lists every game, also the one you are playing. Untick one to never save it."), d.ManageGames), (new("folder", "Open Folder", "Your game history, and taskbar.txt, which says where your taskbars and the numbers are."), d.OpenFolder) }
            },
            new PressRow { In = Topic.Games, Name = "Numbers in Fullscreen", Tip = "In true Fullscreen, Windows only lets Game Bar show something over the game. DataHUD's widget puts the numbers there.", Find = "game bar widget pin help hidden missing win+g xbox", When = d.HasWidget, Buttons = () => new (Option, Action)[] { (new("how", "Show Me How"), d.WidgetHelp) } },

            // ---- how it looks ----
            new OwnRow { In = Topic.Look, Name = "Theme", Tip = "Click a theme to use it. Until you do, DataHUD is dark or light like Windows.", Find = "color colour dark light mode background animated moving birthstone " + string.Join(' ', Theme.All.Select(t => t.Name)) },
            new OwnRow { In = Topic.Look, Name = "Opacity", Tall = false, Tip = "How see-through this panel is. The numbers on the taskbar stay as they are.", Find = "transparent transparency see-through solid" },
            new PickRow { In = Topic.Look, Name = "Panel View", Tip = "Scroll shows everything on one page, Tabs one subject at a time. The same two buttons are at the bottom of the panel.", Find = "scrolling page tab old tabs new page classic", Options = () => new Option[] { new("scroll", "Scroll"), new("tabs", "Tabs") }, Is = x => x == (s.OldTabs ? "tabs" : "scroll"), Take = x => { Saved(() => s.OldTabs = x == "tabs"); d.Way(x == "scroll"); } },
            new PickRow { In = Topic.Look, Name = "Text Size", Tip = "Changes this panel and the numbers on the taskbar.", Find = "font bigger larger small read accessibility zoom scale", Options = () => Logic.TextSizes.Select(t => new Option(t.size.ToString(), t.name)).ToList(), Is = x => x == Logic.TextSize(s.TextSize).ToString(), Take = x => { int v = int.Parse(x); Saved(() => s.TextSize = v == 100 ? null : v); d.TextSize(v); } },
            new OwnRow { In = Topic.Look, Name = "Warning Palette", Tip = "Colors for good, warm, hot and too hot, for people who see colors differently. Each also has a shape of its own.", Find = "color blind colorblind colour accessibility contrast deuteranopia protanopia tritanopia " + string.Join(' ', WarnColors.Sets.Select(w => w.Name)) },
            new SwitchRow { In = Topic.Look, Name = "Cute Faces", Tip = "A small face on the dot in this panel. Birthstones also get a little gem, sparkles and rounder cards.", Find = "smile gem", Now = () => s.CuteFaces, Set = x => { Saved(() => s.CuteFaces = x); d.Cute(x); } },
            new PressRow { In = Topic.Look, Name = "Edit Cards", Tip = "Move, hide and edit the cards. The pencil at the top of the panel does the same.", Find = "customize layout arrange pencil move hide tab panel", Buttons = () => new (Option, Action)[] { (new("edit", "Edit"), d.EditCards) } },

            // ---- heat ----
            new PickRow { In = Topic.Heat, Name = "Unit", Tip = "Everywhere in DataHUD.", Find = "celsius fahrenheit degrees temperature", Options = () => new Option[] { new("C", "°C", "Celsius, everywhere in DataHUD."), new("F", "°F", "Fahrenheit, everywhere in DataHUD.") }, Is = x => x == (Degrees.F ? "F" : "C"), Take = x => { Saved(() => s.Fahrenheit = x == "F"); d.Fahrenheit(x == "F"); } },
            new SwitchRow { In = Topic.Heat, Name = "Overheating Alert", Tip = "A Windows notification when something stays too hot for 10 seconds. At most one every 5 minutes.", Find = "notification pop-up popup warning message sound", Now = () => s.AlertHot, Set = x => Saved(() => s.AlertHot = x) },
            new OwnRow { In = Topic.Heat, Name = "Heat Levels", Tip = "Where colors and warnings change.", Find = "temperature limit warm hot too hot threshold cpu gpu ram drive motherboard " + string.Join(' ', Logic.LevelNames) },
            new OwnRow { In = Topic.Heat, Name = "Reset Readings", Tall = false, Tip = "Starts peaks, charts, ping stats and the lowest, average and highest on All Data fresh from now. Your layout and game history stay.", Find = "peak highest clear start over fresh" },

            // ---- fun ----
            new OwnRow { In = Topic.Fun, Name = "Fun", Tip = "Crumbs collect while DataHUD runs, and bring out a hamster and others who run across this panel. None of it is useful, and it never costs anything.", Find = string.Join(' ', Fun.All.Select(a => a.Name)) + " critters crumbs animals pets eyes" },

            // ---- the app itself ----
            new PickRow { In = Topic.App, Name = "Panel Opens", Tip = "In a corner of the monitor you click on, or right by the numbers.", Find = "where the panel opens corner position left right", Options = () => Logic.Corners.Select(c => new Option(c.Id ?? "", c.Name)).ToList(), Is = x => x == (s.Opens ?? ""), Take = x => { Saved(() => s.Opens = Or(x)); d.Opens(s.Opens); } },
            new SwitchRow { In = Topic.App, Name = "Start with Windows", Tip = "Opens DataHUD when you sign in.", Find = "startup autostart boot login", Now = d.Starts, Set = d.Start },
            new PickRow
            {
                In = Topic.App, Name = "Icons", Many = true, Tip = "Click an icon to open or close this panel. Ctrl+Alt+S works everywhere too, also in a game.", Find = "shortcut show app icon on taskbar desktop button",
                Options = () => new Option[] { new("taskbar", "Taskbar", "Puts DataHUD on the taskbar like your other apps, such as File Explorer. Click it to open or close the panel."), new("desktop", "Desktop", "Puts a DataHUD icon on your desktop. It opens and closes the panel.") },
                Is = x => x == "taskbar" ? s.TaskbarApp : d.Desktop(), Take = x => { if (x == "taskbar") { Saved(() => s.TaskbarApp = !s.TaskbarApp); d.TaskbarIcon(s.TaskbarApp); } else d.DesktopIcon(!d.Desktop()); }
            },
            new PickRow
            {
                In = Topic.App, Name = "Sensors", Many = true, Tip = "Where CPU temperature, power and FPS come from.", Find = "hwinfo hwinfo64 datahud sensors own test driver pawnio",
                Options = () => new Option[] { new("own", "Work without HWiNFO64", "Adds DataHUD Sensors, a small helper that reads CPU temperature, power and FPS.\nFans, RAM and motherboard temperatures only come from HWiNFO64.") }, Is = _ => d.OwnSensors(), Take = _ => d.UseSensors(),
                More = new("test", "Test", "Test DataHUD's Own Sensors: compares them with HWiNFO64 on this PC for ten minutes. You see the result first, and nothing is sent."), Press = d.TestSensors
            },
            new SwitchRow { In = Topic.App, Name = "Share Results", Tip = "Sends your game stats and PC parts now and then, never your name or files.\nTurning it off deletes what wasn't sent yet.", Find = "privacy data report send telemetry", When = d.CanShare, Now = d.Sharing, Set = d.Share },
            new PressRow { In = Topic.App, Name = "What's Sent?", Tip = "The next report word for word, or an example.", Find = "privacy data report share telemetry", When = d.CanShare, Buttons = () => new (Option, Action)[] { (new("show", "Show"), d.ShowSent) } },
            new SwitchRow { In = Topic.App, Name = "Automatic Updates Check", Tip = "Looks for a new version at the start and once a day. Nothing installs without a click from you.", Find = "check for updates at start", Now = () => s.CheckUpdates, Set = x => Saved(() => s.CheckUpdates = x) },
            new PressRow { In = Topic.App, Name = "Check for Updates", Tip = "Looks for the newest DataHUD and HWiNFO64.", Find = "version new upgrade about", Note = () => d.Version, Buttons = () => new (Option, Action)[] { (new("check", "Check Now"), d.Updates) } },
            new PressRow { In = Topic.App, Name = "Switch to Lite", Tip = "Switches right away. Lite is the small version: the numbers and one card, in about 20 MB of memory.\nYour settings and game history stay, and Lite's menu switches back.", Find = "datahud lite small memory", Buttons = () => new (Option, Action)[] { (new("lite", "Switch"), d.Lite) } },
            new PressRow { In = Topic.App, Name = "Tour", Tip = "Three short steps. You can undo everything it changed.", Find = "tutorial help introduction guide how", Buttons = () => new (Option, Action)[] { (new("tour", "Start"), d.Tour) } },
            new PressRow { In = Topic.App, Name = "Reset Layout", Tip = "Puts the cards, taskbar numbers and heat levels back to how they came. Your theme, readings and game history stay.", Find = "default standard undo start over", Buttons = () => { var (name, on) = d.ResetSays(); return new (Option, Action)[] { (new("reset", name, "", on), d.Reset) }; } },
        };
    }

    static void Go(string page) => Panel.Go(page);

    /// Words that say nothing about which row is meant, unless nothing else was typed.
    static readonly HashSet<string> Small = new(StringComparer.OrdinalIgnoreCase) { "a", "an", "the", "in", "on", "at", "to", "of", "for", "is", "my", "i", "how", "do", "can", "set", "show", "change", "turn", "only" };
    /// The rows that hold every word that was typed, best first: in the name, then in the choices, then in the other words. Rows that make no sense here are left out.
    public static List<Row> Search(IEnumerable<Row> rows, string text)
    {
        var words = text.Replace("'s", "").Replace("’s", "").Split(new[] { ' ', ',', '.', '?', '…' }, StringSplitOptions.RemoveEmptyEntries); if (words.Any(w => !Small.Contains(w))) words = words.Where(w => !Small.Contains(w)).ToArray(); if (words.Length == 0) return new();
        static bool Has(string s, string w) => s.Contains(w, StringComparison.OrdinalIgnoreCase);
        return rows.Where(r => r.When()).Select(r =>
        {
            string all = string.Join(' ', r.Words) + " " + r.In; bool hit = words.All(w => Has(all, w)), tip = !hit && words.All(w => Has(all + " " + r.Tip, w));
            return (r, rank: words.All(w => Has(r.Name, w)) ? 0 : hit ? 1 : tip ? 2 : 9);
        }).Where(x => x.rank < 9).OrderBy(x => x.rank).Select(x => x.r).ToList();
    }
}
