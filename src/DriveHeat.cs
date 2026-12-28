using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
namespace DataHUD;

/// Drive temperatures straight from Windows; needs no rights and no other program.
public static class DriveHeat
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr x, uint c, uint f, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint c, int[]? i, int il, byte[] o, int ol, out int got, IntPtr v);
    static SafeFileHandle Open(string n) => CreateFileW(n, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
    public static double? Of(int drive)
    {
        using var h = Open(@"\\.\PhysicalDrive" + drive); if (h.IsInvalid) return null; var o = new byte[512];
        foreach (int what in new[] { 52, 51 }) if (DeviceIoControl(h, 0x2D1400, new[] { what, 0, 0 }, 12, o, o.Length, out int got, IntPtr.Zero) && got >= 40 && BitConverter.ToInt16(o, 12) > 0 && BitConverter.ToInt16(o, 26) is > 0 and < 125 and var t) return t;
        return null;
    }
    /// The temperatures the drive itself calls a warning and critical, and whether it is a hard disk. Missing where it doesn't say.
    static (double? Warn, double? Critical, bool Disk) Limits(int drive)
    {
        using var h = Open(@"\\.\PhysicalDrive" + drive); if (h.IsInvalid) return default; var o = new byte[512]; double? warn = null, critical = null;
        foreach (int what in new[] { 52, 51 }) if (critical == null && DeviceIoControl(h, 0x2D1400, new[] { what, 0, 0 }, 12, o, o.Length, out int got, IntPtr.Zero) && got >= 40) { critical = BitConverter.ToInt16(o, 8) is > 0 and < 125 and var c ? c : null; warn = BitConverter.ToInt16(o, 10) is > 0 and < 125 and var w ? w : null; }
        var seek = new byte[12]; return (warn, critical, DeviceIoControl(h, 0x2D1400, new[] { 7, 0, 0 }, 12, seek, 12, out int n, IntPtr.Zero) && n >= 9 && seek[8] != 0); // a drive that has to move something to seek
    }
    /// Asked once per start; drives don't change their mind.
    public static void Learn() { var l = new Dictionary<string, (double?, double?, bool)>(); foreach (var (n, letters) in Disks()) l[string.Join(", ", letters)] = Limits(n); Logic.DriveLimits = l; }
    /// "C:" or "C:, D:" to temperature.
    public static Dictionary<string, double> All() { var r = new Dictionary<string, double>(); foreach (var (n, l) in Disks()) if (Of(n) is { } t) r[string.Join(", ", l)] = t; return r; }
    /// The number of each drive, and its letters.
    public static SortedDictionary<int, List<string>> Disks()
    {
        var on = new SortedDictionary<int, List<string>>(); foreach (var d in System.IO.DriveInfo.GetDrives()) { if (d.DriveType != System.IO.DriveType.Fixed) continue; using var h = Open(@"\\.\" + d.Name[..2]); var o = new byte[256]; if (!h.IsInvalid && DeviceIoControl(h, 0x560000, null, 0, o, o.Length, out _, IntPtr.Zero) && BitConverter.ToInt32(o, 0) > 0) { int n = BitConverter.ToInt32(o, 8); if (!on.TryGetValue(n, out var l)) on[n] = l = new(); l.Add(d.Name[..2]); } }
        return on;
    }
}
