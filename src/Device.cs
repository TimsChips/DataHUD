using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// What this PC is made of. Read from Windows; serial numbers, addresses and account names are never asked for.
public static class Device
{
    public sealed record Part(string Title, List<(string label, string value)> Rows);

    internal static IEnumerable<dynamic> Ask(string space, string query)
    {
        var found = new List<dynamic>();
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!)!;
            foreach (dynamic x in locator.ConnectServer(".", space).ExecQuery(query)) found.Add(x);
        }
        catch (Exception) { } // a part Windows can't describe is left out
        return found;
    }
    internal static string Get(dynamic from, string name)
    {
        try { object? v = from.Properties_.Item(name).Value; return Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? ""; } catch (Exception) { return ""; }
    }
    static double Number(dynamic from, string name) => double.TryParse((string)Get(from, name), NumberStyles.Any, CultureInfo.InvariantCulture, out double d) ? d : 0;

    /// Windows writes these as 20260918000000.000000+000.
    public static string Day(string wmi) => wmi.Length >= 8 && DateTime.TryParseExact(wmi[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) : "";
    static string With(string a, string b) => a == "" ? "" : b == "" ? a : $"{a}, {b}";
    /// Board makers leave filler text where a name should be.
    public static bool Real(string s) => s != "" && !new[] { "System Product Name", "System Manufacturer", "To Be Filled", "Default string", "Not Applicable", "Unknown" }.Any(f => s.StartsWith(f, StringComparison.OrdinalIgnoreCase));
    /// NVIDIA's own version is the last five digits of the one Windows shows.
    public static string Driver(string name, string version)
    {
        if (!name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) return version;
        string d = new(version.Where(char.IsDigit).ToArray()); return d.Length < 5 ? version : $"{d[^5..^2]}.{d[^2..]}";
    }
    /// Room on a drive, as Explorer counts it, which cuts off instead of rounding. That is about 7 to 9% less than what the drive was sold as.
    public static string Space(double bytes) { double g = bytes / 1024 / Logic.MB; bool t = g >= 1000; double v = t ? g / 1024 : g, k = v >= 100 ? 1 : v >= 10 ? 10 : 100; return (Math.Floor(v * k) / k).ToString(k == 1 ? "0" : k == 10 ? "0.0" : "0.00") + (t ? " TB" : " GB"); }
    /// A drive, as it says on the box.
    public static string Size(double bytes) => bytes >= 1e12 ? $"{bytes / 1e12:0.##} TB" : $"{bytes / 1e9:0} GB";
    static string Maker(string s) => s.StartsWith("ASUSTeK", StringComparison.Ordinal) ? "ASUS" : s.StartsWith("Micro-Star", StringComparison.Ordinal) ? "MSI" : s.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase) ? "Gigabyte" : s;

    public static List<Part> Read(IReadOnlyList<Raw> raw)
    {
        // Each question is independent, and some take a second.
        var win = Task.Run(Windows); var cpu = Task.Run(Processor); var gpu = Task.Run(Graphics); var ram = Task.Run(Memory); var disk = Task.Run(() => Drives(raw)); var show = Task.Run(Displays); var net = Task.Run(Network);
        return new[] { win.Result, cpu.Result, gpu.Result, ram.Result, disk.Result, new Part("Displays and Network", show.Result.Rows.Concat(net.Result.Rows).ToList()) }.Select(p => p with { Rows = p.Rows.Where(r => r.value != "").ToList() }).Where(p => p.Rows.Count > 0).ToList();
    }

    static Part Windows()
    {
        var r = new List<(string, string)>();
        foreach (var c in Ask("root\\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem")) { string m = Get(c, "Model"); if (Real(m)) r.Add(("Model", $"{Maker(Get(c, "Manufacturer"))} {m}")); }
        foreach (var b in Ask("root\\cimv2", "SELECT Manufacturer, Product FROM Win32_BaseBoard")) { string p = Get(b, "Product"); if (Real(p)) r.Add(("Motherboard", $"{Maker(Get(b, "Manufacturer"))} {p}")); }
        foreach (var b in Ask("root\\cimv2", "SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS")) r.Add(("BIOS", With(Get(b, "SMBIOSBIOSVersion"), Day(Get(b, "ReleaseDate")))));
        Bios.Look(); if (Bios.Last is { } start) r.Add((Bios.Label, Bios.Text(start)));
        const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        string V(string n) => Microsoft.Win32.Registry.GetValue(key, n, "")?.ToString() ?? "";
        foreach (var o in Ask("root\\cimv2", "SELECT Caption, InstallDate FROM Win32_OperatingSystem"))
        {
            string name = Get(o, "Caption"); r.Add(("Windows", $"{name.Replace("Microsoft ", "")} {V("DisplayVersion")}, build {V("CurrentBuildNumber")}.{V("UBR")}")); r.Add(("Installed", Day(Get(o, "InstallDate"))));
        }
        var fixes = new List<(DateTime on, string id)>();
        foreach (var q in Ask("root\\cimv2", "SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering")) if (DateTime.TryParse((string)Get(q, "InstalledOn"), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime on)) fixes.Add((on, Get(q, "HotFixID")));
        if (fixes.Count > 0) { var last = fixes.Max(); r.Add(("Last Update", $"{last.id}, {last.on.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}")); }
        return new("PC and Windows", r);
    }

    static Part Processor()
    {
        var r = new List<(string, string)>();
        foreach (var c in Ask("root\\cimv2", "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, SocketDesignation, Description FROM Win32_Processor"))
        {
            r.Add(("Name", Get(c, "Name"))); double mhz = Number(c, "MaxClockSpeed"), l3 = Number(c, "L3CacheSize"), l2 = Number(c, "L2CacheSize"); string more = string.Join(", ", new[] { mhz > 0 ? $"{mhz / 1000:0.0#} GHz" : "", }.Where(x => x != "")); r.Add(("Cores", $"{Get(c, "NumberOfCores")} cores, {Get(c, "NumberOfLogicalProcessors")} threads" + (more == "" ? "" : ", " + more)));
            r.Add(("Cache", string.Join(", ", new[] { l3 > 0 ? $"{l3 / 1024:0} MB L3" : "", l2 > 0 ? $"{l2 / 1024:0.#} MB L2" : "" }.Where(x => x != "")))); string socket = Get(c, "SocketDesignation"); r.Add(("Socket", Real(socket) && !socket.StartsWith("CPU", StringComparison.OrdinalIgnoreCase) ? socket : ""));
            var m = System.Text.RegularExpressions.Regex.Match(Get(c, "Description"), @"Family (\d+) Model (\d+) Stepping (\d+)"); string code = OwnExtra.Microcode(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "Update Revision", null) as byte[]);
            r.Add(("Version", m.Success ? $"Family {m.Groups[1].Value}, model {m.Groups[2].Value}, stepping {m.Groups[3].Value}" + (code == "" ? "" : $", microcode {code}") : "")); r.Add(("Supports", OwnExtra.Instructions()));
        }
        return new("CPU", r);
    }

    static Part Graphics()
    {
        var r = new List<(string, string)>();
        // The size Windows lists stops at 4 GB; the driver's own entry has the real one.
        var sizes = new Dictionary<string, double>();
        using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            foreach (var n in k?.GetSubKeyNames() ?? Array.Empty<string>())
                if (n.Length == 4)
                    try { using var s = k!.OpenSubKey(n); if (s?.GetValue("DriverDesc") is string d && s.GetValue("HardwareInformation.qwMemorySize") is long m) sizes[d] = m; } catch (System.Security.SecurityException) { }
        var cards = new List<(string name, string driver, double size)>();
        foreach (var g in Ask("root\\cimv2", "SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController"))
        {
            string name = Get(g, "Name"); if (name.StartsWith("Microsoft Basic", StringComparison.Ordinal) || name.Contains("Virtual")) continue;
            cards.Add((name, With(Driver(name, Get(g, "DriverVersion")), Day(Get(g, "DriverDate"))), sizes.GetValueOrDefault(name)));
        }
        var more = OwnExtra.Facts();
        foreach (var (name, driver, size) in cards.OrderByDescending(c => c.size))
        {
            r.Add(("Name", name + (size >= 1L << 30 ? $", {size / (1L << 30):0} GB" : ""))); r.Add(("Driver", driver)); if (more is not { } f || !name.StartsWith("NVIDIA", StringComparison.Ordinal)) continue; more = null; // the driver's facts are about the biggest one
            r.Add(("Chip", string.Join(", ", new[] { f.Cores > 0 ? $"{f.Cores.ToString("#,0", CultureInfo.InvariantCulture)} CUDA cores" : "", f.Bus > 0 ? $"{f.Bus}-bit memory" : "" }.Where(x => x != "")))); r.Add(("Card BIOS", f.Bios));
            r.Add(("Slot", f.Gen > 0 && f.Lanes > 0 ? $"PCIe {f.Gen}.0 x{f.Lanes}" + (f.CardGen > f.Gen ? $" (card can do {f.CardGen}.0)" : "") + (f.Bar > 0 && f.Memory > 0 ? ", Resizable BAR " + (f.Bar >= f.Memory * .9 ? "on" : "off") : "") : ""));
        }
        return new("GPU", r);
    }

    /// Every stick of RAM, and how many slots there are.
    internal static List<(double speed, string kind, string form)> Sticks(out int slots)
    {
        slots = Ask("root\\cimv2", "SELECT MemoryDevices FROM Win32_PhysicalMemoryArray").Sum(a => (int)Number(a, "MemoryDevices"));
        return Ask("root\\cimv2", "SELECT ConfiguredClockSpeed, SMBIOSMemoryType, FormFactor FROM Win32_PhysicalMemory").Select(m => ((double)Number(m, "ConfiguredClockSpeed"), Kind((double)Number(m, "SMBIOSMemoryType")), (double)Number(m, "FormFactor") switch { 8 => "DIMM", 12 => "SODIMM", _ => "" })).ToList();
    }
    static string Kind(double type) => type switch { 20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", 29 => "LPDDR3", 30 => "LPDDR4", 35 => "LPDDR5", _ => "" };

    /// Whether the RAM runs at the speed it was sold for. Fast RAM needs a BIOS setting for that (XMP, EXPO or DOCP), which a BIOS reset turns off.
    /// Windows only knows the standard speed and the one in use, so the speed it was sold for comes from its name. When that says nothing, neither does this.
    public static string? RamSpeed(double standard, double now, string name)
    {
        if (now <= 0) return null;
        double sold = System.Text.RegularExpressions.Regex.Matches(name, @"(?<!\d)\d{4}(?!\d)").Select(m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(v => v is >= 2400 and <= 9200 && (v % 200 == 0 || v % 100 is 33 or 66));
        if (sold > now * 1.03 && Math.Abs(sold / now - 2) > 0.05) return $"{now:0} MT/s, sold as {sold:0}"; // exactly half: some PCs give the clock instead
        return standard > 0 && now > standard * 1.03 && now < standard * 1.9 ? $"{now:0} MT/s, XMP or EXPO on" : null;
    }

    static Part Memory()
    {
        var r = new List<(string, string)>(); var sticks = new List<(double size, string name, double speed, double type, double standard)>();
        foreach (var m in Ask("root\\cimv2", "SELECT Capacity, Manufacturer, PartNumber, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
            sticks.Add((Number(m, "Capacity") / (1L << 30), (Real(Get(m, "Manufacturer")) ? Get(m, "Manufacturer") + " " : "") + Get(m, "PartNumber"), Number(m, "ConfiguredClockSpeed"), Number(m, "SMBIOSMemoryType"), Number(m, "Speed")));
        if (sticks.Count == 0) return new("Memory", r);
        string kind = sticks[0].type switch { 20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", 29 => "LPDDR3", 30 => "LPDDR4", 35 => "LPDDR5", _ => "" };
        var slow = sticks.MinBy(s => s.speed); string? speed = RamSpeed(slow.standard, slow.speed, slow.name);
        r.Add(("Size", $"{sticks.Sum(s => s.size):0} GB {kind}".Trim() + $" ({string.Join(" + ", sticks.GroupBy(s => s.size).Select(g => $"{g.Count()} × {g.Key:0} GB"))})" + (speed == null && sticks[0].speed > 0 ? $", {sticks.Min(s => s.speed):0} MT/s" : "")));
        if (speed != null) r.Add(("Speed", speed));
        foreach (var n in sticks.Select(s => s.name.Trim()).Where(n => n != "").Distinct()) r.Add(("Name", n));
        return new("Memory", r);
    }

    static Part Drives(IReadOnlyList<Raw> raw)
    {
        const string storage = "root\\Microsoft\\Windows\\Storage"; var r = new List<(string, string)>(); var letters = new Dictionary<string, List<string>>();
        foreach (var p in Ask(storage, "SELECT DiskNumber, DriveLetter FROM MSFT_Partition"))
        {
            string l = Get(p, "DriveLetter"); if (int.TryParse(l, out int code)) l = code == 0 ? "" : ((char)code).ToString();
            if (l.Trim('\0') != "") { string n = Get(p, "DiskNumber"); if (!letters.TryGetValue(n, out var have)) letters[n] = have = new(); have.Add(l); }
        }
        var disks = new List<(string id, string name, string about)>();
        foreach (var d in Ask(storage, "SELECT DeviceId, FriendlyName, MediaType, BusType, Size, FirmwareVersion FROM MSFT_PhysicalDisk"))
        {
            string kind = Get(d, "BusType") == "17" ? "NVMe SSD" : Get(d, "MediaType") == "4" ? "SSD" : Get(d, "MediaType") == "3" ? "Hard Drive" : Get(d, "BusType") == "7" ? "USB" : "", fw = Get(d, "FirmwareVersion");
            disks.Add((Get(d, "DeviceId"), Get(d, "FriendlyName"), $"{Size(Number(d, "Size"))} {kind}".Trim() + (fw == "" ? "" : $", firmware {fw}")));
        }
        foreach (var (id, name, about) in disks.OrderBy(d => letters.TryGetValue(d.id, out var l) ? l.Min() : "~"))
        {
            var mine = letters.GetValueOrDefault(id) ?? new(); r.Add((mine.Count > 0 ? "Drive " + string.Join(" ", mine.Order().Select(l => l + ":")) : "Drive", name)); r.Add(("", about));
            foreach (var l in mine.Order()) try { var v = new DriveInfo(l); if (v.IsReady) r.Add(("", (mine.Count > 1 ? l + ": " : "") + $"{Space(v.AvailableFreeSpace)} free of {Space(v.TotalSize)}" + Life(raw, l))); } catch (IOException) { }
        }
        return new("Drives", r);
    }

    /// How much of its rated life a drive says it has left.
    static string Life(IReadOnlyList<Raw> raw, string letter) => raw.FirstOrDefault(r => r.Label == "Drive Remaining Life" && r.Sensor.Contains($"[{letter}:")) is { Sensor: not null } r ? $", {r.Now:0}% life left" : "";

    /// The names of the graphics cards.
    internal static string Cards() { var l = new List<string>(); foreach (var g in Ask("root\\cimv2", "SELECT Name FROM Win32_VideoController")) l.Add(Get(g, "Name")); return string.Join(", ", l.Where(n => n != "")); }

    static Part Displays()
    {
        var names = new Dictionary<string, string>();
        foreach (var m in Ask("root\\wmi", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID"))
            try { object[] c = m.Properties_.Item("UserFriendlyName").Value; names[Get(m, "InstanceName").Split('_')[0].Replace('\\', '#').ToUpperInvariant()] = new string(c.Select(x => (char)Convert.ToInt32(x)).TakeWhile(x => x != 0).ToArray()); } catch (Exception) { }
        var r = new List<(string, string)>(); int n = 0;
        foreach (var s in System.Windows.Forms.Screen.AllScreens.OrderByDescending(s => s.Primary))
        {
            var mode = new MODE { Size = (short)Marshal.SizeOf<MODE>() }; if (!EnumDisplaySettings(s.DeviceName, -1, ref mode)) continue;
            var dev = new DISPLAY { Size = Marshal.SizeOf<DISPLAY>() }; EnumDisplayDevices(s.DeviceName, 0, ref dev, 1);
            string id = (dev.Id ?? "").ToUpperInvariant(), name = names.FirstOrDefault(k => id.Contains(k.Key)).Value ?? "";
            r.Add((System.Windows.Forms.Screen.AllScreens.Length > 1 ? $"Display {++n}" : "Display", (name == "" ? "" : name + ", ") + $"{mode.Width} × {mode.Height}, {mode.Hertz} Hz" + (s.Primary && System.Windows.Forms.Screen.AllScreens.Length > 1 ? " (main)" : "")));
        }
        return new("Displays", r);
    }

    static readonly Dictionary<string, int> Fastest = new(); static string _refresh = ""; static long _refreshAt = -60_000;
    /// A line for every monitor: what it is set to, and what it can do when that is more. Looked at again every ten seconds, because a game can change it.
    public static string Refresh()
    {
        if (Environment.TickCount64 - _refreshAt < 10_000) return _refresh; _refreshAt = Environment.TickCount64;
        var all = System.Windows.Forms.Screen.AllScreens; var names = Logic.MonitorNames(all.Select(s => s.Bounds).ToList()); string say = "";
        foreach (int i in Logic.MonitorOrder(all.Select(s => s.Bounds).ToList()))
        {
            string at = all[i].DeviceName; var mode = new MODE { Size = (short)Marshal.SizeOf<MODE>() }; if (!EnumDisplaySettings(at, -1, ref mode) || mode.Hertz < 2) continue; // 0 and 1 mean "whatever it is"
            string key = $"{at} {mode.Width} {mode.Height}"; if (!Fastest.TryGetValue(key, out int best))
            {
                var can = new MODE { Size = (short)Marshal.SizeOf<MODE>() }; for (int n = 0; EnumDisplaySettings(at, n, ref can); n++) if (can.Width == mode.Width && can.Height == mode.Height) best = Math.Max(best, can.Hertz);
                Fastest[key] = best;
            }
            say += "\n" + Logic.Refresh(all.Length == 1 ? "Monitor" : names[i], mode.Hertz, best);
        }
        return _refresh = say == "" ? "" : "\n" + say;
    }

    static Part Network()
    {
        var r = new List<(string, string)>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 && n.GetIPProperties().GatewayAddresses.Count > 0))
            r.Add((n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet", n.Description + (n.Speed > 0 ? $", {(n.Speed >= 1e9 ? $"{n.Speed / 1e9:0.#} Gbps" : $"{n.Speed / 1e6:0} Mbps")}" : "")));
        return new("Network", r);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public short Spec, Driver, Size, Extra; public int Fields, X, Y, Turn, Fixed; public short Color, Duplex, YRes, TT, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public short LogPixels; public int Bits, Width, Height, Flags, Hertz, A, B, C, D, E, F, G, H;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY
    {
        public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref MODE m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint n, ref DISPLAY d, uint flags);
}

public sealed partial class Panel
{
    // ---- this PC ----

    readonly StackPanel _device = new(); readonly DegreePick _devicePick = new();
    ScrollViewer _deviceView = null!; // only scrolls on PCs with a long list
    List<Device.Part>? _parts7; bool _asking, _askedRaw;

    /// Reads the details the first time the tab is opened, and again when it is reopened, for the free space.
    async void ShowDevice()
    {
        if (_asking) return; _asking = true;
        if (_parts7 == null) { _device.Children.Clear(); _device.Children.Add(EditBox(T("Reading Your Hardware…", 13, Text, true), Words("This takes a second or two."))); }
        try
        {
            var raw = _raw; _askedRaw = raw.Count > 0; var found = await Task.Run(() => Device.Read(raw));
            if (_parts7 == null || !found.SelectMany(p => p.Rows).SequenceEqual(_parts7.SelectMany(p => p.Rows))) { _parts7 = found; FillDevice(); }
        }
        catch (Exception e) when (e is AggregateException or COMException) { _device.Children.Clear(); _device.Children.Add(EditBox(T("Windows Didn't Answer", 13, Text, true), Words("Open this tab again to retry."))); }
        finally { _asking = false; }
    }

    void FillDevice()
    {
        _device.Children.Clear();
        foreach (var part in _parts7!)
        {
            var s = new StackPanel(); var head = new DockPanel { Margin = new Thickness(0, 0, 0, 5), LastChildFill = false };
            if (part.Title is "CPU" or "GPU") head.Children.Add(Swatch(part.Title == "CPU" ? CpuC : GpuC));
            head.Children.Add(T(part.Title, 13, Text, true));
            if (part == _parts7[0])
            {
                Button copy = SmallButton("Copy All"), update = SmallButton("Windows Update"); foreach (var b in new[] { copy, update }) { b.FontSize = 11; b.Padding = new Thickness(9, 3, 9, 4); }
                copy.ToolTip = "Copies everything on this tab as text, handy when asking for help."; update.ToolTip = "Opens Windows Update in Settings."; update.Visibility = LinksOn ? Visibility.Visible : Visibility.Hidden; _links.Add(new(update));
                copy.Click += (_, _) => { try { System.Windows.Clipboard.SetText(DeviceText()); copy.Content = "Copied"; } catch (COMException) { copy.Content = "Try Again"; } }; // another app can hold the clipboard
                update.Click += (_, _) => Go("ms-settings:windowsupdate");
                var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { update, copy } }; DockPanel.SetDock(right, Dock.Right); head.Children.Add(right);
            }
            if (part.Title == "Displays and Network") { var go = Link("Displays", "Display Settings"); DockPanel.SetDock(go, Dock.Right); head.Children.Add(go); }
            s.Children.Add(head);
            if (part == _parts7[0])
            {
                (_devicePick.Parent as Grid)?.Children.Remove(_devicePick); _devicePick.Margin = new Thickness(-5, 0, 0, 0); _devicePick.HorizontalAlignment = HorizontalAlignment.Left;
                var unit = Cols(new[] { 104.0, 0 }, T("Temperatures", 12.5, Dim), _devicePick); unit.Margin = new Thickness(0, 0, 0, 1); s.Children.Add(unit);
            }
            foreach (var (label, value) in part.Rows)
            {
                var row = Cols(new[] { 104.0, 0 }, T(label, 12.5, Dim), T(value, 12.5, label == "" ? Dim : Text)); row.Margin = new Thickness(0, label == "" ? 0 : 2, 0, 2); if (part.Title == "Memory" && label == "Speed") row.ToolTip = "Fast RAM needs a BIOS setting to reach its full speed, called XMP, EXPO or DOCP. A BIOS reset turns it off. Some processors, or four sticks, also run it slower."; if (label == Bios.Label) row.ToolTip = Bios.Tip(); s.Children.Add(row);
            }
            _device.Children.Add(new Rounded { Background = CardBack, Padding = new Thickness(14, 10, 14, 9), Margin = new Thickness(0, 0, 0, 8), Child = s });
        }
    }

    string DeviceText() => string.Join("\r\n\r\n", _parts7!.Select(p => p.Title + "\r\n" + string.Join("\r\n", p.Rows.Select(r => "  " + (r.label == "" ? "" : r.label + ": ") + r.value))));
}
