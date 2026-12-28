using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace DataHUD;

/// One graphics chip as Windows knows it: the short name its counters use for it, the name people know, and the memory of its own.
public sealed record GpuChip(string Id, string Name, double Memory, bool Real);

/// Which graphics chip a counter is about. Many PCs have two: a graphics card, and graphics built into the processor, which can draw the desktop when a monitor hangs on the motherboard.
/// The numbers in DataHUD are about the graphics card, so work on the other chip may not be counted with it.
public static class Chips
{
    static volatile IReadOnlyList<GpuChip> _all = Array.Empty<GpuChip>(); static volatile GpuChip? _main; static long _asked = -60_000; static int _busy;
    /// Set once NVIDIA's own readings are used: then the card in the header is an NVIDIA one, also when the other chip has been given more memory.
    public static bool Nvidia;

    /// The one whose load and temperature are shown. Null while it isn't known, and then everything counts as the main one.
    public static GpuChip? Main => _main;
    /// The name of a second chip that can draw, or null on a PC with one.
    public static string? Other => _main is { } m ? _all.FirstOrDefault(c => c.Real && c.Id != m.Id)?.Name : null;

    public static GpuChip? Pick(IReadOnlyList<GpuChip> all, bool nvidia)
    {
        var real = all.Where(c => c.Real).OrderByDescending(c => c.Memory).ToList(); // the biggest, as everywhere in DataHUD
        return nvidia && real.FirstOrDefault(c => c.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) is { } nv ? nv : real.FirstOrDefault();
    }

    /// "pid_12_luid_0x0_0xD9E5_phys_0_eng_1_engtype_3D" gives "luid_0x0_0xD9E5".
    public static string? IdOf(string counter)
    {
        int at = counter.IndexOf("luid_", StringComparison.OrdinalIgnoreCase), end = at < 0 ? -1 : counter.IndexOf("_phys", at, StringComparison.OrdinalIgnoreCase); return end < 0 ? null : counter[at..end];
    }

    public static bool IsMain(string counter)
    {
        var m = _main; string? id = IdOf(counter); if (id == null) return true;
        // A new driver gives the card a new name, so an unknown one means: look again, at most twice a minute.
        if (m == null || !_all.Any(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase))) Look();
        return m == null || id.Equals(m.Id, StringComparison.OrdinalIgnoreCase);
    }

    static void Look()
    {
        if (Environment.TickCount64 - Interlocked.Read(ref _asked) < 30_000 || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try { Interlocked.Exchange(ref _asked, Environment.TickCount64); var l = Gpu.Every(); if (l.Count > 0) Use(l, Nvidia); } finally { _busy = 0; }
    }
    /// Takes this list as the chips of the PC. Also for tests.
    public static void Use(IReadOnlyList<GpuChip> all, bool nvidia) { _all = all; _main = Pick(all, nvidia); }
}

sealed partial class Gpu
{
    /// Every graphics chip, also the ones that only pretend to be one.
    public static List<GpuChip> Every()
    {
        var l = new List<GpuChip>(); var e = new Adapters();
        try
        {
            if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return l; e.Count += 4; e.List = Marshal.AllocHGlobal((int)e.Count * 20);
            try
            {
                if (D3DKMTEnumAdapters2(ref e) != 0) return l;
                for (int i = 0; i < e.Count; i++)
                {
                    uint h = (uint)Marshal.ReadInt32(e.List, i * 20); string id = $"luid_0x{Marshal.ReadInt32(e.List, i * 20 + 8):X8}_0x{Marshal.ReadInt32(e.List, i * 20 + 4):X8}"; uint kind = Ask(h, 15, 4, p => (uint)Marshal.ReadInt32(p)) ?? 0;
                    string name = ""; Ask(h, 8, 2080, p => { name = Marshal.PtrToStringUni(p, 260).Split('\0')[0].Trim(); return 0; }); l.Add(new(id, name == "" ? "Graphics GpuChip" : name, (Ask(h, 3, 24, p => Marshal.ReadInt64(p)) ?? 0) / 1073741824.0, (kind & 5) == 1)); Close(h);
                }
            }
            finally { Marshal.FreeHGlobal(e.List); }
        }
        catch (EntryPointNotFoundException) { }
        return l;
    }
}
