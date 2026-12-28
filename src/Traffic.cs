using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DataHUD;

/// What one app received and sent, in MB: in the last five minutes and in the last hour.
public sealed record AppTraffic(string Label, double Down, double Up, double HourDown, double HourUp, System.Windows.Media.ImageSource? Icon);

/// Traffic of every app, as Windows itself counts it for its Data Usage page. It needs no administrator rights,
/// but Windows adds to its count only about once a minute, so this cannot show a live speed.
public static unsafe class Traffic
{
    public static volatile IReadOnlyList<AppTraffic>? Last; // null until Windows answered
    public static volatile bool Refused;
    static long _at; static int _busy;

    /// Called every second while something shows it. Asks Windows again every 15 seconds.
    public static void Keep()
    {
        if (_at != 0 && Environment.TickCount64 - _at < 15000 || Interlocked.Exchange(ref _busy, 1) == 1) return;
        Task.Run(() =>
        {
            try { var hour = Ask(60); if (hour == null) Refused = true; else { Last = Add(Ask(5) ?? new(), hour); Refused = false; } }
            catch (Exception e) when (e is COMException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException or IOException) { Refused = true; }
            finally { _at = Environment.TickCount64; _busy = 0; }
        });
    }

    static List<AppTraffic> Add(List<(string id, double down, double up)> now, List<(string id, double down, double up)> hour)
    {
        var drives = Drives(); var icons = new Dictionary<string, System.Windows.Media.ImageSource?>();
        string Of(string id) { var (label, icon) = Name(id, drives); if (!icons.TryGetValue(label, out var have) || have == null) icons[label] = icon; return label; }
        var five = Sum(now, Of); var all = Sum(hour, Of);
        return all.Keys.Union(five.Keys).Select(n => { var (d, u) = five.GetValueOrDefault(n); var (hd, hu) = all.GetValueOrDefault(n); return new AppTraffic(n, d, u, Math.Max(d, hd), Math.Max(u, hu), icons.GetValueOrDefault(n)); })
            .Where(a => Math.Max(a.HourDown, a.HourUp) >= 0.05).OrderByDescending(a => a.Down + a.Up).ThenByDescending(a => a.HourDown + a.HourUp).ToList();
    }
    /// One app can appear several times, for example as an old and a new version.
    public static Dictionary<string, (double down, double up)> Sum(IEnumerable<(string id, double down, double up)> rows, Func<string, string> name) =>
        rows.GroupBy(r => name(r.id), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (g.Sum(r => r.down), g.Sum(r => r.up)), StringComparer.OrdinalIgnoreCase);

    static (string label, System.Windows.Media.ImageSource? icon) Name(string id, List<(string device, string letter)> drives)
    {
        if (Known(id) is { } name) return name.StartsWith("Windows", StringComparison.Ordinal) ? (name, null) : AppMonitor.Met(name.Split(' ')[0]) ?? (name, null); // a Store app that also runs as a program is known by that
        string path = id; foreach (var (device, letter) in drives) if (id.StartsWith(device + "\\", StringComparison.OrdinalIgnoreCase)) path = letter + id[device.Length..];
        return AppMonitor.Describe(Path.GetFileNameWithoutExtension(path), path.Length > 1 && path[1] == ':' ? path : null);
    }

    /// The name of something that isn't a program file: Windows itself, or an app from the Store. Null for a program file.
    public static string? Known(string id)
    {
        if (id == "") return "Windows Services";
        if (id.StartsWith("\\device\\", StringComparison.OrdinalIgnoreCase)) return null;
        if (id == "System" || id.StartsWith("System\\", StringComparison.Ordinal)) return "Windows System";
        string s = id.Split('_')[0]; if (Regex.IsMatch(s, @"^(Microsoft\.?Windows|Windows)\.", RegexOptions.IgnoreCase)) return "Windows Features";
        return Regex.Replace(s.Split('.')[^1], "(?<=[a-z])(?=[A-Z])", " ");
    }

    public static string Size(double mb) => mb < 0.05 ? "–" : mb < 9.95 ? $"{mb:0.0}\u2009MB" : mb < 1000 ? $"{mb:0}\u2009MB" : $"{mb / 1024:0.0}\u2009GB";

    static List<(string device, string letter)> Drives()
    {
        var r = new List<(string, string)>(); var b = new char[300];
        foreach (var d in Environment.GetLogicalDrives()) { int n = QueryDosDeviceW(d[..2], b, b.Length); if (n > 0) r.Add((new string(b, 0, Array.IndexOf(b, '\0')), d[..2])); }
        return r;
    }

    // ---- asking Windows ----
    // GetAttributedNetworkUsageAsync, called by hand: the usual way would add 25 MB to the program. The numbers are places in each interface, after the six that all of them share.

    static readonly Guid Statics = new("5074f851-950d-4165-9c15-365619481eea"), Profile3 = new("578c2528-4cd9-4161-8045-201cfd5b115c"), Info = new("00000036-0000-0000-c000-000000000046");

    static List<(string id, double down, double up)>? Ask(int minutes)
    {
        RoInitialize(1); const string cls = "Windows.Networking.Connectivity.NetworkInformation"; IntPtr name = default, info = default, profile = default, p3 = default, op = default, state = default, list = default;
        try
        {
            Check(WindowsCreateString(cls, cls.Length, out name)); var id = Statics; Check(RoGetActivationFactory(name, ref id, out info));
            Check(Get(info, 7, out profile)); if (profile == default) return null; // offline
            id = Profile3; Check(Marshal.QueryInterface(profile, in id, out p3));
            long now = DateTime.UtcNow.ToFileTimeUtc(); IntPtr made; Check(((delegate* unmanaged<IntPtr, long, long, long, IntPtr*, int>)At(p3, 6))(p3, now - minutes * 600000000L, now, 0, &made)); op = made;
            id = Info; Check(Marshal.QueryInterface(op, in id, out state)); int done = 0;
            for (int i = 0; i < 1000 && done == 0; i++) { Thread.Sleep(10); Check(((delegate* unmanaged<IntPtr, int*, int>)At(state, 7))(state, &done)); }
            if (done != 1) return null;
            Check(Get(op, 8, out list)); uint count; Check(((delegate* unmanaged<IntPtr, uint*, int>)At(list, 7))(list, &count)); var r = new List<(string, double, double)>();
            for (uint i = 0; i < count; i++)
            {
                IntPtr a; Check(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)At(list, 6))(list, i, &a));
                try
                {
                    ulong sent, got; Check(((delegate* unmanaged<IntPtr, ulong*, int>)At(a, 6))(a, &sent)); Check(((delegate* unmanaged<IntPtr, ulong*, int>)At(a, 7))(a, &got));
                    Check(Get(a, 8, out var text)); r.Add((Marshal.PtrToStringUni(WindowsGetStringRawBuffer(text, out int n), n), got / 1048576.0, sent / 1048576.0)); WindowsDeleteString(text);
                }
                finally { Marshal.Release(a); }
            }
            return r;
        }
        finally { foreach (var p in new[] { list, state, op, p3, profile, info }) if (p != default) Marshal.Release(p); WindowsDeleteString(name); }
    }
    static void* At(IntPtr it, int place) => (*(void***)it)[place];
    static int Get(IntPtr it, int place, out IntPtr got) { IntPtr r; int e = ((delegate* unmanaged<IntPtr, IntPtr*, int>)At(it, place))(it, &r); got = e < 0 ? default : r; return e; }
    static void Check(int e) { if (e < 0) throw new COMException("Windows didn't share the traffic of apps.", e); }

    [DllImport("combase.dll")] static extern int RoInitialize(int kind);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr cls, ref Guid id, out IntPtr it);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out IntPtr made);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr s);
    [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr s, out int n);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDeviceW(string drive, char[] to, int room);
}
