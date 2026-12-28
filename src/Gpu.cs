using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace DataHUD;

/// Windows' performance counters, asked directly: the ready-made way in .NET takes far more memory.
static class Perf
{
    [StructLayout(LayoutKind.Explicit, Size = 16)] struct One { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }
    public static double? Value(IntPtr counter) => counter != IntPtr.Zero && PdhGetFormattedCounterValue(counter, 0x8200, out _, out var v) == 0 && v.Status <= 1 ? v.Value : null;
    static IntPtr _room; static uint _size;
    /// Every instance of a counter with a * in its name that isn't 0, and how many there were. There can be a thousand, nearly all idle, so idle ones are skipped before their name is read.
    public static int Values(IntPtr counter, Action<string, double> each)
    {
        if (counter == IntPtr.Zero) return 0; uint size = _size, n = 0, code;
        while ((code = PdhGetFormattedCounterArray(counter, 0x8200, ref size, out n, _room)) == 0x800007D2) { if (size > 64 << 20) return 0; // about 100 KB is normal; an odd answer must not eat the memory
            if (_room != IntPtr.Zero) Marshal.FreeHGlobal(_room); size = _size = size + size / 4; _room = Marshal.AllocHGlobal((int)size); }
        if (code != 0) return 0;
        for (int i = 0; i < n; i++) { var at = _room + i * 24; double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(at, 16)); if (v > 0 && (uint)Marshal.ReadInt32(at, 8) <= 1) each(Marshal.PtrToStringUni(Marshal.ReadIntPtr(at))!, v); }
        return (int)n;
    }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")] public static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] public static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] public static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] public static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out One value);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
}

/// The graphics card with the most memory of its own, or else the graphics built into the processor. Asked through Windows the way Task Manager does. That works for every maker, needs no permission
/// and takes about half the memory of NVIDIA's own library, which gave the same numbers when both ran side by side.
sealed partial class Gpu
{
    /// Developer check: use this one instead of the biggest.
    public static int? Only { get; set; }
    uint _adapter; string _luid = ""; double _total; IntPtr _query, _load, _memory; bool _open; int _lost = 60; readonly Dictionary<string, double> _parts = new();

    void Open()
    {
        if (_open) { Close(_adapter); Perf.PdhCloseQuery(_query); _open = false; }
        try
        {
            var e = new Adapters(); if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return; int room = (int)e.Count + 4; e.Count = (uint)room; e.List = Marshal.AllocHGlobal(room * 20);
            try
            {
                if (D3DKMTEnumAdapters2(ref e) != 0) return; long most = -1; int nth = 0;
                for (int i = 0; i < e.Count; i++)
                {
                    uint h = (uint)Marshal.ReadInt32(e.List, i * 20); uint lo = (uint)Marshal.ReadInt32(e.List, i * 20 + 4); int hi = Marshal.ReadInt32(e.List, i * 20 + 8);
                    uint kind = Ask(h, 15, 4, p => (uint)Marshal.ReadInt32(p)) ?? 0; // 1: can draw, 4: only a program that pretends to be a card
                    long mem = Ask(h, 3, 24, p => Marshal.ReadInt64(p)) ?? 0; bool real = (kind & 5) == 1; if (real && Only is { } only && nth++ != only) real = false;
                    if (real && mem > most) { if (_open) Close(_adapter); most = mem; _adapter = h; _luid = $"luid_0x{hi:X8}_0x{lo:X8}_"; _total = mem / 1073741824.0; _open = true; } else Close(h);
                }
            }
            finally { Marshal.FreeHGlobal(e.List); }
            if (!_open) return; Perf.PdhOpenQuery(null, IntPtr.Zero, out _query);
            Perf.PdhAddEnglishCounter(_query, $@"\GPU Engine(*{_luid}*)\Utilization Percentage", IntPtr.Zero, out _load); Perf.PdhAddEnglishCounter(_query, $@"\GPU Adapter Memory({_luid}*)\Dedicated Usage", IntPtr.Zero, out _memory); Perf.PdhCollectQueryData(_query);
        }
        catch (EntryPointNotFoundException) { }
    }
    static void Close(uint h) => D3DKMTCloseAdapter(ref h);


    /// Only the load, in place of what another program calls the load: HWiNFO64's can be just the 3D part, and then an app that computes or plays video shows more than the whole card. Doesn't ask the card itself, so it can sleep.
    public void Load(Sample s) { var x = new Sample(); Read(x, false); if (x.GpuLoad != null) s.GpuLoad = x.GpuLoad; }

    public void Read(Sample s) => Read(s, true);
    void Read(Sample s, bool card)
    {
        // Installing a new graphics driver takes the card away for a moment, and it comes back under another name.
        if (!_open || _lost >= 5) { if (++_lost < 60 && _lost != 6) return; _lost = 0; Open(); if (!_open) return; }
        // Tenths of a degree. Cards and drivers that don't tell say 0.
        if (card && Ask(_adapter, 62, 64, p => (uint)Marshal.ReadInt32(p, 56)) is { } t) { if (t is > 50 and < 1500) s.GpuTemp = t / 10.0; }
        if (card && Ask(_adapter, 61, 56, p => Marshal.ReadInt64(p, 8)) is > 10_000_000 and < 10_000_000_000 and var hz) s.GpuClock = hz / 1e9;
        if (Perf.PdhCollectQueryData(_query) != 0) { _lost++; return; }
        // One number for each program and part of the card: add up the programs, and take the busiest part.
        _parts.Clear(); int all = Perf.Values(_load, (name, v) => { int at = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase); string part = at < 0 ? name : name.Substring(at); _parts[part] = (_parts.TryGetValue(part, out var sum) ? sum : 0) + v; });
        if (all > 0) s.GpuLoad = Math.Clamp(_parts.Values.DefaultIfEmpty(0).Max(), 0, 100);
        double mem = 0; if (Perf.Values(_memory, (_, v) => mem += v) == 0) { _lost++; return; } _lost = 0; if (_total >= 1) { s.VramUsed = mem / 1073741824.0; s.VramTotal = _total; } // built-in graphics use the normal RAM
    }

    static T? Ask<T>(uint adapter, int what, int size, Func<IntPtr, T> read) where T : struct
    {
        var p = Marshal.AllocHGlobal(size);
        try { for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0); var q = new Query { Adapter = adapter, Type = what, Data = p, Size = (uint)size }; return D3DKMTQueryAdapterInfo(ref q) == 0 ? read(p) : null; }
        finally { Marshal.FreeHGlobal(p); }
    }

    struct Adapters { public uint Count; public IntPtr List; }
    struct Query { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref Adapters a);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query q);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);
}
