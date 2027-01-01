using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

// Windows' own folder only, so a file placed next to DataHUD is never loaded in place of a real one.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace DataHUD;

/// Counters of one kind, read together. Windows hands over the whole kind for every single question, so asking once is much cheaper.
sealed class Counters
{
    readonly PerformanceCounterCategory? _cat; InstanceDataCollectionCollection? _old, _new;
    public readonly string[] Names;
    public Counters(string name) { try { _cat = new(name); _new = _cat.ReadCategory(); Names = _cat.GetInstanceNames(); } catch (Exception) { _cat = null; Names = Array.Empty<string>(); } }
    public void Read() { _old = _new; try { _new = _cat?.ReadCategory(); } catch (Exception) { _new = null; } }
    public double? Get(string counter, string instance)
    {
        try { return _old?[counter]?[instance] is { } a && _new?[counter]?[instance] is { } b ? CounterSample.Calculate(a.Sample, b.Sample) : null; } catch (Exception) { return null; }
    }
}

/// The network adapters in use. Asking Windows for the list takes far longer than reading their traffic, so it is asked again only after a change or half a minute.
public static class Adapters
{
    static volatile NetworkInterface[]? _all; static long _at; static string? _gateway;
    static Adapters() { NetworkChange.NetworkAddressChanged += (_, _) => Forget(); NetworkChange.NetworkAvailabilityChanged += (_, _) => Forget(); }
    public static void Forget() => _all = null;
    static readonly object Lock = new();
    public static NetworkInterface[] InUse()
    {
        lock (Lock)
        {
            if (_all is { } had && Environment.TickCount64 - _at < 30_000) return had;
            _at = Environment.TickCount64; var now = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToArray();
            _gateway = now.SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(System.Net.IPAddress.Any))?.ToString();
            return _all = now;
        }
    }
    public static string? Gateway() { InUse(); return _gateway; }
    /// Wi-Fi or cable, of the one that leads to the internet. No names.
    public static string Kind() { var n = InUse().FirstOrDefault(x => x.GetIPProperties().GatewayAddresses.Any(a => a.Address.ToString() == _gateway)); return n?.NetworkInterfaceType switch { NetworkInterfaceType.Wireless80211 => "Wi-Fi", NetworkInterfaceType.Ethernet => "cable", _ => "" }; }
}

public sealed class Sensors
{
    readonly string _map; readonly OwnSensors _ownPart = new(); long _heatAt; Dictionary<string, double> _heat = new();
    readonly Counters _cpu = new("Processor Information"), _disk = new("PhysicalDisk"); readonly string[] _cores, _idle;
    readonly double _baseMhz;
    IntPtr _gpu; int _gpuMisses; Gpu? _windows;
    double? _vramTotal;
    readonly Dictionary<string, (long rx, long tx)> _net = new();
    long _netTime;
    public volatile bool WantRaw; OwnExtra? _extra;
    public List<Raw> LastRaw { get; private set; } = new();

    public Sensors(string map, bool nvidia = true)
    {
        _map = map;
        _cores = _cpu.Names.Where(i => !i.Contains("_Total")).OrderBy(i => i.Split(',').Aggregate(0, (n, x) => n * 1000 + (int.TryParse(x, out int v) ? v : 0))).ToArray();
        _idle = _disk.Names.Where(i => i != "_Total").ToArray();
        _baseMhz = Logic.BaseMhz();
        System.Threading.Tasks.Task.Run(DriveHeat.Learn);
        try { if (nvidia && nvmlInit_v2() == 0) { nvmlDeviceGetHandleByIndex_v2(MainCard(), out _gpu); _gpuName = NameOf(_gpu); Chips.Nvidia = _gpu != IntPtr.Zero; Logic.CardLimit = Logic.Card(Gives(3), Gives(1)); } }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        if (_gpu == IntPtr.Zero) _vramTotal = LargestVram();
    }

    readonly ClockSpeed _clock = new(); ClockSpeed[]? _speeds; // of all threads together, and of each
    static double? Pct(double? v) => v is { } x ? Math.Clamp(x, 0, 100) : null;

    public Sample Read()
    {
        _cpu.Read(); _disk.Read(); var cores = _cores.Select(c => Pct(_cpu.Get("% Processor Time", c))).ToList();
        var s = new Sample
        {
            Cores = cores.Any(c => c != null) ? cores.Select(c => c ?? 0).ToArray() : null, // Windows can skip a second; that is no 0%
            CpuLoad = Pct(_cpu.Get(Logic.LoadCounter, "_Total")),
            CpuCoreMax = cores.Max(),
            CpuClock = _baseMhz > 0 ? _clock.Next(_cpu.Get("% Processor Performance", "_Total")) * _baseMhz / 100 / 1000 : null,
            DiskActive = Pct(100 - _idle.Select(i => _disk.Get("% Idle Time", i)).Min()),
            DiskRate = _disk.Get("Disk Bytes/sec", "_Total") / Logic.MB,
        };
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref m))
        {
            s.RamTotal = m.ullTotalPhys / 1073741824.0;
            s.RamUsed = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
            s.Room = m.ullAvailPageFile / 1073741824.0; s.RoomTotal = m.ullTotalPageFile / 1073741824.0; s.RoomMore = PageFile.More(s.RamTotal, s.Room, s.RoomTotal);
        }
        ReadGpu(s); ReadNet(s);
        var raw = new List<Raw>();
        ReadHwinfo(s, raw);
        // HWiNFO64 stays the main one while the two are compared, and after that until someone decides otherwise.
        bool there = s.HwinfoOk; var theirs = (s.CpuTemp, s.CpuPower, s.Fps, s.Drawing); HwinfoShares = s.HwinfoOk; HwinfoReads = s.HwinfoOk && theirs.CpuTemp != null; bool keep = KeepHwinfo && HwinfoReads; var ours = keep ? new Sample() : s;
        if (_ownPart.Fill(ours)) { if (!keep) s.HwinfoOk = true; Check?.Add(theirs.CpuTemp, theirs.CpuPower, theirs.Fps, theirs.Drawing, ours.CpuTemp, ours.CpuPower, ours.Fps, ours.Drawing, ours.FpsLow); }
        s.OwnHeat = !keep && _ownPart.GaveHeat; if (s.FpsLow != null) s.LowBy ??= "hwinfo";
        s.From = Whose(s.CpuTemp != null, !keep && _ownPart.GaveHeat, s.Fps != null, !keep && _ownPart.GaveFps);
        if (s.Drives.Count == 0) { if (_heatAt == 0 || Environment.TickCount64 - _heatAt > 10_000) { _heatAt = Environment.TickCount64; _heat = DriveHeat.All(); } foreach (var (k, v) in _heat) s.Drives[k] = v; }
        // An AMD or Intel card while HWiNFO64 is closed: Windows knows the main numbers too. Not on battery, so the card can sleep.
        // Its load always comes from Windows, which counts the busiest part as Task Manager and the list of apps do.
        if (_gpu == IntPtr.Zero && !_resting) { _windows ??= new(); if (s.GpuTemp == null && s.GpuLoad == null && !Power.OnBattery) _windows.Read(s); else _windows.Load(s); }
        Alone = !there && s.HwinfoOk; if (Alone && _gpu != IntPtr.Zero) NvMore.Fill(s, _gpuName ?? ""); if (!Alone) _speeds = null; else _speeds ??= _cores.Select(_ => new ClockSpeed()).ToArray(); if (Alone) OwnRaw.Fill(raw, s, Chip, _gpuName ?? "", _baseMhz > 0 ? _cores.Select((c, i) => _speeds![i].Next(_cpu.Get("% Processor Performance", c)) * _baseMhz / 100).ToArray() : Array.Empty<double?>(), WantRaw ? _extra ??= new() : null, _gpu);
        if (raw.Count > 0 && Bios.Last is { } start) { double b = start.Ms / 1000.0; raw.Add(new(8, "Motherboard: Last Start", Bios.Label, "s", b, b, b, b)); }
        LastRaw = raw;
        return s;
    }

    /// Who gave the CPU temperature and the FPS, for sharing results.
    public static string? Whose(bool heat, bool ownHeat, bool fps, bool ownFps) => (heat, fps) switch { (false, false) => null, (true, false) => ownHeat ? "own" : "hwinfo", (false, true) => ownFps ? "own" : "hwinfo", _ => ownHeat != ownFps ? "mixed" : ownHeat ? "own" : "hwinfo" };

    bool _resting, _sharing, _bare;
    /// Asking an NVIDIA card can keep it from sleeping, which costs a laptop battery time. HWiNFO64 has its readings anyway, so on battery those will do.
    void Rest(bool on)
    {
        if (on == _resting) return;
        try
        {
            if (on) { if (_gpu == IntPtr.Zero) return; nvmlShutdown(); _gpu = IntPtr.Zero; _vramTotal ??= LargestVram(); }
            else if (nvmlInit_v2() == 0) nvmlDeviceGetHandleByIndex_v2(MainCard(), out _gpu);
            _resting = on;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
    }

    void ReadGpu(Sample s)
    {
        Rest(Power.OnBattery && _sharing && !_bare);
        if (_gpu == IntPtr.Zero) return;
        if (nvmlDeviceGetTemperature(_gpu, 0, out var t) == 0) { s.GpuTemp = t; _gpuMisses = 0; }
        else if (++_gpuMisses >= 5)
        {
            // Installing a new graphics driver cuts the connection. Connect again, or else use HWiNFO's readings.
            _gpuMisses = 0; nvmlShutdown();
            if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(MainCard(), out _gpu) != 0) { _gpu = IntPtr.Zero; _vramTotal = LargestVram(); }
            return;
        }
        if (nvmlDeviceGetUtilizationRates(_gpu, out var u) == 0) s.GpuLoad = u.gpu;
        if (nvmlDeviceGetClockInfo(_gpu, 0, out var c) == 0) s.GpuClock = c / 1000.0;
        if (nvmlDeviceGetPowerUsage(_gpu, out var p) == 0) s.GpuPower = p / 1000.0;
        if (nvmlDeviceGetEnforcedPowerLimit(_gpu, out var l) == 0) s.GpuPowerLimit = l / 1000.0;
        if (VideoMemory(_gpu) is { } m) { s.VramTotal = m.total / 1073741824.0; s.VramUsed = m.used / 1073741824.0; }
        // 0x20 = software thermal slowdown, 0x40 = hardware thermal slowdown
        if (_fans) try { for (uint i = 0; i < 4; i++) { var fan = new Fan { Version = 12 | 1u << 24, Which = i }; if (nvmlDeviceGetFanSpeedRPM(_gpu, ref fan) != 0) break; s.GpuFan = Math.Max(s.GpuFan ?? 0, fan.Rpm); } } catch (EntryPointNotFoundException) { _fans = false; } // drivers before 2025
        if (nvmlDeviceGetCurrentClocksThrottleReasons(_gpu, out var r) == 0) s.GpuThrottle = (r & 0x60) != 0;
        if (s.GpuLoad >= 30 && Environment.TickCount64 - _linkAt > 10_000) try { _linkAt = Environment.TickCount64; if (nvmlDeviceGetCurrPcieLinkGeneration(_gpu, out uint gen) == 0 && nvmlDeviceGetCurrPcieLinkWidth(_gpu, out uint wide) == 0) s.Link = ((int)gen, (int)wide, nvmlDeviceGetGpuMaxPcieLinkGeneration(_gpu, out uint most) == 0 ? (int)most : 0, nvmlDeviceGetMaxPcieLinkWidth(_gpu, out uint wider) == 0 ? (int)wider : 0); } catch (EntryPointNotFoundException) { _linkAt = long.MaxValue / 2; } // an old driver
    }

    void ReadNet(Sample s)
    {
        long now = Stopwatch.GetTimestamp();
        double secs = _netTime == 0 ? 0 : (now - _netTime) / (double)Stopwatch.Frequency;
        _netTime = now;
        double down = 0, up = 0;
        try
        {
            foreach (var n in Adapters.InUse())
            {
                var st = n.GetIPStatistics();
                if (secs > 0 && _net.TryGetValue(n.Id, out var o))
                {
                    // Virtual adapters repeat the real one's traffic, so take the busiest instead of the sum.
                    down = Math.Max(down, (st.BytesReceived - o.rx) * 8 / secs / 1e6);
                    up = Math.Max(up, (st.BytesSent - o.tx) * 8 / secs / 1e6);
                }
                _net[n.Id] = (st.BytesReceived, st.BytesSent);
            }
        }
        catch (NetworkInformationException) { Adapters.Forget(); return; } // one was just unplugged
        if (secs > 0) { s.NetDown = down; s.NetUp = up; }
    }

    /// HWiNFO calls a separate card "dGPU [#0]", built-in graphics "iGPU [#1]", and either just "GPU [#0]" in older versions.
    public static bool IsGpu(string sensor) => Logic.IsGpu(sensor);

    /// Video memory of the biggest graphics card, as its driver registered it.
    /// The first version of this question counts what the driver keeps for itself as used, about 0.3 GB. The second doesn't, like nvidia-smi and close to Task Manager.
    static (ulong total, ulong used)? VideoMemory(IntPtr gpu)
    {
        try { var n = new Mem2 { version = 40 | 2 << 24 }; if (nvmlDeviceGetMemoryInfo_v2(gpu, ref n) == 0) return (n.total, n.used); } catch (EntryPointNotFoundException) { } // an old driver
        return nvmlDeviceGetMemoryInfo(gpu, out var m) == 0 ? (m.total, m.used) : null;
    }

    string _gpuName = "";
    /// With several NVIDIA cards, the one with the most memory is the one games run on.
    public static uint MainCard()
    {
        uint best = 0; ulong most = 0; if (nvmlDeviceGetCount_v2(out uint n) != 0) return 0;
        for (uint i = 0; i < n; i++) if (nvmlDeviceGetHandleByIndex_v2(i, out var d) == 0 && VideoMemory(d) is { } m && m.total > most) { most = m.total; best = i; }
        return best;
    }
    static string NameOf(IntPtr d) { var b = new byte[96]; return d != IntPtr.Zero && nvmlDeviceGetName(d, b, 96) == 0 ? Str(b, 0, 96).Replace("NVIDIA ", "") : ""; }

    /// Of the same reading on several cards, the one of the card that is shown. The first one if none carries its name.
    public static double? Mine(List<(string sensor, double value)> all, string card)
    {
        foreach (var (s, v) in all) if (card != "" && System.Text.RegularExpressions.Regex.IsMatch(s, System.Text.RegularExpressions.Regex.Escape(card) + @"(?! (Ti|SUPER|D)\b)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return v;
        return all.Count > 0 ? all[0].value : null;
    }

    static double? LargestVram()
    {
        double best = 0;
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var n in k?.GetSubKeyNames() ?? Array.Empty<string>())
                try { using var c = k!.OpenSubKey(n); if (c?.GetValue("HardwareInformation.qwMemorySize") is long b) best = Math.Max(best, b / 1073741824.0); }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { }
        return best > 0 ? best : null;
    }

    /// AMD and Intel cards: use HWiNFO's readings. With several, the one with a fan or hot spot sensor is the real card, not the CPU's built-in graphics.
    void GpuFromHwinfo(Sample s, Dictionary<uint, Dictionary<string, double>> gpus)
    {
        if (gpus.Count == 0) return;
        double Score(Dictionary<string, double> g) => g["real"] * 10 + (g.Keys.Any(k => k.StartsWith("GPU Fan", StringComparison.Ordinal)) ? 2 : 0) + (g.ContainsKey("GPU Hot Spot Temperature") ? 1 : 0) + (g.TryGetValue("GPU D3D Memory Dedicated", out var m) ? m / 1e6 : 0);
        var best = gpus.Values.MaxBy(Score)!;
        double? Get(params string[] names) { foreach (var n in names) if (best.TryGetValue(n, out var x)) return x; return null; }
        s.GpuTemp = Get("GPU Temperature", "GPU Core Temperature");
        s.GpuLoad = Pct(Get("GPU Core Load", "GPU Utilization", "GPU Core Utilization", "GPU D3D Usage"));
        s.GpuClock = Get("GPU Clock", "GPU Core Clock") / 1000;
        s.GpuPower = Get("Total Board Power (TBP)", "Total Graphics Power (TGP)", "GPU Power", "GPU ASIC Power", "Total GPU Power");
        s.VramUsed = Get("GPU D3D Memory Dedicated", "GPU Memory Allocated") / 1024; s.VramTotal = _vramTotal;
        s.GpuHotSpot = Get("GPU Hot Spot Temperature"); s.GpuMemTemp = Get("GPU Memory Junction Temperature", "GPU Memory Temperature");
    }

    /// CPU temperature and FPS come from HWiNFO's "Shared Memory Support".
    void ReadHwinfo(Sample s, List<Raw> raw)
    {
        _sharing = false;
        try
        {
            using var map = MemoryMappedFile.OpenExisting(_map, MemoryMappedFileRights.Read);
            using var v = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (v.ReadUInt32(0) != 0x53695748) return; // "HWiS"
            long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - v.ReadInt64(12);
            if (age > 15) return; // stale: HWiNFO stopped updating
            uint sOff = v.ReadUInt32(20), sSize = v.ReadUInt32(24), sCount = v.ReadUInt32(28);
            uint off = v.ReadUInt32(32), size = v.ReadUInt32(36), count = v.ReadUInt32(40);
            if (size < 316 || count > 20000) return;
            s.HwinfoOk = true; s.TheirAge = (int)Math.Clamp(age, 0, 15);
            int best = 99; List<(string, double)> spots = new(), mems = new();
            double ppt = 0, pptPct = 0; double? average = null, ofLimit = null;
            const string Far = " Distance to TjMAX"; var coreTemps = new Dictionary<string, double>(); var coreRoom = new Dictionary<string, double>();
            var gpus = new Dictionary<uint, Dictionary<string, double>>();
            var b = new byte[316];
            var names = new string[Math.Min(sCount, 1000)];
            var nb = new byte[136];
            for (uint i = 0; i < names.Length; i++) { v.ReadArray(sOff + (long)i * sSize, nb, 0, nb.Length); names[i] = Name(i, nb); }
            for (uint i = 0; i < count; i++)
            {
                v.ReadArray(off + (long)i * size, b, 0, b.Length);
                var (label, unit) = Words(i, b);
                double val = BitConverter.ToDouble(b, 284); if (!Logic.Believable(val)) continue; // a broken sensor must not end up in the numbers
                uint type = BitConverter.ToUInt32(b, 0), si = BitConverter.ToUInt32(b, 4);
                string sensor = si < names.Length ? names[si] : ""; if (type == 1 && !Logic.Warmth(val, unit)) continue;
                double Or(int at) => BitConverter.ToDouble(b, at) is var x && Logic.Believable(x) ? x : val;
                if (WantRaw && type != 0) raw.Add(new(type, sensor, label, unit, val, Or(292), Or(300), Or(308)));
                if (_gpu == IntPtr.Zero && type != 0 && IsGpu(sensor))
                {
                    if (!gpus.TryGetValue(si, out var g)) gpus[si] = g = new() { ["real"] = sensor.StartsWith("dGPU", StringComparison.Ordinal) ? 1 : 0 };
                    g.TryAdd(label, type == 1 && unit.EndsWith("F", StringComparison.Ordinal) ? (val - 32) / 1.8 : val);
                }
                if (type == 1)
                {
                    double c = unit.EndsWith("F", StringComparison.Ordinal) ? (val - 32) / 1.8 : val;
                    if (sensor.StartsWith("CPU", StringComparison.Ordinal) && val > 0)
                    {
                        if (label == "CPU Die (average)") average ??= c;
                        // In Fahrenheit it isn't clear how HWiNFO converts a distance, so only Celsius is used.
                        else if (label.EndsWith(Far, StringComparison.OrdinalIgnoreCase)) { if (!unit.EndsWith("F", StringComparison.Ordinal)) coreRoom.TryAdd(label[..^Far.Length], val); }
                        else if (label.Contains("ore ")) coreTemps.TryAdd(label, c);
                    }
                    if (label == "GPU Hot Spot Temperature") spots.Add((sensor, c));
                    else if (label == "GPU Memory Junction Temperature") mems.Add((sensor, c));
                    else if (label is "SPD Hub Temperature" or "DIMM Temperature") s.RamTemp = Math.Max(s.RamTemp ?? 0, c);
                    else if (label is "Motherboard" or "Mainboard" or "System" or "System 1" or "System1") s.BoardTemp ??= c;
                    else if (label == "Drive Temperature" && sensor.LastIndexOf('[') is var p and >= 0)
                        s.Drives[sensor[(p + 1)..].TrimEnd(']', ' ')] = c;
                    int rank = Logic.CpuTempRank(label);
                    if (rank < best && val > 0) { best = rank; s.CpuTemp = c; }
                }
                else if (type == 3)
                {
                    if (label.StartsWith("CPU", StringComparison.Ordinal)) { if (val > 0) s.CpuFan ??= val; }
                    else if (label.StartsWith("Chassis", StringComparison.Ordinal) || label.StartsWith("System", StringComparison.Ordinal) || label.StartsWith("SYS", StringComparison.Ordinal) || label.StartsWith("Case", StringComparison.Ordinal)) { if (val > 0) s.CaseFan ??= val; }
                    else if (label.StartsWith("GPU Fan", StringComparison.Ordinal)) s.GpuFan = Math.Max(s.GpuFan ?? 0, val);
                }
                else if (label == "CPU PPT") ppt = val;
                else if (label == "CPU PPT Limit") pptPct = val;
                else if (label == "CPU PPT FAST Limit" && pptPct <= 0) pptPct = val;
                else if (label == "Thermal Limit" && sensor.StartsWith("CPU", StringComparison.Ordinal)) ofLimit ??= val;
                else if (label == "CPU Package Power") s.CpuPower ??= val;
                else if (label == "Frame Time Presented (avg)") s.FrameMs ??= val > 0 ? val : null;
                else if (label == "Frame Time Presented (99%)") s.FrameMsHigh ??= val > 0 ? val : null;
                else if (label == "GPU Busy (avg)") s.GpuBusy ??= val;
                else if (label == "CPU Busy (avg)") s.CpuBusy ??= val;
                else if (label.Contains("Thermal Throttling") && !IsGpu(sensor)) { s.KnowsSlowing = true; if (val > 0) s.CpuThrottle = true; }
                else if (label.StartsWith("Framerate", StringComparison.OrdinalIgnoreCase) && val > 0)
                {
                    // "(1%)" is a percentile and "(1% low)" an average of the slowest frames; only the latter is a 1% low.
                    if (label.Contains("0.1% low", StringComparison.OrdinalIgnoreCase)) s.FpsLow01 ??= val;
                    else if (label.Contains("1% low", StringComparison.OrdinalIgnoreCase)) s.FpsLow ??= val;
                    else if (!label.Contains('%'))
                    {
                        s.Fps ??= val; s.Drawing ??= Logic.DrawnBy(sensor);
                        // The sensor's own name is only "PresentMon". The one on screen, right after it, has the program: "PresentMon [RuneLite.exe]".
                        if (s.Drawing == null && si < names.Length && sSize >= 264) { v.ReadArray(sOff + (long)si * sSize + 128, nb, 0, 136); s.Drawing = Logic.DrawnBy(Str(nb, 8, 128)); }
                    }
                }
            }
            s.GpuHotSpot = Mine(spots, _gpuName); s.GpuMemTemp = Mine(mems, _gpuName);
            _sharing = true; if (_resting && gpus.Count == 0) _bare = true; // HWiNFO64 knows no card here, so it has to be asked after all
            if (_gpu == IntPtr.Zero) GpuFromHwinfo(s, gpus);
            s.CpuTempLimit = Logic.RealLimit(average, ofLimit, coreTemps, coreRoom);
            if (pptPct > 1 && ppt > 0) s.CpuPowerLimit = Math.Round(ppt / pptPct * 100); // HWiNFO gives the limit as "% used"
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    // The names stay the same all day, so the text is made once and only checked after that.
    (byte[] raw, string label, string unit)[] _words = Array.Empty<(byte[], string, string)>(); (byte[] raw, string name)[] _named = Array.Empty<(byte[], string)>();
    (string label, string unit) Words(uint i, byte[] b)
    {
        if (i >= _words.Length) Array.Resize(ref _words, (int)i + 256);
        ref var w = ref _words[i]; var name = b.AsSpan(12, 128); var unit = b.AsSpan(268, 16);
        if (w.raw == null || !w.raw.AsSpan(0, 128).SequenceEqual(name) || !w.raw.AsSpan(128).SequenceEqual(unit)) w = ([.. name, .. unit], Str(b, 12, 128), Str(b, 268, 16));
        return (w.label, w.unit);
    }
    string Name(uint i, byte[] b)
    {
        if (i >= _named.Length) Array.Resize(ref _named, (int)i + 64);
        ref var w = ref _named[i]; var name = b.AsSpan(8, 128);
        if (w.raw == null || !w.raw.AsSpan().SequenceEqual(name)) w = (name.ToArray(), Str(b, 8, 128));
        return w.name;
    }

    static string Str(byte[] b, int o, int n)
    {
        int e = Array.IndexOf(b, (byte)0, o, n);
        return Encoding.Latin1.GetString(b, o, (e < 0 ? o + n : e) - o);
    }

    [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential)] struct Util { public uint gpu, memory; }
    [StructLayout(LayoutKind.Sequential)] struct Mem { public ulong total, free, used; }
    /// RAM in use in GB at this moment.
    public static double? RamNow() { var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() }; return GlobalMemoryStatusEx(ref m) ? (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0 : null; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [StructLayout(LayoutKind.Sequential)] struct Mem2 { public uint version; public ulong total, reserved, free, used; }
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo_v2(IntPtr d, ref Mem2 m);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperatureThreshold(IntPtr d, int which, out uint t);
    uint? Gives(int which) { try { return _gpu != IntPtr.Zero && nvmlDeviceGetTemperatureThreshold(_gpu, which, out uint t) == 0 ? t : null; } catch (EntryPointNotFoundException) { return null; } }
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [StructLayout(LayoutKind.Sequential)] struct Fan { public uint Version, Which, Rpm; } bool _fans = true; [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr d, ref Fan f);
    /// HWiNFO64 isn't there, so some parts have no reading at all.
    /// Whether HWiNFO64 gave a CPU temperature just now, whether it goes first, and the comparison that runs.
    public static volatile bool HwinfoReads, HwinfoShares, KeepHwinfo; public static volatile SensorCheck? Check;
    public static bool Alone { get; internal set; } static readonly string Chip = (Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string ?? "").Trim();
    long _linkAt = -60_000; [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr d, out uint v); [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrPcieLinkWidth(IntPtr d, out uint v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetGpuMaxPcieLinkGeneration(IntPtr d, out uint v); [DllImport("nvml.dll")] static extern int nvmlDeviceGetMaxPcieLinkWidth(IntPtr d, out uint v);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint n);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr d, byte[] name, uint room);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr d, int sensor, out uint t);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out Util u);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr d, int type, out uint c);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr d, out uint mw);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr d, out Mem m);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr d, out ulong r);
}
