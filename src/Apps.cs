using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace DataHUD;

/// CPU % of the whole PC, RAM in GB, and GPU % of its busiest engine, added up over all processes with one name.
/// Gpu is about the graphics card; Side is the same for another graphics chip, such as the one in the processor.
public record AppUse(string Name, double Cpu, double Ram, double Gpu, int Count = 1, double Side = 0)
{
    /// Filled in for the apps near the top: "Google Chrome" and its icon instead of just "chrome".
    public string Label { get; set; } = Name;
    public System.Windows.Media.ImageSource? Icon { get; set; }
    /// Only for parts of Windows, to add them up: the load on each part of the graphics card.
    public IReadOnlyDictionary<string, double>? Engines { get; set; }
    /// GB it has reserved, in RAM or not.
    public double Held { get; set; }
}

/// The apps of one moment, with the RAM in use at that same moment, so the two can be compared.
public sealed class AppList : List<AppUse> { public AppList() { } public AppList(IEnumerable<AppUse> l) : base(l) { } public double? RamUsed { get; set; } /** The load of the graphics card counted the same way as the rows, so no row can show more. */ public double? GpuUsed { get; set; } }

/// Per-app usage. One system call covers every process, including elevated ones, without admin rights.
public sealed class AppMonitor
{
    Dictionary<(long pid, long born), long> _cpu = new();
    IntPtr _gpu, _use; bool _noGpu;
    long _time;
    IntPtr _buf = Marshal.AllocHGlobal(1 << 20);
    int _size = 1 << 20;

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string label, System.Windows.Media.ImageSource? icon, int asked)> _known = new(StringComparer.OrdinalIgnoreCase);

    static readonly Dictionary<string, string> Plain = new(StringComparer.OrdinalIgnoreCase)
    {
        ["svchost"] = "Windows Services", ["dwm"] = WindowsParts.Desktop, ["System"] = "Windows System", ["MsMpEng"] = "Microsoft Defender", ["explorer"] = "Windows Explorer",
        ["MemCompression"] = WindowsParts.Packed, ["Memory Compression"] = WindowsParts.Packed, ["Registry"] = "Windows Registry", ["audiodg"] = "Windows Audio"
    };

    /// Developer check: how many programs it remembers.
    public static int Remembered => _known.Count;
    /// What is already known about a program, or null.
    public static (string label, System.Windows.Media.ImageSource? icon)? Met(string name) => _known.TryGetValue(name, out var k) ? (k.label, k.icon) : null;
    /// Asked again a few times while its file isn't known: other lists can meet a program first, without knowing where it is, and it would stay without a picture.
    static bool Settled(string name) => _known.TryGetValue(name, out var k) && k.asked >= Enough; const int Enough = 5;

    /// The name people know a program by, and its icon. Read from its file once.
    public static (string label, System.Windows.Media.ImageSource? icon) Describe(string name, string? path)
    {
        if (name == Mine) path = Environment.ProcessPath;
        int asked = _known.TryGetValue(name, out var had) ? had.asked : 0; if (had.label != null && (asked >= Enough || path == null)) return (had.label, had.icon);
        (string label, System.Windows.Media.ImageSource? icon) k = (name, null);
        if (path != null)
        {
            try { if (FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 1 and <= 40 } d) k.label = d; } catch (System.IO.IOException) { }
            try
            {
                using var i = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (i != null)
                {
                    k.icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(i.Handle, System.Windows.Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    k.icon.Freeze(); // made here, shown on the window's thread
                }
            }
            catch (Exception e) when (e is ArgumentException or System.IO.IOException or System.ComponentModel.Win32Exception or COMException or UnauthorizedAccessException) { }
        }
        if (Plain.TryGetValue(name, out var plain) || (plain = WindowsParts.Name(name)) != null) k.label = plain;
        if (_known.Count > 400) _known.Clear(); // programs with ever new names, such as installers
        _known[name] = (k.label, k.icon, k.icon != null ? Enough : path == null ? asked : asked + 1);
        return k;
    }

    static readonly string Mine = Process.GetCurrentProcess().ProcessName;

    /// The ones a list can show, which need a name and a picture. Apps and parts of Windows apart, as in the lists: together, busy parts of Windows pushed out the last apps, and those showed only a letter.
    public static IEnumerable<AppUse> Listed(IReadOnlyList<AppUse> apps) => apps.GroupBy(a => WindowsParts.IsPart(a.Name)).SelectMany(l => l.OrderByDescending(a => a.Cpu).Take(6).Concat(l.OrderByDescending(a => a.Ram).Take(6)).Concat(l.OrderByDescending(a => a.Gpu).Take(6)).Concat(l.Where(a => a.Side >= 0.5).OrderByDescending(a => a.Side).Take(3))).Distinct();

    void Describe(List<AppUse> apps, Dictionary<string, long> pids)
    {
        foreach (var a in Listed(apps))
        {
            var k = Describe(a.Name, Settled(a.Name) ? null : PathOf(pids[a.Name]));
            a.Label = k.label; a.Icon = k.icon;
        }
    }

    public static string? PathOf(long pid)
    {
        var h = OpenProcess(0x1000, false, (int)pid);
        if (h == IntPtr.Zero) return null;
        try { var s = new System.Text.StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; }
        finally { CloseHandle(h); }
    }
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, System.Text.StringBuilder s, ref int n);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public AppList Read(bool withGpu)
    {
        int st, tries = 0;
        while ((st = NtQuerySystemInformation(5, _buf, _size, out int need)) == unchecked((int)0xC0000004))
        {
            if (need < 0 || need > 64 << 20 || ++tries > 10) return new(); // the list takes about 1 MB; an odd answer must not keep this going
            _size = need + (1 << 18);
            _buf = Marshal.ReAllocHGlobal(_buf, _size);
        }
        if (st != 0) return new(); double? ram = Sensors.RamNow();
        long now = Stopwatch.GetTimestamp();
        double span = _time == 0 ? 0 : (now - _time) * 1e7 / Stopwatch.Frequency * Environment.ProcessorCount;
        _time = now;

        var cpuNow = new Dictionary<(long, long), long>();
        var names = new Dictionary<long, string>();
        var sum = new Dictionary<string, (double cpu, double ram, int n, double held)>();
        for (var p = _buf; ;)
        {
            // SYSTEM_PROCESS_INFORMATION, 64-bit layout
            int next = Marshal.ReadInt32(p);
            long pid = Marshal.ReadInt64(p, 80);
            if (pid != 0)
            {
                int len = (ushort)Marshal.ReadInt16(p, 56) / 2;
                string name = len > 0 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 64), len) : "System";
                bool exe = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); string file = name; if (exe) name = name[..^4];
                var key = (pid, Marshal.ReadInt64(p, 32));
                long cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);
                if (WindowsParts.Signed(name) && !Real(key, name, exe, Marshal.ReadInt64(p, 88))) name = exe ? file : name + ".exe"; // something else under the same name stays apart
                cpuNow[key] = cpu; names[pid] = name;
                double used = span > 0 && _cpu.TryGetValue(key, out long old) ? (cpu - old) / span * 100 : 0;
                var a = sum.GetValueOrDefault(name);
                sum[name] = (a.cpu + used, a.ram + Marshal.ReadInt64(p, 8) / 1073741824.0, a.n + 1, a.held + Marshal.ReadInt64(p, 200) / 1073741824.0);
            }
            if (next == 0) break;
            p += next;
        }
        _cpu = cpuNow; foreach (var gone in _real.Keys.Where(k => !cpuNow.ContainsKey(k)).ToList()) _real.Remove(gone);
        double? all = null; var gpu = withGpu ? ReadGpu(names, out all) : new();
        var apps = new AppList(sum.Select(x => new AppUse(x.Key, x.Value.cpu, x.Value.ram, gpu.GetValueOrDefault(x.Key).main, x.Value.n, gpu.GetValueOrDefault(x.Key).side) { Held = x.Value.held })) { RamUsed = ram, GpuUsed = all }; foreach (var a in apps) if (_byPart.TryGetValue(a.Name, out var on)) a.Engines = on;
        var pids = new Dictionary<string, long>();
        foreach (var n in names) pids.TryAdd(n.Value, n.Key);
        Describe(apps, pids);
        return apps;
    }

    readonly Dictionary<(long, long), bool> _real = new(); Dictionary<string, IReadOnlyDictionary<string, double>> _byPart = new();
    /// Asked once for each process.
    bool Real((long pid, long born) key, string name, bool exe, long parent) => _real.TryGetValue(key, out bool r) ? r : _real[key] = WindowsParts.Real(name, exe, key.pid, parent, () => PlaceOf(key.pid));
    [StructLayout(LayoutKind.Sequential)] struct Named { public IntPtr Id; public ushort Length, Room; public IntPtr Text; }
    [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")] static extern int AskName(int cls, ref Named n, int len, out int need);
    /// The file of any process as the core of Windows names it, also of protected ones. Needs no permission.
    public static string? PlaceOf(long pid)
    {
        var n = new Named { Id = (IntPtr)pid, Room = 2048, Text = Marshal.AllocHGlobal(2048) };
        try { return AskName(88, ref n, Marshal.SizeOf<Named>(), out _) == 0 && n.Length > 0 ? Marshal.PtrToStringUni(n.Text, n.Length / 2) : null; } catch (EntryPointNotFoundException) { return null; } finally { Marshal.FreeHGlobal(n.Text); }
    }

    /// Adds up the programs within each part of a chip, and takes the busiest part, for the graphics card and for any other chip apart.
    public static Dictionary<string, (double main, double side)> Share(IEnumerable<(string app, string engine, double v)> all, Func<string, bool> isMain, out double load)
    {
        var l = all.GroupBy(x => (x.app, x.engine)).Select(g => (g.Key.app, g.Key.engine, v: g.Sum(x => x.v), main: isMain(g.Key.engine))).ToList(); static double Top(IEnumerable<double> v) => Math.Clamp(v.DefaultIfEmpty(0).Max(), 0, 100);
        load = Top(l.Where(x => x.main).GroupBy(x => x.engine).Select(g => g.Sum(x => x.v)));
        return l.GroupBy(x => x.app).ToDictionary(g => g.Key, g => (Top(g.Where(x => x.main).Select(x => x.v)), Top(g.Where(x => !x.main).Select(x => x.v))));
    }

    Dictionary<string, (double main, double side)> ReadGpu(Dictionary<long, string> names, out double? load)
    {
        // pid_1234_luid_0x.._0x.._phys_0_eng_0_engtype_3D: one number for each process and part of the card.
        load = null; _byPart = new(); var engines = new Dictionary<(string app, string engine), double>();
        if (_gpu == IntPtr.Zero) { if (_noGpu || Perf.PdhOpenQuery(null, IntPtr.Zero, out _gpu) != 0) return new(); _noGpu = Perf.PdhAddEnglishCounter(_gpu, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _use) != 0; }
        if (_noGpu || Perf.PdhCollectQueryData(_gpu) != 0) return new();
        int seen = Perf.Values(_use, (name, v) =>
        {
            var parts = name.Split('_', 3); if (parts.Length < 3 || !long.TryParse(parts[1], out long pid) || false) return; string app = names.GetValueOrDefault(pid, ""); // one that ended just now still counts in the load
            var k = (app, parts[2]); engines[k] = engines.GetValueOrDefault(k) + v;
        });
        var share = Share(engines.Select(x => (x.Key.app, x.Key.engine, x.Value)), Chips.IsMain, out double sum); if (seen > 0) load = sum; share.Remove(""); _byPart = engines.Where(x => WindowsParts.IsPart(x.Key.app) && Chips.IsMain(x.Key.engine)).GroupBy(x => x.Key.app).ToDictionary(g => g.Key, g => (IReadOnlyDictionary<string, double>)g.ToDictionary(x => x.Key.engine, x => x.Value)); return share;
    }

    // Microsoft promises neither this function nor its answers, so a Windows without it leaves the list empty.
    static int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int need) { try { return Ask(cls, buf, len, out need); } catch (EntryPointNotFoundException) { need = 0; return -1; } }
    [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")] static extern int Ask(int cls, IntPtr buf, int len, out int need);
}

/// Pings a public server, the home router and the open game's server every two seconds, and remembers five minutes of results.
public sealed class NetMonitor
{
    const string Server = "1.1.1.1"; // Cloudflare
    readonly PingStats _stats = new(); readonly PingHealth _net = new(), _home = new(); NetHealth? _gameHealth;
    readonly object _lock = new();
    double? _ping, _router, _gamePing; string _server = "", _serverOf = "", _way = ""; int _sent, _lost, _moves; bool _hosting; double[] _guests = Array.Empty<double>(); readonly Dictionary<string, GameServer> _finds = new(StringComparer.OrdinalIgnoreCase); readonly PingPlace _place = new();
    public volatile string[] Games = Array.Empty<string>(); // the games used lately, latest first
    public volatile bool Enabled;

    public NetMonitor(bool enabled)
    {
        Enabled = enabled;
        new Thread(Loop) { IsBackground = true }.Start();
    }

    void Loop()
    {
        while (true)
        {
            if (Enabled)
                try
                {
                    _place.Look(); double? ping = Send(Server), router = Gateway() is { } g ? Send(g) : null;
                    var games = Games; foreach (var gone in _finds.Keys.Except(games, StringComparer.OrdinalIgnoreCase).ToList()) _finds.Remove(gone);
                    foreach (var one in games) { if (!_finds.TryGetValue(one, out var f)) _finds[one] = f = new(); f.Look(one, Send); }
                    int at = Array.FindIndex(games, x => _finds[x].Open); var now = at < 0 ? null : _finds[games[at]];
                    lock (_lock) { _stats.Add(ping); _net.Add(ping); _home.Add(router); _gameHealth = now?.Health; _ping = ping; _router = router; _gamePing = now?.Ping; _hosting = now?.Hosting == true; _guests = now?.Guests ?? Array.Empty<double>(); _server = now?.Name ?? ""; _serverOf = at < 0 ? "" : games[at]; (_way, _sent, _lost, _moves) = now == null ? ("", 0, 0, 0) : (now.Way, now.Sent, now.Lost, now.Moves); }
                }
                catch (Exception) { } // skip one, such as while an adapter is being unplugged
            else lock (_lock) { _stats.Clear(); _net.Clear(); _home.Clear(); _gameHealth = null; _ping = _router = _gamePing = null; _hosting = false; _guests = Array.Empty<double>(); _server = _serverOf = _way = ""; }
            Thread.Sleep(2000);
        }
    }

    static double? Send(string host)
    {
        try { using var p = new Ping(); var r = p.Send(host, 1000); return r.Status == IPStatus.Success ? r.RoundtripTime : null; }
        catch (Exception e) when (e is PingException or InvalidOperationException) { return null; }
    }

    static string? Gateway() { try { return Adapters.Gateway(); } catch (NetworkInformationException) { return null; } }

    public void Reset() { lock (_lock) _stats.Clear(); }

    public void Fill(Sample s)
    {
        lock (_lock) { s.Ping = _ping; s.GamePing = _gamePing; s.Hosting = _hosting; s.Guests = _guests; s.Server = _gamePing == null ? "" : _server; s.ServerOf = _serverOf; (s.Way, s.WaySent, s.WayLost, s.WayMoves) = (_way, _sent, _lost, _moves); s.PingCity = _place.City; s.Router = _router; s.PingOn = Enabled; s.Net = Enabled ? _stats.Now() : null; s.Loss = s.Net?.LossPercent; if (Enabled) { s.NetHealth = _net.Now(); s.RouterHealth = _home.Now(); s.GameHealth = _gameHealth; } }
    }
}
