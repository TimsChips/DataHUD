using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace DataHUD;

/// The right-click menu, and what each row of Settings does in the running app. The menu holds only what people do often; every choice is in Settings.
public static partial class Program
{
    static void BuildTray(System.Windows.Application app)
    {
        _tray = new Forms.NotifyIcon { Text = "DataHUD", ContextMenuStrip = new DarkMenu() };
        SetIcon(Level.Good); _tray.Visible = true; _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Toggle(true); };
        var menu = _tray.ContextMenuStrip; var items = menu.Items; void Line() => items.Add(new Forms.ToolStripSeparator());

        items.Add(DarkMenu.Item("Open DataHUD", "\uE9D9", () => Toggle(true), "Ctrl+Alt+S"));
        var settings = DarkMenu.Item("Settings", "\uE713", () => ShowSettings(Topic.Numbers)); settings.ToolTipText = "Everything you can change, with a search box."; items.Add(settings);
        var windows = DarkMenu.Sub("Extra Windows", "\uE8A7"); windows.DropDownItems.Add(new Forms.ToolStripMenuItem("New Window") { Enabled = false }); items.Add(windows); // filled each time the menu opens
        windows.DropDown.Closing += (_, e) => { if (_ticked && e.CloseReason == Forms.ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; _ticked = false; }; // only a tick: the list stays
        Line();
        var rec = DarkMenu.Item("Save This Game", "\uE81C", () => { if (_log.Saving) { _log.Skip(); return; }
            string game = _log.Current?.App ?? _lastApp; if (game == "") return; _log.SetNever(game, false); if (_log.Current == null) _log.Begin(game, DateTime.Now); }); items.Add(rec);
        var hide = DarkMenu.Item("Hide Numbers", "\uE890", () => { _set.Strip = !_set.Strip; ShowMonitors(); }); items.Add(hide);
        Line();
        items.Add(DarkMenu.Item("Exit", "\uE7E8", () => Leave(app)));
        menu.Opening += (_, _) =>
        {
            FillWindows(windows); hide.Text = _set.Strip ? "Hide Numbers" : "Show Numbers"; hide.ToolTipText = _set.Strip ? "Takes them off the taskbar. The DataHUD icon by the clock brings them back." : "Puts them back where they were.";
            bool on = _set.GameHistory, now = _log.Saving; string game = _log.Current?.App ?? _lastApp; rec.Text = !on ? "Game History is Off" : now ? "Stop Saving This Game" : "Save This Game"; rec.Enabled = on && game != "";
            rec.ToolTipText = !on ? "Turn on Save Game History in Settings, Games, to save the numbers of your games." : game == "" ? "No game is open." : now ? $"{game} then leaves nothing in your game history this time. Its earlier games stay. To never save it, choose Settings, Games, Saved Games." : $"Adds the numbers of {game}, such as FPS and temperatures, to your game history. No video or screenshots.";
        };

        _panel.Can = Wire(); _log.KeepAsked += x => { _set.GameHistory = x; _set.Save(); KeepGames(x); };
        _panel.Opens = _set.Opens; if (!_shotMode) AppButton(app, _set.TaskbarApp);
        Panel.MenuAsked += p => p.Hold(menu);
    }

    /// From Setup's last page or from Settings, never by itself.
    static void TakeTour() { Panel.TourDay = _set.TourDay = DateTime.Today; _set.Save(); _panel.StartTour(); OpenPanel(); }
    static void OpenPanel() { if (!_panel.IsVisible) Toggle(true); }
    /// First the page, then the panel, so it opens with the page in it.
    static void ShowSettings(Topic at, string? row = null) { _panel.OpenSettings(at, row); OpenPanel(); }
    /// Puts the choice of monitors to work.
    static void ShowMonitors() { _set.Save(); if (_strip == null) return; _strip.On(_set.EveryMonitor, _set.OffMonitors); _strip.Wanted = _set.Strip; }
    static void KeepGames(bool on) { _log.Keep = on; foreach (var w in Panel.Active) if (w.Sees(4)) w.ShowSessions(_log); }
    /// Also from Setup's last page.
    static void TaskbarIcon(bool on) { _set.TaskbarApp = on; _set.Save(); AppButton(System.Windows.Application.Current, on); }

    static Does Wire()
    {
        List<(string Id, string Name, string About)> Screens()
        {
            var all = Strips.Monitors(); var places = all.Select(m => m.Screen.Bounds).ToList(); var names = Logic.MonitorNames(places);
            return Logic.MonitorOrder(places).Select(i => (all[i].Id, names[i], $"{places[i].Width} × {places[i].Height}{(all[i].Screen.Primary ? ", your main monitor" : "")}. Tick each monitor that should show the numbers.")).ToList();
        }
        return new()
        {
            Set = _set, Save = _set.Save, Monitors = ShowMonitors, Hidden = on => _strip?.SetHidden(on), Screens = Screens, Missing = () => Strips.Monitors().Count < Forms.Screen.AllScreens.Length,
            Try = (style, space) => { Strip.Look(style, space); _strip?.Restyle(); }, Ink = () => _panel.TextColor, PickInk = _panel.PickInk, AskInk = _panel.AskInk,
            Colors = x => { if (_strip != null) _strip.Colors = x; }, DarkInGames = x => { if (_strip != null) _strip.Dark = x && _watch.On; },
            BringBack = () => { _set.Strip = true; _set.Blur = false; _strip?.SetHidden(false); ShowMonitors(); _put(Spot.Clock); _strip?.Renew(); },
            OverNow = () => _set.Over ?? Forms.Screen.AllScreens.Length == 1, InGames = show => { if (_strip == null) return; _strip.OverGames = _set.OverGames; ShowGameLook(); if (show) _strip.Preview(menu: _panel.IsVisible ? new WindowInteropHelper(_panel).Handle : default); }, CustomLook = () => PickLook(true),
            Ping = x => _net.Enabled = x, Keep = KeepGames, ManageGames = () => { OpenPanel(); _panel.CloseSettings(); _panel.ManageGames(_log, true); }, OpenFolder = OpenHistory,
            TextSize = v => { _panel.SetTextSize(v); if (_strip != null) _strip.Big = v / 100.0; }, Cute = on => { Theme.Cute = on; Theme.Use(Theme.Now.Name); }, EditCards = () => { OpenPanel(); _panel.CloseSettings(); _panel.Customize(true); },
            Fahrenheit = Degrees.Use, Way = _panel.ChooseWay, Opens = id => { _panel.Opens = id; if (_panel.IsVisible) _panel.Place(); }, Starts = Starts, Start = StartWithWindows,
            TaskbarIcon = TaskbarIcon, Desktop = () => _place.Desktop, DesktopIcon = on => _place.Desktop = on,
            OwnSensors = () => SensorSetup.Here && !Sensors.KeepHwinfo, UseSensors = () => { OpenPanel(); if (SensorSetup.Here && Sensors.KeepHwinfo) _panel.UseOwn(); else if (SensorSetup.Here) _panel.AskSensorsOff(); else _ = _panel.TurnOnSensors(); }, TestSensors = () => { OpenPanel(); _panel.AskTest(); },
            CanShare = () => Share.Offered, Sharing = () => _shared?.Sharing == true, Share = on => { if (!on) _shared?.Set(false); else { OpenPanel(); _panel.AskSharing(); } }, ShowSent = () => { OpenPanel(); _panel.ShowSent(); },
            Version = "DataHUD " + SelfUpdate.Mine, Updates = () => { OpenPanel(); _ = _panel.CheckUpdates(true, null); }, Lite = async () => { if (_strip != null) _strip.Switching = true; bool went = await _panel.SwitchNow(_place.Starts, _place.Lite); if (_strip != null) _strip.Switching = false; if (!went) OpenPanel(); },
            HasWidget = () => _bar?.Installed == true, WidgetHelp = () => TheNote().ShowSteps(), Tour = TakeTour, Demo = level => _strip?.Demo(level), ResetSays = () => _panel.ResetSays, Reset = _panel.ResetAll,
        };
    }

    static bool Starts() { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("DataHUD") != null; }
    static void StartWithWindows(bool on) { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey); if (on) k.SetValue("DataHUD", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("DataHUD", false); }

    static void OpenHistory()
    {
        System.IO.Directory.CreateDirectory(DataFolder);
        try { if (_strip != null) System.IO.File.WriteAllText(System.IO.Path.Combine(DataFolder, "taskbar.txt"), "Where your taskbars and the numbers are, in pixels. Useful when the numbers sit in an odd place.\r\n\r\n" + _strip.Positions()); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
        Panel.Go(DataFolder);
    }
}
