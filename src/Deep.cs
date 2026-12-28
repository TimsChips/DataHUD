using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DataHUD;

/// One second of what Windows keeps count of, for the charts of Inspect. Sizes are in GB, delays in ms.
public sealed record Deep
{
    public double? Switches, Calls, Interrupts, Queue, User, Kernel, Dpc, Interrupt, Processes, Threads, Handles, C1, C2, C3;
    public double? InUse, Modified, Standby, Free, Commit, CommitLimit, Compressed, Paged, Nonpaged, Cached, Faults, HardFaults, PagesOut, PageFile;
    public double? ReadMs, WriteMs, DiskQueue; // of the slowest drive
    public double? Resent, SegmentsIn, SegmentsOut, Open;
    public Dictionary<string, double> Engines = new(); // "Copy" -> %
    public double? SharedVram, MemClock;
}

public sealed record DriveUse(string Name, double Active, double? ReadMs, double? WriteMs, double Queue, double Reads, double Writes, double ReadRate, double WriteRate);
/// Memory is what Task Manager's Processes page shows: its own memory that is in RAM. Committed can partly be in the page file, and InRam counts shared parts too.
/// Engines: how much of each part of the graphics card it uses, for adding up an app. App is the program it belongs to; Key and Depth place a row in a list that opens.
public sealed record Proc(long Id, string Name, double Cpu, double Memory, double Committed, double InRam, double Gpu, double Vram, double Io, int Threads, int Handles, int Priority, int Count = 1, Fold Fold = Fold.Closed, IReadOnlyDictionary<string, double>? Engines = null, long Born = 0, string App = "", AppKind Kind = AppKind.Background, string Key = "", int Depth = 0);
/// How a row of a grouped list shows: an app that can be opened, one that is open, or one process under it.
public enum Fold { Closed, Open, Inside }
public sealed record Sockets(string App, int Online, int Local, int Listening);

/// The lists that go with the newest second. They are too long to remember for an hour.
public sealed class DeepLists
{
    public Deep Now = new();
    public double[] Clocks = Array.Empty<double>(); // GHz of each thread
    public int Parked; public double Timer; // ms
    public List<DriveUse> Drives = new();
    public List<Proc> Procs = new();
    public List<Sockets> Sockets = new();
    public string Adapter = ""; public double LinkSpeed; public int Mtu; public long Errors, Discards;
    public string? Limit; public int? PState, Lanes, MaxLanes, Gen, MaxGen;
}

/// Reads the deeper numbers once a second on a thread of its own, and only while Inspect is open.
public sealed class DeepReader
{
    public volatile DeepLists? Last;
    readonly ManualResetEventSlim _go = new(false);
    bool _started;
    public bool On
    {
        get => _go.IsSet;
        set
        {
            if (value == _go.IsSet) return;
            if (!value) { _go.Reset(); Last = null; return; }
            _go.Set(); if (_started) return;
            _started = true; new Thread(Loop) { IsBackground = true, Name = "Inspect", Priority = ThreadPriority.BelowNormal }.Start();
        }
    }

    /// Developer check: the average time one reading takes, in ms of processor time and of waiting.

    void Loop()
    {
        Pdh? main = null, gpu = null; var clock = new Stopwatch(); int n = 0;
        while (true)
        {
            if (!_go.IsSet) { main?.Dispose(); gpu?.Dispose(); main = gpu = null; _cpu.Clear(); _io.Clear(); _time = 0; _go.Wait(); }
            clock.Restart();
            try
            {
                if (main == null) { main = Counters(); gpu = Gpu(); main.Collect(); gpu.Collect(); n = 0; Snapshot(new()); Thread.Sleep(500); }
                var x = Read(main, gpu!, n++); if (_go.IsSet) Last = x;
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or NetworkInformationException or ArgumentException) { } // skip one bad second
            Thread.Sleep((int)Math.Clamp(1000 - clock.ElapsedMilliseconds, 100, 1000));
        }
    }

    const string Cpu = @"\Processor Information(_Total)\", Each = @"\Processor Information(*)\", Mem = @"\Memory\", Disk = @"\PhysicalDisk(*)\";
    static Pdh Counters() => new(@"\System\Context Switches/sec", @"\System\System Calls/sec", @"\System\Processor Queue Length", @"\System\Processes", @"\System\Threads",
        Cpu + "Interrupts/sec", Cpu + "% User Time", Cpu + "% Privileged Time", Cpu + "% DPC Time", Cpu + "% Interrupt Time", Cpu + "% C1 Time", Cpu + "% C2 Time", Cpu + "% C3 Time", Each + "% Processor Performance", Each + "Parking Status",
        Mem + "Committed Bytes", Mem + "Commit Limit", Mem + "Standby Cache Normal Priority Bytes", Mem + "Standby Cache Reserve Bytes", Mem + "Standby Cache Core Bytes", Mem + "Modified Page List Bytes", Mem + "Free & Zero Page List Bytes",
        Mem + "Pool Paged Bytes", Mem + "Pool Nonpaged Bytes", Mem + "Cache Bytes", Mem + "Page Faults/sec", Mem + "Page Reads/sec", Mem + "Pages Output/sec", @"\Paging File(_Total)\% Usage",
        Disk + "% Idle Time", Disk + "Avg. Disk sec/Read", Disk + "Avg. Disk sec/Write", Disk + "Current Disk Queue Length", Disk + "Disk Reads/sec", Disk + "Disk Writes/sec", Disk + "Disk Read Bytes/sec", Disk + "Disk Write Bytes/sec",
        @"\TCPv4\Segments Retransmitted/sec", @"\TCPv6\Segments Retransmitted/sec", @"\TCPv4\Segments Received/sec", @"\TCPv6\Segments Received/sec", @"\TCPv4\Segments Sent/sec", @"\TCPv6\Segments Sent/sec");
    static Pdh Gpu() => new(@"\GPU Engine(*)\Utilization Percentage", @"\GPU Process Memory(*)\Local Usage", @"\GPU Adapter Memory(*)\Shared Usage");

    bool _ready; readonly Dictionary<(long, long), bool> _real = new();
    readonly double _base = Logic.BaseMhz() / 1000;
    Dictionary<string, double> _engines = new(); Dictionary<long, double> _gpuBy = new(), _vramBy = new(); Dictionary<long, Dictionary<string, double>> _enginesBy = new(); double? _shared; List<Sockets> _sockets = new(); List<Proc> _procs = new();

    DeepLists Read(Pdh p, Pdh g, int n)
    {
        p.Collect(); const double GB = 1L << 30;
        double? G(string c) => p.One(c) / GB; double? Sum(string a, string b) => p.One(a) is var x && p.One(b) is var y && x == null && y == null ? null : (x ?? 0) + (y ?? 0);
        var d = new Deep
        {
            Switches = p.One(@"\System\Context Switches/sec"), Calls = p.One(@"\System\System Calls/sec"), Queue = p.One(@"\System\Processor Queue Length"), Processes = p.One(@"\System\Processes"), Threads = p.One(@"\System\Threads"), Interrupts = p.One(Cpu + "Interrupts/sec"),
            User = p.One(Cpu + "% User Time"), Kernel = p.One(Cpu + "% Privileged Time"), Dpc = p.One(Cpu + "% DPC Time"), Interrupt = p.One(Cpu + "% Interrupt Time"), C1 = p.One(Cpu + "% C1 Time"), C2 = p.One(Cpu + "% C2 Time"), C3 = p.One(Cpu + "% C3 Time"),
            Commit = G(Mem + "Committed Bytes"), CommitLimit = G(Mem + "Commit Limit"), Modified = G(Mem + "Modified Page List Bytes"), Free = G(Mem + "Free & Zero Page List Bytes"),
            Standby = G(Mem + "Standby Cache Normal Priority Bytes") + (G(Mem + "Standby Cache Reserve Bytes") ?? 0) + (G(Mem + "Standby Cache Core Bytes") ?? 0),
            Paged = G(Mem + "Pool Paged Bytes"), Nonpaged = G(Mem + "Pool Nonpaged Bytes"), Cached = G(Mem + "Cache Bytes"), Faults = p.One(Mem + "Page Faults/sec"), HardFaults = p.One(Mem + "Page Reads/sec"), PagesOut = p.One(Mem + "Pages Output/sec"), PageFile = p.One(@"\Paging File(_Total)\% Usage"),
            Resent = Sum(@"\TCPv4\Segments Retransmitted/sec", @"\TCPv6\Segments Retransmitted/sec"), SegmentsIn = Sum(@"\TCPv4\Segments Received/sec", @"\TCPv6\Segments Received/sec"), SegmentsOut = Sum(@"\TCPv4\Segments Sent/sec", @"\TCPv6\Segments Sent/sec")
        };
        var m = new MEMORY { Length = (uint)Marshal.SizeOf<MEMORY>() }; if (GlobalMemoryStatusEx(ref m)) d.InUse = Math.Max(0, m.Total / GB - (d.Modified + d.Standby + d.Free ?? m.Free / GB));
        var pi = new PERF { Size = (uint)Marshal.SizeOf<PERF>() }; if (GetPerformanceInfo(ref pi, pi.Size)) { d.Processes = pi.Processes; d.Threads = pi.Threads; d.Handles = pi.Handles; } // the counter for threads also counts some that have ended (about 1% more)
        var l = new DeepLists { Now = d };

        var speed = p.Many(Each + "% Processor Performance").Where(x => !x.name.Contains("_Total")).OrderBy(x => Place(x.name)).ToList();
        if (_base > 0) l.Clocks = speed.Select(x => x.value * _base / 100).ToArray();
        l.Parked = p.Many(Each + "Parking Status").Count(x => !x.name.Contains("_Total") && x.value > 0);
        if (NtQueryTimerResolution(out _, out _, out uint tick) == 0) l.Timer = tick / 10000.0;

        // The delay of a drive that did nothing this second is unknown, not zero.
        var disk = new[] { "% Idle Time", "Avg. Disk sec/Read", "Avg. Disk sec/Write", "Current Disk Queue Length", "Disk Reads/sec", "Disk Writes/sec", "Disk Read Bytes/sec", "Disk Write Bytes/sec" }.Select(c => p.Many(Disk + c).GroupBy(x => x.name).ToDictionary(x => x.Key, x => x.First().value)).ToArray();
        foreach (var name in disk[0].Keys.Where(k => k != "_Total"))
        {
            double V(int i) => disk[i].GetValueOrDefault(name);
            l.Drives.Add(new(DriveName(name), Math.Clamp(100 - V(0), 0, 100), V(4) > 0 ? V(1) * 1000 : null, V(5) > 0 ? V(2) * 1000 : null, V(3), V(4), V(5), V(6) / Logic.MB, V(7) / Logic.MB));
        }
        l.Drives.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name)); d.ReadMs = l.Drives.Max(x => x.ReadMs); d.WriteMs = l.Drives.Max(x => x.WriteMs); d.DiskQueue = l.Drives.Count > 0 ? l.Drives.Max(x => x.Queue) : null;

        if (n % 2 == 0) // the long lists take the most work, so every other second
        {
            g.Collect(); var all = g.Many(@"\GPU Engine(*)\Utilization Percentage"); var engine = new Dictionary<string, double>(); var by = new Dictionary<(long, string), double>();
            foreach (var (name, v) in all) if (v > 0 && Engine(name) is { } e) { if (Chips.IsMain(name)) engine[e.engine] = engine.GetValueOrDefault(e.engine) + v; by[(e.pid, e.engine)] = by.GetValueOrDefault((e.pid, e.engine)) + v; }
            _engines = EngineKinds.ToDictionary(k => k, k => Math.Min(100, engine.Where(e => Kind(e.Key) == k).Select(e => e.Value).DefaultIfEmpty(0).Max()));
            if (all.Count == 0) _engines = new();
            _gpuBy = by.Where(x => Chips.IsMain(x.Key.Item2)).GroupBy(x => x.Key.Item1).ToDictionary(x => x.Key, x => Math.Min(100, x.Max(e => e.Value)));
            _enginesBy = by.GroupBy(x => x.Key.Item1).ToDictionary(x => x.Key, x => x.ToDictionary(e => e.Key.Item2, e => e.Value));
            // "Dedicated Usage" gives the desktop everyone's windows as well, several GB too many.
            _vramBy = g.Many(@"\GPU Process Memory(*)\Local Usage").Where(x => Chips.IsMain(x.name)).GroupBy(x => Pid(x.name)).ToDictionary(x => x.Key, x => x.Sum(v => v.value) / GB);
            var shared = g.Many(@"\GPU Adapter Memory(*)\Shared Usage").Where(x => Chips.IsMain(x.name)).ToList(); _shared = shared.Count > 0 ? shared.Sum(x => x.value) / GB : null;
            var names = new Dictionary<long, string>(); _procs = Snapshot(names); if (!_ready) { _ready = true; AppTree.Nest(_procs, null, "", (_, _) => true, x => x.Cpu, false, out _); } // once here, so .NET has it ready before the Processes tab is clicked
            _sockets = Connections(names);
        }
        d.Engines = _engines; d.SharedVram = _shared; l.Procs = _procs; l.Sockets = _sockets; d.Open = _sockets.Sum(s => s.Online);
        d.Compressed = _procs.FirstOrDefault(x => x.Name is "Memory Compression" or "MemCompression")?.InRam;
        Net(l); Nvidia(l); return l;
    }

    // ---- names Windows gives things ----

    /// "0,3" is thread 3 of the first processor group.
    static int Place(string name) => name.Split(',').Aggregate(0, (n, x) => n * 1000 + (int.TryParse(x, out int v) ? v : 0));
    /// "0 C: D:" is the first drive, holding both.
    public static string DriveName(string name) => name.IndexOf(' ') is var i and > 0 ? name[(i + 1)..].ToUpperInvariant() : "Disk " + name;
    static long Pid(string name) => name.StartsWith("pid_", StringComparison.OrdinalIgnoreCase) && long.TryParse(name.AsSpan(4, Math.Max(0, name.IndexOf('_', 4) - 4)), out long id) ? id : 0;

    /// "pid_12_luid_0x0_0x9_phys_0_eng_3_engtype_Copy": which process, and which engine of which card.
    public static (long pid, string engine)? Engine(string name) => name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase) is var i and > 0 && Pid(name) is var id ? (id, name[(i + 1)..]) : null;
    public static readonly string[] EngineKinds = { "3D", "Compute", "Copy", "Video Decode", "Video Encode" };
    /// Every maker names its engines a little differently.
    public static string Kind(string engine)
    {
        int i = engine.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase); string t = i < 0 ? "" : engine[(i + 8)..].ToLowerInvariant().Replace(" ", "").Replace("_", "");
        return t.Contains("3d") || t.StartsWith("graphics", StringComparison.Ordinal) ? "3D" : t.Contains("compute") || t.StartsWith("cuda", StringComparison.Ordinal) ? "Compute" : t.StartsWith("copy", StringComparison.Ordinal) ? "Copy" : t.Contains("encode") ? "Video Encode" : t.Contains("decode") || t.StartsWith("videocodec", StringComparison.Ordinal) ? "Video Decode" : "";
    }

    // ---- processes ----

    IntPtr _buf = Marshal.AllocHGlobal(1 << 20); int _size = 1 << 20; long _time;
    Dictionary<(long, long), long> _cpu = new(), _io = new(); readonly AppTree _tree = new();

    List<Proc> Snapshot(Dictionary<long, string> names)
    {
        int st, tries = 0; while ((st = NtQuerySystemInformation(5, _buf, _size, out int need)) == unchecked((int)0xC0000004)) { if (need < 0 || need > 64 << 20 || ++tries > 10) return new(); _size = need + (1 << 18); _buf = Marshal.ReAllocHGlobal(_buf, _size); }
        var all = new List<Proc>(); var ties = new List<AppTree.One>(); if (st != 0) return all;
        long now = Stopwatch.GetTimestamp(); double secs = _time == 0 ? 0 : (now - _time) / (double)Stopwatch.Frequency; _time = now; var cpus = new Dictionary<(long, long), long>(); var ios = new Dictionary<(long, long), long>();
        for (var p = _buf; ;)
        {
            int next = Marshal.ReadInt32(p); long id = Marshal.ReadInt64(p, 80);
            if (id != 0)
            {
                int len = (ushort)Marshal.ReadInt16(p, 56) / 2; string name = len > 0 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 64), len) : "System"; bool exe = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); if (exe) name = name[..^4];
                var key = (id, Marshal.ReadInt64(p, 32)); if (WindowsParts.Signed(name)) { if (!_real.TryGetValue(key, out bool real)) _real[key] = real = WindowsParts.Real(name, exe, id, Marshal.ReadInt64(p, 88), () => AppMonitor.PlaceOf(id)); if (!real) name += ".exe"; } // as on the Apps tab
                long cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48), io = Marshal.ReadInt64(p, 232) + Marshal.ReadInt64(p, 240); cpus[key] = cpu; ios[key] = io; names[id] = name; ties.Add(new(id, key.Item2, Marshal.ReadInt64(p, 88), name));
                all.Add(new(id, name, secs > 0 && _cpu.TryGetValue(key, out long was) ? (cpu - was) / 1e7 / secs / Environment.ProcessorCount * 100 : 0, Marshal.ReadInt64(p, 8) / 1073741824.0, Marshal.ReadInt64(p, 200) / 1073741824.0, Marshal.ReadInt64(p, 144) / 1073741824.0,
                    _gpuBy.GetValueOrDefault(id), _vramBy.GetValueOrDefault(id), secs > 0 && _io.TryGetValue(key, out was) ? Math.Max(0, io - was) / Logic.MB / secs : 0, Marshal.ReadInt32(p, 4), Marshal.ReadInt32(p, 96), Marshal.ReadInt32(p, 72), Engines: _enginesBy.GetValueOrDefault(id), Born: key.Item2));
            }
            if (next == 0) break; p += next;
        }
        _cpu = cpus; _io = ios; if (_real.Count > cpus.Count + 200) foreach (var gone in _real.Keys.Where(k => !cpus.ContainsKey(k)).ToList()) _real.Remove(gone); var small = new HashSet<long>(); var apps = _tree.Sort(ties, AppTree.Windowed(small), small);
        for (int i = 0; i < all.Count; i++) { var (app, kind) = apps[all[i].Id]; all[i] = all[i] with { App = app, Kind = kind }; }
        return all;
    }

    /// The word Task Manager uses for a base priority.
    public static string Priority(int p) => p switch { >= 24 => "Realtime", >= 13 => "High", >= 9 => "Above Normal", 8 => "Normal", >= 5 => "Below Normal", _ => "Low" };

    // ---- network ----

    static List<Sockets> Connections(Dictionary<long, string> names)
    {
        var all = new Dictionary<string, (int online, int local, int listening)>();
        foreach (var c in Tcp.Read())
        {
            string app = names.GetValueOrDefault(c.Owner, "System"); var a = all.GetValueOrDefault(app);
            all[app] = c.Listening ? (a.online, a.local, a.listening + 1) : System.Net.IPAddress.IsLoopback(c.To) ? (a.online, a.local + 1, a.listening) : (a.online + 1, a.local, a.listening);
        }
        return all.Select(a => new Sockets(a.Key, a.Value.online, a.Value.local, a.Value.listening)).OrderByDescending(a => a.Online).ThenByDescending(a => a.Local + a.Listening).ToList();
    }

    static void Net(DeepLists l)
    {
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var ip = n.GetIPProperties(); if (ip.GatewayAddresses.Count == 0) continue;
            var s = n.GetIPStatistics(); l.Adapter = n.Description; l.LinkSpeed = n.Speed; l.Errors = s.IncomingPacketsWithErrors + s.OutgoingPacketsWithErrors; l.Discards = s.IncomingPacketsDiscarded + s.OutgoingPacketsDiscarded;
            try { l.Mtu = ip.GetIPv4Properties()?.Mtu ?? 0; } catch (NetworkInformationException) { }
            return;
        }
    }

    // ---- NVIDIA ----

    IntPtr _card; bool _asked;
    void Nvidia(DeepLists l)
    {
        try
        {
            if (!_asked) { _asked = true; if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(Sensors.MainCard(), out _card) != 0) _card = default; }
            if (_card == default) return;
            if (nvmlDeviceGetPerformanceState(_card, out int state) != 0) { _asked = false; return; } // a new driver was installed: connect again next time
            l.PState = state;
            if (nvmlDeviceGetCurrPcieLinkGeneration(_card, out int v) == 0) l.Gen = v; if (nvmlDeviceGetCurrPcieLinkWidth(_card, out v) == 0) l.Lanes = v;
            if (nvmlDeviceGetMaxPcieLinkGeneration(_card, out v) == 0) l.MaxGen = v; if (nvmlDeviceGetMaxPcieLinkWidth(_card, out v) == 0) l.MaxLanes = v;
            if (nvmlDeviceGetClockInfo(_card, 2, out uint mhz) == 0) l.Now.MemClock = mhz / 1000.0;
            if (nvmlDeviceGetCurrentClocksThrottleReasons(_card, out ulong why) == 0) l.Limit = Why(why);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { _card = default; }
    }

    /// What keeps the clock from going higher. Several can be true at once; the one that matters most is named.
    public static string Why(ulong r) => (r & 0x60) != 0 ? "Heat" : (r & 0x88) != 0 ? "Power Supply" : (r & 0x4) != 0 ? "Power Limit" : (r & 0x200) != 0 ? "Board Limit" : (r & 0x400) != 0 ? "Voltage" : (r & 0x102) != 0 ? "Clock Setting" : (r & 0x10) != 0 ? "Sync Boost" : (r & 0x1) != 0 ? "Nothing to Do" : "Nothing";

    [StructLayout(LayoutKind.Sequential)] struct MEMORY { public uint Length, Load; public ulong Total, Free, A, B, C, D, E; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY m);
    [StructLayout(LayoutKind.Sequential)] struct PERF { public uint Size; public nuint A, B, C, D, E, F, G, H, I, J; public uint Handles, Processes, Threads; }
    [DllImport("psapi.dll")] static extern bool GetPerformanceInfo(ref PERF p, uint size);
    // Microsoft promises neither this function nor its answers, so a Windows without it leaves the list empty.
    static int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int need) { try { return Ask(cls, buf, len, out need); } catch (EntryPointNotFoundException) { need = 0; return -1; } }
    [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")] static extern int Ask(int cls, IntPtr buf, int len, out int need);
    static int NtQueryTimerResolution(out uint longest, out uint shortest, out uint now) { try { return AskTimer(out longest, out shortest, out now); } catch (EntryPointNotFoundException) { longest = shortest = now = 0; return -1; } }
    [DllImport("ntdll.dll", EntryPoint = "NtQueryTimerResolution")] static extern int AskTimer(out uint longest, out uint shortest, out uint now);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPerformanceState(IntPtr d, out int v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr d, out int v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrPcieLinkWidth(IntPtr d, out int v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMaxPcieLinkGeneration(IntPtr d, out int v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMaxPcieLinkWidth(IntPtr d, out int v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr d, int type, out uint mhz);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr d, out ulong r);
}

/// Windows' performance counters, all read in one go. The English names work in every language of Windows.
public sealed class Pdh : IDisposable
{
    IntPtr _query; readonly Dictionary<string, IntPtr> _counters = new(); byte[] _buf = new byte[1 << 16];
    public Pdh(params string[] paths)
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) throw new InvalidOperationException("Windows' counters didn't open");
        foreach (var p in paths) if (PdhAddEnglishCounter(_query, p, IntPtr.Zero, out var c) == 0) _counters[p] = c; // one this PC lacks stays unknown
    }
    public void Collect() => PdhCollectQueryData(_query);
    public double? One(string path) => _counters.TryGetValue(path, out var c) && PdhGetFormattedCounterValue(c, Format, IntPtr.Zero, out var v) == 0 && v.Status <= 1 && double.IsFinite(v.Value) ? v.Value : null;

    const int Format = 0x200 | 0x8000; // as a double, and not cut off at 100
    public List<(string name, double value)> Many(string path)
    {
        var all = new List<(string, double)>(); if (!_counters.TryGetValue(path, out var c)) return all;
        for (int i = 0; i < 4; i++)
        {
            int size = _buf.Length; var pin = GCHandle.Alloc(_buf, GCHandleType.Pinned);
            try
            {
                int st = PdhGetFormattedCounterArray(c, Format, ref size, out int count, pin.AddrOfPinnedObject());
                if (st == 0) { for (int k = 0; k < count; k++) { int at = k * 24; if (BitConverter.ToUInt32(_buf, at + 8) <= 1 && BitConverter.ToDouble(_buf, at + 16) is var v && double.IsFinite(v)) all.Add((Marshal.PtrToStringUni((IntPtr)BitConverter.ToInt64(_buf, at)) ?? "", v)); } return all; }
                if (st != unchecked((int)0x800007D2)) return all; // anything but "needs more room"
            }
            finally { pin.Free(); }
            _buf = new byte[size + (1 << 14)];
        }
        return all;
    }
    public void Dispose() { if (_query != default) PdhCloseQuery(_query); _query = default; }

    [StructLayout(LayoutKind.Sequential)] struct VALUE { public uint Status; public double Value; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr counter, int format, IntPtr type, out VALUE value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr counter, int format, ref int size, out int count, IntPtr items);
    [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
}
