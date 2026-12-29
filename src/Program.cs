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

public static class Program
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly List<Sample> History = new();
    static readonly Since Fresh = new();
    static readonly string DataFolder = System.IO.Path.Combine(Logic.Documents(), "DataHUD");
    static SessionLog _log = null!;
    static readonly List<string> _games = new(); // drew frames while in use or full screen, latest first
    static string _lastApp = ""; static readonly Playing _playing = new();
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
    static volatile bool _seen; static OwnWindows? _own; static readonly GameWatch _watch = new(); static string? _playFile; // whether anyone looks at a panel, and at Apps
    static Panel _panel = null!; static Fun? _fun; static Installer _place = null!; static int _minute;
    static Forms.NotifyIcon _tray = null!;
    static Forms.ToolStripMenuItem _pin = null!, _iconLine = null!;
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
            Rescue.Watch(args, folder, () => { if (_tray != null) _tray.Visible = false; _log?.Finish(); _log?.Work.Finish(); });
        }

        // Test runs (--shot, --data, --bars) keep to themselves; a normal start replaces a copy from another folder.
        bool normal = shot == null && Arg("--data") == null && Arg("--bars") == null;
        string me = System.Diagnostics.Process.GetCurrentProcess().ProcessName, inst = normal ? me : Arg("--inst") ?? me + Environment.ProcessId;
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Quit"); using var iconOn = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".IconOn"); using var iconOff = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".IconOff");
        if (normal) ReplaceOtherCopies(me, quit);

        // Starting the app a second time just toggles the panel of the running one.
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Toggle", out bool first);
        if (!first) { signal.Set(); return; }
        Hurry(true); Strips.LookAhead(); // where the clock and the weather are, meanwhile

        Boot.Mark("other copies"); var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Hover.Init(); app.Resources = Hover.Style(); Theme.Use(Theme.Standard(LightTaskbar()));
        Logic.StartLimit(Arg("--cpu") ?? Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string ?? "");
        WarnColors.Use(Arg("--warn")); Strip.Look(Arg("--style"), Arg("--spacing")); if (Arg("--looks") is { } looks) { Strip.Looks(looks, double.Parse(Arg("--scale") ?? "1", System.Globalization.CultureInfo.InvariantCulture), Logic.TextSize(int.TryParse(Arg("--text"), out var much) ? much : null) / 100.0); return; } if (Arg("--bars") is { } bars) { Degrees.Use(Arg("--unit") == "F"); Strip.Samples(bars, Logic.TextSize(int.TryParse(Arg("--text"), out var size) ? size : null) / 100.0); return; }
        Boot.Mark("app and theme");
        _set = Settings.Load(System.IO.Path.Combine(folder, "settings.json"));
        bool light = Arg("--light") is { } said ? said == "1" : LightTaskbar(); // developer check: --light 1 pretends Windows is in light mode
        WarnColors.Use(Arg("--warn") ?? _set.WarningColors); Theme.Cute = _set.CuteFaces || Array.IndexOf(args, "--cute") >= 0; Theme.Use(Arg("--theme") ?? _set.Theme ?? Theme.Standard(light));
        Degrees.Use(Arg("--unit") is { } deg ? deg == "F" : _set.Fahrenheit == true); // developer check: --unit F
        Logic.Own = Panel.Sound(_set.HeatLevels); int textSize = Logic.TextSize(int.TryParse(Arg("--text"), out var big) ? big : _set.TextSize); // developer check: --text 130
        _set.Blur |= Array.IndexOf(args, "--blur") >= 0; _net = new NetMonitor(_set.Ping); Boot.Mark("settings");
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
            Strip.Look(Arg("--style") ?? _set.StripStyle, Arg("--spacing") ?? _set.StripSpacing); _strip = new Strips(_set.Strip, _set.Over, _set.EveryMonitor, _set.OffMonitors) { Colors = _set.StripColors, FpsAlways = _set.FpsAlways };
            ShowGameLook(); _strip.SpotOn = _set.SpotOn; _strip.TextColor = Panel.Ink(_set.StripText); _strip.Big = textSize / 100.0; _strip.Arrange(_set.Layout ?? new()); _strip.SetHidden(_set.Blur); Boot.Mark("strip made");
            app.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); Boot.Mark("strip painted");
        }
        reader.Start(); // not sooner: it loads libraries, and on a busy PC the first window then waited for it for seconds
        Memory.Draw(); _panel = new Panel(); Boot.Mark("panel made");
        if (double.TryParse(Arg("--height"), out var room)) _panel.Room = room;
        _panel.Deactivated += (_, _) => { if (!_pin.Checked && !_panel.Customizing && !_panel.MenuOpen) Hide(); }; // stays open while things are being moved
        _panel.SizeChanged += (_, _) => _panel.Place();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => app.Dispatcher.BeginInvoke(() => { if (_set.Theme == null && Arg("--theme") == null && Arg("--light") == null && Theme.Now.Name != Theme.Standard(LightTaskbar())) Theme.Use(Theme.Standard(LightTaskbar())); });
        _panel.ThemeChosen += Choose; _panel.CuteChosen += on => { Theme.Cute = _set.CuteFaces = on; _set.Save(); Theme.Use(Theme.Now.Name); }; _panel.WarnChosen += w => { WarnColors.Use(w); _set.WarningColors = WarnColors.Standard ? null : w; _set.Save(); Theme.Use(Theme.Now.Name); _strip?.TakeColors(); if (_iconLevel is { } l) SetIcon(l); };
        Degrees.Changed.On(app, () => { foreach (var w in Panel.Every) w.LimitChanged(); if (_last is not { } l) return;
            _strip?.Update(l.s, l.v, l.raw); Tell(l.s, l.v); // everything at once, not at the next reading
            foreach (var w in Panel.Every.Where(w => w.IsVisible)) { w.Update(l.s, l.v, History, l.raw, true); if (w.Shown == 4) w.ShowSessions(_log); if (w.Shown == 5) w.All.Update(l.raw); } });
        Degrees.Picked += f => { Degrees.Use(f); _set.Fahrenheit = f; _set.Save(); };
        _panel.Solid = _set.Opacity ?? 100; _panel.OpacityChosen += v => { if (_own != null) foreach (var w in _own.Open) w.Opacity = v / 100.0; int? now = v == 100 ? null : v; if (_set.Opacity == now) return; _set.Opacity = now; _set.Save(); };
        _panel.SetReach(int.TryParse(Arg("--reach"), out var far) ? far : _set.Seconds ?? Reach.Usual); _panel.ReachChosen += SpanChosen; void SpanChosen(int r) { foreach (var w in Panel.Active) w.SetReach(r); _set.Seconds = r == Reach.Usual ? null : r; _set.Save(); }
        _panel.SetView(Enum.TryParse<View>(Arg("--view") ?? _set.View, out var view) && Enum.IsDefined(view) ? view : View.Look); _panel.ViewChosen += v => { _set.View = v == View.Look ? null : v.ToString(); _set.Save(); };
        Panel.PartsChosen = n => { _set.WindowsParts = n; _set.Save(); };
        ProcList.GroupChosen = on => { _set.GroupApps = on; _set.Save(); };
        void Restart() { _net.Reset(); Reach.Restart(History); Fresh.Start(); }
        _panel.ReadingsReset += Restart;
        Boot.Mark("panel set up"); Handover.Wait(inst); _log = new SessionLog(folder) { Keep = _set.GameHistory, Facts = ThisPc.Read, Window = ThisPc.Window }; ThisPc.Hushed = _set.HiddenFacts?.ToList() ?? new(); ThisPc.Changed += () => { _set.HiddenFacts = ThisPc.Hushed.Count > 0 ? ThisPc.Hushed.ToList() : null; _set.Save(); }; _log.TakeNever(_set.NeverSave);
        void Relist() { foreach (var w in Panel.Active) if (w.Shown == 4) w.ShowSessions(_log); }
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
            _strip.Clicked += s => Toggle(normal && !Strip.GameInFront(), s.Bar); // never pull focus out of a full-screen game; test copies never take it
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
        _panel.SetTextSize(textSize); _panel.TextSizeChosen += v => { _panel.SetTextSize(v); if (_strip != null) _strip.Big = v / 100.0; _set.TextSize = v == 100 ? null : v; _set.Save(); }; // developer check: --text 130
        _panel.Escaped += Hide;
        _panel.LinksOn = _set.Links; ProcList.Grouped = _set.GroupApps; Panel.PartsOpen = _set.WindowsParts; _panel.Arrange(_set.Layout);
        if (old != null && Carry.Fits(old.Shape, _panel.PeakShape)) _panel.Peaks = old.Peaks; // after Arrange: numbers the user added have peaks too
        _panel.LevelsChanged += () => { _set.HeatLevels = Logic.Own.Count > 0 ? Logic.Own : null; _set.Save(); };
        _panel.LayoutChanged += l => { _set.Layout = l; _set.Save(); _strip?.Arrange(l ?? new()); if (_own != null) foreach (var w in _own.Open) w.Arrange(l); };
        void Blur(bool on) { _set.Blur = on; _strip?.SetHidden(on); }
        if (_strip != null) _strip.ToggleClicked += () => { Blur(!_set.Blur); _set.Save(); };
        if (Arg("--find") is { } find) _panel.All.Search(find);
        if (int.TryParse(Arg("--deep"), out int deep) && deep is >= 0 and < 10) _panel.SelectDeep(deep); else if (int.TryParse(Arg("--tab"), out int tab) && tab is >= 0 and < 8) _panel.Select(tab);
        _own = new OwnWindows(_panel, w => { w.ReachChosen += SpanChosen; w.ReadingsReset += Restart; w.SetReach(Reach.Seconds); }, l => { _set.Windows = l; _set.Save(); }, !normal);
        _own.Moved += Hide; app.SessionEnding += (_, _) => _own.Leaving = true;
        Boot.Mark("arranged"); BuildTray(app); Boot.Mark("menu and icon"); _own.Restore(_set.Windows);
        if (!normal && Arg("--feed") is { } feed) { SelfUpdate.Test(feed, Arg("--test-root"), Arg("--test-key"), folder); if (Array.IndexOf(args, "--update-now") >= 0) _ = _panel.UpdateNow(); if (Array.IndexOf(args, "--switch-now") >= 0) _ = _panel.SwitchNow(true, new Installer(Arg("--test-root"), Arg("--test-key")).Lite); } // developer check
        if (Rescue.Reopened) _panel.SayReopened(Rescue.FileIn(folder));
        if (!normal && Arg("--crash") is { } crash && !(crash == "once" && Rescue.Reopened))
        {
            if (crash == "once") { _log.Begin("Test Game", DateTime.Now.AddMinutes(-2)); _log.Current!.End = DateTime.Now; }
            Rescue.Break(crash, app.Dispatcher);
        }

        bool leaving = false, again = false; app.Exit += (_, _) => leaving = true;
        foreach (var (asked, on) in new[] { (iconOn, true), (iconOff, false) }) ThreadPool.RegisterWaitForSingleObject(asked, (_, _) => app.Dispatcher.BeginInvoke(() => _iconLine.Checked = on), null, -1, false); // from Setup's last page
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
                    m.Show(-5000, 0); m.Items[2].Select();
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
        _ready = true; app.Run(); Boot.Mark("leaving");
        // From here on a new start is a new copy, which waits until this one has saved. Before, it only told this one to open its panel, and nothing came.
        using var saving = Handover.Hold(inst); opened.Unregister(null); again |= signal.WaitOne(0); signal.Dispose();
        if (shot == null) { _log.Finish(); _log.Work.Finish(); _shared?.Save(true); _fun?.Save(); Carry.Save(folder, History, _panel.PeakShape, _panel.Peaks); }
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
        if (s.Fps > 0 && drawn != "" && !Playing.Sure(drawn) && (Titles.Of(drawn) != Titles.Other || _log.Past.Any(p => p.App.Equals(drawn, StringComparison.OrdinalIgnoreCase)))) Playing.Remember(drawn); // a known game that draws, wherever it is
        // A full-screen game also counts while someone types in Discord on another monitor. Only something drawing frames can be a game.
        bool plays = Plays(front, ahead, whole), beside = filled != ahead && Plays(filling, filled, true); var asSeen = s with { }; // with every frame rate, for the start of a saved game
        if (plays && s.Fps > 0) _lastApp = front; else if (beside && _lastApp == "") _lastApp = filling;
        Logic.LastUsed(_games, plays && s.Fps > 0 ? front : "", beside ? filling : "", Playing.Sure(drawn) ? drawn : "");
        s.Played = Playing.Sure(s.ServerOf); s.InGame = _log.Current != null || plays || beside || Playing.Sure(drawn); s.FrontGame = plays ? front : s.Played ? s.ServerOf : "";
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
        var v = Logic.Blame(Logic.Judge(History.TakeLast(5).ToList()), apps);
        Panel.KeepDeep(History.Count, missed); var all = Panel.Active.ToList(); var open = all.Where(p => p.IsVisible).ToList();
        _seen = open.Count > 0;
        foreach (var p in open)
        {
            if (p.Shown == 3) p.ShowApps(apps, s);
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
        if (_strip != null) _strip.Dark = _set.DarkInGames && _watch.On;
        if (!_watch.On) _log.Forgive(); // the game that shouldn't be saved has closed
        foreach (var p in open) if (p.Shown == 4) p.ShowSessions(_log);

        Tell(s, v); _panel.WatchTest();
        if (_iconLevel != v.Level || _iconOnLight != LightTaskbar()) { _iconLevel = v.Level; SetIcon(v.Level); }

        _hotSeconds = v.Level == Level.Hot ? _hotSeconds + 1 : 0;
        if (_set.AlertHot && _hotSeconds >= 10 && DateTime.Now - _alertedAt > TimeSpan.FromMinutes(5))
        {
            _alertedAt = DateTime.Now;
            _tray.ShowBalloonTip(5000, v.Title, v.Detail + "\nTo turn this off: right-click the numbers, Settings, Overheating Alert.", Forms.ToolTipIcon.Warning);
        }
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
        _panel.Customize(false); _panel.Hide(); _hiddenAt = DateTime.Now;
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

    static void BuildTray(System.Windows.Application app)
    {
        _tray = new Forms.NotifyIcon { Text = "DataHUD", ContextMenuStrip = new DarkMenu() };
        SetIcon(Level.Good);
        _tray.Visible = true;
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Toggle(true); };

        _pin = new Forms.ToolStripMenuItem("Keep Panel Open") { CheckOnClick = true, ToolTipText = "The panel stays when you click somewhere else." };
        var start = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) start.Checked = k?.GetValue("DataHUD") != null;
        start.CheckedChanged += (_, _) =>
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (start.Checked) k.SetValue("DataHUD", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("DataHUD", false);
        };
        // What people do often stands in the menu itself. Choices that are made once are one step deeper, by subject. Looks and layout are in the panel, which shows them as they change.
        var menu = _tray.ContextMenuStrip; var items = menu.Items; var sub = items;
        void Line() => sub.Add(new Forms.ToolStripSeparator());
        Forms.ToolStripMenuItem Option(string text, bool on, Action<bool> set, string? tip = null)
        {
            var m = new Forms.ToolStripMenuItem(text) { CheckOnClick = true, Checked = on, ToolTipText = tip };
            m.CheckedChanged += (_, _) => { set(m.Checked); _set.Save(); };
            return m;
        }
        void Open() { if (!_panel.IsVisible) Toggle(true); }
        items.Add(DarkMenu.Head("DataHUD", SelfUpdate.Mine)); Line();
        items.Add(DarkMenu.Item("Open DataHUD", "\uE9D9", () => Toggle(true), "Ctrl+Alt+S"));
        var windows = DarkMenu.Sub("Extra Windows", "\uE8A7"); windows.DropDownItems.Add(_pin); items.Add(windows);
        windows.DropDown.Closing += (_, e) => { if (_ticked && e.CloseReason == Forms.ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; _ticked = false; }; // only a tick: the list stays
        menu.Opening += (_, _) => FillWindows(windows);
        items.Add(DarkMenu.Item("Customize", "\uE70F", () => { Open(); _panel.Customize(true); }));
        var fun = DarkMenu.Item("Fun", "\uE76E", () => { Open(); _panel.Customize(true); _panel.ChooseSection(Section.Fun); }); fun.ToolTipText = "A hamster and other nonsense. Off until you turn it on there."; items.Add(fun);
        items.Add(DarkMenu.Item("Set Heat Levels", "\uE9CA", () => { Open(); _panel.EditLevels(); }));
        items.Add(DarkMenu.Item("Reset Readings", "\uE72C", () => _panel.ResetReadings()));
        Line();
        var rec = DarkMenu.Item("Save This Game", "\uE81C", () => { if (_log.Saving) { _log.Skip(); return; }
            string game = _log.Current?.App ?? _lastApp; if (game == "") return; _log.SetNever(game, false); if (_log.Current == null) _log.Begin(game, DateTime.Now); });
        var never = DarkMenu.Item("Never Save This Game", "\uE711", () => { if (_log.Current is { } c) _log.SetNever(c.App, true); }); never.ToolTipText = "Leaves this game out from now on. Manage Games brings it back.";
        menu.Opening += (_, _) => { bool on = _set.GameHistory, now = _log.Saving; never.Visible = on && now; string game = _log.Current?.App ?? _lastApp;
            rec.Text = !on ? "Game History is Off" : now ? "Stop Saving This Game" : "Save This Game"; rec.Enabled = on && game != "";
            rec.ToolTipText = !on ? "Turn on Save Game History under Settings to save the numbers of your games." : game == "" ? "No game is open." : now ? $"{game} then leaves nothing in your game history this time. Its earlier games stay." : $"Adds the numbers of {game}, such as FPS and temperatures, to your game history. No video or screenshots.";  };
        items.Add(rec); items.Add(never);
        items.Add(DarkMenu.Item("Manage Games", "\uE7FC", () => { Open(); _panel.ManageGames(_log, true); }));
        items.Add(DarkMenu.Item("Open Game History Folder", "\uE838", () =>
        {
            System.IO.Directory.CreateDirectory(DataFolder);
            try { if (_strip != null) System.IO.File.WriteAllText(System.IO.Path.Combine(DataFolder, "taskbar.txt"), "Where your taskbars and the numbers are, in pixels. Useful when the numbers sit in an odd place.\r\n\r\n" + _strip.Positions()); } catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
            Panel.Go(DataFolder);
        }));
        Line();
        var bar = DarkMenu.Sub("Taskbar Settings", "\uE90E", true); items.Add(bar); sub = bar.DropDownItems;
        menu.Opening += (_, _) => FillMonitors(bar.DropDownItems); FillMonitors(sub); Line();
        var hide = new Forms.ToolStripMenuItem("Hide Until I Point at Them") { ToolTipText = "Leaves a soft glow in their place, like the small arrow beside the numbers does." }; hide.Click += (_, _) => { _strip?.Toggle(); hide.Checked = _set.Blur; }; sub.Add(hide);
        menu.Opening += (_, _) => hide.Checked = _set.Blur;
        sub.Add(Option("Show Warning Colors", _set.StripColors, x => { _set.StripColors = x; if (_strip != null) _strip.Colors = x; }));
        sub.Add(Option("Show FPS Only in Games", !_set.FpsAlways, x => { _set.FpsAlways = !x; if (_strip != null) _strip.FpsAlways = !x; }, "FPS and Slowest 1% leave the taskbar while nothing has a frame rate."));
        sub.Add(Option("Dark on the Taskbar in Games", _set.DarkInGames, x => { _set.DarkInGames = x; if (_strip != null) _strip.Dark = x && _watch.On; }, "Gives the numbers a dark background while a game is open. It goes away when you close the game."));
        var look = DarkMenu.Sub("Taskbar Style", "\uE8A9", true); sub.Insert(sub.IndexOf(hide), look); var looks = look.DropDownItems;
        void Try(string? style, string? space) { Strip.Look(style, space); _strip?.Restyle(); }
        void Kept() => Try(_set.StripStyle, _set.StripSpacing);
        void ShowLook() { foreach (var m in looks.OfType<Forms.ToolStripMenuItem>()) if (m.Tag is string t) m.Checked = t == "style " + Strip.Known(_set.StripStyle) || t == "space " + Strip.Known(_set.StripSpacing, true); }
        void Choice(string name, string tag, string? tip, Action see, Action take)
        {
            var m = new Forms.ToolStripMenuItem(name) { Tag = tag, ToolTipText = tip }; looks.Add(m); m.MouseEnter += (_, _) => see(); m.MouseLeave += (_, _) => Kept(); m.Click += (_, _) => { take(); _set.Save(); Kept(); ShowLook(); };
        }
        looks.Add(new Forms.ToolStripMenuItem("Style") { Enabled = false });
        foreach (var (id, name, tip) in Strip.Styles) Choice(name, "style " + id, tip, () => Try(id, _set.StripSpacing), () => _set.StripStyle = id);
        looks.Add(new Forms.ToolStripSeparator()); looks.Add(new Forms.ToolStripMenuItem("Spacing") { Enabled = false });
        foreach (var (id, name) in Strip.Spaces) Choice(name, "space " + id, null, () => Try(_set.StripStyle, id), () => _set.StripSpacing = id);
        look.DropDownClosed += (_, _) => Kept(); menu.Opening += (_, _) => ShowLook(); ShowLook(); // pointing at one shows it on the taskbar, leaving puts the chosen one back
        var inGames = DarkMenu.Sub("Numbers in Full-Screen Games", "\uE7FC", true); sub.Add(inGames); var games = inGames.DropDownItems;
        var over = new Forms.ToolStripMenuItem("Show over Full-Screen Games") { ToolTipText = "Until you choose, this is on for a PC with one monitor.\nA few games cover the numbers anyway. Borderless or windowed full screen in the game's settings helps." };
        over.Click += (_, _) => { _set.OverGames = !over.Checked; ShowInGames(); _set.Save(); if (_strip != null) _strip.OverGames = _set.OverGames; };
        void Title(string t) => games.Add(new Forms.ToolStripMenuItem(t) { Enabled = false });
        games.Add(over); games.Add(new Forms.ToolStripSeparator()); Title("Spot in Games");
        void InGames(Action change) { change(); _set.OverGames = true; _set.Save(); ShowInGames(); if (_strip == null) return; _strip.OverGames = true; ShowGameLook(); _strip.Preview(menu: menu.Visible ? menu.Handle : default); }
        foreach (var (name, at) in Spot.Named.Where(n => !n.At.OnBar).Select(n => (n.Name, (string?)n.At.Write())).Prepend(("Same as Usual", null)))
        {
            var m = new Forms.ToolStripMenuItem(name) { Tag = "at " + at, ToolTipText = at == null ? "Where the numbers are on that monitor anyway." : "For full-screen games only. Shows you for a few seconds.\nIn a game, you can also drag them anywhere." }; games.Add(m); m.Click += (_, _) => InGames(() => _set.GameSpot = at);
        }
        games.Add(new Forms.ToolStripSeparator()); Title("Background in Games");
        foreach (var (name, back) in new[] { ("Dark", "Dark"), ("Faint", null), ("None", (string?)"None") }) { var m = new Forms.ToolStripMenuItem(name) { Tag = "back " + back, ToolTipText = "For full-screen games only. Shows you for a few seconds." }; games.Add(m); m.Click += (_, _) => InGames(() => _set.GameBack = back); }
        var custom = new Forms.ToolStripMenuItem("Custom…") { Tag = "back Custom", ToolTipText = "Pick your own colors for the text and the background, and how see-through they are." }; games.Add(custom);
        custom.Click += (_, _) => { _set.GameBack = "Custom"; _set.OverGames = true; _set.Save(); ShowInGames(); if (_strip != null) _strip.OverGames = true; ShowGameLook(); menu.Close(); PickLook(true); };
        void ShowInGames() { over.Checked = _set.Over ?? Forms.Screen.AllScreens.Length == 1; foreach (var m in games.OfType<Forms.ToolStripMenuItem>()) if (m.Tag is string t && t.Length > 1) m.Checked = t == "at " + _set.GameSpot || t == "back " + _set.GameBack; }
        menu.Opening += (_, _) => ShowInGames(); ShowInGames();
        Line();
        sub.Add(new Forms.ToolStripMenuItem("Bring Numbers Back", null, (_, _) => { _set.Strip = true; ShowMonitors(); if (_set.Blur) _strip?.Toggle(); hide.Checked = _set.Blur; _put(Spot.Clock); _strip?.Renew(); }) { ToolTipText = "Lost them? This shows them by the clock again." });
        var more = DarkMenu.Sub("Settings", "\uE713", true); items.Add(more); sub = more.DropDownItems;
        sub.Add(start);
        var button = _iconLine = Option("Show App Icon on Taskbar", _set.TaskbarApp, x => { _set.TaskbarApp = x; AppButton(app, x); _panel.SetWay(Panel.OnTaskbar, x); }, "Puts DataHUD on the taskbar like your other apps, such as File Explorer. Click it to open or close the panel."); items.Insert(items.IndexOf(bar), button); // in the menu itself: one step deeper, people didn't find it
        var opens = DarkMenu.Sub("Where the Panel Opens", "\uE737", true); opens.ToolTipText = "In a corner of the monitor you click on, or right by the numbers."; items.Insert(items.IndexOf(bar), opens);
        foreach (var (id, name) in Logic.Corners) { var m = new Forms.ToolStripMenuItem(name) { Tag = id ?? "" }; opens.DropDownItems.Add(m); m.Click += (_, _) => OpenAt(id); }
        void OpenAt(string? id) { _set.Opens = _panel.Opens = id; _set.Save(); ShowOpens(); if (_panel.IsVisible) _panel.Place(); }
        void ShowOpens() { foreach (Forms.ToolStripMenuItem o in opens.DropDownItems) o.Checked = (string)o.Tag! == (_set.Opens ?? ""); _panel.SetOpens(_set.Opens); }
        ShowOpens(); _panel.OpensChosen += OpenAt;
        var icon = new Forms.ToolStripMenuItem("Desktop Shortcut") { Checked = _place.Desktop, ToolTipText = "Puts a DataHUD icon on your desktop. It opens and closes the panel." }; sub.Add(icon);
        void Icon(bool on) { _place.Desktop = on; ShowIcon(); }
        void ShowIcon() { icon.Checked = _place.Desktop; _panel.SetWay(Panel.OnDesktop, icon.Checked); }
        icon.Click += (_, _) => Icon(!icon.Checked); menu.Opening += (_, _) => ShowIcon(); ShowIcon(); _panel.SetWay(Panel.OnTaskbar, _set.TaskbarApp);
        _panel.WayChosen += (way, on) => { if (way == Panel.OnTaskbar) button.Checked = on; else Icon(on); };
        if (!_shotMode) AppButton(app, _set.TaskbarApp);
        var own = new Forms.ToolStripMenuItem("Work without HWiNFO64") { ToolTipText = "Adds DataHUD Sensors, a small helper that reads CPU temperature, power and FPS.\nFans, RAM and motherboard temperatures only come from HWiNFO64." }; sub.Add(own);
        own.Click += (_, _) => { Open(); if (SensorSetup.Here && Sensors.KeepHwinfo) _panel.UseOwn(); else if (SensorSetup.Here) _panel.AskSensorsOff(); else _ = _panel.TurnOnSensors(); }; menu.Opening += (_, _) => own.Checked = SensorSetup.Here && !Sensors.KeepHwinfo;
        sub.Add(new Forms.ToolStripMenuItem("Test DataHUD's Own Sensors", null, (_, _) => { Open(); _panel.AskTest(); }) { ToolTipText = "Compares them with HWiNFO64 on this PC for ten minutes. You see the result first, and nothing is sent." });
        var share = new Forms.ToolStripMenuItem("Share Results") { ToolTipText = "Sends your game stats and PC parts now and then, never your name or files.\nTurning it off deletes what wasn't sent yet." }; share.Click += (_, _) => { if (_shared is { Sharing: true }) _shared.Set(false); else { Open(); _panel.AskSharing(); } };
        var what = new Forms.ToolStripMenuItem("What's Sent?", null, (_, _) => { Open(); _panel.ShowSent(); }); sub.Add(share); sub.Add(what); menu.Opening += (_, _) => { share.Checked = _shared?.Sharing == true; share.Visible = what.Visible = Share.Offered; };
        sub.Add(Option("Check for Updates at Start", _set.CheckUpdates, x => _set.CheckUpdates = x));
        Line();
        sub.Add(Option("Overheating Alert", _set.AlertHot, x => _set.AlertHot = x, "A Windows notification when something stays too hot for 10 seconds. At most one every 5 minutes."));
        var keep = Option("Save Game History", _set.GameHistory, x => { _set.GameHistory = x; _log.Keep = x; foreach (var w in Panel.Active) if (w.Shown == 4) w.ShowSessions(_log); }, "Saves FPS, temperatures, playing time and the models of your parts for each game on this PC, for the Sessions tab. Other apps that work your PC hard are saved there too, under Heavy Apps.\nOnly numbers: no video, sound or screenshots. Turning it off keeps what is already saved."); sub.Add(keep); _log.KeepAsked += x => keep.Checked = x;
        sub.Add(Option("Show Ping", _set.Ping, x => { _set.Ping = x; _net.Enabled = x; }, "In a game, the taskbar shows the ping to the game's own server.\nIf a game's ping can't be read, as in Valorant and many other shooters, it says how your internet is doing instead: Stable, Slow, Spikes, Drops or Offline.\nWhile pings get lost or jump around, it says PING LOSS or PING SPIKES."));
        sub.Add(Option("Show Links to Windows Settings", _set.Links, x => { _set.Links = x; foreach (var w in Panel.Active) w.LinksOn = x; }));
        sub = items; Line();
        items.Add(DarkMenu.Item("Check for Updates", "\uE895", () => { Open(); _ = _panel.CheckUpdates(true, null); }));
        var small = DarkMenu.Item("Switch to DataHUD Lite", "\uE8AB", async () => { if (_strip != null) _strip.Switching = true; bool went = await _panel.SwitchNow(_place.Starts, _place.Lite); if (_strip != null) _strip.Switching = false; if (!went) Open(); }); small.ToolTipText = "Switches right away. Lite is the small version: the numbers and one card, in about 20 MB of memory.\nYour settings and game history stay, and Lite's menu switches back."; items.Add(small);
        items.Add(DarkMenu.Item("Exit", "\uE7E8", () => Leave(app)));
        Panel.MenuAsked += p => p.Hold(menu);
    }

    static readonly List<Forms.ToolStripItem> _monitorLines = new(); static readonly List<Action> _monitorTicks = new();
    /// Puts the choice of monitors to work and updates the ticks.
    static void ShowMonitors()
    {
        _set.Save(); if (_strip != null) { _strip.On(_set.EveryMonitor, _set.OffMonitors); _strip.Wanted = _set.Strip; }
        foreach (var t in _monitorTicks) t();
    }

    /// Where the numbers show, at the top of Taskbar Settings: a tick for each monitor that has a taskbar, and one to hide them everywhere.
    static void FillMonitors(Forms.ToolStripItemCollection d)
    {
        foreach (var old in _monitorLines) { d.Remove(old); old.Dispose(); }
        _monitorLines.Clear(); _monitorTicks.Clear();
        void Add(Forms.ToolStripItem i) { d.Insert(_monitorLines.Count, i); _monitorLines.Add(i); }
        void Pick(string text, string? right, string tip, Func<bool> on, Action set)
        {
            var m = new Forms.ToolStripMenuItem(text) { ShortcutKeyDisplayString = right, Checked = on(), ToolTipText = tip }; _monitorTicks.Add(() => m.Checked = on());
            m.Click += (_, _) => { set(); ShowMonitors(); }; Add(m);
        }
        var all = Strips.Monitors(); var ids = all.Select(m => m.Id).ToList(); ICollection<string> Off() => (ICollection<string>?)_set.OffMonitors ?? Array.Empty<string>();
        if (all.Count < 2) Pick("Show Numbers", null, "Turn off to hide them. The DataHUD icon by the clock brings them back.", () => _set.Strip, () => _set.Strip = !_set.Strip);
        else
        {
            Add(new Forms.ToolStripMenuItem("Show Numbers On") { Enabled = false });
            var places = all.Select(m => m.Screen.Bounds).ToList(); var names = Logic.MonitorNames(places);
            foreach (int i in Logic.MonitorOrder(places))
            {
                string id = ids[i];
                Pick(names[i], all[i].Screen.Primary ? "Main" : null, $"{all[i].Screen.Bounds.Width} × {all[i].Screen.Bounds.Height}. Tick each monitor that should show the numbers.", () => _set.Strip && Logic.ShowOn(ids, _set.EveryMonitor, Off()).Contains(id), () =>
                {
                    var (show, off) = Logic.PickMonitor(ids, _set.Strip, _set.EveryMonitor, Off(), id);
                    _set.Strip = show; _set.EveryMonitor = true; _set.OffMonitors = off.Count > 0 ? off : null;
                });
            }
            Pick("Hide Everywhere", null, "Click again to bring them back where they were. The DataHUD icon stays by the clock.", () => !_set.Strip, () => _set.Strip = !_set.Strip);
        }
        if (all.Count < Forms.Screen.AllScreens.Length)
        {
            var m = new Forms.ToolStripMenuItem("Missing a Monitor?") { ToolTipText = "The numbers need a taskbar there. This opens Windows Settings: under Taskbar Behaviors, turn on Show My Taskbar on All Displays." };
            m.Click += (_, _) => Panel.Go("ms-settings:taskbar"); Add(m);
        }
    }

    /// The Extra Windows menu lists every window, open or waiting for a game, with its choices.
    static bool _forGames, _ticked;
    static void FillWindows(Forms.ToolStripMenuItem to)
    {
        var d = to.DropDownItems; while (d.Count > 1) { var old = d[1]; d.RemoveAt(1); old.Dispose(); }
        if (_own == null) return; var list = _own.List().ToList(); bool room = list.Count < OwnWindows.Most;
        // The tabs stand in this list itself. In a list of their own, one step deeper, they were easy to lose on the way.
        d.Add(new Forms.ToolStripSeparator()); d.Add(new Forms.ToolStripMenuItem(room ? "New Window" : $"New Window ({OwnWindows.Most} is the Most)") { Enabled = false });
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
