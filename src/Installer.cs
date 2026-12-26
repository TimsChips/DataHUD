using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DataHUD;

/// Puts DataHUD in the user's own programs folder and takes it out again. Needs no administrator rights.
/// Tests pass a folder and a registry key of their own, so they never touch the real install.
public sealed class Installer
{
    public readonly string Folder, Exe;
    readonly string _menu, _run, _apps; readonly bool _test;

    public Installer(string? testRoot = null, string? testKey = null)
    {
        _test = testRoot != null;
        Folder = _test ? Path.Combine(testRoot!, "DataHUD") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DataHUD");
        _menu = _test ? Path.Combine(testRoot!, "Start Menu") : Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        string root = _test ? $@"{testKey}\" : @"Software\Microsoft\Windows\CurrentVersion\";
        _run = root + "Run"; _apps = root + "Uninstall";
        Exe = Path.Combine(Folder, "DataHUD.exe");
    }

    public bool Installed => File.Exists(Exe);

    public void Install()
    {
        CloseRunning();
        Directory.CreateDirectory(Folder); Directory.CreateDirectory(_menu);
        string from = Environment.ProcessPath!, part = Exe + ".new";
        if (!string.Equals(from, Exe, StringComparison.OrdinalIgnoreCase))
        {
            // Copied next to the old one first, so a full disk can't leave half a program behind.
            using (var a = File.OpenRead(from)) using (var b = File.Create(part)) a.CopyTo(b);
            File.Move(part, Exe, true);
        }
        using (var k = Registry.CurrentUser.CreateSubKey(_run)) k.SetValue("DataHUD", $"\"{Exe}\"");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(Path.Combine(_menu, "DataHUD.lnk")); link.TargetPath = Exe; link.IconLocation = Exe; link.Save();
        using var u = Registry.CurrentUser.CreateSubKey(_apps + @"\DataHUD");
        foreach (var (name, value) in new[] { ("DisplayName", "DataHUD"), ("DisplayIcon", Exe), ("InstallLocation", Folder), ("Publisher", "DataHUD"), ("DisplayVersion", SelfUpdate.Mine), ("UninstallString", $"\"{Exe}\" --uninstall") }) u.SetValue(name, value);
        u.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024)); u.SetValue("NoModify", 1); u.SetValue("NoRepair", 1);
    }

    /// data is the folder with settings and sessions, when those should go too.
    public void Uninstall(string? data)
    {
        CloseRunning();
        using (var k = Registry.CurrentUser.OpenSubKey(_run, true)) k?.DeleteValue("DataHUD", false);
        Registry.CurrentUser.DeleteSubKeyTree(_apps + @"\DataHUD", false);
        File.Delete(Path.Combine(_menu, "DataHUD.lnk"));
        if (data != null)
            foreach (var f in new[] { "settings.json", "sessions.jsonl", "DataHUD Errors.txt" }.Select(f => Path.Combine(data, f)).Where(File.Exists))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    /// A program can't delete itself while it runs, so this waits for it to close. Only the program and its folder, if that is empty.
    public void RemoveSelfAfterExit()
    {
        if (!File.Exists(Exe)) return;
        Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c \"for /l %i in (1,1,20) do if exist \"{Exe}\" (ping -n 2 127.0.0.1 >nul & del /q \"{Exe}\") & rmdir \"{Folder}\"\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(), RedirectStandardError = false })?.Dispose();
    }

    void CloseRunning()
    {
        List<Process> Mine() => Process.GetProcessesByName("DataHUD").Where(p => { try { return p.Id != Environment.ProcessId && string.Equals(p.MainModule?.FileName, Exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }).ToList();
        if (Mine().Count == 0) return;
        if (!_test && EventWaitHandle.TryOpenExisting("DataHUD.Quit", out var quit)) using (quit) quit.Set(); // lets it save the game being played
        for (int i = 0; i < 20 && Mine().Count > 0; i++) Thread.Sleep(200);
        foreach (var p in Mine()) { try { p.Kill(); p.WaitForExit(3000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
    }
}

/// Installs, updates and sets up HWiNFO64. Run has to be started as administrator; the rest only looks.
public static class HwinfoSetup
{
    /// Run's answers.
    public const int Done = 0, Failed = 1, NoWinget = 2, NotInstalled = 3, NoPermission = 5;
    const string Task = "HWiNFO";
    static readonly (string key, int value)[] Share = { ("SensorsSM", 1) };
    static readonly (string key, int value)[] Quiet = { ("SensorsSM", 1), ("SensorsOnly", 1), ("OpenSystemSummary", 0), ("ShowWelcomeAndProgress", 0), ("MinimalizeMainWnd", 1), ("MinimalizeSensors", 1), ("MinimalizeSensorsClose", 1), ("Autorun", 1),
        ("AutoUpdate", 0) }; // its own notice sends people to a website; DataHUD offers the update instead

    /// Someone already using HWiNFO keeps their own setup, unless it is the one an earlier DataHUD Setup made.
    /// Only closing with the X is changed to minimizing, if they never chose either, because closing it would blank the numbers.
    static (string key, int value)[] Wanted(string ini, bool had)
    {
        if (!had || !File.Exists(ini)) return Quiet;
        var now = File.ReadAllLines(ini, Encoding.Latin1).Select(l => l.Replace(" ", "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Quiet.Where(q => q.key is not ("SensorsSM" or "MinimalizeSensors" or "MinimalizeSensorsClose" or "AutoUpdate")).All(q => now.Contains($"{q.key}={q.value}")) ? Quiet
            : now.Any(l => l.StartsWith("MinimalizeSensorsClose=", StringComparison.OrdinalIgnoreCase)) ? Share : Share.Append(("MinimalizeSensorsClose", 1)).ToArray();
    }

    /// Changes only the listed settings, leaving anything else in the file alone.
    public static void Apply(string ini, bool had)
    {
        var wanted = Wanted(ini, had);
        var lines = File.Exists(ini) ? File.ReadAllLines(ini, Encoding.Latin1).ToList() : new List<string>();
        int at = lines.FindIndex(l => l.Trim() == "[Settings]"); if (at < 0) { lines.Insert(0, "[Settings]"); at = 0; }
        foreach (var (key, value) in wanted)
        {
            int i = lines.FindIndex(l => l.Split('=')[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase) && l.Contains('='));
            if (i >= 0) lines[i] = $"{key}={value}"; else lines.Insert(at + 1, $"{key}={value}");
        }
        File.WriteAllLines(ini, lines, Encoding.Latin1);
    }

    /// True when HWiNFO64 is installed, set up and starting with Windows, so there is nothing to ask permission for.
    public static bool Ready()
    {
        try
        {
            if (Hwinfo.Find() is not { } exe) return false;
            string ini = Path.Combine(Path.GetDirectoryName(exe)!, "HWiNFO64.INI"); if (!File.Exists(ini)) return false;
            var now = File.ReadAllLines(ini, Encoding.Latin1).Select(l => l.Replace(" ", "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Wanted(ini, true).All(w => now.Contains($"{w.key}={w.value}")) && TaskStarts() is { } t && File.Exists(t) && Hwinfo.Running;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static dynamic Tasks() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!; s.Connect(); return s.GetFolder("\\"); }
    /// The program HWiNFO's startup task runs, or null without one.
    static string? TaskStarts()
    {
        try { dynamic t = Tasks().GetTask(Task); foreach (dynamic a in t.Definition.Actions) return Environment.ExpandEnvironmentVariables(((string)a.Path).Trim('"')); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        return null;
    }

    /// The same task HWiNFO's own Auto Start option makes. It has to run as administrator to read the sensors.
    public static string TaskXml(string exe, string sid)
    {
        string X(string s) => System.Security.SecurityElement.Escape(s)!;
        return $"""
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{X(sid)}</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>
          <Principals><Principal id="Author"><UserId>{X(sid)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
          <Settings><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy></Settings>
          <Actions Context="Author"><Exec><Command>"{X(exe)}"</Command><WorkingDirectory>{X(Path.GetDirectoryName(exe)!)}</WorkingDirectory></Exec></Actions>
        </Task>
        """;
    }

    public static int Run(bool update, string sid)
    {
        int answer = Done; bool closed = false;
        try
        {
            string? exe = Hwinfo.Find(); bool had = exe != null;
            if (!had) { if (!Winget("")) return NoWinget; exe = Hwinfo.Find(); if (exe == null) return NotInstalled; }
            string folder = Path.GetDirectoryName(exe)!, ini = Path.Combine(folder, "HWiNFO64.INI");
            if (had && update)
            {
                string? before = FileVersionInfo.GetVersionInfo(exe!).FileVersion; byte[]? saved = File.Exists(ini) ? File.ReadAllBytes(ini) : null;
                Close(); closed = true;
                if (!Winget("--force ")) answer = NoWinget;
                else { Close(); if (saved != null) File.WriteAllBytes(ini, saved); exe = Hwinfo.Find() ?? exe; if (FileVersionInfo.GetVersionInfo(exe!).FileVersion == before) answer = NotInstalled; }
            }
            // HWiNFO saves its settings when it closes, so it has to be closed before they are changed.
            Close(); closed = true;
            if (File.Exists(ini)) File.Copy(ini, ini + ".before-datahud", true);
            Apply(ini, had);
            if (TaskStarts() is not { } t || !File.Exists(t))
            {
                string launcher = Path.Combine(folder, "HWiNFO64Launcher.exe");
                Tasks().RegisterTask(Task, TaskXml(File.Exists(launcher) ? launcher : exe!, sid), 6, null, null, 3, null); // 6: make or replace, 3: as the signed-in user
            }
        }
        catch (Exception) { answer = Failed; }
        if (closed) try { Tasks().GetTask(Task).Run(null); } catch (Exception) { if (answer == Done) answer = Failed; } // never leave it closed
        return answer;
    }

    static void Close()
    {
        foreach (var p in Process.GetProcessesByName("HWiNFO64")) using (p) try { p.Kill(); p.WaitForExit(5000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        Thread.Sleep(1000);
    }

    /// False when this PC has no winget. Whether it installed anything is judged by looking at the program.
    static bool Winget(string extra)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget.exe", $"install --id REALiX.HWiNFO --exact --source winget --silent {extra}--accept-package-agreements --accept-source-agreements --disable-interactivity") { UseShellExecute = false, CreateNoWindow = true });
            p!.WaitForExit(10 * 60 * 1000); return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// Starts Run as administrator, after Windows has asked for permission.
    public static async System.Threading.Tasks.Task<int> Ask(bool update)
    {
        try
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--hwinfo {(update ? "update" : "install")} --sid {me.User!.Value}") { UseShellExecute = true, Verb = "runas" });
            if (p == null) return Failed;
            await p.WaitForExitAsync(); return p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception) { return NoPermission; }
    }
}
