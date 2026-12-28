using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DataHUD;

/// Reads the PC once a second. Everything but the CPU temperature and FPS comes from Windows; those two need HWiNFO64 to be open.
sealed class Reader
{
    readonly string _map; readonly double _baseMhz; readonly Gpu _gpu = new();
    readonly IntPtr _query, _util, _perf;
    long[] _idle = new long[0], _busy = new long[0];
    /// HWiNFO64 is open and sharing.
    public bool Sharing { get; private set; } readonly OwnSensors _own = new();

    public Reader(string map)
    {
        _map = map; _baseMhz = Logic.BaseMhz();
        Logic.StartLimit(Microsoft.Win32.Registry.GetValue(Cpu, "ProcessorNameString", "") as string ?? "");
        if (Perf.PdhOpenQuery(null, IntPtr.Zero, out _query) == 0)
        {
            Perf.PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out _util);
            Perf.PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out _perf);
            Perf.PdhCollectQueryData(_query);
        }
    }
    const string Cpu = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0";

    public Sample Read()
    {
        var s = new Sample();
        if (Perf.PdhCollectQueryData(_query) == 0)
        {
            s.CpuLoad = Perf.Value(_util) is { } u ? Math.Clamp(u, 0, 100) : null;
            s.CpuClock = _baseMhz > 0 ? Perf.Value(_perf) * _baseMhz / 100_000 : null;
        }
        s.CpuCoreMax = Cores();
        var m = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        if (GlobalMemoryStatusEx(ref m)) { s.RamTotal = m.Total / 1073741824.0; s.RamUsed = (m.Total - m.Free) / 1073741824.0; s.Room = m.Left / 1073741824.0; s.RoomTotal = m.Most / 1073741824.0; }
        _gpu.Read(s); Hwinfo64(s); if (_own.Fill(s)) Sharing = true;
        s.HwinfoOk = true; // running without it is normal here, and no reason for a warning
        return s;
    }

    /// The busiest thread, which can hold a game back while the whole CPU looks idle.
    double? Cores()
    {
        const int One = 48; int n = Environment.ProcessorCount; var p = Marshal.AllocHGlobal(One * n);
        try
        {
            if (NtQuerySystemInformation(8, p, One * n, out int got) != 0) return null;
            n = got / One; var idle = new long[n]; var all = new long[n]; double? most = null;
            for (int i = 0; i < n; i++) { idle[i] = Marshal.ReadInt64(p, i * One); all[i] = Marshal.ReadInt64(p, i * One + 8) + Marshal.ReadInt64(p, i * One + 16); } // kernel time holds idle time
            if (_idle.Length == n) for (int i = 0; i < n; i++) if (all[i] > _busy[i]) most = Math.Max(most ?? 0, Math.Clamp(100 - (idle[i] - _idle[i]) * 100.0 / (all[i] - _busy[i]), 0, 100));
            _idle = idle; _busy = all; return most;
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    // Where HWiNFO64 keeps what is needed. Its list only changes when it restarts, so it is searched once and then only checked.
    readonly Dictionary<string, (uint At, byte[] Name)> _found = new(); (uint Count, uint Off) _list; long _searched = -60_000;

    void Hwinfo64(Sample s)
    {
        Sharing = false;
        try
        {
            using var map = MemoryMappedFile.OpenExisting(_map, MemoryMappedFileRights.Read); using var v = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (v.ReadUInt32(0) != 0x53695748 || DateTimeOffset.UtcNow.ToUnixTimeSeconds() - v.ReadInt64(12) > 15) return; // "HWiS", and not one that stopped
            uint sOff = v.ReadUInt32(20), sSize = v.ReadUInt32(24), sCount = v.ReadUInt32(28), off = v.ReadUInt32(32), size = v.ReadUInt32(36), count = v.ReadUInt32(40);
            if (size < 316 || count > 20000 || sCount > 1000) return;
            Sharing = true; var b = new byte[316]; long now = Environment.TickCount64;
            bool Same(uint at, byte[] name) { v.ReadArray(off + (long)at * size, b, 0, 316); for (int i = 0; i < 132; i++) if (b[i + 8] != name[i]) return false; return true; }
            // A game that opens brings new readings, so FPS is looked for again now and then.
            if (_list != (count, off) || now - _searched > 60_000 || _found.Values.Any(f => !Same(f.At, f.Name)))
            {
                _list = (count, off); _searched = now; _found.Clear(); int best = 99; var names = new string[sCount]; var nb = new byte[136];
                for (uint i = 0; i < sCount; i++) { v.ReadArray(sOff + (long)i * sSize, nb, 0, 136); names[i] = Text(nb, 8, 128); }
                for (uint i = 0; i < count; i++)
                {
                    v.ReadArray(off + (long)i * size, b, 0, 316); uint type = BitConverter.ToUInt32(b, 0), si = BitConverter.ToUInt32(b, 4); if (type == 0) continue;
                    string label = Text(b, 12, 128), sensor = si < sCount ? names[si] : ""; double val = BitConverter.ToDouble(b, 284);
                    void Keep(string key, bool over = false) { if (over || !_found.ContainsKey(key)) { var n = new byte[132]; Array.Copy(b, 8, n, 0, 132); _found[key] = (i, n); } }
                    if (type == 1 && val > 0) { int rank = label.StartsWith("CPU (Tctl/Tdie)", StringComparison.Ordinal) ? 0 : label.StartsWith("CPU Die (average)", StringComparison.Ordinal) ? 1 : label.StartsWith("CPU Package", StringComparison.Ordinal) ? 2 : 99; if (rank < best) { best = rank; Keep("cpu", true); } else if (label == "GPU Temperature" && Logic.IsGpu(sensor)) Keep("gpu"); }
                    else if (label.StartsWith("Framerate", StringComparison.OrdinalIgnoreCase)) { if (label.Contains("0.1% low", StringComparison.OrdinalIgnoreCase)) { } else if (label.Contains("1% low", StringComparison.OrdinalIgnoreCase)) Keep("low"); else if (!label.Contains('%')) { Keep("fps"); _drawing = si; } }
                    else if (label.Contains("Thermal Throttling") && !Logic.IsGpu(sensor)) Keep("slow" + i);
                }
            }
            double? Get(string key)
            {
                if (!_found.TryGetValue(key, out var f)) return null; v.ReadArray(off + (long)f.At * size, b, 0, 316);
                double x = BitConverter.ToDouble(b, 284); return !Logic.Believable(x) || BitConverter.ToUInt32(b, 0) == 1 && !Logic.Warmth(x, Text(b, 268, 16)) ? null : BitConverter.ToUInt32(b, 0) == 1 && Text(b, 268, 16).EndsWith("F", StringComparison.Ordinal) ? (x - 32) / 1.8 : x;
            }
            if (Get("cpu") is > 0 and var c) s.CpuTemp = c; if (s.GpuTemp == null && Get("gpu") is > 0 and var warm) s.GpuTemp = warm;
            if (Get("fps") is > 0 and var fps) { s.Fps = fps; if (Get("low") is > 0 and var low) s.FpsLow = low; var nb = new byte[136]; if (_drawing < sCount) { v.ReadArray(sOff + (long)_drawing * sSize, nb, 0, 136); s.Drawing = Logic.DrawnBy(Text(nb, 8, 128)); if (s.Drawing == null && sSize >= 264) { v.ReadArray(sOff + (long)_drawing * sSize + 128, nb, 0, 136); s.Drawing = Logic.DrawnBy(Text(nb, 8, 128)); } } }
            s.CpuThrottle = _found.Keys.Where(k => k.StartsWith("slow", StringComparison.Ordinal)).ToList().Any(k => Get(k) > 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }
    uint _drawing;

    static string Text(byte[] b, int at, int n) { int e = Array.IndexOf(b, (byte)0, at, n); return Encoding.Latin1.GetString(b, at, (e < 0 ? at + n : e) - at); }

    [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Size, Load; public ulong Total, Free, Most, Left, d, f, g; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
    // Microsoft promises neither this function nor its answers, so a Windows without it leaves the list empty.
    static int NtQuerySystemInformation(int cls, IntPtr buf, int len, out int need) { try { return Ask(cls, buf, len, out need); } catch (EntryPointNotFoundException) { need = 0; return -1; } }
    [DllImport("ntdll.dll", EntryPoint = "NtQuerySystemInformation")] static extern int Ask(int cls, IntPtr buf, int len, out int need);
}

/// Pings 1.1.1.1 every two seconds.
sealed class Pinger
{
    readonly PingHealth _health = new(); readonly object _lock = new(); double? _last; public volatile bool On;
    public Pinger(bool on)
    {
        On = on;
        new Thread(() =>
        {
            while (true)
            {
                if (On)
                {
                    double? ms = null; try { using var p = new Ping(); var r = p.Send("1.1.1.1", 1000); if (r.Status == IPStatus.Success) ms = r.RoundtripTime; } catch (Exception e) when (e is PingException or InvalidOperationException) { }
                    lock (_lock) { _health.Add(ms); _last = ms; }
                }
                else lock (_lock) { _health.Clear(); _last = null; }
                Thread.Sleep(2000);
            }
        }, 256 * 1024) { IsBackground = true }.Start();
    }
    public void Fill(Sample s) { lock (_lock) { s.PingOn = On; s.Ping = _last; s.NetHealth = On ? _health.Now() : null; } }
}
