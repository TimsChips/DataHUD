using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace DataHUD;

public static partial class Program
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly List<Sample> History = new();
    static readonly Since Fresh = new();
    static readonly string DataFolder = System.IO.Path.Combine(Logic.Documents(), "DataHUD");
    static SessionLog _log = null!;
    static readonly List<string> _games = new(); // drew frames while in use or full screen, latest first
    static GameBarFile? _bar; static string _lastApp = ""; static readonly Playing _playing = new();
    static bool _shotMode;
    static Settings _set = null!;
    static NetMonitor _net = null!;
    static GameLook? _look;
    static void ShowGameLook() => _strip?.InGames(GameSpot(), _set.GameBack ?? "", GameLook.Read(_set.GameInk, GameLook.Ink), GameLook.Read(_set.GameFill, GameLook.Fill));
    /// The window with the color wheel. The preview stays as long as it is open.
    static void PickLook(bool front)
    {
        if (_look != null) { _look.Activate(); return; }
        _look = new GameLook(GameLook.Read(_set.GameInk, GameLook.Ink), GameLook.Read(_set.GameFill, GameLook.Fill)) { ShowActivated = front };
        _look.Changed += (ink, fill) => { _set.GameInk = GameLook.Write(ink); _set.GameFill = GameLook.Write(fill); ShowGameLook(); }; // saved when it closes
        _look.Closed += (_, _) => { _look = null; _set.Save(); _strip?.EndPreview(); }; _look.Show(); _strip?.Preview(true);
    }
    static Spot? GameSpot() => _set.GameSpot is { Length: > 0 } g ? Spot.Read(g) : null;
    static Strips? _strip; static Action<Spot> _put = _ => { };
    static IntPtr _openOn;
    static volatile bool _seen; static OwnWindows? _own; static Widgets? _widgets; static string? _playedNow; static readonly GameWatch _watch = new(); static string? _playFile; // whether anyone looks at a panel, and at Apps
    static Panel _panel = null!; static Fun? _fun; static Installer _place = null!; static int _minute;
    static Forms.NotifyIcon _tray = null!;
    static bool _fill;
    static DateTime _hiddenAt, _alertedAt;
    static Level? _iconLevel;
    static int _hotSeconds;

    [STAThread]
    static void Main(string[] args)
    {
        // Developer switches: --map <name> reads a simulated HWiNFO feed, --shot <png> saves the panel and exits.
        string? Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string? shot = Arg("--shot"); if (Arg("--battery") is { } pretend) Power.Pretend(pretend == "1"); // developer check

        Boot.Begin(Arg("--timing"));
        if (Setup(args, Arg, shot)) return;
        _shotMode = shot != null; _fill = Array.IndexOf(args, "--fill") >= 0;

        string folder = Arg("--data") ?? DataFolder;
        if (shot != null) Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException); // a broken picture run ends with an error instead of a message box
        if (shot == null)
        {
            Rescue.Begin(args);
            Rescue.Watch(args, folder, () => { if (_tray != null) _tray.Visible = false; _bar?.Close(); _log?.Finish(); _log?.Work.Finish(); });
        }

        // Test runs (--shot, --data, --bars) keep to themselves; a normal start replaces a copy from another folder.
        bool normal = shot == null && Arg("--data") == null && Arg("--bars") == null;
        string me = System.Diagnostics.Process.GetCurrentProcess().ProcessName, inst = normal ? me : Arg("--inst") ?? me + Environment.ProcessId;
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Quit"); using var iconOn = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".IconOn"); using var iconOff = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".IconOff"); using var tour = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Tour");
        if (normal) ReplaceOtherCopies(me, quit);

        // Starting the app a second time just toggles the panel of the running one.
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Toggle", out bool first);
        if (!first) { signal.Set(); return; }
        Hurry(true); Strips.LookAhead(); // where the clock and the weather are, meanwhile

        Boot.Mark("other copies"); var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Hover.Init(); app.Resources = Hover.Style(); Theme.Use(Theme.Standard(LightTaskbar())); Theme.Hold();
        Logic.StartLimit(Arg("--cpu") ?? Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string ?? "");
        WarnColors.Use(Arg("--warn")); Strip.Look(Arg("--style"), Arg("--spacing")); if (Arg("--looks") is { } looks) { Strip.Looks(looks, double.Parse(Arg("--scale") ?? "1", System.Globalization.CultureInfo.InvariantCulture), Logic.TextSize(int.TryParse(Arg("--text"), out var much) ? much : null) / 100.0); return; } if (Arg("--bars") is { } bars) { Degrees.Use(Arg("--unit") == "F"); Strip.Samples(bars, Logic.TextSize(int.TryParse(Arg("--text"), out var size) ? size : null) / 100.0); return; }
        Boot.Mark("app and theme");
        _set = Settings.Load(System.IO.Path.Combine(folder, "settings.json")); Panel.OnePage = Panel.PageAsked(args, _set.OldTabs);
        if (Panel.OnePage && !_set.CardsCarried && Panel.Carry(_set.Layout) is { Count: > 0 } hidden) { _set.Layout!.Off.AddRange(hidden); _set.CardsCarried = true; _set.Save(); } // what the tabs have stays as it is
        bool light = Arg("--light") is { } said ? said == "1" : LightTaskbar(); // developer check: --light 1 pretends Windows is in light mode
        WarnColors.Use(Arg("--warn") ?? _set.WarningColors); Theme.Cute = _set.CuteFaces || Array.IndexOf(args, "--cute") >= 0; Theme.Use(Arg("--theme") ?? _set.Theme ?? Theme.Standard(light));
        Degrees.Use(Arg("--unit") is { } deg ? deg == "F" : _set.Fahrenheit == true); // developer check: --unit F
        Logic.Own = Panel.Sound(_set.HeatLevels); int textSize = Logic.TextSize(int.TryParse(Arg("--text"), out var big) ? big : _set.TextSize); // developer check: --text 130
        _set.Blur |= Array.IndexOf(args, "--blur") >= 0; _net = new NetMonitor(_set.Ping); Panel.TourDay = _set.TourDay; Boot.Mark("settings");
        string map = Arg("--map") ?? @"Global\HWiNFO_SENS_SM2";
        var reader = new Thread(() =>
        {
            var sensors = new Sensors(map, Array.IndexOf(args, "--no-nvidia") < 0);
            Boot.Mark("sensors opened"); var mon = new AppMonitor(); Boot.Mark("app monitor");
            var apps = new List<AppUse>();
            Thread.Sleep(FirstLook); var clock = System.Diagnostics.Stopwatch.StartNew(); long due = 0; // the first numbers need two looks; these are close together, so nobody waits a whole second
            for (int n = 0; ; n++)
            {
                if (n > 0) Thread.Sleep(Reach.Wait(ref due, clock.ElapsedMilliseconds));
                Sample s;
                try
                {
                    sensors.WantRaw = _seen || _set.Layout?.NeedsRaw == true || Fresh.On; // ready before the All data tab is opened
                    s = sensors.Read(); _net.Fill(s);
                    if (n > 0 && (n - 1) % (_seen || _log?.Current != null ? 2 : Power.OnBattery ? 15 : 5) == 0) apps = mon.Read(true);
                } catch (Exception) { continue; } // skip one bad second, keep running
                Boot.Once("first reading"); if (s.CpuTemp != null) Boot.Once("first temperature read"); var a = apps; var raw = sensors.LastRaw;
                app.Dispatcher.BeginInvoke(() => OnSample(s, a, raw));
            }
        }) { IsBackground = true };

        // The taskbar numbers come before everything else, in their place and with dashes. The panel takes longer to make and nobody sees it yet.
        if (shot == null)
        {
            Strip.Look(Arg("--style") ?? _set.StripStyle, Arg("--spacing") ?? _set.StripSpacing); _strip = new Strips(_set.Strip, _set.Over, _set.EveryMonitor, _set.OffMonitors) { Colors = _set.StripColors };
            ShowGameLook(); _strip.SpotOn = _set.SpotOn; _strip.TextColor = Panel.Ink(_set.StripText); _strip.Big = textSize / 100.0; _strip.Arrange(_set.Layout ?? new()); _strip.SetHidden(_set.Blur); Boot.Mark("strip made");
            app.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); Boot.Mark("strip painted");
        }
        reader.Start(); // not sooner: it loads libraries, and on a busy PC the first window then waited for it for seconds
        Memory.Draw(); _panel = new Panel(); _panel.Carried = _set.CardsCarried; _panel.WayChosen += scroll => { _set.OldTabs = !scroll; _set.CardsCarried = true; _set.Save(); }; Boot.Mark("panel made");
        if (double.TryParse(Arg("--height"), out var room)) _panel.Room = room; if (Arg("--data") != null && Array.IndexOf(args, "--away") >= 0) { Panel.OutOfSight = true; _panel.Left = _panel.Top = -9000; } // developer check: never on the screen
        _panel.Deactivated += (_, _) => { if (!_panel.Customizing && !_panel.InSettings && !_panel.InTour && !_panel.MenuOpen) Hide(); }; // stays open while things are being moved or set
        _panel.SizeChanged += (_, _) => _panel.Place();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() => { if (_set.Theme == null && Arg("--theme") == null && Arg("--light") == null && Theme.Now.Name != Theme.Standard(LightTaskbar())) Theme.Use(Theme.Standard(LightTaskbar())); });
        _panel.ThemeChosen += Choose; _panel.WarnChosen += w => { WarnColors.Use(w); _set.WarningColors = WarnColors.Standard ? null : w; _set.Save(); Theme.Use(Theme.Now.Name); _strip?.TakeColors(); if (_iconLevel is { } l) SetIcon(l); };
        Degrees.Changed.On(app, () => { foreach (var w in Panel.Every) w.LimitChanged(); if (_last is not { } l) return;
            _strip?.Update(l.s, l.v, l.raw); Tell(l.s, l.v); // everything at once, not at the next reading
            foreach (var w in Panel.Every.Where(w => w.IsVisible)) { w.Update(l.s, l.v, History, l.raw, true); if (w.Sees(4)) w.ShowSessions(_log); if (w.Shown == 5) w.All.Update(l.raw); } });
        Degrees.Picked += f => { Degrees.Use(f); _set.Fahrenheit = f; _set.Save(); };
        _panel.Solid = _set.Opacity ?? 100; _panel.OpacityChosen += v => { if (_own != null) foreach (var w in _own.Open) w.Opacity = v / 100.0; int? now = v == 100 ? null : v; if (_set.Opacity == now) return; _set.Opacity = now; _set.Save(); };
        _panel.SetReach(int.TryParse(Arg("--reach"), out var far) ? far : _set.Seconds ?? Reach.Usual); _panel.ReachChosen += SpanChosen; void SpanChosen(int r) { foreach (var w in Panel.Active) w.SetReach(r); _set.Seconds = r == Reach.Usual ? null : r; _set.Save(); }
        _panel.SetView(Enum.TryParse<View>(Arg("--view") ?? _set.View, out var view) && Enum.IsDefined(view) ? view : View.Look); _panel.ViewChosen += v => { _set.View = v == View.Look ? null : v.ToString(); _set.Save(); };
        Panel.PartsChosen = n => { _set.WindowsParts = n; _set.Save(); };
        ProcList.GroupChosen = on => { _set.GroupApps = on; _set.Save(); };
        void Restart() { _net.Reset(); Reach.Restart(History); Fresh.Start(); }
        _panel.ReadingsReset += Restart;
        Boot.Mark("panel set up"); Handover.Wait(inst); _log = new SessionLog(folder) { Keep = _set.GameHistory, Facts = ThisPc.Read, Window = ThisPc.Window }; ThisPc.Hushed = _set.HiddenFacts?.ToList() ?? new(); ThisPc.Changed += () => { _set.HiddenFacts = ThisPc.Hushed.Count > 0 ? ThisPc.Hushed.ToList() : null; _set.Save(); }; _log.TakeNever(_set.NeverSave);
        void Relist() { foreach (var w in Panel.Active) if (w.Sees(4)) w.ShowSessions(_log); }
        _log.NeverChanged += () => { _set.NeverSave = _log.Never.Count > 0 ? _log.Never.ToList() : null; _set.Save(); Relist(); };
        Boot.Mark("session history"); _place = normal ? new() : new(System.IO.Path.Combine(folder, "place"), "none"); // test copies have a desktop of their own
        if (shot == null || Arg("--fun") != null)
        {
            _fun = Fun.Load(folder); if (double.TryParse(Arg("--fun"), out var crumbs)) { _fun.Crumbs = crumbs; _fun.Playing = true; } // developer check: --fun 3000
            _panel.TakeFun(_fun); _panel.FunChosen += FunChosen; _panel.Silly = _fun.Uses(Fun.Silly);
            _panel.Critters.Talk = who => _last is { } l ? Fun.Say(who, l.s, Random.Shared.Next()) : "Hi!";
            _panel.Critters.Poked += _ => _fun.Earn(1); _panel.Critters.Numbers = () => Strip.GameInFront() ? null : _strip?.Seen(_openOn); _panel.Googly = _fun.Uses(Fun.Googly);
        }
        Boot.Mark("fun and place"); Carry.Kept? old = null;
        if (shot == null && Carry.Load(folder) is { } kept)
        {
            History.AddRange(kept.History); Reach.Total += kept.History.Count; old = kept;
        }
        if (!normal && Arg("--preview") is { } after) { var soon = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(after)) }; soon.Tick += (_, _) => { soon.Stop(); _strip?.Preview(); }; soon.Start(); } // developer check: how the numbers look over a game
        if (!normal && Arg("--look") is { } lookFile) app.Dispatcher.BeginInvoke(() => { PickLook(false); foreach (bool back in new[] { false, true }) { _look!.Turn(back); _look.UpdateLayout(); var b = new RenderTargetBitmap((int)(_look.ActualWidth * 2), (int)(_look.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32); b.Render((System.Windows.Media.Visual)_look.Content); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = System.IO.File.Create(lookFile + (back ? "2.png" : "1.png")); e.Save(o); } }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); // developer check: the window with the color wheel
        _playFile = normal ? null : Arg("--playing"); // developer check: a game counts as open while this file is there
        Boot.Mark("saved charts");
        if (_strip != null)
        {
            _strip.Clicked += s =>
            {
                bool open = _panel.IsVisible; if (open && s.Bar == _openOn && _panel.GoToNumber(s.Pressed)) return; // on the one page a number opens its section, and closes the panel when that is open already
                Toggle(normal && !Strip.GameInFront(), s.Bar); if (!open && _panel.IsVisible) _panel.GoToNumber(s.Pressed);
            }; // never pull focus out of a full-screen game; test copies never take it
            _strip.FixClicked += s => Fix(s, normal, Arg("--fix"));
            _strip.RightClicked += _ => DarkMenu.ShowAt(_tray.ContextMenuStrip!, Forms.Cursor.Position);
        }
        void Put(Spot at) { _set.Position = at == Spot.Clock ? null : at.Write(); _set.Positions = null; Placed(at); } // on every monitor
        void PutOn(string monitor, Spot at) { (_set.Positions ??= new())[monitor] = at.Write(); Placed(at); }
        void Placed(Spot at) { _set.Save(); _panel.SetSpot(at); if (_strip != null) _strip.SpotOn = _set.SpotOn; }
        if (_strip != null) { _strip.GameMoved += at => { _set.GameSpot = at.Write(); _set.Save(); ShowGameLook(); }; }
        _put = Put; _panel.SetSpot(Spot.Read(_set.Position)); if (_strip != null) { _strip.Moved += PutOn;
            _strip.Crossed += (from, to, at) =>
            {
                var off = Logic.MoveMonitor(Strips.Monitors().Select(m => m.Id).ToList(), _set.EveryMonitor, (ICollection<string>?)_set.OffMonitors ?? Array.Empty<string>(), from, to);
                _set.EveryMonitor = true; _set.OffMonitors = off.Count > 0 ? off : null; (_set.Positions ??= new())[to] = at.Write(); _strip.SpotOn = _set.SpotOn; ShowMonitors(); PutOn(to, at);
            }; } _panel.SpotChosen += Put;
        Panel.TakeTest(_set.SensorTest); Panel.TestStateChanged += x => { _set.SensorTest = x; _set.Save(); }; _panel.TestDone += words => _tray?.ShowBalloonTip(5000, "Sensor Test is Done", words, Forms.ToolTipIcon.Info);
        if (!normal && Arg("--sensor-test") is { } made) app.Dispatcher.BeginInvoke(() => _panel.PretendTest(made), System.Windows.Threading.DispatcherPriority.ApplicationIdle); // developer check
        _panel.TakeLevels(_set.HeatLevels); _panel.SetInk(_set.StripText);
        _panel.TextColorChanged += c => { _set.StripText = c == "" ? null : c; _set.Save(); if (_strip != null) _strip.TextColor = c; };
        _panel.SetTextSize(textSize); // developer check: --text 130
        _panel.Escaped += Hide;
        ProcList.Grouped = _set.GroupApps; Panel.PartsOpen = _set.WindowsParts; _panel.Arrange(_set.Layout);
        if (old != null && Carry.Fits(old.Shape, _panel.PeakShape)) _panel.Peaks = old.Peaks; // after Arrange: numbers the user added have peaks too
        _panel.LevelsChanged += () => { _set.HeatLevels = Logic.Own.Count > 0 ? Logic.Own : null; _set.Save(); };
        _panel.LayoutChanged += l => { _set.Layout = l; _set.Save(); _strip?.Arrange(l ?? new()); if (_own != null) foreach (var w in _own.Open) w.Arrange(l); };
        void Blur(bool on) { _set.Blur = on; _strip?.SetHidden(on); }
        if (_strip != null) _strip.ToggleClicked += () => { Blur(!_set.Blur); _set.Save(); };
        if (Arg("--find") is { } find) _panel.All.Search(find);
        if (int.TryParse(Arg("--deep"), out int deep) && deep is >= 0 and < 10) _panel.SelectDeep(deep); else if (int.TryParse(Arg("--tab"), out int tab) && tab is >= 0 and < 8) _panel.Select(tab);
        _own = new OwnWindows(_panel, w => { w.ReachChosen += SpanChosen; w.ReadingsReset += Restart; w.SetReach(Reach.Seconds); }, l => { _set.Windows = l; _set.Save(); }, !normal);
        _own.Moved += Hide;
        // Windows is about to shut down or sign out, and can end DataHUD at any moment from here on, also when the shutdown is cancelled a second later. So the game and the apps that are open now are saved first. The rest follows below, when there is time.
        app.SessionEnding += (_, _) => { _own.Leaving = true; if (shot == null) { _log?.Finish(); _log?.Work.Finish(); _shared?.Save(true); } };
        Boot.Mark("arranged"); BuildTray(app); Boot.Mark("menu and icon"); _own.Restore(_set.Windows); _own.Watch();
        var sets = _set.Widgets ?? new(); _widgets = new Widgets(sets, () => { _set.Widgets = sets.Empty ? null : sets; _set.Save(); }); _log.Forgotten += g => _widgets.Forget(g); _widgets.RightClicked += w => WidgetMenu(app, w); _widgets.Restore();
        if (!normal && Arg("--feed") is { } feed) { SelfUpdate.Test(feed, Arg("--test-root"), Arg("--test-key"), folder); if (Array.IndexOf(args, "--update-now") >= 0) _ = _panel.UpdateNow(); if (Array.IndexOf(args, "--switch-now") >= 0) _ = _panel.SwitchNow(true, new Installer(Arg("--test-root"), Arg("--test-key")).Lite); } // developer check
        if (Rescue.Reopened) _panel.SayReopened(Rescue.FileIn(folder));
        if (!normal && Arg("--crash") is { } crash && !(crash == "once" && Rescue.Reopened))
        {
            if (crash == "once") { _log.Begin("Test Game", DateTime.Now.AddMinutes(-2)); _log.Current!.End = DateTime.Now; }
            Rescue.Break(crash, app.Dispatcher);
        }

        bool leaving = false, again = false; app.Exit += (_, _) => leaving = true;
        foreach (var (asked, on) in new[] { (iconOn, true), (iconOff, false) }) ThreadPool.RegisterWaitForSingleObject(asked, (_, _) => app.Dispatcher.BeginInvoke(() => TaskbarIcon(on)), null, -1, false); // from Setup's last page
        ThreadPool.RegisterWaitForSingleObject(tour, (_, _) => app.Dispatcher.BeginInvoke(TakeTour), null, -1, false);
        var opened = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => { if (leaving) again = true; else app.Dispatcher.BeginInvoke(() => { if (leaving) again = true; else Toggle(true); }); }, null, -1, false);

        ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => app.Dispatcher.BeginInvoke(() => Leave(app)), null, -1, true);
        if (normal) RefreshAutostart();
        _panel.UpdateSkipped += v => { _set.SkipVersion = v; _set.Save(); };
        _panel.StatsSkipped += v => { _set.SkipStats = v; _set.Save(); };
        if (Arg("--updated") is { } from) { SelfUpdate.Tidy(); _panel.SayUpdated(from); }
        if (Array.IndexOf(args, "--switched") >= 0) { SelfUpdate.Tidy(); if (normal || Arg("--test-root") != null) new Installer(Arg("--test-root"), Arg("--test-key")).Lite.Sweep(); _panel.SaySwitched(); if (normal) app.Dispatcher.BeginInvoke(() => Toggle(true), System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
        if (normal && _set.CheckUpdates)
        {
            // A minute in, so it doesn't slow down starting Windows.
            var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            later.Tick += (_, _) => { later.Interval = TimeSpan.FromHours(24); if (_set.CheckUpdates) _ = _panel.CheckUpdates(false, _set.SkipVersion, _set.SkipStats); }; later.Start();
        }

        var hwnd = new WindowInteropHelper(_panel).EnsureHandle();
        HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0312) { Toggle(false); handled = true; } // WM_HOTKEY: leave focus in the game
            return IntPtr.Zero;
        });
        RegisterHotKey(hwnd, 1, 0x4003, 0x53); // Ctrl+Alt+S, no repeat

        if (shot != null)
        {
            Toggle(false);
            if (Arg("--steps") is { } steps)
            {
                var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                wait.Tick += (_, _) => { wait.Stop(); _panel.Script(steps); }; wait.Start(); // once sensor data has arrived
            }
            if (Arg("--frames") is { } film) // the last seconds as small pictures, ten a second, to show movement
            {
                System.IO.Directory.CreateDirectory(film); int k = 0; var cam = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
                cam.Tick += (_, _) =>
                {
                    var b = new RenderTargetBitmap((int)_panel.ActualWidth, 560, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(_panel);
                    var e = new JpegBitmapEncoder { QualityLevel = 82 }; e.Frames.Add(BitmapFrame.Create(b)); using var o = System.IO.File.Create(System.IO.Path.Combine(film, $"{k++:000}.jpg")); e.Save(o);
                };
                cam.Start();
            }
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(Arg("--hover") != null ? 3 : int.Parse(Arg("--seconds") ?? "8")) };
            t.Tick += (_, _) =>
            {
                var bmp = new RenderTargetBitmap((int)(_panel.ActualWidth * 2), (int)(_panel.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(_panel);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var f = System.IO.File.Create(shot)) enc.Save(f);
                if (Arg("--hover") is { } label) Hover.Test(_panel, label, shot + ".txt");
                if (Arg("--tips") is { } tipFile) _panel.DumpTips(tipFile);
                if (Arg("--menu") is { } menuFile)
                {
                    var m = _tray.ContextMenuStrip!;
                    m.Show(-5000, 0); m.Items[1].Select();
                    foreach (var it in m.Items.OfType<Forms.ToolStripMenuItem>().Where(x => x.HasDropDownItems)) { it.ShowDropDown(); Forms.Application.DoEvents(); using var one = new Bitmap(it.DropDown.Width, it.DropDown.Height); it.DropDown.DrawToBitmap(one, new Rectangle(0, 0, one.Width, one.Height)); one.Save(menuFile + "." + it.Text!.Split(' ')[0] + ".png"); foreach (var deep in it.DropDownItems.OfType<Forms.ToolStripMenuItem>().Where(x => x.HasDropDownItems)) { deep.ShowDropDown(); Forms.Application.DoEvents(); using var two = new Bitmap(deep.DropDown.Width, deep.DropDown.Height); deep.DropDown.DrawToBitmap(two, new Rectangle(0, 0, two.Width, two.Height)); two.Save(menuFile + "." + deep.Text!.Split(' ')[0] + ".png"); deep.HideDropDown(); } it.HideDropDown(); }
                    using var pic = new Bitmap(m.Width, m.Height);
                    m.DrawToBitmap(pic, new Rectangle(0, 0, m.Width, m.Height)); pic.Save(menuFile);
                    m.Close();
                }
                Leave(app);
            };
            t.Start();
        }
        app.Dispatcher.BeginInvoke(() => Boot.Mark("idle"), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Given.Take(_set.Readings); Bios.Before = _set.Starts ?? new(); Bios.Found = s => app.Dispatcher.BeginInvoke(() => { if (Bios.With(_set.Starts, s) is { } l) { Bios.Before = _set.Starts = l; _set.Save(); } });
        System.Threading.Tasks.Task.Delay(5000).ContinueWith(_ => Bios.Look());
        System.Threading.Tasks.Task.Delay(15_000).ContinueWith(_ => app.Dispatcher.BeginInvoke(() => Hurry(false))); // also when nothing could be read
        _shared = new(folder); _panel.TakeShared(_shared, () => { lock (_log.Past) return _log.Past.ToList(); }); if (shot != null) Panel.NeverAsk(); if (Arg("--data") != null && Arg("--inbox") is { } fake) Share.Address = fake; // tests only: a pretend inbox on this PC
        _bar = normal ? new(GameBarFile.Home) : Arg("--gamebar") is { } pretended ? new(pretended) : null; // a test copy never writes to the real widget
        _ready = true; app.Run(); Boot.Mark("leaving");
        // From here on a new start is a new copy, which waits until this one has saved. Before, it only told this one to open its panel, and nothing came.
        using var saving = Handover.Hold(inst); opened.Unregister(null); again |= signal.WaitOne(0); signal.Dispose();
        _bar?.Close(); if (shot == null) { _log.Finish(); _log.Work.Finish(); _shared?.Save(true); _fun?.Save(); Carry.Save(folder, History, _panel.PeakShape, _panel.Peaks); }
        Boot.Mark("saved"); _tray.Visible = false; _tray.Dispose(); Boot.Mark("gone"); Boot.Save();
        if (again && shot == null) { saving.Dispose(); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false })?.Dispose(); } // someone opened it again in that moment
    }

    static (Sample s, Verdict v, List<Raw> raw)? _last; static long _at;
    static void Tell(Sample s, Verdict v)
    {
        static string T(double? t) => t is { } x ? Degrees.Say(x) : "N/A";
        _tray.Text = Logic.TrayText($"{v.Title}\nCPU {T(s.CpuTemp)}, GPU {T(s.GpuTemp)}" + (s.Fps is { } f ? $", {f:0} FPS" : ""));
    }
    static GamePings? _shared; static bool _ready, _hurried; const int FirstLook = 300;
    /// A little ahead of other programs until the first numbers are there. On a PC that is busy with something else they took 5 to 8 seconds.
    static void Hurry(bool on)
    {
        if (on == _hurried) return; _hurried = on;
        try { using var me = System.Diagnostics.Process.GetCurrentProcess(); if (on ? me.PriorityClass == System.Diagnostics.ProcessPriorityClass.Normal : me.PriorityClass == System.Diagnostics.ProcessPriorityClass.AboveNormal) me.PriorityClass = on ? System.Diagnostics.ProcessPriorityClass.AboveNormal : System.Diagnostics.ProcessPriorityClass.Normal; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
    static void OnSample(Sample s, List<AppUse> apps, List<Raw> raw)
    {
        if (!_ready) { System.Windows.Application.Current.Dispatcher.BeginInvoke(() => OnSample(s, apps, raw), System.Windows.Threading.DispatcherPriority.ApplicationIdle); return; } // the panel isn't there yet
        Boot.Once("first numbers"); Hurry(false);
        if (Sensors.Alone && !Fresh.On) Fresh.Start(); // nobody else counts the lowest and highest then
        Fresh.Apply(raw);
        if (apps.Apps().MaxBy(a => a.Cpu) is { Cpu: >= 1 } top) (s.App, s.AppCpu) = (top.Label, top.Cpu);
        // Before anything else looks at the numbers: whose frames are these, and is that a game?
        IntPtr ahead = GetForegroundWindow(), filled = s.Fps > 0 ? Strip.Filling() : IntPtr.Zero; string front = AppOf(ahead), filling = AppOf(filled), drawn = s.Drawing ?? ""; bool whole = Strip.GameInFront(); if (_log.Current is { } now) Playing.Remember(now.App);
        bool Plays(string app, IntPtr w, bool full) { GetWindowThreadProcessId(w, out uint pid); return app != "" && _playing.Look(app, s.Fps, drawn == "" || drawn.Equals(app, StringComparison.OrdinalIgnoreCase), apps.FirstOrDefault(a => a.Name == app)?.Gpu ?? 0, full, _log.Past.Any(p => p.App == app), () => Playing.Known(app, pid)); }
        if (s.Fps > 0 && drawn != "" && !Playing.Sure(drawn) && (Titles.Of(drawn) != Titles.Other || !drawn.Equals(front, StringComparison.OrdinalIgnoreCase) && !Playing.Launcher(drawn) && _log.Past.Any(p => p.App.Equals(drawn, StringComparison.OrdinalIgnoreCase)))) Playing.Remember(drawn); // a known game that draws, wherever it is. The one in front is looked at below
        // A full-screen game also counts while someone types in Discord on another monitor. Only something drawing frames can be a game.
        bool plays = Plays(front, ahead, whole), beside = filled != ahead && Plays(filling, filled, true); var asSeen = s with { }; // with every frame rate, for the start of a saved game
        if (plays && s.Fps > 0) _lastApp = front; else if (beside && _lastApp == "") _lastApp = filling;
        Logic.LastUsed(_games, plays && s.Fps > 0 ? front : "", beside ? filling : "", Playing.Sure(drawn) ? drawn : "");
        s.Played = Playing.Sure(s.ServerOf); s.InGame = _log.Current != null || plays || beside || Playing.Sure(drawn); s.GameGone = _log.Current != null && !_watch.On && !plays && !beside && !Playing.Sure(drawn); s.FrontGame = plays ? front : s.Played ? s.ServerOf : "";
        Playing.OnlyGames(s, s.Fps > 0 && (drawn == "" ? plays || beside : Playing.Sure(drawn)));
        if (_fill && s.HwinfoOk) // developer check: a made-up hour before the first real second
        {
            _fill = false; var rnd = new Random(1);
            for (int t = Reach.Longest - 1; t > 0; t--)
            {
                int i = t % 700; Reach.Total++;
                double wave = Math.Sin(t / 26.0), j = rnd.NextDouble() - 0.5, busy = i is > 90 and < 210 ? 1 : 0.55; double? K(double? x, double by) => x * (busy + wave * by + j * by);
                var cores = s.Cores?.Select((c, n) => Math.Clamp(n == 2 ? 88 + j * 22 : 18 + wave * 12 + rnd.NextDouble() * 30 + (busy == 1 ? 25 : 0), 0, 100)).ToArray(); bool hitch = i is 171 or 168 or 160 or 131 or 44;
                History.Add(s with { CpuTemp = s.CpuTemp - 12 + wave * 6 + j * 3 + busy * 8, CpuLoad = K(s.CpuLoad, 0.2), CpuPower = K(s.CpuPower, 0.1), GpuTemp = s.GpuTemp - 5 + wave * 3, GpuLoad = Math.Min(100, K(s.GpuLoad, 0.1) ?? 0), GpuPower = K(s.GpuPower, 0.12), Fps = K(s.Fps, 0.05), Cores = cores, CpuCoreMax = cores?.Max(), App = i is > 100 and < 205 ? "Sample Game" : i is > 40 and < 62 ? "Sample Backup" : "Sample Browser", AppCpu = 12 + j * 6, FrameMs = 6.9 + j * 0.8, FrameMsHigh = hitch ? 24 + j * 14 : 9.5 + j * 4, Ping = 6 + (rnd.Next(40) == 0 ? 30 : j * 3), NetDown = rnd.Next(12) == 0 ? 40 * rnd.NextDouble() : 0.1, DiskActive = rnd.Next(9) == 0 ? 60 * rnd.NextDouble() : 1 });
            }
        }
        if (Logic.TakeLimit(s.CpuTempLimit)) foreach (var w in Panel.Active) w.LimitChanged();
        // While the PC slept nothing was read. Those seconds stay empty, so "5 minutes ago" on a chart is true.
        long at = Waking.Clock(); int missed = Reach.Missed(_at, at); _at = at; for (int i = 0; i < missed; i++) History.Add(new Sample());
        if (!_shotMode && Given.See(s)) { _set.Readings = Given.Kept; _set.Save(); }
        History.Add(s);
        Reach.Total += missed + 1; if (History.Count > Reach.Longest) History.RemoveRange(0, History.Count - Reach.Longest);
        Panel.SeeHeat(s);
        var v = Logic.Blame(Logic.Judge(History.TakeLast(5).ToList()), apps);
        Panel.KeepDeep(History.Count, missed); var all = Panel.Active.ToList(); var open = all.Where(p => p.IsVisible).ToList();
        _seen = open.Count > 0;
        foreach (var p in open)
        {
            if (p.Sees(3)) p.ShowApps(apps, s);
            if ((raw.Count > 0 || !s.HwinfoOk) && (p.Shown == 5 || p.Customizing || p.All.Raw.Count == 0 || !s.HwinfoOk)) p.All.Update(raw); // the list is only kept fresh where it shows
        }
        _last = (s, v, raw); _strip?.Update(s, v, raw);
        foreach (var p in all) if (p.IsVisible) p.Update(s, v, History, raw); else p.Rest(s, v, History, raw);
        Memory.Tidy(open.Count > 0); if (_fun is { Playing: true }) Play(_fun);
        _net.Games = _games.ToArray();
        bool game = Strip.GameInFront(); _panel.Scene.Paused = (game || Power.OnBattery) && !_shotMode; // on battery a moving theme stands still
        if (!_shotMode) { _log.Add(asSeen, v, front, DateTime.Now, apps, game, plays); _log.Work.Add(apps, s, DateTime.Now, a => _log.IsNever(a) || a == _log.Current?.App || Playing.Sure(a) || GameNames.IsGame(a) && _log.Past.Any(p => p.App == a)); }
        if (!_shotMode) { _shared?.Add(s, front); bool free = _shared?.Free(plays || whole || beside || Reach.Total % 60 == 0 && Strip.Filling() != IntPtr.Zero) == true; if (Reach.Total % 60 == 0) _shared?.Mail(!free, _log.Past); }
        if (_playFile is { } play) OwnWindows.Pretend = System.IO.File.Exists(play) ? ("Pretend", "Pretend") : (null, "nothing");
        _own?.Playing(OwnWindows.Pretend is { } x ? _watch.Look(x.game, new HashSet<string> { x.running }) : _watch.Look(_log.Current?.App, apps.Select(a => a.Name).ToHashSet(), GameWatch.HasWindow));
        _playedNow = !_watch.On ? null : (OwnWindows.Pretend?.game ?? _log.Current?.App) ?? _playedNow; _widgets?.Take(History, apps, whole || plays, _playedNow); // after the watch: a game keeps its widgets while something else is in front
        if (_strip != null) _strip.Dark = _set.DarkInGames && _watch.On;
        _bar?.Tell(new(s.InGame || _watch.On, _set.Strip && Logic.StaysOver(_set.Over, Forms.Screen.AllScreens.Length, true, _set.Blur), plays && whole, GameBarFile.IsBar(front)), () => _bar.Text(s, v.Level, raw, _set.Layout ?? new(), _set.StripColors, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        SeenInGame(s, front, ahead, plays, whole);
        if (!_watch.On) _log.Forgive(); // the game that shouldn't be saved has closed
        foreach (var p in open) if (p.Sees(4)) p.ShowSessions(_log);

        Tell(s, v); _panel.WatchTest();
        if (_iconLevel != v.Level || _iconOnLight != LightTaskbar()) { _iconLevel = v.Level; SetIcon(v.Level); }

        _hotSeconds = v.Level == Level.Hot ? _hotSeconds + 1 : 0;
        if (_set.AlertHot && _hotSeconds >= 10 && DateTime.Now - _alertedAt > TimeSpan.FromMinutes(5))
        {
            _alertedAt = DateTime.Now;
            _tray.ShowBalloonTip(5000, v.Title, v.Detail + "\nTo turn this off: right-click the numbers, Settings, Heat, Overheating Alert.", Forms.ToolTipIcon.Warning);
        }
    }

    // ---- the note about true Fullscreen, see GameHelp.cs ----

    static readonly GameHelp _help = new(); static HelpNote? _note;
    static HelpNote TheNote()
    {
        if (_note != null) return _note; _note = new(); void Keep(string what) { var l = _set.GameBarHelp ??= new(); if (!l.Contains(what)) { l.Add(what); _set.Save(); } }
        _note.Seen += Keep; _note.NeverAgain += () => Keep(GameHelp.Never); return _note;
    }
    /// Once a second. ahead: the window in front.
    static void SeenInGame(Sample s, string front, IntPtr ahead, bool plays, bool whole)
    {
        if (_bar is not { There: true } b) { _note?.Tick(); return; }
        bool open = s.InGame || _watch.On, free = !whole && !plays && Strip.Filling() == IntPtr.Zero;
        var say = _help.Look(new(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), plays && whole ? front : "", open, b.Full && plays && whole, _set.Strip && Logic.StaysOver(_set.Over, System.Windows.Forms.Screen.AllScreens.Length, true, _set.Blur), _strip?.Beside(System.Windows.Forms.Screen.FromHandle(ahead).DeviceName) == true, b.Status, free), _set.GameBarHelp);
        bool wait = !free || Panel.Talking || _tray.ContextMenuStrip?.Visible == true; if (wait) { if (_note?.Shown != GameHelp.Steps || !free) _note?.Away(); } else if (say is { } x) TheNote().Say(x.Cause, x.Game);
        _note?.Tick();
    }

    static int _games0 = -1, _openFor;
    /// Once a second: crumbs, and a visitor now and then while the panel is open and no game is on screen.
    static void Play(Fun f)
    {
        if (_games0 < 0) _games0 = _log.Past.Count; else if (_log.Past.Count < _games0) _games0 = _log.Past.Count; else if (_log.Past.Count > _games0) { f.Earn(10 * (_log.Past.Count - _games0)); _games0 = _log.Past.Count; f.Save(); }
        if (++_minute % 60 == 0 && (f.Earn(1) != null || _minute % 600 == 0)) f.Save();
        _openFor = _panel.IsVisible ? _openFor + 1 : 0; if (_openFor < 3 || Strip.GameInFront() || _panel.Critters.Busy) return;
        _panel.Critters.Look(f.Critters, f.Uses(Fun.Antics));
    }

    static void FunChosen(string name)
    {
        if (_fun is not { } f) return;
        if (name == "") { if (f.Uses(Fun.Chaos)) Chaos(f, false); f.Stop(); _panel.Critters.Clear(); }
        else if (name == Fun.Start0) { f.Start(_log.Past.Count); _games0 = _log.Past.Count; _panel.Critters.Send(Fun.All[0].Name); }
        else if (name == Fun.Party) _panel.Critters.Party(f.Critters);
        else if (name == Fun.Stampede) _panel.Critters.Stampede(Fun.All.Where(a => Fun.IsCritter(a.Name) && f.Has(a.Name)).Select(a => a.Name).ToList());
        else
        {
            bool on = !f.Uses(name); f.Turn(name, on);
            if (name == Fun.Chaos) Chaos(f, on); else if (Fun.IsCritter(name) && on) _panel.Critters.Send(name); else if (name == Fun.Antics && on) _panel.Critters.Play(Critters.Gags[Random.Shared.Next(Critters.Gags.Length)], f.Critters);
        }
        _panel.Silly = f.Uses(Fun.Silly); _panel.Googly = f.Uses(Fun.Googly); _panel.TakeFun(f); f.Save();
    }
    /// The theme from before comes back afterwards.
    static void Chaos(Fun f, bool on)
    {
        if (on) { f.Before = _set.Theme; Theme.Use(Fun.Chaos); _set.Theme = Fun.Chaos; }
        else { f.Turn(Fun.Chaos, false); _set.Theme = f.Before == Fun.Chaos ? null : f.Before; Theme.Use(_set.Theme ?? Theme.Standard(LightTaskbar())); }
        _set.Save();
    }

    static void ReplaceOtherCopies(string name, EventWaitHandle quit)
    {
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(name))
            using (p)
                try
                {
                    if (p.Id == Environment.ProcessId || string.Equals(p.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
                    quit.Set(); // newer copies save their session and exit
                    if (!p.WaitForExit(2000)) { p.Kill(); p.WaitForExit(2000); }
                    quit.Reset();
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// The same program installs, updates and removes itself, depending on how it is started. False means run normally.
    static bool Setup(string[] args, Func<string, string?> arg, string? shot)
    {
        bool Has(string n) => Array.IndexOf(args, n) >= 0;
        if (arg("--clear") is { } gone) { Place.Clear(gone); return true; }
        if (arg("--apply") is { } old) { SelfUpdate.Apply(old, arg("--test-root"), arg("--test-key"), arg("--data")); return true; }
        if (arg("--switch") is { } starts) { SelfUpdate.Switch(starts == "1", arg("--test-root"), arg("--test-key"), arg("--data")); return true; }
        if (arg("--sensors") is { } sensors) { Environment.ExitCode = SensorSetup.Run(sensors, arg("--zip") ?? "", arg("--sha") ?? ""); return true; }
        if (arg("--hwinfo") is { } job) { Environment.ExitCode = job == "get" ? HwinfoSetup.GetNow(arg("--sid") ?? "") : HwinfoSetup.Run(job == "new", arg("--sid") ?? "", job == "again"); return true; }
        if (arg("--ini") is { } ini) { HwinfoSetup.Apply(ini, Has("--had"), Has("--again")); return true; } // developer check
        if (arg("--taskxml") is { } xml) { System.IO.File.WriteAllText(xml, HwinfoSetup.TaskXml(@"C:\Program Files\HWiNFO64\HWiNFO64Launcher.exe", arg("--sid") ?? "")); return true; } // developer check
        string? stopped = arg("--stopped");
        bool remove = Has("--uninstall"), setup = Has("--setup") || System.IO.Path.GetFileName(Environment.ProcessPath ?? "").Contains("Setup", StringComparison.OrdinalIgnoreCase);
        if (!remove && !setup && stopped == null) return false;
        var it = new Installer(arg("--test-root"), arg("--test-key"));
        if (Has("--quiet") && arg("--test-root") != null) // developer check, never the real install
        {
            try { if (remove) { it.Uninstall(arg("--data")); it.RemoveSelf(); } else { if (arg("--folder") is { } picked && it.GoTo(picked) is { } wrong) throw new InvalidOperationException(wrong); it.Install(true); } } catch (Exception e) { Environment.ExitCode = 1; System.IO.File.WriteAllText(arg("--test-root") + ".txt", e.ToString()); }
            return true;
        }
        var app = new System.Windows.Application(); app.Resources = Hover.Style(); Theme.Use(Theme.Standard(LightTaskbar()));
        var w = new SetupWindow(it, arg("--data") ?? DataFolder, remove, stopped);
        if (shot != null)
        {
            w.Show(arg("--page") ?? ""); w.ShowActivated = false; w.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual; w.Left = -20000;
            w.ContentRendered += (_, _) =>
            {
                var c = (FrameworkElement)w.Content; var bmp = new RenderTargetBitmap((int)(c.ActualWidth * 2), (int)(c.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32); bmp.Render(c);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp)); using (var f = System.IO.File.Create(shot)) enc.Save(f); app.Shutdown();
            };
        }
        app.Run(w); w.CleanUp?.Invoke(); return true;
    }

    /// If "Start with Windows" is on, point it at the copy that is running now.
    static void RefreshAutostart()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (k?.GetValue("DataHUD") != null) k.SetValue("DataHUD", $"\"{Environment.ProcessPath}\"");
    }

    static string FrontApp() => AppOf(GetForegroundWindow());
    static string AppOf(IntPtr window)
    {
        if (window == IntPtr.Zero) return ""; GetWindowThreadProcessId(window, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception) { return ""; } // it closed in between
    }

    /// bar is the taskbar that was clicked; the panel opens on its monitor, or the main one.
    static void Toggle(bool activate, IntPtr bar = default)
    {
        bool moved = bar != default && bar != _openOn; // clicking the strip on another monitor brings the panel over
        if (_panel.IsVisible && !moved) { Hide(); return; }
        _openOn = bar; _panel.Bar = bar; _panel.Near = _strip?.Where(bar); _panel.Opens = _set.Opens;
        if (_panel.IsVisible) { _panel.Place(); return; }
        // Clicking the icon while open first closes the panel by taking focus; do not reopen it.
        if (activate && DateTime.Now - _hiddenAt < TimeSpan.FromMilliseconds(300)) return;
        _panel.ShowActivated = activate; _panel.Freshen();
        _panel.Show(); _panel.UpdateLayout(); _panel.Place();
        if (activate) _panel.Activate();
    }

    /// CLICK TO RESTART HWINFO64 does it right away. The panel opens only when there is something to read: it didn't work, it was tried a moment ago, or HWiNFO64 isn't installed.
    static async void Fix(Strip s, bool normal, string? pretend)
    {
        bool game = Strip.GameInFront(), lately = _strip!.TriedAt is { } t && Environment.TickCount64 - t < 180_000 && !_panel.IsVisible; var what = Hwinfo.Check(false, false);
        if (game || lately || (normal ? what is not (Hwinfo.State.Closed or Hwinfo.State.NotSharing) : pretend == null)) { Toggle(normal && !game, s.Bar); return; }
        _strip.Fixing = true; bool ok;
        if (normal) ok = await _panel.Fix(what); else { await System.Threading.Tasks.Task.Delay(3000); ok = pretend == "1"; } // test copies never touch HWiNFO64
        if (ok) return; // the strip says so until the numbers are back
        _strip.Fixing = false; if (!_panel.IsVisible) Toggle(normal, s.Bar);
    }

    static void Hide()
    {
        if (!_panel.IsVisible) return;
        _panel.Customize(false); _panel.Hide(); _panel.EndTour(); _panel.CloseSettings(); _hiddenAt = DateTime.Now;
    }

    static System.Windows.Window? _button;
    /// An empty window that is always minimized, so Windows shows a taskbar button for it. Clicking the button opens or closes the panel; closing it there closes DataHUD, as with any app.
    static void AppButton(System.Windows.Application app, bool on)
    {
        if (!on) { var old = _button; _button = null; old?.Close(); return; }
        if (_button != null) return;
        var w = _button = new System.Windows.Window { Title = "DataHUD", Width = 1, Height = 1, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = true, WindowState = WindowState.Minimized };
        HwndSource.FromHwnd(new WindowInteropHelper(w).EnsureHandle()).AddHook((IntPtr h, int msg, IntPtr wide, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x112 && ((long)wide & 0xFFF0) is 0xF120 or 0xF030) { handled = true; app.Dispatcher.BeginInvoke(() => Toggle(true)); } // restore or maximize: it stays minimized
            return IntPtr.Zero;
        });
        w.Closing += (_, _) => { if (_button == w) { _button = null; app.Dispatcher.BeginInvoke(() => Leave(app)); } };
        w.Show();
    }

    /// The usual menu, with the lines for one widget on top. They go once a click on them has done its work.
    static void WidgetMenu(System.Windows.Application app, Widget w)
    {
        var m = _tray.ContextMenuStrip!; if (m.Visible) m.Close(); var away = _widgets!.Own(m.Items, w); void Gone(object? _, Forms.ToolStripDropDownClosedEventArgs e) { m.Closed -= Gone; app.Dispatcher.BeginInvoke(away, System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
        m.Closed += Gone; DarkMenu.Front(); DarkMenu.ShowAt(m, Forms.Cursor.Position);
    }

    /// The Extra Windows menu lists every window, open or waiting for a game, with its choices.
    static bool _forGames, _ticked;
    static void FillWindows(Forms.ToolStripMenuItem to)
    {
        var d = to.DropDownItems; if (_own == null) return; while (d.Count > 0) { var old = d[0]; d.RemoveAt(0); old.Dispose(); }
        if (_widgets != null) { _widgets.Fill(d); d.Add(new Forms.ToolStripSeparator()); }
        var list = _own.List().ToList(); bool room = list.Count < OwnWindows.Most;
        // The tabs stand in this list itself. In a list of their own, one step deeper, they were easy to lose on the way.
        d.Add(new Forms.ToolStripMenuItem(room ? "New Window" : $"New Window ({OwnWindows.Most} is the Most)") { Enabled = false });
        var only = new Forms.ToolStripMenuItem("Open Only in Games") { Checked = _forGames, Enabled = room, ToolTipText = "Tick this, then choose a tab: its window opens when a game starts and closes when the game does." };
        only.MouseDown += (_, _) => _ticked = true; only.Click += (_, _) => only.Checked = _forGames = !_forGames; d.Add(only); // Windows Forms asks whether to close before it tells of the click
        foreach (int i in Panel.TabOrder) { int n = i; var add = DarkMenu.Item(Panel.TabNames[n], "", () => { bool games = _forGames; _forGames = false; _own.New(n, games); }); add.Enabled = room; add.ToolTipText = "Opens this tab in a window of its own."; d.Add(add); }
        if (list.Count == 0) return;
        d.Add(new Forms.ToolStripSeparator());
        foreach (var w in list)
        {
            var one = DarkMenu.Sub(w.Name + (w.Games ? "  (Games)" : ""));
            Forms.ToolStripMenuItem Pick(string text, bool games) { var m = DarkMenu.Item(text, "", () => w.Set(games)); m.Checked = w.Games == games; return m; }
            one.DropDownItems.Add(Pick(Panel.Always, false)); one.DropDownItems.Add(Pick(Panel.ForGames, true)); one.DropDownItems.Add(new Forms.ToolStripSeparator()); one.DropDownItems.Add(DarkMenu.Item("Remove This Window", "", w.Close)); d.Add(one);
        }
        d.Add(new Forms.ToolStripSeparator());
        if (_own.HasGames) { var play = DarkMenu.Item("Show Game Windows Now", "", () => _own.ShowGames(!_own.GamesOpen)); play.Checked = _own.GamesOpen; d.Add(play); }
        if (_own.Open.Count > 0) d.Add(DarkMenu.Item("Close All Windows", "", () => _own.CloseAll()));
    }

    static void Leave(System.Windows.Application app) { if (_own != null) _own.Leaving = true; app.Shutdown(); }

    static void Choose(string theme) { if (_fun?.Uses(Fun.Chaos) == true) { _fun.Turn(Fun.Chaos, false); _fun.Save(); } Theme.Use(theme); _set.Theme = theme; _set.Save(); }

    static void SetIcon(Level level)
    {
        var c = Theme.OnDark[level].Color;
        _iconOnLight = LightTaskbar();
        using var bmp = TrayIcon.Draw(Math.Max(16, Forms.SystemInformation.SmallIconSize.Width), Color.FromArgb(c.R, c.G, c.B), _iconOnLight, false);
        var h = bmp.GetHicon();
        var old = _tray.Icon;
        using (var tmp = Icon.FromHandle(h)) _tray.Icon = (Icon)tmp.Clone();
        // The clone shares the handle until it is replaced, so free the previous one only now.
        if (old != null) old.Dispose();
        if (_lastHandle != IntPtr.Zero) DestroyIcon(_lastHandle);
        _lastHandle = h;
    }
    static IntPtr _lastHandle;
    static bool _iconOnLight;
    static bool LightTaskbar()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("SystemUsesLightTheme") is 1;
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
}
