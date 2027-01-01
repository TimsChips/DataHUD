using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DataHUD;

/// Finds and starts HWiNFO64, which CPU temperature, FPS and most sensors come from.
public static class Hwinfo
{
    public enum State { Fine, NotSharing, Closed, Missing, NoCpuTemp, New, Leftover, OwnStopped, OwnNoTemp } // the last two: not about HWiNFO64 at all, see Panel.CheckHelp
    public const string Page = "https://www.hwinfo.com/download/";

    public static bool Running { get { var all = Process.GetProcessesByName("HWiNFO64"); foreach (var p in all) p.Dispose(); return all.Length > 0; } }

    /// How long it has been open, or null when it isn't or Windows doesn't say.
    public static TimeSpan? Ran { get { TimeSpan? most = null; foreach (var p in Process.GetProcessesByName("HWiNFO64")) using (p) try { var t = DateTime.Now - p.StartTime; if (most == null || t > most) most = t; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { } return most; } }

    public static string? Find()
    {
        var places = new System.Collections.Generic.List<string>();
        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root);
            foreach (var n in k?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var a = k!.OpenSubKey(n);
                if (a?.GetValue("DisplayName") is string name && name.StartsWith("HWiNFO", StringComparison.Ordinal) && a.GetValue("InstallLocation") is string at && at != "") places.Add(at);
            }
        }
        places.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HWiNFO64"));
        return places.Select(p => Path.Combine(p, "HWiNFO64.EXE")).FirstOrDefault(File.Exists);
    }

    /// Whether Windows lists it as installed. When it is removed while it runs, its program file stays behind: no entry in Start and none among the installed apps, so after closing it nobody finds it again.
    public static bool Listed
    {
        get
        {
            foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                {
                    using var k = hive.OpenSubKey(root);
                    foreach (var n in k?.GetSubKeyNames() ?? Array.Empty<string>()) { using var a = k!.OpenSubKey(n); if (a?.GetValue("DisplayName") is string name && name.StartsWith("HWiNFO", StringComparison.Ordinal)) return true; }
                }
            return false;
        }
    }
    /// Installed the normal way, and its program is there. A leftover doesn't count.
    public static bool Installed => Find() != null && Listed;

    /// The version that is installed, or null.
    public static string? Version { get { try { return Find() is { } exe ? FileVersionInfo.GetVersionInfo(exe).FileVersion : null; } catch (IOException) { return null; } } }

    public static State Check(bool sharing, bool cpuTemp) => sharing ? Judge(true, cpuTemp, true, true, true) : Judge(false, false, Running, Find() != null, Listed);
    public static State Judge(bool sharing, bool cpuTemp, bool running, bool file, bool listed) => sharing ? cpuTemp ? State.Fine : State.NoCpuTemp : running ? State.NotSharing : !file ? State.Missing : listed ? State.Closed : State.Leftover;

    public static async Task<bool> CanInstall()
    {
        try { using var p = Process.Start(new ProcessStartInfo("winget.exe", "--version") { UseShellExecute = false, CreateNoWindow = true }); if (p != null) await p.WaitForExitAsync(); return p?.ExitCode == 0; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    public const string Get = "install --silent --id REALiX.HWiNFO --exact --source winget --accept-source-agreements";
    /// Installs it with Windows' own installer (winget), in a window people can follow and close. Only ever after a click. Null when this PC has no winget.
    public static async Task<bool?> Install()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget.exe", Get) { UseShellExecute = true });
            if (p != null) await p.WaitForExitAsync();
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
        return Find() != null;
    }

    /// Uses the task that starts it with Windows, which needs no permission prompt; otherwise opens it the normal way.
    public static async Task<bool> Start()
    {
        if (Running) return true;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/Run /TN HWiNFO") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
            if (p != null) { await p.WaitForExitAsync(); if (p.ExitCode == 0) for (int i = 0; i < 16; i++) { if (Running) return true; await Task.Delay(500); } }
        }
        catch (System.ComponentModel.Win32Exception) { }
        if (Find() is not { } exe) return false;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! })?.Dispose(); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; } // permission was not given
    }
}
