using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace DataHUD;

/// What the Windows tab of Inspect shows. It only looks, and nothing here needs administrator rights.
public sealed class WindowsFacts
{
    public sealed record Event(DateTime Last, int Count, string Source, string Text, bool Critical, int Id, string Provider = "");
    public List<Event> Events = new(); public bool EventsRead;
    public List<(string label, string value)> Setup = new(), Security = new();
    public List<(string name, bool on)> Startup = new();
    public int Services, Running; public List<Stopped> Failed = new(); // set to start with Windows, but stopped with an error
    public sealed record Stopped(string Name, string Why, string Text, DateTime? When);

    public static WindowsFacts Read()
    {
        var f = new WindowsFacts(); Task.WaitAll(Task.Run(f.ReadEvents), Task.Run(f.ReadSetup), Task.Run(f.ReadStartup), Task.Run(f.ReadServices)); return f;
    }

    /// Errors of the last seven days in the System log, the same ones counted together.
    void ReadEvents()
    {
        try
        {
            var found = new Dictionary<(string, int), Event>(); int n = 0;
            using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName, "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= 604800000]]]") { ReverseDirection = true });
            while (n++ < 3000 && r.ReadEvent() is { } e)
                using (e)
                {
                    var key = (e.ProviderName ?? "", e.Id); if (found.TryGetValue(key, out var had)) { found[key] = had with { Count = had.Count + 1 }; continue; }
                    string text = ""; try { text = e.FormatDescription() ?? ""; } catch (EventLogException) { } // its program is gone
                    if (text == "") try { text = e.Properties.Select(p => p.Value).OfType<string>().LastOrDefault(t => t.Contains(' ')) ?? ""; } catch (EventLogException) { } // drivers often leave out the sentence but keep its details
                    found[key] = new(e.TimeCreated ?? default, 1, Source(key.Item1), Clean(text), e.Level == 1, e.Id, key.Item1);
                }
            Events = found.Values.OrderByDescending(e => e.Last).ToList(); EventsRead = true;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { }
    }
    /// Windows writes the account and the PC into some errors. They are left out, also as the long number Windows knows an account by.
    public static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(Rescue.Private(OneLine(s)), @"S-1-5-21(-\d+)+|S-1-12-1(-\d+)+|\b([0-9A-Fa-f]{2}[-:]){5}[0-9A-Fa-f]{2}\b", m => m.Value[0] == 'S' ? "(account)" : "(address)");
    public static string OneLine(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    /// The names programs sign with, in words where it helps.
    public static string Source(string s) => s switch
    {
        "nvlddmkm" => "NVIDIA Driver", "amdkmdag" or "amdwddmg" => "AMD Graphics Driver", "Service Control Manager" => "Windows Services", "Microsoft-Windows-Kernel-Power" => "Power", "Microsoft-Windows-WHEA-Logger" => "Hardware Error", "Microsoft-Windows-DistributedCOM" or "DCOM" => "App Communication",
        "Microsoft-Windows-WindowsUpdateClient" => "Windows Update", "disk" or "Disk" or "stornvme" or "storahci" => "Drive", "Ntfs" or "Microsoft-Windows-Ntfs" => "File System", "volmgr" => "Crash Dump", "EventLog" => "Event Log", _ => s.Replace("Microsoft-Windows-", "").Replace('-', ' ')
    };

    static object? Machine(string key, string name) { try { return Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, name, null); } catch (Exception e) when (e is System.Security.SecurityException or IOException) { return null; } }

    void ReadSetup()
    {
        static string OnOff(object? v, int on = 1) => v is int i ? i == on ? "On" : "Off" : "";
        void Add(string label, string value) { if (value != "") Setup.Add((label, value)); }
        void Safe(string label, string value) { if (value != "") Security.Add((label, value)); }
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64); Add("Running For", up.TotalDays >= 1 ? $"{(int)up.TotalDays} d {up.Hours} h" : $"{up.Hours} h {up.Minutes} min");
        Add("Power Plan", Plan());
        Security.Add(("Firewall", Guard(1))); string virus = Guard(4), by = string.Join(", ", Device.Ask("root\\SecurityCenter2", "SELECT displayName FROM AntiVirusProduct").Select(p => (string)Device.Get(p, "displayName")).Distinct().Take(2)); Security.Add(("Antivirus", virus == "On" && by != "" ? by : virus));
        foreach (var g in Device.Ask("root\\Microsoft\\Windows\\DeviceGuard", "SELECT VirtualizationBasedSecurityStatus, SecurityServicesRunning FROM Win32_DeviceGuard"))
        {
            Safe("Virtualization Security", Device.Get(g, "VirtualizationBasedSecurityStatus") == "2" ? "Running" : "Off");
            try { object[] on = g.Properties_.Item("SecurityServicesRunning").Value; Safe("Memory Integrity", on.Any(x => Convert.ToInt32(x) == 2) ? "On" : "Off"); } catch (Exception) { }
        }
        Safe("Secure Boot", OnOff(Machine(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled")));
        Add("GPU Scheduling", OnOff(Machine(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode"), 2));
        Add("Game Mode", Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "AutoGameModeEnabled", null) is 0 ? "Off" : "On"); // Windows only writes it down once it was changed
        Add("Fast Startup", OnOff(Machine(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled")));
        bool wait = false;
        foreach (var k in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending", @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired" })
            try { using var r = Registry.LocalMachine.OpenSubKey(k); wait |= r != null; } catch (System.Security.SecurityException) { }
        Add("Restart Needed", wait ? "Yes" : "No");
    }

    /// What Windows Security says about the firewall (1) or antivirus (4), whichever program provides it.
    static string Guard(int kind) { try { return WscGetSecurityProviderHealth(kind, out int h) != 0 ? "Unknown" : h switch { 0 => "On", 1 => "Unknown", 3 => "Paused", _ => "Off" }; } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return "Unknown"; } }
    [DllImport("wscapi.dll")] static extern int WscGetSecurityProviderHealth(int kind, out int health);

    static string Plan()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out var id) != 0) return "";
        try { int n = 0; PowerReadFriendlyName(IntPtr.Zero, id, IntPtr.Zero, IntPtr.Zero, null, ref n); if (n is <= 0 or > 4096) return ""; var b = new byte[n]; return PowerReadFriendlyName(IntPtr.Zero, id, IntPtr.Zero, IntPtr.Zero, b, ref n) == 0 ? Encoding.Unicode.GetString(b, 0, n).TrimEnd('\0') : ""; }
        finally { LocalFree(id); }
    }

    void ReadStartup()
    {
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", ok = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\"; var all = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        // Task Manager keeps the ones that were switched off in a list of its own. An odd first byte means off.
        static bool Allowed(RegistryKey root, string list, string name) { using var k = root.OpenSubKey(ok + list); return k?.GetValue(name) is not byte[] { Length: > 0 } b || b[0] % 2 == 0; }
        try
        {
            foreach (var (root, path, list) in new[] { (Registry.CurrentUser, run, "Run"), (Registry.LocalMachine, run, "Run"), (Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32") })
                using (var k = root.OpenSubKey(path)) foreach (var n in k?.GetValueNames() ?? Array.Empty<string>()) if (n != "") all[n] = Allowed(root, list, n);
            foreach (var (where, root) in new[] { (Environment.SpecialFolder.Startup, Registry.CurrentUser), (Environment.SpecialFolder.CommonStartup, Registry.LocalMachine) })
                if (Environment.GetFolderPath(where) is { Length: > 0 } dir && Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir)) if (!f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)) all[Path.GetFileNameWithoutExtension(f)] = Allowed(root, "StartupFolder", Path.GetFileName(f));
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        Startup = all.Select(a => (a.Key, a.Value)).OrderByDescending(a => a.Value).ToList();
    }

    /// What an error number means, in Windows' words. Services can also use numbers of their own.
    public static string Why(uint code, uint own) => code == 1066 ? $"Its own error {own}" : new System.ComponentModel.Win32Exception(unchecked((int)code)).Message.Trim().TrimEnd('.');

    /// Finds the error of one service in the event log. Null for a name that can't be put in a search.
    public static string? Search(string name) => name.IndexOfAny(new[] { '\'', '"', '<', '&' }) >= 0 ? null : $"*[System[Provider[@Name='Service Control Manager'] and (Level=1 or Level=2)] and EventData[Data='{name}']]";

    /// Finds one kind of error in the event log.
    public static string? Search(string provider, int id) => provider == "" || provider.IndexOfAny(new[] { '\'', '"', '<', '&' }) >= 0 ? null : $"*[System[Provider[@Name='{provider}'] and (EventID={id}) and (Level=1 or Level=2)]]";

    static Stopped Explain(string name, string why)
    {
        try
        {
            if (Search(name) is { } find) { using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName, find) { ReverseDirection = true }); using var e = r.ReadEvent(); if (e != null) return new(name, why, Clean(e.FormatDescription() ?? ""), e.TimeCreated); }
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { }
        return new(name, why, "", null);
    }

    void ReadServices()
    {
        foreach (var s in Device.Ask("root\\cimv2", "SELECT DisplayName, State, StartMode, ExitCode, ServiceSpecificExitCode FROM Win32_Service"))
        {
            Services++; bool on = Device.Get(s, "State") == "Running"; if (on) Running++;
            if (!on && Device.Get(s, "StartMode") == "Auto" && Device.Get(s, "ExitCode") is not ("0" or "1077" or "")) { uint.TryParse(Device.Get(s, "ExitCode"), out uint code); uint.TryParse(Device.Get(s, "ServiceSpecificExitCode"), out uint own); Failed.Add(Explain(Device.Get(s, "DisplayName"), Why(code, own))); } // 1077: not tried since Windows started
        }
    }

    [DllImport("powrprof.dll")] static extern int PowerGetActiveScheme(IntPtr root, out IntPtr id);
    [DllImport("powrprof.dll")] static extern int PowerReadFriendlyName(IntPtr root, IntPtr scheme, IntPtr group, IntPtr setting, byte[]? text, ref int size);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
