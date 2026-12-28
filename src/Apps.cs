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
public record AppUse(string Name, double Cpu, double Ram, double Gpu, int Count = 1)
{
    /// Filled in for the apps near the top: "Google Chrome" and its icon instead of just "chrome".
    public string Label { get; set; } = Name;
    public System.Windows.Media.ImageSource? Icon { get; set; }
}

/// Per-app usage. One system call covers every process, including elevated ones, without admin rights.
public sealed class AppMonitor
{
    Dictionary<(long pid, long born), long> _cpu = new();
    IntPtr _gpu, _use; bool _noGpu;
    long _time;
    IntPtr _buf = Marshal.AllocHGlobal(1 << 20);
    int _size = 1 << 20;

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string label, System.Windows.Media.ImageSource? icon)> _known = new(StringComparer.OrdinalIgnoreCase);

    static readonly Dictionary<string, string> Plain = new(StringComparer.OrdinalIgnoreCase)
    {
        ["svchost"] = "Windows Services", ["dwm"] = "Windows Desktop Display", ["System"] = "Windows System", ["MsMpEng"] = "Microsoft Defender", ["explorer"] = "Windows Explorer",
        ["MemCompression"] = "Compressed Memory", ["Memory Compression"] = "Compressed Memory", ["Registry"] = "Windows Registry", ["csrss"] = "Windows Core Process", ["audiodg"] = "Windows Audio"
    };

    /// What is already known about a program, or null.
    public static (string label, System.Windows.Media.ImageSource? icon)? Met(string name) => _known.TryGetValue(name, out var k) ? k : null;

    /// The name people know a program by, and its icon. Read from its file once.
    public static (string label, System.Windows.Media.ImageSource? icon) Describe(string name, string? path)
    {
        if (_known.TryGetValue(name, out var k)) return k;
        k = (name, null);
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
        if (Plain.TryGetValue(name, out var plain)) k.label = plain;
        _known[name] = k;
        return k;
    }

    void Describe(List<AppUse> apps, Dictionary<string, long> pids)
    {
        var top = apps.OrderByDescending(a => a.Cpu).Take(6).Concat(apps.OrderByDescending(a => a.Ram).Take(6)).Concat(apps.OrderByDescending(a => a.Gpu).Take(6));
        foreach (var a in top)
        {
            var k = Describe(a.Name, _known.ContainsKey(a.Name) ? null : PathOf(pids[a.Name]));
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

    public List<AppUse> Read(bool withGpu)
    {
        int st, tries = 0;
        while ((st = NtQuerySystemInformation(5, _buf, _size, out int need)) == unchecked((int)0xC0000004))
        {
            if (need < 0 || need > 64 << 20 || ++tries > 10) return new(); // the list takes about 1 MB; an odd answer must not keep this going
            _size = need + (1 << 18);
            _buf = Marshal.ReAllocHGlobal(_buf, _size);
        }
        if (st != 0) return new();
        long now = Stopwatch.GetTimestamp();
        double span = _time == 0 ? 0 : (now - _time) * 1e7 / Stopwatch.Frequency * Environment.ProcessorCount;
        _time = now;

        var cpuNow = new Dictionary<(long, long), long>();
        var names = new Dictionary<long, string>();
        var sum = new Dictionary<string, (double cpu, double ram, int n)>();
        for (var p = _buf; ;)
        {
            // SYSTEM_PROCESS_INFORMATION, 64-bit layout
            int next = Marshal.ReadInt32(p);
            long pid = Marshal.ReadInt64(p, 80);
            if (pid != 0)
            {
                int len = (ushort)Marshal.ReadInt16(p, 56) / 2;
                string name = len > 0 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 64), len) : "System";
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                var key = (pid, Marshal.ReadInt64(p, 32));
                long cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48);
                cpuNow[key] = cpu; names[pid] = name;
                double used = span > 0 && _cpu.TryGetValue(key, out long old) ? (cpu - old) / span * 100 : 0;
                var a = sum.GetValueOrDefault(name);
                sum[name] = (a.cpu + used, a.ram + Marshal.ReadInt64(p, 8) / 1073741824.0, a.n + 1);
            }
            if (next == 0) break;
            p += next;
        }
        _cpu = cpuNow;
        var gpu = withGpu ? ReadGpu(names) : new();
        var apps = sum.Select(x => new AppUse(x.Key, x.Value.cpu, x.Value.ram, gpu.GetValueOrDefault(x.Key), x.Value.n)).ToList();
        var pids = new Dictionary<string, long>();
        foreach (var n in names) pids.TryAdd(n.Value, n.Key);
        Describe(apps, pids);
        return apps;
    }

    Dictionary<string, double> ReadGpu(Dictionary<long, string> names)
    {
        // pid_1234_luid_0x.._0x.._phys_0_eng_0_engtype_3D: one number for each process and part of the card.
        var engines = new Dictionary<(string app, string engine), double>();
        if (_gpu == IntPtr.Zero) { if (_noGpu || Perf.PdhOpenQuery(null, IntPtr.Zero, out _gpu) != 0) return new(); _noGpu = Perf.PdhAddEnglishCounter(_gpu, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _use) != 0; }
        if (_noGpu || Perf.PdhCollectQueryData(_gpu) != 0) return new();
        Perf.Values(_use, (name, v) =>
        {
            var parts = name.Split('_', 3); if (parts.Length < 3 || !long.TryParse(parts[1], out long pid) || !names.TryGetValue(pid, out var app)) return;
            var k = (app, parts[2]); engines[k] = engines.GetValueOrDefault(k) + v;
        });
        return engines.GroupBy(x => x.Key.app).ToDictionary(g => g.Key, g => Math.Clamp(g.Max(x => x.Value), 0, 100));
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
    double? _ping, _router, _gamePing; string _server = "", _serverOf = ""; bool _hosting; double[] _guests = Array.Empty<double>(); readonly Dictionary<string, GameServer> _finds = new(StringComparer.OrdinalIgnoreCase); readonly PingPlace _place = new();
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
                    lock (_lock) { _stats.Add(ping); _net.Add(ping); _home.Add(router); _gameHealth = now?.Health; _ping = ping; _router = router; _gamePing = now?.Ping; _hosting = now?.Hosting == true; _guests = now?.Guests ?? Array.Empty<double>(); _server = now?.Name ?? ""; _serverOf = at < 0 ? "" : games[at]; }
                }
                catch (Exception) { } // skip one, such as while an adapter is being unplugged
            else lock (_lock) { _stats.Clear(); _net.Clear(); _home.Clear(); _gameHealth = null; _ping = _router = _gamePing = null; _hosting = false; _guests = Array.Empty<double>(); _server = _serverOf = ""; }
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
        lock (_lock) { s.Ping = _ping; s.GamePing = _gamePing; s.Hosting = _hosting; s.Guests = _guests; s.Server = _gamePing == null ? "" : _server; s.ServerOf = _serverOf; s.PingCity = _place.City; s.Router = _router; s.PingOn = Enabled; s.Net = Enabled ? _stats.Now() : null; s.Loss = s.Net?.LossPercent; if (Enabled) { s.NetHealth = _net.Now(); s.RouterHealth = _home.Now(); s.GameHealth = _gameHealth; } }
    }
}
