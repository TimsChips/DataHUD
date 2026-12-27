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
        bool again = Installed; CloseRunning();
        try { if (Directory.Exists(Leftover)) Directory.Delete(Leftover, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Directory.CreateDirectory(Folder); Directory.CreateDirectory(_menu);
        string from = Environment.ProcessPath!, part = Exe + ".new";
        if (!string.Equals(from, Exe, StringComparison.OrdinalIgnoreCase))
        {
            // Copied next to the old one first, so a full disk can't leave half a program behind.
            using (var a = File.OpenRead(from)) using (var b = File.Create(part)) a.CopyTo(b);
            File.Move(part, Exe, true);
        }
        using (var k = Registry.CurrentUser.CreateSubKey(_run)) if (!again || k.GetValue("DataHUD") != null) k.SetValue("DataHUD", $"\"{Exe}\""); // an update leaves "Start with Windows" off if the user turned it off
        Link(Path.Combine(_menu, "DataHUD.lnk"));
        using var u = Registry.CurrentUser.CreateSubKey(_apps + @"\DataHUD");
        foreach (var (name, value) in new[] { ("DisplayName", "DataHUD"), ("DisplayIcon", Exe), ("InstallLocation", Folder), ("Publisher", "DataHUD"), ("DisplayVersion", SelfUpdate.Mine), ("UninstallString", $"\"{Exe}\" --uninstall") }) u.SetValue(name, value);
        u.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024)); u.SetValue("NoModify", 1); u.SetValue("NoRepair", 1);
    }

    void Link(string file)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(file); string to = Installed ? Exe : Environment.ProcessPath!; link.TargetPath = to; link.IconLocation = to; link.Save();
    }

    string OnDesktop => Path.Combine(_test ? Path.GetDirectoryName(Folder)! : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DataHUD.lnk");
    /// A shortcut on the desktop. Opening it opens the panel, or closes it.
    public bool Desktop
    {
        get => File.Exists(OnDesktop);
        set { try { if (value) { Directory.CreateDirectory(Path.GetDirectoryName(OnDesktop)!); Link(OnDesktop); } else File.Delete(OnDesktop); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { } }
    }

    /// Setup is not the running app, so it asks that one to show or hide its taskbar icon. It may still be starting.
    public void AskIcon(bool on) => System.Threading.Tasks.Task.Run(() =>
    {
        for (int i = 0; i < 40; i++) { if (EventWaitHandle.TryOpenExisting(on ? "DataHUD.IconOn" : "DataHUD.IconOff", out var ask)) { using (ask) ask.Set(); return; } Thread.Sleep(250); }
    });

    /// data is the folder with settings and sessions, when those should go too.
    public void Uninstall(string? data)
    {
        CloseRunning();
        using (var k = Registry.CurrentUser.OpenSubKey(_run, true)) k?.DeleteValue("DataHUD", false);
        Registry.CurrentUser.DeleteSubKeyTree(_apps + @"\DataHUD", false);
        File.Delete(Path.Combine(_menu, "DataHUD.lnk")); Desktop = false;
        if (data != null)
            foreach (var f in new[] { "settings.json", "settings.json.bak", "settings set aside.json", "sessions.jsonl", "fun.json", Carry.Name, "DataHUD Errors.txt" }.Select(f => Path.Combine(data, f)).Where(File.Exists))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    /// Where the program goes when it is removed. A new install clears it.
    string Leftover => _test ? Folder + " Removed" : Path.Combine(Path.GetTempPath(), "DataHUD Removed");

    /// A program can't delete itself while it runs, but it can move. So it goes to Windows' temporary files, and its folder goes if that is empty.
    /// Has to be the very last thing the program does: it can't load more of itself afterwards.
    public void RemoveSelf()
    {
        if (!File.Exists(Exe)) return;
        try
        {
            Directory.CreateDirectory(Leftover); string to = Path.Combine(Leftover, Guid.NewGuid().ToString("N") + ".tmp");
            if (!string.Equals(Path.GetPathRoot(to), Path.GetPathRoot(Exe), StringComparison.OrdinalIgnoreCase)) return; // another drive would mean copying it
            File.Move(Exe, to); Directory.Delete(Folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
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

/// Sets up HWiNFO64. It is installed by Hwinfo.Install or by hand, and updated from its maker's page. Run has to be started as administrator; the rest only looks.
public static class HwinfoSetup
{
    /// Run's answers.
    public const int Done = 0, Failed = 1, NotInstalled = 3, NoPermission = 5, NoWinget = 7;
    const string Task = "HWiNFO";
    static readonly (string key, int value)[] Share = { ("SensorsSM", 1) };
    static readonly (string key, int value)[] Quiet = { ("SensorsSM", 1), ("SensorsOnly", 1), ("OpenSystemSummary", 0), ("ShowWelcomeAndProgress", 0), ("MinimalizeMainWnd", 1), ("MinimalizeSensors", 1), ("MinimalizeSensorsClose", 1), ("Autorun", 1),
        ("AutoUpdate", 0) }; // its own notice sends people to a website at a bad moment; DataHUD tells them in the panel instead

    /// A restart from DataHUD comes back minimized, without a welcome window that waits for a click.
    static readonly (string key, int value)[] Tucked = Quiet.Where(q => q.key is "OpenSystemSummary" or "ShowWelcomeAndProgress" or "MinimalizeMainWnd" or "MinimalizeSensors").ToArray();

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
    public static void Apply(string ini, bool had, bool again = false)
    {
        var wanted = again ? Wanted(ini, had).Concat(Tucked).DistinctBy(w => w.key).ToArray() : Wanted(ini, had);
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

    /// fresh: it was installed just now for DataHUD, so it gets the quiet setup. again: it was set up before and only has to come back.
    public static int Run(bool fresh, string sid, bool again = false)
    {
        int answer = Done; bool closed = false;
        try
        {
            if (Hwinfo.Find() is not { } exe) return NotInstalled;
            string folder = Path.GetDirectoryName(exe)!, ini = Path.Combine(folder, "HWiNFO64.INI");
            // HWiNFO saves its settings when it closes, so it has to be closed before they are changed.
            Close(); closed = true;
            if (File.Exists(ini)) File.Copy(ini, ini + ".before-datahud", true);
            Apply(ini, again, again); // from Setup it always comes back minimized: a big window looks like the product people just installed
            if (TaskStarts() is not { } t || !File.Exists(t))
            {
                string launcher = Path.Combine(folder, "HWiNFO64Launcher.exe");
                Tasks().RegisterTask(Task, TaskXml(File.Exists(launcher) ? launcher : exe, sid), 6, null, null, 3, null); // 6: make or replace, 3: as the signed-in user
            }
        }
        catch (Exception) { answer = Failed; }
        if (closed) try { Tasks().GetTask(Task).Run(null); } catch (Exception) { if (answer == Done) answer = Failed; } // never leave it closed
        return answer;
    }

    /// Before HWiNFO64 is installed, or a very old one is replaced: puts its settings and startup task in place. Its installer opens it at the end, and without settings that is a big window
    /// that looks like the product, and that really closes with the X. With them it comes up minimized, and already shares its readings.
    public static int Prepare(string sid)
    {
        try
        {
            string folder = Path.GetDirectoryName(Hwinfo.Find()) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HWiNFO64"), ini = Path.Combine(folder, "HWiNFO64.INI"); Directory.CreateDirectory(folder);
            if (Hwinfo.Running) Close(); // it can't be replaced while it runs, and would write its old settings back
            if (File.Exists(ini)) File.Copy(ini, ini + ".before-datahud", true);
            Apply(ini, false); if (TaskStarts() is { } t && File.Exists(t)) return Done;
            Tasks().RegisterTask(Task, TaskXml(Path.Combine(folder, "HWiNFO64.EXE"), sid), 6, null, null, 3, null);
            return Done;
        }
        catch (Exception) { return Failed; } // it is then set up after installing, as for people who already had it
    }

    /// The administrator part of a first install or of replacing a very old one: settings, install and start with one permission.
    /// Windows' own installer checks the maker's file against its published fingerprint before running it.
    public static int GetNow(string sid)
    {
        if (Winget() is not { } winget) return NoWinget;
        string? before = Hwinfo.Version; bool ready = Prepare(sid) == Done;
        int code = 1;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(winget, Hwinfo.Get + " --disable-interactivity") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory });
            if (p != null) { if (p.WaitForExit(600_000)) code = p.ExitCode; else p.Kill(true); }
        }
        catch (System.ComponentModel.Win32Exception) { }
        bool got = Hwinfo.Find() != null && (code == 0 || Hwinfo.Version != before);
        if (Hwinfo.Find() == null) return NotInstalled;
        if (got && !ready) return Run(true, sid);
        Thread.Sleep(2000); // its installer may be opening it
        if (!Hwinfo.Running) try { Tasks().GetTask(Task).Run(null); } catch (Exception) { if (got) return Failed; }
        for (int i = 0; i < 20 && !Hwinfo.Running; i++) Thread.Sleep(500);
        return got ? Done : NotInstalled;
    }

    /// Windows' own installer, by its full path, and only when that leads to Microsoft's protected folder: it is going to run as administrator.
    static string? Winget()
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        return LeadsTo(file).Contains(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsApps\Microsoft.DesktopAppInstaller_"), StringComparison.OrdinalIgnoreCase) ? file : null;
    }

    /// The program behind one of Windows' app shortcuts, or "".
    public static string LeadsTo(string file)
    {
        using var h = CreateFile(file, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero); if (h.IsInvalid) return "";
        var b = new byte[16384]; if (!DeviceIoControl(h, 0x900A8, IntPtr.Zero, 0, b, b.Length, out int n, IntPtr.Zero) || n < 12 || BitConverter.ToUInt32(b, 0) != 0x8000001B) return "";
        return Encoding.Unicode.GetString(b, 12, n - 12).Split('\0').FirstOrDefault(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) ?? "";
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string file, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, IntPtr i, int il, byte[] o, int ol, out int n, IntPtr over);

    /// Installs HWiNFO64 and sets it up, with one permission. Only ever after a click. Got is null when this PC has no winget.
    public static async System.Threading.Tasks.Task<(bool? Got, int Code)> Get()
    {
        if (!await Hwinfo.CanInstall()) return (null, NotInstalled);
        int code = await Ask("get");
        if (code != NoWinget) return (code is Done or Failed && Hwinfo.Find() != null, code);
        // Someone else's password gave the permission, and that account has no winget: the old way, in a window, with a second permission.
        if (await Hwinfo.Install() is not true) return (false, NotInstalled);
        await System.Threading.Tasks.Task.Delay(2000); return (true, await Ask(true));
    }

    static void Close()
    {
        foreach (var p in Process.GetProcessesByName("HWiNFO64")) using (p) try { p.Kill(); p.WaitForExit(5000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        Thread.Sleep(1000);
    }

    /// Starts Run as administrator, after Windows has asked for permission.
    public static async System.Threading.Tasks.Task<int> Ask(bool fresh, bool again = false) => await Ask(fresh ? "new" : again ? "again" : "have");
    static async System.Threading.Tasks.Task<int> Ask(string job)
    {
        try
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--hwinfo {job} --sid {me.User!.Value}") { UseShellExecute = true, Verb = "runas" });
            if (p == null) return Failed;
            await p.WaitForExitAsync(); return p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception) { return NoPermission; }
    }
}
