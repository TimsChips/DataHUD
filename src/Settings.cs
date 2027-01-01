using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// What the user chose, kept in settings.json.
public sealed class Settings
{
    public bool Strip { get; set; } = true;
    public bool StripOverGames { get; set; } // from older versions, where off was the standard
    public bool? OverGames { get; set; } // null shows the numbers over games on a PC with one monitor
    public string? GameSpot { get; set; } // of the numbers over full-screen games; null is the usual one
    public string? GameBack { get; set; } // what is behind them there: Dark, None or Custom; null is a faint shade
    public string? GameInk { get; set; } // the custom colors there, #AARRGGBB; null is white
    public string? GameFill { get; set; } // null is the faint shade
    [System.Text.Json.Serialization.JsonIgnore] public bool? Over => Logic.Chosen(OverGames, StripOverGames);
    public bool EveryMonitor { get; set; } = true; // false is only the main one
    public List<string>? OffMonitors { get; set; } // these don't show the numbers; null is none
    public bool StripColors { get; set; } = true;
    public bool DarkInGames { get; set; } // a dark background for the numbers while a game is open
    public Dictionary<string, Logic.Levels>? HeatLevels { get; set; } // null leaves them all automatic
    public Layout? Layout { get; set; } // null is the standard layout
    public string? StripText { get; set; } // null follows the taskbar
    public bool TaskbarApp { get; set; } // a taskbar button like other apps have
    public int WindowsParts { get; set; } // which cards of the Apps tab show what Windows consists of
    public string? StripStyle { get; set; } // Grouped, Line or Bare (called Compact); null is stacked
    public string? StripSpacing { get; set; } // Tight or Roomy; null is normal
    public string? Position { get; set; } // of the numbers; null is by the clock
    public Dictionary<string, string>? Positions { get; set; } // of the numbers on monitors where they were dragged; null is none
    /// Where the numbers are on this monitor.
    public Spot SpotOn(string monitor) => Spot.Read(Positions != null && Positions.TryGetValue(monitor, out var own) ? own : Position);
    public string? Opens { get; set; } // where the panel opens; null is the right corner
    public string? Theme { get; set; } // null is the first one
    public string? View { get; set; } // how much the panel shows; null is Look
    public int? Seconds { get; set; } // how far back the charts go; null is 5 minutes
    public bool CuteFaces { get; set; }
    public string? WarningColors { get; set; } // null is the standard ones
    public int? TextSize { get; set; } // in percent; null is standard
    public int? Opacity { get; set; } // of the panel, in percent; null is solid
    public bool? Fahrenheit { get; set; } // Celsius until someone picks
    public bool AlertHot { get; set; } = true; // a Windows notification when something overheats
    public bool FpsAlways { get; set; } // not used anymore, FPS shows only in games. Kept, so an older version still finds it
    public bool CheckUpdates { get; set; } = true; // look for newer versions at start and once a day
    public string? SkipVersion { get; set; } // of HWiNFO64
    public string? SkipStats { get; set; } // of DataHUD
    public bool Ping { get; set; } = true;
    public bool GroupApps { get; set; } = true; // one row per app in the process lists
    public bool Links { get; set; } = true; // not used anymore, the links always show. Kept, so an older version still finds it
    public string? SensorTest { get; set; } // the comparison with HWiNFO64, see SensorTest.cs; null is not asked yet
    public bool GameHistory { get; set; } = true; // save the numbers of each game
    public List<string>? NeverSave { get; set; } // games left out of it; null is none
    public List<string>? HiddenFacts { get; set; } // facts about the parts, under a game, that were hidden; null is none
    public List<Bios.Start>? Starts { get; set; } // how long the motherboard took at the last few starts, see Bios.cs
    public List<string>? Readings { get; set; } // which ones this PC has given, see Given.cs; null until that is known
    public bool Blur { get; set; }
    public bool OldTabs { get; set; } // the panel with tabs instead of the one page
    public bool CardsCarried { get; set; } // cards hidden on the tabs were switched off on the page too. Only once, so turning them on again lasts
    public List<string>? GameBarHelp { get; set; } // which notes about Game Bar were seen, see GameHelp.cs; null is none
    public DateTime? TourDay { get; set; } // when the tour was last taken; the sharing question waits for another day. null is never
    public List<Pinned>? Windows { get; set; } // left open; null is none
    public WidgetSets? Widgets { get; set; } // null is none
    /// What a newer version added stays in the file when an older one is run for a while.
    [System.Text.Json.Serialization.JsonExtensionData] public Dictionary<string, System.Text.Json.JsonElement>? Other { get; set; }
    string _file = "";

    public static Settings Load(string file)
    {
        var s = Read(file);
        if (s != null) try { System.IO.File.Copy(file, file + ".bak", true); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        s ??= Read(file + ".bak") ?? new(); s._file = file; // a damaged file falls back to the one from the last good start
        s.Layout?.Mend(); s.Windows?.RemoveAll(w => w is not { View: not null }); s.Widgets?.Mend(); if (s.HeatLevels != null) foreach (var k in s.HeatLevels.Where(l => l.Value == null).Select(l => l.Key).ToList()) s.HeatLevels.Remove(k);
        return s;
    }
    static Settings? Read(string file)
    {
        try
        {
            string text; for (int i = 0; ; i++) try { text = System.IO.File.ReadAllText(file); break; } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException && i < 5 && System.IO.File.Exists(file)) { System.Threading.Thread.Sleep(200); } // in use, for example by a backup: an older copy or fresh settings would be saved over it
            try { return System.Text.Json.JsonSerializer.Deserialize<Settings>(text); } catch (System.Text.Json.JsonException) { return OneByOne(text); }
        }
        catch (Exception e) when (e is System.IO.IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { return null; }
    }
    /// One setting that can't be read, such as one that changed its kind between versions, costs only itself and not all the others.
    static Settings OneByOne(string text)
    {
        using var all = System.Text.Json.JsonDocument.Parse(text); if (all.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) throw new System.Text.Json.JsonException();
        var s = new Settings(); var known = typeof(Settings).GetProperties().Where(p => p.CanWrite && p.Name != nameof(Other)).ToDictionary(p => p.Name);
        foreach (var one in all.RootElement.EnumerateObject())
            if (known.TryGetValue(one.Name, out var p)) try { p.SetValue(s, System.Text.Json.JsonSerializer.Deserialize(one.Value.GetRawText(), p.PropertyType)); } catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException) { }
            else (s.Other ??= new())[one.Name] = one.Value.Clone();
        return s;
    }
    public void Save()
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_file)!);
            // Written next to it first, so losing power halfway can't wipe the settings.
            System.IO.File.WriteAllText(_file + ".new", System.Text.Json.JsonSerializer.Serialize(this)); System.IO.File.Move(_file + ".new", _file, true);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
    }
}
