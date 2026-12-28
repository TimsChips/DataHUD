using System; using System.Collections.Generic; using System.ComponentModel; using System.Runtime.InteropServices; using System.Security.Principal; using System.Threading; using Microsoft.Win32.SafeHandles;
namespace DataHud.Reader;

/// What the part with rights hands out: numbers only, no names, no paths. Programs are process numbers; DataHUD looks the name up itself.
public readonly record struct Drawn(int Pid, uint Chain, int Frames, float SumMs, float CpuMs = 0, float GpuMs = 0, float[]? Slow = null)     // Slow: the eight slowest frames of the quarter, longest first
{ public const int Kept = 8; }
public sealed record Notice(long Utc, long Quarter, float? Temp, float? Watts, bool Hot, IReadOnlyList<(long Quarter, Drawn D)> Frames, float? Cores1 = null, float? Cores2 = null);

/// A sheet of shared memory. The service writes, everyone else may only read, so there is nothing to send it and no command to abuse.
/// Layout 1. Later versions only add at the end, so an old DataHUD keeps reading a new service and the other way round.
public sealed unsafe class Board : IDisposable
{
    public const string Name = @"Global\DataHUD.Readings", Lock = "O:SYG:SYD:P(A;;GA;;;SY)(A;;GR;;;IU)"; const uint Magic = 0x44554844; const int Layout = 1, Head = 64, Slots = 512, Slot = 64, Size = Head + Slots * Slot;
    [StructLayout(LayoutKind.Sequential)] struct Sa { public int Len; public IntPtr Sd; public int Inherit; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileMappingW(IntPtr f, ref Sa sa, uint prot, uint hi, uint lo, string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle OpenFileMappingW(uint access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError = true)] static extern byte* MapViewOfFile(SafeFileHandle h, uint access, uint hi, uint lo, nuint n); [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(byte* p); [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string s, uint rev, out IntPtr sd, IntPtr len);
    [DllImport("advapi32.dll")] static extern uint GetSecurityInfo(SafeFileHandle h, int type, uint what, out IntPtr owner, IntPtr g, IntPtr d, IntPtr s, out IntPtr sd);
    readonly SafeFileHandle _h; readonly byte* _p; int _slot; Board(SafeFileHandle h, byte* p) { _h = h; _p = p; }

    /// After a crash the old sheet lives on while a DataHUD still has it open. It is taken over, but only when Windows itself made it; somebody else's is never used.
    public static Board Create(string name = Name, string rights = Lock, Func<SecurityIdentifier, bool>? trusted = null)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(rights, 1, out var sd, IntPtr.Zero)) throw new Win32Exception();
        try { var sa = new Sa { Len = Marshal.SizeOf<Sa>(), Sd = sd }; var h = CreateFileMappingW(new IntPtr(-1), ref sa, 4, 0, Size, name); int e = Marshal.GetLastWin32Error(); if (h.IsInvalid) throw new Win32Exception(e); if (e == 183 && !Owned(h, trusted)) { h.Dispose(); throw new InvalidOperationException("the name is taken"); }
            var p = MapViewOfFile(h, 2, 0, 0, Size); if (p == null) { e = Marshal.GetLastWin32Error(); h.Dispose(); throw new Win32Exception(e); } if (e == 183) for (int i = 0; i < Size / 8; i++) ((long*)p)[i] = 0;     // also when it died half-way through writing
            *(int*)(p + 4) = Layout; *(int*)(p + 8) = Slots; Volatile.Write(ref *(uint*)p, Magic); return new(h, p); }
        finally { LocalFree(sd); }
    }

    static bool Owned(SafeFileHandle h, Func<SecurityIdentifier, bool>? trusted)
    {
        IntPtr sd = IntPtr.Zero; try { return GetSecurityInfo(h, 6, 1, out var owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out sd) == 0 && (trusted ?? (s => s.IsWellKnown(WellKnownSidType.LocalSystemSid)))(new SecurityIdentifier(owner)); } finally { LocalFree(sd); }
    }

    /// Null when there is no service, when the sheet isn't Windows' own (a program pretending), or when it is a stranger's layout.
    public static Board? Open(string name = Name, Func<SecurityIdentifier, bool>? trusted = null)
    {
        var h = OpenFileMappingW(0x20004, false, name); if (h.IsInvalid) { h.Dispose(); return null; }
        if (!Owned(h, trusted)) { h.Dispose(); return null; }
        var p = MapViewOfFile(h, 4, 0, 0, Size); if (p == null) { h.Dispose(); return null; } var b = new Board(h, p); if (Volatile.Read(ref *(uint*)p) != Magic || *(int*)(p + 4) < Layout || *(int*)(p + 8) != Slots) { b.Dispose(); return null; } return b;
    }

    public void Write(long utc, long quarter, float? temp, float? watts, bool hot, IEnumerable<(long Quarter, Drawn D)> drawn, float? cores1 = null, float? cores2 = null)
    {
        ref int turn = ref *(int*)(_p + 12); Interlocked.Increment(ref turn);
        *(long*)(_p + 16) = utc; *(long*)(_p + 24) = quarter; *(float*)(_p + 32) = temp ?? float.NaN; *(float*)(_p + 36) = watts ?? float.NaN; *(int*)(_p + 40) = hot ? 1 : 0; *(float*)(_p + 44) = cores1 ?? 0; *(float*)(_p + 48) = cores2 ?? 0;     // since 1.1; an older service leaves zeros there
        foreach (var (dq, d) in drawn) { byte* s = _p + Head + _slot++ % Slots * Slot; *(long*)s = dq; *(int*)(s + 8) = d.Pid; *(uint*)(s + 12) = d.Chain; *(int*)(s + 16) = d.Frames; *(float*)(s + 20) = d.SumMs; *(float*)(s + 24) = d.CpuMs; *(float*)(s + 28) = d.GpuMs; for (int i = 0; i < Drawn.Kept; i++) *(float*)(s + 32 + i * 4) = d.Slow != null && i < d.Slow.Length ? d.Slow[i] : 0; }
        Interlocked.Increment(ref turn);
    }

    /// The newest readings, or null when they are older than five seconds: a blank instead of an old number.
    public Notice? Read(long nowUtc)
    {
        for (int go = 0; go < 20; go++)
        {
            int a = Volatile.Read(ref *(int*)(_p + 12)); if ((a & 1) != 0) { Thread.Yield(); continue; }
            long utc = *(long*)(_p + 16), q = *(long*)(_p + 24); float t = *(float*)(_p + 32), w = *(float*)(_p + 36); bool hot = *(int*)(_p + 40) != 0; static float Sane(float x) => x is > 0 and < 1e6f ? x : 0; float c1 = *(float*)(_p + 44), c2 = *(float*)(_p + 48); var l = new List<(long, Drawn)>();
            for (int i = 0; i < Slots; i++) { byte* s = _p + Head + i * Slot; long sq = *(long*)s; if (sq > q - 40 && sq <= q && *(int*)(s + 16) > 0) { var slow = new float[Drawn.Kept]; for (int k = 0; k < slow.Length; k++) slow[k] = Sane(*(float*)(s + 32 + k * 4)); l.Add((sq, new(*(int*)(s + 8), *(uint*)(s + 12), *(int*)(s + 16), Sane(*(float*)(s + 20)), Sane(*(float*)(s + 24)), Sane(*(float*)(s + 28)), slow))); } }
            Thread.MemoryBarrier(); if (Volatile.Read(ref *(int*)(_p + 12)) != a) continue;
            if (utc <= 0 || Math.Abs(nowUtc - utc) > 5000) return null;
            return new(utc, q, t is > 0 and < 125 ? t : null, w is > 0 and < 1500 ? w : null, hot, l, c1 is > 0 and < 125 ? c1 : null, c2 is > 0 and < 125 ? c2 : null);
        }
        return null;
    }
    public void Dispose() { UnmapViewOfFile(_p); _h.Dispose(); }
}
