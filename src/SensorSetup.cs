using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.IO.Compression; using System.Linq; using System.Runtime.InteropServices; using System.Security.Cryptography; using System.Threading; using Microsoft.Win32;
namespace DataHUD;

/// Puts DataHUD Sensors on this PC and takes it away: the small background part that reads CPU temperature, power and FPS.
/// Run has to be started as administrator. It works from a copy that only administrators can change, and only with the download whose fingerprint was checked and is on the command line people say yes to.
public static class SensorSetup
{
    public const int Done = 0, Failed = 1, Damaged = 2, NoPermission = 5, NoDriver = 6;
    const string Service = "DataHUDSensors", Program = "DataHUD Sensors.exe", Driver = "PawnIO_setup.exe", DriverIs = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032", Note = @"SOFTWARE\DataHUD Sensors", DriverKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
    static readonly string[] Files = { Program, Program + ".config", "PresentMon.exe", "licenses.txt" };
    /// Somewhere else in tests, where Windows' services, the registry and the driver are left alone.
    public static string? Test; static string Dir => Test ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DataHUD Sensors");

    /// Only in tests: acts as if this version were here, or none with an empty one.
    public static string? Pretend;
    /// Whether it is on this PC, and which one.
    public static bool Here { get { if (Pretend != null) return Pretend != ""; try { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Service); return k != null; } catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; } } }
    public static string? Version { get { if (Pretend != null) return Pretend; string f = Path.Combine(Dir, Program); try { return File.Exists(f) ? FileVersionInfo.GetVersionInfo(f).ProductVersion : null; } catch (IOException) { return null; } } }

    /// Who made the processor, as Windows writes it down.
    public static string? Maker { get { try { using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"); return k?.GetValue("VendorIdentifier") as string; } catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; } } }
    /// Whether it can read this processor's temperature: Ryzen since 2017 and Intel Core. For others HWiNFO64 is offered. The same rule as in sensors/core/Chip.cs, and the checks compare the two.
    public static bool ReadsThisCpu { get { try { using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"); return Reads(k?.GetValue("VendorIdentifier") as string, k?.GetValue("Identifier") as string); } catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; } } }
    public static bool Reads(string? maker, string? id)
    {
        var p = (id ?? "").Split(' '); int i = Array.IndexOf(p, "Family"); int family = i >= 0 && i + 1 < p.Length && int.TryParse(p[i + 1], out int v) ? v : 0;
        return maker == "AuthenticAMD" ? family is >= 0x17 and <= 0x1A : maker == "GenuineIntel" && (family == 6 || family >= 18);
    }

    /// The one this DataHUD was made for. An older one keeps working; it only knows less.
    public const string Newest = "1.1.2";
    public static bool Outdated => Here && System.Version.TryParse((Version ?? "").Split('+')[0], out var have) && have < new System.Version(Newest);

    /// Starts Run as administrator, after Windows has asked for permission.
    public static async System.Threading.Tasks.Task<int> Ask(string job, string zip = "", string sha = "")
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--sensors {job}" + (zip == "" ? "" : $" --zip \"{zip}\" --sha {sha}")) { UseShellExecute = true, Verb = "runas" }); if (p == null) return Failed;
            await p.WaitForExitAsync(); return p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception) { return NoPermission; }
    }

    /// job: "install" (also over an older one) or "remove".
    public static int Run(string job, string zip, string sha)
    {
        try { return job == "remove" ? Remove() : job == "install" ? Install(zip, sha) : Failed; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException or System.ComponentModel.Win32Exception or InvalidOperationException) { return Failed; }
    }

    static int Install(string zip, string sha)
    {
        string fresh = Dir + ".new", old = Dir + ".old"; Clear(fresh); Directory.CreateDirectory(fresh);
        try
        {
            // Held open from the check to the last byte, so nothing can change in between.
            using (var held = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (Print(held) != sha.ToLowerInvariant()) return Damaged; held.Position = 0;
                using var z = new ZipArchive(held, ZipArchiveMode.Read, true);
                foreach (var f in Files.Append(Driver)) { if (z.Entries.FirstOrDefault(e => e.Name == f) is not { } e) return Damaged; using var from = e.Open(); using var to = File.Create(Path.Combine(fresh, f)); from.CopyTo(to); }
            }
            string setup = Path.Combine(fresh, Driver); using (var d = File.OpenRead(setup)) if (Print(d) != DriverIs) return Damaged;
            if (Test == null && !HasDriver)
            {
                using (var p = Process.Start(new ProcessStartInfo(setup, "-install -silent") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = fresh })) { if (p == null || !p.WaitForExit(180_000) || p.ExitCode is not (0 or 3010)) return NoDriver; }
                using var k = Registry.LocalMachine.CreateSubKey(Note); k.SetValue("PawnIOByDataHUD", 1);
            }
            File.Delete(setup); if (Test == null) Halt();
            Clear(old); if (Directory.Exists(Dir)) Directory.Move(Dir, old);
            try { Directory.Move(fresh, Dir); if (Test == null) Register(); }
            catch (Exception) { if (Directory.Exists(old)) { Clear(Dir); Directory.Move(old, Dir); } throw; } // the one that worked comes back
            Clear(old); return Done;
        }
        finally { Clear(fresh); }
    }

    static int Remove()
    {
        if (Test == null) { Halt(); With(0x10000, s => DeleteService(s)); }
        foreach (var d in new[] { Dir, Dir + ".new", Dir + ".old" }) Clear(d);
        if (Test == null) Registry.LocalMachine.DeleteSubKeyTree(Note, false); return Done; // the driver stays: FanControl and other programs may use it
    }

    static bool HasDriver { get { using var k = Registry.LocalMachine.OpenSubKey(DriverKey); return k?.GetValue("DisplayVersion") != null; } } // an older one belongs to another program and is left alone
    static string Print(Stream s) { using var h = SHA256.Create(); return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }
    /// The service lets go of its files a moment after it stops.
    static void Clear(string d) { for (int i = 0; Directory.Exists(d); i++) try { Directory.Delete(d, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 20) { Thread.Sleep(250); } }

    // ---- Windows' list of services ----

    static void Halt()
    {
        With(0x24, s => { ControlService(s, 1, out _); for (int i = 0; i < 80 && QueryServiceStatus(s, out var now) && now.State != 1; i++) Thread.Sleep(250); return true; });
    }
    static bool With(int access, Func<IntPtr, bool> what)
    {
        IntPtr m = OpenSCManagerW(null, null, 1), s = m == IntPtr.Zero ? IntPtr.Zero : OpenServiceW(m, Service, access);
        try { return s != IntPtr.Zero && what(s); } finally { if (s != IntPtr.Zero) CloseServiceHandle(s); if (m != IntPtr.Zero) CloseServiceHandle(m); }
    }
    static void Register()
    {
        string run = $"\"{Path.Combine(Dir, Program)}\""; IntPtr m = OpenSCManagerW(null, null, 2); if (m == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try { var s = CreateServiceW(m, Service, "DataHUD Sensors", 0xF01FF, 0x10, 3, 1, run, null, IntPtr.Zero, null, null, null); if (s != IntPtr.Zero) CloseServiceHandle(s); else if (Marshal.GetLastWin32Error() is var e && e != 1073) throw new System.ComponentModel.Win32Exception(e); } // 1073: there already
        finally { CloseServiceHandle(m); }
        if (!With(0xF01FF, s =>
        {
            var about = new Text { Is = "Reads CPU temperature, power and FPS for DataHUD. Runs only while DataHUD is open." }; ChangeServiceConfig2W(s, 1, ref about);
            var again = new[] { 1, 5000, 1, 60000, 0, 0 }; var held = GCHandle.Alloc(again, GCHandleType.Pinned); try { var f = new Failure { Reset = 86400, Count = 3, Actions = held.AddrOfPinnedObject() }; ChangeServiceConfig2W(s, 2, ref f); } finally { held.Free(); } // after a crash: again after 5, then 60 seconds, then not any more
            // Anyone at this PC may start it and look at it, but not stop, change or replace it.
            if (!ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;LCRPLO;;;IU)", 1, out var sd, IntPtr.Zero)) return false;
            try { return SetServiceObjectSecurity(s, 4, sd); } finally { LocalFree(sd); }
        })) throw new System.ComponentModel.Win32Exception();
    }

    [StructLayout(LayoutKind.Sequential)] struct Status { public int Type, State, Takes, Code, Own, Check, Wait; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Text { public string Is; }
    [StructLayout(LayoutKind.Sequential)] struct Failure { public int Reset; public IntPtr Message, Command; public int Count; public IntPtr Actions; }
    const string Api = "advapi32.dll";
    [DllImport(Api, CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenSCManagerW(string? pc, string? db, int access); [DllImport(Api, CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr OpenServiceW(IntPtr m, string name, int access);
    [DllImport(Api, CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateServiceW(IntPtr m, string name, string shown, int access, int type, int start, int error, string path, string? group, IntPtr tag, string? needs, string? user, string? password);
    [DllImport(Api)] static extern bool DeleteService(IntPtr s); [DllImport(Api)] static extern bool ControlService(IntPtr s, int what, out Status st); [DllImport(Api)] static extern bool QueryServiceStatus(IntPtr s, out Status st); [DllImport(Api)] static extern bool CloseServiceHandle(IntPtr h);
    [DllImport(Api, CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfig2W(IntPtr s, int what, ref Text t); [DllImport(Api, CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfig2W(IntPtr s, int what, ref Failure f);
    [DllImport(Api, SetLastError = true)] static extern bool SetServiceObjectSecurity(IntPtr s, int what, IntPtr sd); [DllImport(Api, CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string s, uint rev, out IntPtr sd, IntPtr len); [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
