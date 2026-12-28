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
    public string Folder { get; private set; } public string Exe { get; private set; } public OtherOne Lite { get; private set; } readonly string? _root, _key;
    readonly string _menu, _run, _apps; readonly bool _test;

    public Installer(string? testRoot = null, string? testKey = null)
    {
        _test = testRoot != null;
        _root = testRoot; _key = testKey; Folder = Place.Of("DataHUD", Place.Of("DataHUD Lite", null, testRoot, testKey), testRoot, testKey);
        _menu = _test ? Path.Combine(testRoot!, "Start Menu") : Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        string root = _test ? $@"{testKey}\" : @"Software\Microsoft\Windows\CurrentVersion\";
        _run = root + "Run"; _apps = root + "Uninstall";
        Exe = Path.Combine(Folder, "DataHUD.exe"); Lite = new OtherOne("DataHUD Lite", Folder, testRoot, testKey);
    }

    /// Another folder, picked in Setup before the first install. Says what is wrong with it, or null.
    public string? GoTo(string picked)
    {
        var (to, wrong) = Place.Pick(picked, "DataHUD"); if (wrong != null || Installed) return wrong;
        Lite.Now(to); Folder = to; Exe = Path.Combine(to, "DataHUD.exe"); return null;
    }

    public bool Installed => File.Exists(Exe);
    public bool Starts
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(_run); return k?.GetValue("DataHUD") != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(_run); if (value) k.SetValue("DataHUD", $"\"{Exe}\""); else k.DeleteValue("DataHUD", false); }
    }

    /// instead: chosen in Setup, so this one takes the place of DataHUD Lite. An update only turns Lite off, so the two never run together.
    static readonly string[] Packed = { "DataHUD-Sensors.zip", "DataHUD-Sensors.zip.sig" };
    public void Install(bool instead)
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
            foreach (var f in Packed) { string at = Path.Combine(Path.GetDirectoryName(from)!, f), to = Path.Combine(Folder, f); if (File.Exists(at)) File.Copy(at, to, true); else File.Delete(to); } // one that came with it for a test
        }
        using (var k = Registry.CurrentUser.CreateSubKey(_run)) if (!again || k.GetValue("DataHUD") != null) k.SetValue("DataHUD", $"\"{Exe}\""); // an update leaves "Start with Windows" off if the user turned it off
        Link(Path.Combine(_menu, "DataHUD.lnk")); if (instead) Lite.Remove(); else Lite.TurnOff();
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

    public bool Tested => _test;
    /// data is the folder with settings and sessions, when those should go too.
    public void Uninstall(string? data)
    {
        CloseRunning();
        using (var k = Registry.CurrentUser.OpenSubKey(_run, true)) k?.DeleteValue("DataHUD", false);
        Registry.CurrentUser.DeleteSubKeyTree(_apps + @"\DataHUD", false);
        File.Delete(Path.Combine(_menu, "DataHUD.lnk")); Desktop = false; Lite.Forget();
        if (data != null) new GameIcons(data, _ => false).Delete(null);
        if (data != null)
            foreach (var f in new[] { "settings.json", "settings.json.bak", "settings set aside.json", "sessions.jsonl", "sessions.jsonl.new", "heavy apps.jsonl", "heavy apps.jsonl.new", GamePings.FileName, GamePings.FileName + ".new", "fun.json", Carry.Name, "taskbar.txt", "DataHUD Errors.txt" }.Select(f => Path.Combine(data, f)).Where(File.Exists))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    /// Where the program goes when it is removed. A new install clears it.
    string Leftover => _test ? Path.Combine(_root!, "DataHUD Removed") : Path.Combine(Path.GetTempPath(), "DataHUD Removed");

    /// A program can't delete itself while it runs, but it can move. So it goes to Windows' temporary files, and its folder goes if that is empty.
    /// Has to be the very last thing the program does: it can't load more of itself afterwards.
    public void RemoveSelf()
    {
        if (!File.Exists(Exe)) return;
        try
        {
            foreach (var f in Packed) File.Delete(Path.Combine(Folder, f)); Place.Leave(Exe, Leftover);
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
