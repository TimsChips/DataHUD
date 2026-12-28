using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using System.Threading.Tasks; using Microsoft.Win32.SafeHandles;
namespace DataHUD;

/// How worn a drive is, straight from the drive. Only NVMe drives tell this to a program without rights; others give nothing.
public static class DriveHealth
{
    public sealed record Of(double LifeLeft, double Spare, double WrittenGB, double ReadGB, double Hours, double Errors, bool Warning = false, double? Second = null, double? Third = null);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr x, uint c, uint f, IntPtr t); [DllImport("kernel32.dll")] static extern bool DeviceIoControl(SafeFileHandle h, uint c, byte[] i, int il, byte[] o, int ol, out int got, IntPtr v);
    static Dictionary<string, Of> _last = new(); static long _at; static volatile bool _busy;
    /// By the same names as the temperatures: "C:" or "C:, D:". Looked at again every five minutes, not on the caller's time.
    public static IReadOnlyDictionary<string, Of> Last { get { if (!_busy && (_at == 0 || Environment.TickCount64 - _at > 300_000)) { _busy = true; _at = Environment.TickCount64; Task.Run(() => { try { var r = new Dictionary<string, Of>(); foreach (var (n, l) in DriveHeat.Disks()) if (Read(n) is { } h) r[string.Join(", ", l)] = h; _last = r; } finally { _busy = false; } }); } return _last; } }
    static Of? Read(int disk)
    {
        using var h = CreateFileW(@"\\.\PhysicalDrive" + disk, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) return null; const int At = 48; var b = new byte[At + 512]; void Put(int o, int v) => BitConverter.GetBytes(v).CopyTo(b, o);
        Put(0, 50); Put(8, 3); Put(12, 2); Put(16, 2); Put(24, 40); Put(28, 512); if (!DeviceIoControl(h, 0x2D1400, b, b.Length, b, b.Length, out int got, IntPtr.Zero) || got < At + 192) return null; // the drive's own health page
        return Parse(b.AsSpan(At));
    }
    static double? More(ReadOnlySpan<byte> p, int at) => p.Length >= at + 2 && (p[at] | p[at + 1] << 8) is > 233 and < 423 and var k ? k - 273 : null; // other spots on the same drive; not every drive has them
    public static Of? Parse(ReadOnlySpan<byte> p)
    {
        if (p.Length < 192) return null; int kelvin = p[1] | p[2] << 8; if (kelvin is < 233 or > 423) return null; // no drive is that cold or hot, so this isn't the page
        static double Big(ReadOnlySpan<byte> x) => BitConverter.ToUInt64(x) + BitConverter.ToUInt64(x[8..]) * 18446744073709551616.0;
        return new(Math.Max(0, 100 - p[5]), Math.Min((int)p[3], 100), Big(p[48..]) * 512_000 / (1L << 30), Big(p[32..]) * 512_000 / (1L << 30), Big(p[128..]), Big(p[160..]), p[0] != 0, More(p, 200), More(p, 202));
    }
}

/// Hardware errors Windows has written down since the PC started. None is normal.
public static class HardwareErrors
{
    static int? _last; static long _at; static volatile bool _busy;
    public static int? Last { get { if (!_busy && (_at == 0 || Environment.TickCount64 - _at > 120_000)) { _busy = true; _at = Environment.TickCount64; Task.Run(() => { try { _last = Count(); } finally { _busy = false; } }); } return _last; } }
    static int? Count()
    {
        try
        {
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= {Environment.TickCount64}]]]");
            using var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q); int n = 0; while (n < 999) { using var e = r.ReadEvent(); if (e == null) break; n++; } return n;
        }
        catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException) { return null; }
    }
}

/// The RAM as Task Manager describes it. It doesn't change while the PC runs, so it is asked once.
public static class RamFacts
{
    public sealed record Is(int Speed, int Used, int Slots, string Kind, string Form, double ReservedMB);
    static Task<Is?>? _ask; public static Is? Last { get { _ask ??= Task.Run(Read); return _ask.IsCompletedSuccessfully ? _ask.Result : null; } }
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out long kb);
    static Is? Read()
    {
        try
        {
            var sticks = Device.Sticks(out int slots); if (sticks.Count == 0) return null; double reserved = GetPhysicallyInstalledSystemMemory(out long kb) ? kb / 1024.0 - GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1048576.0 : 0;
            return new((int)sticks.Min(s => s.speed), sticks.Count, Math.Max(slots, sticks.Count), sticks[0].kind, sticks[0].form, reserved);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException) { return null; }
    }
}

/// Memory temperature and voltage of a GeForce card, from NVIDIA's own driver. NVIDIA doesn't describe this call, so every answer has to make sense, and after a few that don't it isn't asked again.
/// Only with one NVIDIA card, so there is no doubt which one it is. The hot spot of the RTX 50 cards isn't here: NVIDIA took it out of the driver, and going around that isn't safe.
public static unsafe class NvMore
{
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr Find(uint id);
    static IntPtr _card; static int _state, _bad, _series; public static double? Volts { get; private set; } // _state: 0 not tried, 1 works, 2 leave it

    public static void Fill(Sample s, string name)
    {
        Volts = null; if (_state == 2 || s.GpuTemp is not { } core) return;
        try
        {
            if (_state == 0) { _state = 2; if (Series(name) is not { } n || !Open()) return; _series = n; _state = 1; }
            const int Head = 10, All = Head + 32; int at = _series == 50 ? 2 : _series == 40 ? 7 : 9; var b = stackalloc int[All]; new Span<int>(b, All).Clear(); b[0] = All * 4 | 2 << 16; b[1] = (1 << at + 1) - 1;
            var heat = (delegate* unmanaged[Cdecl]<IntPtr, int*, int>)Find(0x65FE3AAD); bool ok = heat != null && heat(_card, b) == 0; double memory = b[Head + at] / 256.0, hot = b[Head + 1] / 256.0;
            if (ok && Sane(memory)) s.GpuMemTemp ??= memory; else ok = false; if (_series < 50 && Sane(hot) && hot >= core - 2 && hot < core + 60) s.GpuHotSpot ??= hot;
            var v = stackalloc int[19]; new Span<int>(v, 19).Clear(); v[0] = 76 | 1 << 16; var volt = (delegate* unmanaged[Cdecl]<IntPtr, int*, int>)Find(0x465F9BCF); if (volt != null && volt(_card, v) == 0 && v[10] is > 300_000 and < 1_500_000) Volts = v[10] / 1e6;
            _bad = ok ? 0 : _bad + 1; if (_bad >= 10) _state = 2;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { _state = 2; }
    }
    static bool Sane(double t) => t is > 5 and < 125;
    static bool Open()
    {
        var start = (delegate* unmanaged[Cdecl]<int>)Find(0x0150E828); var list = (delegate* unmanaged[Cdecl]<IntPtr*, int*, int>)Find(0xE5AC921F); if (start == null || list == null || start() != 0) return false;
        var g = stackalloc IntPtr[64]; int n = 0; if (list(g, &n) != 0 || n != 1) return false; _card = g[0]; return true;
    }
    /// The first cards that have it are the RTX 20 and GTX 16; a newer kind than we know gives nothing until someone has looked at it.
    public static int? Series(string name) { var m = System.Text.RegularExpressions.Regex.Match(name, @"\b(?:RTX|GTX) (16|20|30|40|50)\d\d\b"); return m.Success ? int.Parse(m.Groups[1].Value) : null; }
}
