using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace DataHUD;

/// What a saved play remembers about the PC, so plays on other parts aren't compared: model names and versions, never serial numbers or ids.
public static class ThisPc
{
    public sealed record Is(string? Card, string? Cpu, string? Driver, string? Windows);
    static readonly object Lock = new();

    /// The names of the parts. The card is left out when there are several and it isn't clear which one plays.
    public static Is Read()
    {
        lock (Lock)
        {
            string? card = null, driver = null;
            try
            {
                var sizes = new Dictionary<string, long>();
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    foreach (var n in k?.GetSubKeyNames() ?? Array.Empty<string>()) if (n.Length == 4)
                        try { using var s = k!.OpenSubKey(n); if (s?.GetValue("DriverDesc") is string d) sizes[d] = Math.Max(sizes.GetValueOrDefault(d), s.GetValue("HardwareInformation.qwMemorySize") is long m ? m : 0); } catch (System.Security.SecurityException) { }
                var all = new List<(string Name, string Version, long Size)>(); foreach (var g in Device.Ask("root\\cimv2", "SELECT Name, DriverVersion FROM Win32_VideoController")) { string n = Device.Get(g, "Name"); all.Add((n, Device.Get(g, "DriverVersion"), sizes.GetValueOrDefault(n))); }
                if (Which(all) is { } it) (card, driver) = (Clean(it.Name), Device.Driver(it.Name, it.Version));
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { }
            string V(string n) => Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", n, "")?.ToString() ?? "";
            string cpu = Clean(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string ?? ""), win = $"{V("DisplayVersion")} {V("CurrentBuildNumber")}.{V("UBR")}".Trim();
            return new(No(card), No(cpu), No(driver), win == "." ? null : win);
        }
        static string? No(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    }
    public static (string Name, string Version, long Size)? Which(List<(string Name, string Version, long Size)> all)
    {
        var real = all.Where(g => g.Name != "" && !g.Name.StartsWith("Microsoft Basic", StringComparison.Ordinal) && !g.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)).ToList(); if (real.Count == 1) return real[0];
        var big = real.OrderByDescending(g => g.Size).ToList(); return big.Count > 1 && big[0].Size >= 2L << 30 && big[0].Size >= big[1].Size * 2 && big[0].Name != big[1].Name ? big[0] : null;
    }
    public static string Clean(string name) => System.Text.RegularExpressions.Regex.Replace(name.Replace("(R)", "").Replace("(TM)", "").Replace("NVIDIA ", ""), @"\s+(\d+-Core Processor|CPU @.*|with Radeon.*)?\s*$|\s{2,}", " ").Trim();

    /// The size of the window in front, in real pixels.
    public static string? Window()
    {
        var w = GetForegroundWindow(); return w != IntPtr.Zero && GetClientRect(w, out var r) && r.R >= 320 && r.B >= 200 ? $"{r.R} × {r.B}" : null;
    }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w, out RECT r);

    /// The PCIe connection a play saw, next to what the card can do. Only the fastest counts, because it slows down whenever the card rests.
    public static string? Faster(string? had, int gen, int lanes, int most, int mostLanes)
    {
        if (gen <= 0 || lanes <= 0) return had; var was = Link(had); return was is { } h && (h.Gen > gen || h.Gen == gen && h.Lanes >= lanes) ? had : $"{gen} x{lanes} of {Math.Max(gen, most)} x{Math.Max(lanes, mostLanes)}";
    }
    public static (int Gen, int Lanes, int Most, int MostLanes)? Link(string? s) => System.Text.RegularExpressions.Regex.Match(s ?? "", @"^(\d) x(\d{1,2}) of (\d) x(\d{1,2})$") is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value)) : null;

    // ---- facts about the parts, next to what they were made for ----

    public sealed record Fact(string Id, string Text, string Help);
    static List<string> _hushed = new(); public static event Action? Changed;
    /// Facts someone doesn't want to see again, by id.
    public static List<string> Hushed { get => _hushed; set => _hushed = value ?? new(); }
    public static void Hush(string id) { if (!_hushed.Contains(id)) _hushed.Add(id); Changed?.Invoke(); }
    public static void Unhush() { _hushed.Clear(); Changed?.Invoke(); }

    /// What was seen while playing.
    public static List<Fact> Seen(Session s)
    {
        var l = new List<Fact>(); if (Link(s.Link) is not { } k) return l;
        if (k.Gen < k.Most) l.Add(new("link", $"The graphics card ran at PCIe {k.Gen}.0, and supports {k.Most}.0.", "The slot, a riser cable or a BIOS setting decides this, and it can be on purpose. Usually a small difference in games."));
        else if (k.Lanes < k.MostLanes) l.Add(new("lanes", $"The graphics card used {k.Lanes} of its {k.MostLanes} PCIe lanes.", "Many boards share lanes with a second slot or an SSD. Usually a small difference in games, more on older PCIe versions."));
        return l;
    }

    static Task<List<Fact>>? _now; static long _at;
    /// What is true right now. Asking Windows takes a second, so it is done in the background and kept for ten minutes; null until it is there.
    public static List<Fact>? Now(Action done)
    {
        if (_now == null || _now.IsCompleted && Environment.TickCount64 - _at > 600_000) { _at = Environment.TickCount64; _now = Task.Run(Ask); }
        if (_now.IsCompletedSuccessfully) return _now.Result; if (!_now.IsCompleted) _now.ContinueWith(_ => done(), TaskScheduler.Default); return null;
    }
    static List<Fact> Ask()
    {
        var sticks = new List<(double Standard, double Now, string Name, double Form)>();
        foreach (var m in Device.Ask("root\\cimv2", "SELECT PartNumber, Speed, ConfiguredClockSpeed, FormFactor FROM Win32_PhysicalMemory")) { double N(string n) => double.TryParse((string)Device.Get(m, n), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0; sticks.Add((N("Speed"), N("ConfiguredClockSpeed"), Device.Get(m, "PartNumber"), N("FormFactor"))); }
        Guid plan = default; if (PowerGetActiveScheme(IntPtr.Zero, out var id) == 0) { plan = Marshal.PtrToStructure<Guid>(id); LocalFree(id); }
        return About(sticks, Device.Refresh(), plan);
    }
    public static List<Fact> About(List<(double Standard, double Now, string Name, double Form)> sticks, string monitors, Guid plan)
    {
        var l = new List<Fact>();
        if (sticks.Count > 0 && sticks.MinBy(s => s.Now) is var slow && Device.RamSpeed(slow.Standard, slow.Now, slow.Name) is { } speed && speed.Contains(", sold as ")) l.Add(new("ram", $"The RAM runs at {speed.Replace(", sold as ", " and was sold as ")}.", "A BIOS setting (XMP, EXPO or DOCP) turns on the full speed. A BIOS reset turns it off, and some processors or four sticks can't reach it."));
        if (sticks.Count == 1 && sticks[0].Form is 8 or 12) l.Add(new("stick", "There is one memory stick.", "Two sticks let the processor read from both at once, which often helps games that wait for it. DataHUD can't see memory that is built onto the board."));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(monitors, @"^(.+?): (\d+) Hz\tmax (\d+) Hz$", System.Text.RegularExpressions.RegexOptions.Multiline))
            if (int.Parse(m.Groups[2].Value) is var now && int.Parse(m.Groups[3].Value) is var most && now < most * 0.95) l.Add(new("refresh " + m.Groups[1].Value, $"{(m.Groups[1].Value == "Monitor" ? "The monitor" : m.Groups[1].Value)} is set to {now} Hz and can do {most} Hz.", "Windows Settings, Display, Advanced Display changes it. A lower number can be a choice, for example to save power."));
        if (plan == new Guid("a1841308-3541-4fab-bc81-f71556f20b4a")) l.Add(new("plan", "Windows uses the Power Saver plan.", "It keeps the processor slower to save electricity. Balanced is the usual one."));
        return l;
    }
    [DllImport("powrprof.dll")] static extern int PowerGetActiveScheme(IntPtr root, out IntPtr id);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
