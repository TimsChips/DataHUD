using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace DataHUD;

/// Puts DataHUD Lite in the user's own programs folder and takes it out again. Needs no administrator rights. Tests pass a folder and a registry key of their own.
sealed class Installer
{
    public const string Name = "DataHUD Lite"; public string Folder { get; private set; } public string Exe { get; private set; } public readonly OtherOne Full; readonly string _menu, _run, _apps; readonly bool _test; readonly string? _root;
    public Installer(string? root = null, string? key = null)
    {
        _test = root != null; _root = root; Folder = Place.Of(Name, Place.Of("DataHUD", null, root, key), root, key); Exe = Path.Combine(Folder, Name + ".exe");
        _menu = _test ? Path.Combine(root!, "Start Menu") : Environment.GetFolderPath(Environment.SpecialFolder.Programs); string at = _test ? key + "\\" : @"Software\Microsoft\Windows\CurrentVersion\"; _run = at + "Run"; _apps = at + @"Uninstall\" + Name; Full = new OtherOne("DataHUD", Folder, root, key);
    }
    /// Another folder, picked in Setup before the first install. Says what is wrong with it, or null.
    public string? GoTo(string picked)
    {
        var (to, wrong) = Place.Pick(picked, Name); if (wrong != null || Installed) return wrong;
        Full.Now(to); Folder = to; Exe = Path.Combine(to, Name + ".exe"); return null;
    }
    public bool Installed => File.Exists(Exe);
    public bool Here => string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase);

    public bool Starts
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(_run); return k?.GetValue(Name) != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(_run); if (value) k.SetValue(Name, $"\"{Exe}\" --startup"); else k.DeleteValue(Name, false); }
    }

    /// start: whether it starts with Windows. Null leaves that as it is, for an update. Without an update it was chosen in Setup, so it takes the place of the full DataHUD.
    public void Install(bool? start)
    {
        CloseRunning(); try { if (Directory.Exists(Leftover)) Directory.Delete(Leftover, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Directory.CreateDirectory(Folder); Directory.CreateDirectory(_menu);
        if (!Here) { using (var a = File.OpenRead(Environment.ProcessPath!)) using (var b = File.Create(Exe + ".new")) a.CopyTo(b); File.Move(Exe + ".new", Exe, true); } // next to the old one first, so a full disk can't leave half a program behind
        if (start is { } s) { Starts = s; Full.Remove(); }
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic link = shell.CreateShortcut(Path.Combine(_menu, Name + ".lnk")); link.TargetPath = Exe; link.Save();
        using var u = Registry.CurrentUser.CreateSubKey(_apps);
        foreach (var (name, value) in new[] { ("DisplayName", Name), ("DisplayIcon", Exe), ("InstallLocation", Folder), ("Publisher", "DataHUD"), ("DisplayVersion", Updater.Mine), ("UninstallString", $"\"{Exe}\" --uninstall") }) u.SetValue(name, value);
        u.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024)); u.SetValue("NoModify", 1); u.SetValue("NoRepair", 1);
    }

    public void Uninstall(string data)
    {
        CloseRunning(); Starts = false; Full.Forget(); Registry.CurrentUser.DeleteSubKeyTree(_apps, false); File.Delete(Path.Combine(_menu, Name + ".lnk"));
        if (!Directory.Exists(data)) return; // nothing was ever saved
        foreach (var f in new[] { "settings.txt", "settings.txt.new", "Errors.txt" }.Select(f => Path.Combine(data, f))) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use: the program itself still goes
        try { Directory.Delete(data); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // someone put a file of their own there
    }
    string Leftover => _test ? Path.Combine(_root!, Name + " Removed") : Path.Combine(Path.GetTempPath(), Name + " Removed");

    /// A program can't delete itself while it runs, but it can move. So it goes to Windows' temporary files. Has to be the very last thing it does.
    public void RemoveSelf()
    {
        if (!Installed) return;
        try { Place.Leave(Exe, Leftover); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    void CloseRunning()
    {
        Process[] Mine() => Process.GetProcessesByName(Name).Where(p => { try { return p.Id != Environment.ProcessId && string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }).ToArray();
        if (Mine().Length == 0) return; if (!_test && EventWaitHandle.TryOpenExisting(Name + ".Quit", out var quit)) using (quit) quit.Set();
        for (int i = 0; i < 15 && Mine().Length > 0; i++) Thread.Sleep(200);
        foreach (var p in Mine()) try { p.Kill(); p.WaitForExit(3000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
