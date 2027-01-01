using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DataHUD;

static partial class Program
{
    public static readonly (string Id, string Name)[] Numbers = { ("CPU", "CPU Temperature"), ("CPU %", "CPU Load"), ("GPU", "GPU Temperature"), ("GPU %", "GPU Load"), ("RAM", "RAM"), ("VRAM", "Video Memory"), ("FPS", "FPS in Games"), ("PING", "Internet Ping") };
    static Settings _set = null!; static Strips _strips = null!; static Card _card = null!; static Reader _read = null!; static Pinger _ping = null!; static Installer _place = null!; static NotifyIcon _tray = null!; static Control _ui = null!;
    static readonly List<Sample> History = new(); static Verdict _v = new(Level.Good, "Starting Up", "Collecting the first readings."); static bool _hadHeat, _fixing, _normal; static int _gone, _noFps = 99; static long _triedAt = -600_000; static Updater.Release? _new; static DateTime _started = DateTime.Now;

    [STAThread]
    static int Main(string[] args)
    {
        string? Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; } bool Has(string n) => Array.IndexOf(args, n) >= 0;
        if (Arg("--sensors") is { } sensors) return SensorSetup.Run(sensors, Arg("--zip") ?? "", Arg("--sha") ?? "");
        if (Arg("--hwinfo") is { } job) return job == "get" ? HwinfoSetup.GetNow(Arg("--sid") ?? "") : HwinfoSetup.Run(job == "new", Arg("--sid") ?? "", job == "again");
        if (int.TryParse(Arg("--gpu"), out int card)) Gpu.Only = card;
        if (Has("--wait")) Thread.Sleep(2000); // the copy that broke has to be gone first
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        if (Arg("--clear") is { } gone) { Place.Clear(gone); return 0; }
        if (Arg("--shot") is { } pics) { Shots.Save(pics); return 0; }
        _place = new(Arg("--test-root"), Arg("--test-key")); string data = Arg("--data") ?? Path.Combine(Logic.Documents(), "DataHUD Lite"); _normal = Arg("--data") == null;
        if (Has("--uninstall")) { if (!Has("--quiet") && MessageBox.Show("Remove DataHUD Lite and its settings from this PC?", "DataHUD Lite", MessageBoxButtons.YesNo) != DialogResult.Yes) return 0; if (!Has("--quiet") && _normal && SensorSetup.Here && !_place.Full.Installed) Task.Run(() => SensorSetup.Ask("remove")).Wait(); _place.Uninstall(data); _place.RemoveSelf(); return 0; }
        string more = _normal ? "" : $" --data \"{data}\" --test-root \"{Arg("--test-root")}\" --test-key {Arg("--test-key")}"; bool one = _normal || Has("--test-root"); // a copy opened for a test doesn't mind the real full one
        if (Has("--apply")) { try { _place.Install(null); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } if (_place.Installed) Process.Start(new ProcessStartInfo(_place.Exe, "--updated" + more) { UseShellExecute = false, WorkingDirectory = _place.Folder }); return 0; }
        if (Arg("--switch") is { } starts) { try { _place.Install(starts == "1"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (!_place.Installed) return 1; } Process.Start(new ProcessStartInfo(_place.Exe, "--switched" + more) { UseShellExecute = false, WorkingDirectory = _place.Folder }); return 0; } // the full DataHUD started this download
        if (Has("--setup") || _normal && !_place.Here && !Has("--run"))
        {
            bool start = true, heat = false;
            if (!Has("--quiet")) { using var w = new SetupWindow(_place.Installed, !HwinfoSetup.Ready() && !SensorSetup.Here, GetDpiForSystem() / 96f, !_place.Installed || _place.Starts, _place.Full.Installed, _place); Application.Run(w); if (!w.Go) return 0; start = w.Start; heat = w.Heat; }
            if (Has("--quiet") && Arg("--folder") is { } picked && _place.GoTo(picked) is { } wrong) { Console.Error.WriteLine(wrong); return 2; } // for tests
            try { _place.Install(start); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (!Has("--quiet")) MessageBox.Show("Windows wouldn't let DataHUD Lite be copied:\n" + e.Message, "DataHUD Lite Setup"); return 1; }
            if (!Has("--quiet")) Process.Start(new ProcessStartInfo(_place.Exe, heat ? "--heat" : "--first") { UseShellExecute = false, WorkingDirectory = _place.Folder }); return 0;
        }
        if (one && Has("--startup") && _place.Full.Starts) return 0; // that one starts with Windows too
        if (one && _place.Full.Open)
        {
            if (!_normal || Has("--startup") || Has("--updated") || !Ask.Yes("Switch to DataHUD Lite?", "The full DataHUD is open, and only one of the two runs at a time. Your settings and game history stay, and Lite's menu switches back.", "Switch")) return 0;
            _place.Starts = _place.Full.Starts; _place.Full.Remove();
        }
        string inst = _normal ? Installer.Name : Installer.Name + Environment.ProcessId; using var toggle = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Toggle", out bool first); if (!first) { toggle.Set(); return 0; }
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, inst + ".Quit");

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); Application.ThreadException += (_, e) => Broke(e.Exception, data); AppDomain.CurrentDomain.UnhandledException += (_, e) => Broke(e.ExceptionObject as Exception, data);
        _set = new(data); Degrees.F = _set.F; DataHUD.Look.Theme = _set.Theme; WarnColors.Use(_set.Warn); _ui = new Control(); _ = _ui.Handle; _card = new() { Opens = _set.Opens }; _card.Heat += () => _ = GetHeat(); _card.Newer += () => _ = Update(); _ping = new(_set.Ping);
        _strips = new(_set); _strips.Opened += s => Open(s.Bar, s.Pixels); _strips.MenuWanted += s => Menu(s.Pixels); _strips.Toggled += () => { _set.Hidden = !_set.Hidden; _set.Save(); Show(); }; _strips.Fixed += () => _ = Fix();
        _tray = new NotifyIcon { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath), Text = "DataHUD Lite", Visible = _normal }; _tray.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) OpenFirst(); else if (e.Button == MouseButtons.Right) Menu(null); };
        string map = Arg("--map") ?? "Global\\HWiNFO_SENS_SM2"; if (Arg("--feed") is { } feed) Updater.Test(feed, new[] { "--test-root", Arg("--test-root")!, "--test-key", Arg("--test-key")!, "--data", data });
        var loop = new Thread(() => { _read = new(map); int turn = 0; while (true) { var t = Stopwatch.StartNew(); Thread.Sleep(turn == 0 ? 300 : 1000); /* the first numbers need two looks, close together */ try { var s = _read.Read(); _ping.Fill(s); if (++turn % 30 == 5) GC.Collect(); // on processors with a big cache .NET would otherwise let leftovers pile up to many times what is in use
                bool sharing = _read.Sharing; _ui.BeginInvoke(new Action(() => Take(s, sharing))); } catch (InvalidOperationException) { return; } } }, 512 * 1024) { IsBackground = true, Name = "Readings" }; loop.Start();
        new Thread(() => { while (true) { int w = WaitHandle.WaitAny(new WaitHandle[] { quit, toggle }); try { _ui.BeginInvoke(new Action(() => { if (w == 0) Quit(); else if (_closing) _again = true; else OpenFirst(); })); if (w == 1 && _closing) _again = true; } catch (InvalidOperationException) { return; } if (w == 0) return; } }, 256 * 1024) { IsBackground = true }.Start();
        var sync = new System.Windows.Forms.Timer { Interval = 2000 }; sync.Tick += (_, _) => { if (one && _place.Full.Open) Quit(); else _strips.Sync(); /* only one of the two is used at a time */ }; sync.Start(); _strips.Sync();
        var day = new System.Windows.Forms.Timer { Interval = 30_000 }; day.Tick += (_, _) => { day.Interval = 24 * 3600 * 1000; Updater.Tidy(); if (_set.CheckUpdates) _ = Look(false); }; if (_normal) day.Start();
        if (Has("--heat")) _ui.BeginInvoke(new Action(() => _ = GetHeat(true))); if (Has("--update-now")) _ui.BeginInvoke(new Action(async () => { await Look(false); await Update(); File.WriteAllText(Path.Combine(data, "update.txt"), _card.Note + "|" + _new?.Version); }));
        if (Has("--switched")) { Updater.Tidy(); if (one) _place.Full.Sweep(); _ui.BeginInvoke(new Action(() => { Say("You now have DataHUD Lite."); if (_normal) OpenFirst(); })); } if (Has("--switch-now")) _ui.BeginInvoke(new Action(async () => { await Switch(); File.WriteAllText(Path.Combine(data, "update.txt"), _card.Note); }));
        Application.Run(); _closing = true; _tray.Visible = false;
        if (_again || toggle.WaitOne(0)) { toggle.Dispose(); Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--run" + more) { UseShellExecute = false })?.Dispose(); } // opened again while it was closing
        return 0;
    }

    static volatile bool _closing, _again;
    static void Quit() { _closing = true; _tray.Visible = false; Application.Exit(); }

    /// Without the Windows account's name and the PC's, because people send this file to someone.
    internal static string Private(string text)
    {
        foreach (var (name, word) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "~"), (Environment.UserName, "(user)"), (Environment.MachineName, "(pc)") })
            if (name.Length > 1) text = System.Text.RegularExpressions.Regex.Replace(text, @"(?<!\w)" + System.Text.RegularExpressions.Regex.Escape(name) + @"(?!\w)", word, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return text;
    }

    /// Writes down what happened and opens again, but not when it keeps going wrong.
    static void Broke(Exception? e, string data)
    {
        try { Directory.CreateDirectory(data); File.WriteAllText(Path.Combine(data, "Errors.txt"), $"DataHUD Lite {Updater.Mine}, {DateTime.Now}\r\n{Private(e?.ToString() ?? "")}\r\n"); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        if (_tray != null) _tray.Visible = false; if (_normal && DateTime.Now - _started > TimeSpan.FromMinutes(2)) Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--run --wait") { UseShellExecute = false }); Environment.Exit(1);
    }

    // ---- once a second ----

    static readonly Playing _playing = new();
    static void Take(Sample s, bool sharing)
    {
        string front = Strip.FrontProgram(); bool whole = Strip.GameInFront(); string draws = s.Drawing is { Length: > 0 } d ? d : front; s.InGame = _playing.Look(draws, s.Fps, true, s.GpuLoad ?? 0, whole, false, () => Playing.Known(draws, Strip.FrontId())) && s.Fps >= 10 && (string.Equals(front, draws, StringComparison.OrdinalIgnoreCase) || whole); // HWiNFO64 doesn't always name the program that draws
        _noFps = s.InGame ? 0 : _noFps + 1; if (s.CpuTemp != null) _hadHeat = true; _gone = sharing ? 0 : _gone + 1; if (sharing) { _fixing = false; _triedAt = -600_000; } else if (_fixing && Environment.TickCount64 - _triedAt > 45_000) _fixing = false;
        History.Add(s); if (History.Count > Card.Minutes * 60) History.RemoveAt(0);
        _v = Judge(History.Skip(Math.Max(0, History.Count - 5)).ToList()); _card.Sharing = sharing || _fixing; Show(); _tray.Text = Logic.TrayText("DataHUD Lite: " + _v.Title);
    }

    public static Verdict Judge(List<Sample> last)
    {
        var v = Logic.Judge(last); return v.Title == "Running Smoothly" ? v with { Detail = (last[last.Count - 1].CpuTemp != null, last[last.Count - 1].GpuTemp != null) switch { (true, true) => "Temperatures are fine.", (true, _) => "The CPU temperature is fine.", (_, true) => "The GPU temperature is fine.", _ => "Nothing is holding your PC back." } } : v;
    }

    static void Show() { if (History.Count == 0) return; var s = History[History.Count - 1]; _strips.Update(Cells(s, _set.Off, _hadHeat && _gone >= 4, _fixing, _noFps < 10), _v); _card.Fill(s, _v, History); }

    public static List<Cell> Cells(Sample s, HashSet<string> off, bool broken, bool fixing, bool fps)
    {
        var l = new List<Cell>(); string? T(double? c) => c is { } x ? $"{Degrees.Show(x):0}" : null; string? P(double? v) => v is { } x ? $"{x:0}" : null; bool On(string id) => !off.Contains(id);
        void Add(string id, string? value, string unit, string label, string tip) { if (On(id)) l.Add(new(id, value ?? "–", value == null ? "" : unit, label, tip)); }
        string heat = Degrees.F ? "°F" : "°C", clock = s.CpuClock is > 0 and var c ? $"\n{c:0.00} GHz" : ""; bool cpu = s.CpuTemp != null, gpu = s.GpuTemp != null;
        if (broken) Add("CPU", null, "", fixing ? "RESTARTING…" : Strip.Broken, fixing ? "HWiNFO64 is starting. The numbers return in a few seconds." : "HWiNFO64 stopped giving readings. Click to start it again, minimized. Windows may ask for permission.");
        else if (cpu) Add("CPU", T(s.CpuTemp), "°", "CPU", $"CPU temperature: {T(s.CpuTemp)} {heat}\nToo hot from {Degrees.Say(Logic.CpuHot)}.");
        Add("CPU %", P(s.CpuLoad), "%", cpu && On("CPU") ? "UTIL" : "CPU", $"CPU load: {P(s.CpuLoad) ?? "–"}%{clock}");
        if (gpu) Add("GPU", T(s.GpuTemp), "°", "GPU", $"GPU temperature: {T(s.GpuTemp)} {heat}\nToo hot from {Degrees.Say(Logic.GpuHot)}.");
        if (s.GpuLoad != null) Add("GPU %", P(s.GpuLoad), "%", gpu && On("GPU") ? "UTIL" : "GPU", $"GPU load: {P(s.GpuLoad)}%");
        Add("RAM", P(s.RamUsed / s.RamTotal * 100), "%", "RAM", $"RAM: {s.RamUsed:0.0} of {s.RamTotal:0} GB used"); if (s.VramTotal > 0) Add("VRAM", P(s.VramUsed / s.VramTotal * 100), "%", "VRAM", $"Video memory: {s.VramUsed:0.0} of {s.VramTotal:0} GB used");
        if (fps && s.InGame) Add("FPS", P(s.Fps), "", "FPS", Logic.StripFps(s).Tip);
        if (s.PingOn) { var h = s.NetHealth; bool down = h?.Word == "Down"; double? ms = s.Ping ?? h?.Last; Add("PING", down ? "DOWN" : P(ms), "", down ? "INTERNET" : h?.Word == "Spikes" ? "PING SPIKES" : h?.Word == "Drops" ? "PING LOSS" : "PING", $"Internet ping: {(down || ms == null ? "no answer" : $"{ms:0} ms")}, to 1.1.1.1, a server usually close to you.\nA game's own ping can be higher, because its server is farther away."); }
        return l;
    }

    // ---- clicks ----

    static void Open(IntPtr bar, Rectangle at) { if (_card.Visible) { _card.Close_(); return; } if (DateTime.Now - _card.HiddenAt < TimeSpan.FromMilliseconds(300)) return; _card.Open(bar, at, _normal && !Strip.GameInFront()); } // never pull focus out of a full-screen game
    static void OpenFirst() { var (bar, at) = _strips.First(); Open(bar, at); }
    static void Site(string page) { try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true })?.Dispose(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { } } // no browser set up
    static ContextMenuStrip? _menu;

    static ContextMenuStrip Build(float k)
    {
        var look = DataHUD.Look.For(DataHUD.Look.AppsLight); var font = DataHUD.Look.Type(12.5 * k); var m = new ContextMenuStrip { Renderer = new MenuLook(look), Font = font, ShowImageMargin = true, ImageScalingSize = new((int)(16 * k), (int)(16 * k)) };
        ToolStripMenuItem Item(string s, Action? go, bool? on = null, ToolStripMenuItem? under = null) { var i = new ToolStripMenuItem(s.Replace("&", "&&")) { Checked = on == true, Font = font, Padding = new(0, (int)(3 * k), 0, (int)(3 * k)) }; if (go != null) i.Click += (_, _) => go(); (under?.DropDownItems ?? m.Items).Add(i); return i; }
        void Keep(Action change) { change(); _set.Save(); _strips.Sync(); Show(); } void Line() => m.Items.Add(new ToolStripSeparator());
        Item("DataHUD Lite " + Updater.Mine, null).Enabled = false; Line(); Item("Open DataHUD Lite", OpenFirst); Item(_set.Hidden ? "Show Numbers" : "Hide Numbers", () => Keep(() => _set.Hidden = !_set.Hidden)); Line();
        var numbers = Item("Numbers on the Taskbar", null); foreach (var (id, name) in Numbers) Item(name, () => Keep(() => { if (!_set.Off.Remove(id) && _set.Off.Count < Numbers.Length - 1) _set.Off.Add(id); if (id == "PING") _ping.On = _set.Ping = !_set.Off.Contains(id); }), !_set.Off.Contains(id), numbers);
        var all = Strips.Monitors(); if (all.Count > 1) { var on = Item("Show on Monitors", null); var names = Logic.MonitorNames(all.Select(a => a.Screen.Bounds).ToList()); for (int i = 0; i < all.Count; i++) { string id = all[i].Id; Item(names[i], () => Keep(() => { if (!_set.OffMonitors.Remove(id) && all.Count(a => !_set.OffMonitors.Contains(a.Id)) > 1) _set.OffMonitors.Add(id); }), !_set.OffMonitors.Contains(id), on); } }
        if (_set.Spots.Count > 0) Item("Put Numbers by the Clock", () => Keep(() => _set.Spots.Clear()));
        bool over = _set.OverGames ?? Screen.AllScreens.Length == 1; Item("Show over Full-Screen Games", () => Keep(() => _set.OverGames = !over), over); Item("Use Fahrenheit", () => Keep(() => Degrees.F = _set.F = !_set.F), _set.F);
        var theme = Item("Theme", null); foreach (var (id, name) in new[] { ("Light", "Light"), ("Dark", "Dark"), ("", "Windows Theme") }) Item(name, () => Keep(() => DataHUD.Look.Theme = _set.Theme = id), _set.Theme == id, theme);
        var warn = Item("Warning Colors", null); foreach (var (name, tip) in WarnColors.Sets) Item(name, () => Keep(() => { WarnColors.Use(name); _set.Warn = WarnColors.Standard ? "" : name; }), WarnColors.Now == name, warn).ToolTipText = tip;
        var opens = Item("Where the Card Opens", null); foreach (var (id, name) in Logic.Corners) Item(name, () => Keep(() => _card.Opens = _set.Opens = id ?? ""), _set.Opens == (id ?? ""), opens);
        if (_place.Installed) Item("Start with Windows", () => _place.Starts = !_place.Starts, _place.Starts); Line();
        if (!_card.Sharing && !SensorSetup.Here) Item("Show CPU Temperature and FPS…", () => _ = GetHeat()); if (SensorSetup.Outdated) Item("Update DataHUD Sensors…", () => _ = GetSensors()); else Item("Work without HWiNFO64", () => _ = GetSensors(), SensorSetup.Here); Item("Check for Updates Now", () => { OpenFirst(); _ = DataHUD.Program.Look(true); }); Item("Check for Updates Daily", () => Keep(() => _set.CheckUpdates = !_set.CheckUpdates), _set.CheckUpdates); Item("Switch to the Full DataHUD", () => { OpenFirst(); _ = Switch(); }); Line(); Item("Exit", Quit);
        foreach (var i in m.Items.OfType<ToolStripMenuItem>().Where(i => i.HasDropDownItems)) { ((ToolStripDropDownMenu)i.DropDown).Renderer = m.Renderer; Steer.Watch(i.DropDown); } Steer.Watch(m); m.HandleCreated += (_, _) => { int round = 2; DwmSetWindowAttribute(m.Handle, 33, ref round, 4); };
        return m;
    }

    static void Menu(Rectangle? strip)
    {
        _menu?.Dispose(); var m = _menu = Build(GetDpiForWindow(_strips.First().Bar) is > 0 and var d ? d / 96f : 1);
        SetForegroundWindow(_ui.Handle); /* always there, unlike the numbers: a menu closes with the window it belongs to */ if (strip is { } r) { var at = Cursor.Position; bool tall = r.Height > r.Width; m.Show(tall ? new Point(r.Right, at.Y) : new Point(at.X, r.Top), tall ? ToolStripDropDownDirection.Default : ToolStripDropDownDirection.AboveRight); } else { m.Show(Cursor.Position, ToolStripDropDownDirection.AboveLeft); }
    }

    /// For pictures.
    public static ContextMenuStrip Sample(string data) { _set = new(data); _strips = new(_set); _place = new(); _card = new(); return Build(2); }

    // ---- HWiNFO64, for CPU temperature and FPS ----

    static void Say(string note) { _card.Note = note; _card.Working = false; _card.Offer = ""; Show(); }

    /// Installs or starts HWiNFO64 and turns on its sharing. Only ever after a click.
    static async Task GetHeat(bool agreed = false)
    {
        if (_card.Working) return; bool have = Hwinfo.Running || Hwinfo.Installed;
        if (!agreed && !Ask.Yes("CPU Temperature and FPS", have ? "HWiNFO64 is on this PC, but DataHUD Lite can't read it yet. This turns on its sharing and starts it with Windows, minimized. Windows may ask for permission."
            : "Windows doesn't share these. HWiNFO64 reads them: a separate program, free for personal use. It installs through Windows' own installer, starts with Windows and stays minimized. Windows asks for permission once.", have ? "Set Up" : "Install", _set.Opens)) return;
        if (!_normal) return; // test copies never touch HWiNFO64
        _card.Note = ""; _card.Working = true; _card.Offer = have ? "Setting up HWiNFO64…" : "Installing HWiNFO64, a minute or two…"; Show(); if (!_card.Visible) OpenFirst();
        int code; bool? got = true; if (have) code = await HwinfoSetup.Ask(false, Hwinfo.Running); else (got, code) = await HwinfoSetup.Get();
        if (got == null) { Say("Get the installer, not the portable version."); Site(Hwinfo.Page); } else if (code == HwinfoSetup.Done) { _fixing = true; _triedAt = Environment.TickCount64; Say(""); } else Say(code == HwinfoSetup.NoPermission ? "Windows needs your permission first." : "That didn't work. You can try again.");
    }

    /// CLICK TO RESTART HWINFO64.
    static async Task Fix()
    {
        if (_fixing || !_normal) return; if (Environment.TickCount64 - _triedAt < 180_000 || !Hwinfo.Running && !Hwinfo.Installed) { _hadHeat = false; Show(); await GetHeat(); return; }
        _fixing = true; _triedAt = Environment.TickCount64; Show(); if (Hwinfo.Running ? await HwinfoSetup.Ask(false, true) != HwinfoSetup.Done : !await Hwinfo.Start()) { _fixing = false; Show(); }
    }

    // ---- updates ----

    static async Task Look(bool asked)
    {
        if (asked) Say("Checking for updates…"); var r = await Task.Run(() => Updater.Check()); if (r != null && Logic.Newer(r.Version, Updater.Mine)) { _new = r; _card.Update_ = $"DataHUD Lite {r.Version} is available"; Say(""); }
        else if (asked) { Say(Checked(r?.Version, SensorSetup.Outdated)); if (r != null && SensorSetup.Outdated) await GetSensors(); }
    }
    /// The answer to Check for Updates when there is no newer DataHUD Lite. sensors: DataHUD Sensors is an older one, so not everything is new.
    internal static string Checked(string? newest, bool sensors) => newest == null ? "Couldn't check. Is your internet working?" : sensors ? "DataHUD Sensors has an update." : $"You have the newest version, {Updater.Mine}.";
    static async Task Update() { if (_new is not { } r) return; _card.Update_ = ""; Say($"Updating to {r.Version}…"); string? wrong = await Task.Run(() => Updater.Apply(r)); if (wrong != null) { _card.Update_ = $"Try {r.Version} again"; Say(wrong); } }

    static bool _switching;
    static async Task Switch()
    {
        if (_switching) return; _switching = true; string? wrong; bool starts = _place.Starts; var kept = _place.Full.KeptVersion; Say(kept == null ? "Looking up the full DataHUD…" : "Opening the full DataHUD…");
        var look = Task.Run(() => Updater.Check(true)); if (kept != null) await Task.WhenAny(look, Task.Delay(4000)); var r = kept != null && !look.IsCompleted ? null : await look; // no waiting for a slow connection when it is here already
        if (kept != null && (r == null || !Logic.Newer(r.Version, kept))) wrong = await Task.Run(() => Updater.Start(_place.Full.Kept, true, starts));
        else if (r == null) wrong = "Couldn't reach the DataHUD page. Try again later."; else if (Logic.Newer(Updater.Mine, r.Version)) wrong = "There is no full version of this one yet.";
        else wrong = await Task.Run(() => Updater.Apply(r, true, starts, p => _ui.BeginInvoke(new Action(() => Say(p < 100 ? $"Downloading the full DataHUD, {p}%" : "Installing. It opens in a few seconds.")))));
        _switching = false; if (wrong != null) Say(wrong);
    }

    [DllImport("user32.dll")] static extern int GetDpiForSystem();
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}
