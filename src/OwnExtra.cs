using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using System.Runtime.Intrinsics.X86;
namespace DataHUD;

/// More readings for All Data without HWiNFO64, from NVIDIA's driver and Windows' own counters. Only read while All Data or an added number needs them.
public sealed class OwnExtra
{
    Pdh? _pc; readonly string _disks = @"\PhysicalDisk(*)\";
    static readonly (string counter, string label, string unit, uint type, double scale)[] Disk = { ("% Disk Read Time", "Read Activity", "%", 7, 1), ("% Disk Write Time", "Write Activity", "%", 7, 1), ("Disk Read Bytes/sec", "Read Rate", "MB/s", 8, 1 / 1048576.0), ("Disk Write Bytes/sec", "Write Rate", "MB/s", 8, 1 / 1048576.0) };
    static readonly (string counter, string label, double scale, string unit, uint type)[] Pc = { (@"\Processor Information(_Total)\% Processor Utility", "Total CPU Utility", 1, "%", 7), (@"\Processor(_Total)\% C1 Time", "C1 Residency", 1, "%", 7), (@"\Processor(_Total)\% C2 Time", "C2 Residency", 1, "%", 7), (@"\Processor(_Total)\% C3 Time", "C3 Residency", 1, "%", 7) };

    public void Fill(List<Raw> to, string cpu, string gpu, IntPtr card)
    {
        void Add(uint type, string part, string label, string unit, double? v) { if (v is { } x && double.IsFinite(x)) to.Add(new(type, part, label, unit, x, x, x, x)); }
        if (_pc == null) { _pc = new(Pc.Select(c => c.counter).Concat(Disk.Select(d => _disks + d.counter)).Append(@"\Paging File(_Total)\% Usage").ToArray()); _pc.Collect(); }
        else
        {
            _pc.Collect(); foreach (var (counter, label, scale, unit, type) in Pc) Add(type, cpu, label, unit, _pc.One(counter) * scale);
            const string m = "System: Memory"; double? used = _pc.One(@"\Paging File(_Total)\% Usage"); Add(7, m, "Page File Usage", "%", used);
            var k = new Room { Size = 64 }; if (GlobalMemoryStatusEx(ref k)) { double page = (k.TotalPage - (double)k.Total) / 1048576; Add(7, m, "Virtual Memory Load", "%", 100.0 * (k.TotalPage - k.FreePage) / k.TotalPage); if (page > 0) { Add(8, m, "Page File Total", "MB", page); Add(8, m, "Page File Used", "MB", page * used / 100); } }
            foreach (var (counter, label, unit, type, scale) in Disk) foreach (var (name, v) in _pc.Many(_disks + counter)) if (Letters(name) is { } l) Add(type, $"Drive: [{l}]", label, unit, type == 7 ? Math.Min(100, v) : v * scale);
        }
        if (card != IntPtr.Zero) Card(card, (t, l, u, v) => Add(t, gpu, l, u, v));
    }
    /// Windows calls a drive "0 C: D:".
    public static string? Letters(string name) { var l = name.Split(' ').Where(p => p.Length == 2 && p[1] == ':').ToList(); return l.Count == 0 ? null : string.Join(", ", l); }

    static void Card(IntPtr g, Action<uint, string, string, double?> add)
    {
        try
        {
            if (nvmlDeviceGetClockInfo(g, 2, out uint v) == 0) add(6, "GPU Memory Clock (Driver)", "MHz", v); if (nvmlDeviceGetClockInfo(g, 3, out v) == 0) add(6, "GPU Video Clock", "MHz", v);
            if (nvmlDeviceGetUtilizationRates(g, out var u) == 0) add(7, "GPU Memory Controller Load", "%", u.Memory);
            if (nvmlDeviceGetEncoderUtilization(g, out v, out _) == 0) add(7, "GPU Video Encode Usage", "%", v); if (nvmlDeviceGetDecoderUtilization(g, out v, out _) == 0) add(7, "GPU Video Decode Usage", "%", v);
            if (nvmlDeviceGetFanSpeed(g, out v) == 0) add(7, "GPU Fan Speed", "%", v); if (nvmlDeviceGetPowerManagementDefaultLimit(g, out v) == 0) add(5, "GPU Power Limit (rated)", "W", v / 1000.0); if (nvmlDeviceGetPowerManagementLimitConstraints(g, out _, out v) == 0) add(5, "GPU Power Limit (max)", "W", v / 1000.0);
            if (nvmlDeviceGetCurrPcieLinkGeneration(g, out v) == 0) add(8, "PCIe Link Generation", "", v); if (nvmlDeviceGetCurrPcieLinkWidth(g, out v) == 0) add(8, "PCIe Link Width", "x", v); if (nvmlDeviceGetPcieReplayCounter(g, out v) == 0) add(8, "PCIe Replay Count", "", v);
            if (nvmlDeviceGetCurrentClocksThrottleReasons(g, out ulong r) == 0) foreach (var (bit, name) in new[] { (0x84ul, "Power"), (0x60ul, "Thermal"), (0x400ul, "Reliability Voltage") }) add(8, "Performance Limit - " + name, "Yes/No", (r & bit) != 0 ? 1 : 0);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    public sealed record CardFacts(int Cores, int Bus, string Bios, int Gen, int CardGen, int Lanes, double Bar, double Memory);
    /// What is fixed about the first NVIDIA card, as its driver tells it.
    public static CardFacts? Facts()
    {
        try
        {
            if (nvmlInit_v2() != 0) return null;
            try
            {
                if (nvmlDeviceGetHandleByIndex_v2(Sensors.MainCard(), out var g) != 0) return null; uint Get(Fact f) { try { return f(g, out uint v) == 0 ? v : 0; } catch (EntryPointNotFoundException) { return 0; } }
                var b = new byte[64]; string bios = nvmlDeviceGetVbiosVersion(g, b, 64) == 0 ? System.Text.Encoding.ASCII.GetString(b).TrimEnd('\0') : ""; bool bar = nvmlDeviceGetBAR1MemoryInfo(g, out var w) == 0, mem = nvmlDeviceGetMemoryInfo(g, out var m) == 0;
                return new((int)Get(nvmlDeviceGetNumGpuCores), (int)Get(nvmlDeviceGetMemoryBusWidth), bios, (int)Get(nvmlDeviceGetMaxPcieLinkGeneration), (int)Get(nvmlDeviceGetGpuMaxPcieLinkGeneration), (int)Get(nvmlDeviceGetCurrPcieLinkWidth), bar ? w.Total : 0, mem ? m.Total : 0);
            }
            finally { nvmlShutdown(); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return null; }
    }
    /// Newer instructions that some games and programs ask for.
    public static string Instructions() => string.Join(", ", new[] { (Avx2.IsSupported, "AVX2"), (Avx512F.IsSupported, "AVX-512"), (Aes.IsSupported, "AES"), (Sse42.IsSupported && !Avx2.IsSupported, "SSE4.2") }.Where(x => x.Item1).Select(x => x.Item2));
    /// The processor's own small update, from the BIOS or Windows. Intel writes it in the upper half.
    public static string Microcode(byte[]? b) => b == null || b.Length < 4 ? "" : (b.Length >= 8 && BitConverter.ToUInt32(b, 4) is > 0 and var hi ? hi : BitConverter.ToUInt32(b, 0)) is > 0 and var v ? $"0x{v:X}" : "";

    delegate int Fact(IntPtr g, out uint v);
    [StructLayout(LayoutKind.Sequential)] struct Use { public uint Gpu, Memory; }
    [StructLayout(LayoutKind.Sequential)] struct Mem { public ulong Total, Free, Used; }
    [StructLayout(LayoutKind.Sequential)] struct Room { public uint Size, Load; public ulong Total, Free, TotalPage, FreePage, A, B, C; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Room m);
    const string N = "nvml.dll";
    [DllImport(N)] static extern int nvmlInit_v2(); [DllImport(N)] static extern int nvmlShutdown(); [DllImport(N)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr g);
    [DllImport(N)] static extern int nvmlDeviceGetClockInfo(IntPtr g, int which, out uint v); [DllImport(N)] static extern int nvmlDeviceGetUtilizationRates(IntPtr g, out Use u);
    [DllImport(N)] static extern int nvmlDeviceGetEncoderUtilization(IntPtr g, out uint v, out uint us); [DllImport(N)] static extern int nvmlDeviceGetDecoderUtilization(IntPtr g, out uint v, out uint us); [DllImport(N)] static extern int nvmlDeviceGetFanSpeed(IntPtr g, out uint v);
    [DllImport(N)] static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr g, out uint v); [DllImport(N)] static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr g, out uint min, out uint max);
    [DllImport(N)] static extern int nvmlDeviceGetCurrPcieLinkGeneration(IntPtr g, out uint v); [DllImport(N)] static extern int nvmlDeviceGetMaxPcieLinkGeneration(IntPtr g, out uint v); [DllImport(N)] static extern int nvmlDeviceGetGpuMaxPcieLinkGeneration(IntPtr g, out uint v); [DllImport(N)] static extern int nvmlDeviceGetCurrPcieLinkWidth(IntPtr g, out uint v); [DllImport(N)] static extern int nvmlDeviceGetPcieReplayCounter(IntPtr g, out uint v);
    [DllImport(N)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr g, out ulong r); [DllImport(N)] static extern int nvmlDeviceGetNumGpuCores(IntPtr g, out uint v); [DllImport(N)] static extern int nvmlDeviceGetMemoryBusWidth(IntPtr g, out uint v);
    [DllImport(N)] static extern int nvmlDeviceGetVbiosVersion(IntPtr g, byte[] b, uint n); [DllImport(N)] static extern int nvmlDeviceGetBAR1MemoryInfo(IntPtr g, out Mem m); [DllImport(N)] static extern int nvmlDeviceGetMemoryInfo(IntPtr g, out Mem m);
}
