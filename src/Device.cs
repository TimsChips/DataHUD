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
    public static string Size(double bytes) => bytes >= 1e12 ? $"{bytes / 1e12:0.##} TB" : $"{bytes / 1e9:0} GB";
    static string Maker(string s) => s.StartsWith("ASUSTeK") ? "ASUS" : s.StartsWith("Micro-Star") ? "MSI" : s.StartsWith("Gigabyte", StringComparison.OrdinalIgnoreCase) ? "Gigabyte" : s;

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
        foreach (var c in Ask("root\\cimv2", "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L3CacheSize FROM Win32_Processor"))
        {
            r.Add(("Name", Get(c, "Name"))); double mhz = Number(c, "MaxClockSpeed"), l3 = Number(c, "L3CacheSize"); string more = string.Join(", ", new[] { mhz > 0 ? $"{mhz / 1000:0.0#} GHz" : "", l3 > 0 ? $"{l3 / 1024:0} MB L3 cache" : "" }.Where(x => x != "")); r.Add(("Cores", $"{Get(c, "NumberOfCores")} cores, {Get(c, "NumberOfLogicalProcessors")} threads" + (more == "" ? "" : ", " + more)));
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
            string name = Get(g, "Name"); if (name.StartsWith("Microsoft Basic") || name.Contains("Virtual")) continue;
            cards.Add((name, With(Driver(name, Get(g, "DriverVersion")), Day(Get(g, "DriverDate"))), sizes.GetValueOrDefault(name)));
        }
        foreach (var (name, driver, size) in cards.OrderByDescending(c => c.size))
        {
            r.Add(("Name", name + (size >= 1L << 30 ? $", {size / (1L << 30):0} GB" : ""))); r.Add(("Driver", driver));
        }
        return new("GPU", r);
    }

    static Part Memory()
    {
        var r = new List<(string, string)>(); var sticks = new List<(double size, string name, double speed, double type)>();
        foreach (var m in Ask("root\\cimv2", "SELECT Capacity, Manufacturer, PartNumber, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
            sticks.Add((Number(m, "Capacity") / (1L << 30), (Real(Get(m, "Manufacturer")) ? Get(m, "Manufacturer") + " " : "") + Get(m, "PartNumber"), Number(m, "ConfiguredClockSpeed"), Number(m, "SMBIOSMemoryType")));
        if (sticks.Count == 0) return new("Memory", r);
        string kind = sticks[0].type switch { 20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", 29 => "LPDDR3", 30 => "LPDDR4", 35 => "LPDDR5", _ => "" };
        r.Add(("Size", $"{sticks.Sum(s => s.size):0} GB {kind}".Trim() + $" ({string.Join(" + ", sticks.GroupBy(s => s.size).Select(g => $"{g.Count()} × {g.Key:0} GB"))})" + (sticks[0].speed > 0 ? $", {sticks.Min(s => s.speed):0} MT/s" : "")));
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
            foreach (var l in mine.Order()) try { var v = new DriveInfo(l); if (v.IsReady) r.Add(("", (mine.Count > 1 ? l + ": " : "") + $"{Size(v.AvailableFreeSpace)} free of {Size(v.TotalSize)}" + Life(raw, l))); } catch (IOException) { }
        }
        return new("Drives", r);
    }

    /// How much of its rated life a drive says it has left.
    static string Life(IReadOnlyList<Raw> raw, string letter) => raw.FirstOrDefault(r => r.Label == "Drive Remaining Life" && r.Sensor.Contains($"[{letter}:")) is { Sensor: not null } r ? $", {r.Now:0}% life left" : "";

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
                update.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true });
                var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { update, copy } }; DockPanel.SetDock(right, Dock.Right); head.Children.Add(right);
            }
            s.Children.Add(head);
            if (part == _parts7[0])
            {
                (_devicePick.Parent as Grid)?.Children.Remove(_devicePick); _devicePick.Margin = new Thickness(-5, 0, 0, 0); _devicePick.HorizontalAlignment = HorizontalAlignment.Left;
                var unit = Cols(new[] { 104.0, 0 }, T("Temperatures", 12.5, Dim), _devicePick); unit.Margin = new Thickness(0, 0, 0, 1); s.Children.Add(unit);
            }
            foreach (var (label, value) in part.Rows)
            {
                var row = Cols(new[] { 104.0, 0 }, T(label, 12.5, Dim), T(value, 12.5, label == "" ? Dim : Text)); row.Margin = new Thickness(0, label == "" ? 0 : 2, 0, 2); s.Children.Add(row);
            }
            _device.Children.Add(new Border { Background = CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 9), Margin = new Thickness(0, 0, 0, 8), Child = s });
        }
    }

    string DeviceText() => string.Join("\r\n\r\n", _parts7!.Select(p => p.Title + "\r\n" + string.Join("\r\n", p.Rows.Select(r => "  " + (r.label == "" ? "" : r.label + ": ") + r.value))));
}
