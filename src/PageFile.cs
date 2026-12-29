using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace DataHUD;

/// How far Windows can still make its page file larger. What it can hand out to programs is the RAM and the page files together, and that limit moves up by itself while a page file can grow.
/// So a limit that is nearly reached means nothing on most PCs, where Windows looks after the page file. It does with the page file off, fixed at its largest size, or on a full drive.
public static class PageFile
{
    public readonly record struct One(bool Managed, double Most, double Now, double Drive, double Free); // GB
    /// Microsoft: one that Windows manages grows up to three times the RAM or 4 GB, whichever is more, but no more than an eighth of the drive. A gigabyte of the drive stays free here.
    public static double Growth(double ram, IEnumerable<One> files) => files.Sum(f => Math.Max(0, Math.Min(f.Managed ? Math.Min(Math.Max(3 * ram, 4), f.Drive / 8) : f.Most, f.Now + Math.Max(0, f.Free - 1)) - f.Now));

    /// A line of Windows' own setting: "?:\pagefile.sys" for all by itself, "D:\pagefile.sys 0 0" for one it manages, or the smallest and largest size in MB.
    public static (string Drive, bool Managed, double Most)? Read(string line)
    {
        line = line.Trim().Trim('"'); if (line.Length < 3 || line[1] != ':') return null; int end = line.IndexOf(".sys", StringComparison.OrdinalIgnoreCase); if (end < 0) return null;
        var size = line.Substring(end + 4).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); double most = size.Length > 1 && double.TryParse(size[1], out double m) ? m : 0;
        return (line.Substring(0, 1).ToUpperInvariant(), line[0] == '?' || most <= 0, most / 1024);
    }

    static long _at; static double? _more; static bool _asked;
    /// In GB, or null when Windows doesn't say. Only asked when there is little left, and every ten seconds at most.
    public static double? More(double? ram, double? room, double? all)
    {
        if (room is not { } r || all is not { } a || ram is not { } mine || r >= Math.Max(2, a * .1)) return null; if (_asked && Environment.TickCount64 - _at < 10_000) return _more; _asked = true; _at = Environment.TickCount64;
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"); if (k?.GetValue("PagingFiles") is not string[] set) return _more = null;
            var now = Sizes(); string main = (Environment.SystemDirectory + "C").Substring(0, 1).ToUpperInvariant(); var files = new List<One>();
            foreach (var l in set) if (Read(l) is { } f) { string at = f.Drive == "?" ? now.Keys.FirstOrDefault() ?? main : f.Drive; var d = new DriveInfo(at); files.Add(new(f.Managed, f.Most, now.TryGetValue(at, out double n) ? n : 0, d.TotalSize / 1073741824.0, d.AvailableFreeSpace / 1073741824.0)); }
            return _more = Growth(mine, files);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { return _more = null; }
    }
    /// The page files there are now, by drive.
    static Dictionary<string, double> Sizes()
    {
        var o = new Dictionary<string, double>(); const int room = 4096; var b = Marshal.AllocHGlobal(room);
        try
        {
            if (NtQuerySystemInformation(18, b, room, out _) != 0) return o;
            for (var p = b; ;)
            {
                int next = Marshal.ReadInt32(p), pages = Marshal.ReadInt32(p, 4), len = (ushort)Marshal.ReadInt16(p, 16) / 2; string name = len > 0 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(p, 24), len) : "";
                int at = name.IndexOf(':'); if (at > 0 && name.EndsWith("pagefile.sys", StringComparison.OrdinalIgnoreCase)) o[name.Substring(at - 1, 1).ToUpperInvariant()] = (uint)pages * (double)Environment.SystemPageSize / 1073741824.0;
                if (next == 0) return o; p += next;
            }
        }
        catch (EntryPointNotFoundException) { return o; } finally { Marshal.FreeHGlobal(b); }
    }
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr to, int len, out int need);
}
