using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace DataHUD;

/// Where a version of DataHUD is or goes. Setup offers the user's own programs folder and lets people pick another.
public static class Place
{
    /// Where it is installed, as noted in Windows' list of apps; otherwise next to the other version, or in the usual spot.
    public static string Of(string name, string? beside, string? testRoot, string? testKey)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey((testRoot != null ? testKey + "\\" : @"Software\Microsoft\Windows\CurrentVersion\") + @"Uninstall\" + name);
            if (k?.GetValue("InstallLocation") is string { Length: > 2 } f && Path.IsPathRooted(f) && File.Exists(Path.Combine(f, name + ".exe"))) return Path.GetFullPath(f);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return Path.Combine(beside != null ? Path.GetDirectoryName(beside)! : testRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), name);
    }

    /// The folder for the program inside the one that was picked, and what is wrong with it, if anything. It always gets a folder of its own, so removing it never touches other files.
    public static (string Folder, string? Wrong) Pick(string picked, string name)
    {
        string to = picked;
        try
        {
            if (!Path.IsPathRooted(picked) || picked.StartsWith(@"\\", StringComparison.Ordinal)) return (to, "Pick a folder on a drive in this PC.");
            picked = Path.GetFullPath(picked); to = string.Equals(Path.GetFileName(picked.TrimEnd('\\')), name, StringComparison.OrdinalIgnoreCase) ? picked.TrimEnd('\\') : Path.Combine(picked, name);
            if (new DriveInfo(Path.GetPathRoot(to)!).DriveType != DriveType.Fixed) return (to, "That drive may be missing when Windows starts. Pick a folder on a drive in this PC.");
            if (File.Exists(to)) return (to, "A file with that name is in the way. Pick another folder.");
            bool made = !Directory.Exists(to); Directory.CreateDirectory(to); string probe = Path.Combine(to, Guid.NewGuid().ToString("N") + ".tmp");
            try { File.WriteAllText(probe, ""); File.Delete(probe); } finally { if (made) Directory.Delete(to); }
            return (to, null);
        }
        catch (UnauthorizedAccessException) { return (to, "Windows protects that folder. Pick another one."); }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return (to, "That folder can't be used. Pick another one."); }
    }

    /// A program can't delete itself while it runs, but it can move within its drive. On another drive than Windows' temporary files, a copy there does it instead, as other uninstallers do.
    public static void Leave(string exe, string leftover)
    {
        Directory.CreateDirectory(leftover); string to = Path.Combine(leftover, Guid.NewGuid().ToString("N") + ".tmp");
        if (string.Equals(Path.GetPathRoot(to), Path.GetPathRoot(exe), StringComparison.OrdinalIgnoreCase)) { File.Move(exe, to); Directory.Delete(Path.GetDirectoryName(exe)!); return; }
        string helper = Path.Combine(leftover, Path.GetFileName(exe)); File.Copy(exe, helper, true); Process.Start(new ProcessStartInfo(helper, $"--clear \"{exe}\"") { UseShellExecute = false, WorkingDirectory = leftover })?.Dispose();
    }

    /// Runs in that copy: waits until the program has closed, then deletes it, and its folder if nothing else is in it. Only ever a program with this one's own name.
    public static void Clear(string exe)
    {
        if (!string.Equals(Path.GetFileName(exe), Path.GetFileName(Environment.ProcessPath), StringComparison.OrdinalIgnoreCase) || string.Equals(exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return;
        for (int i = 0; i < 40 && File.Exists(exe); i++) try { File.Delete(exe); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        try { Directory.Delete(Path.GetDirectoryName(exe)!); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// The other version of DataHUD on this PC: DataHUD Lite, seen from the full one, and the other way around. Only one of them is used at a time, so installing one takes the place of the other.
/// Its settings and history are never touched, so switching back finds everything as it was.
public sealed class OtherOne
{
    readonly string _name, _folder, _exe, _run, _apps, _link; string _stay; readonly string? _desk; readonly bool _test;

    /// from: the folder of the version that asks. The other one's program is kept in there after a switch, so switching back needs no download.
    public OtherOne(string name, string from, string? testRoot, string? testKey)
    {
        _stay = Path.Combine(from, Other); Kept = Path.Combine(_stay, name + ".exe");
        _name = name; _test = testRoot != null; _folder = Place.Of(name, from, testRoot, testKey); _exe = Path.Combine(_folder, name + ".exe");
        string at = _test ? testKey + "\\" : @"Software\Microsoft\Windows\CurrentVersion\"; _run = at + "Run"; _apps = at + @"Uninstall\" + name;
        _link = Path.Combine(_test ? Path.Combine(testRoot!, "Start Menu") : Environment.GetFolderPath(Environment.SpecialFolder.Programs), name + ".lnk"); _desk = _test ? null : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk");
    }

    const string Other = "Other Version"; public string Kept { get; private set; }
    public string? KeptVersion => File.Exists(Kept) ? FileVersionInfo.GetVersionInfo(Kept).ProductVersion : null;

    /// The version that asks goes to another folder.
    public OtherOne Now(string from) { _stay = Path.Combine(from, Other); Kept = Path.Combine(_stay, _name + ".exe"); return this; }

    public bool Installed => File.Exists(_exe);
    public bool Starts { get { using var k = Registry.CurrentUser.OpenSubKey(_run); return Installed && k?.GetValue(_name) != null; } }

    /// Whether it is open now.
    public bool Open { get { if (_test) return Its().Length > 0; if (!EventWaitHandle.TryOpenExisting(_name + ".Quit", out var e)) return false; e.Dispose(); return true; } }

    /// Closes it and keeps it from starting with Windows. It stays installed.
    public void TurnOff()
    {
        if (!Installed) return; Close(); using var k = Registry.CurrentUser.OpenSubKey(_run, true); k?.DeleteValue(_name, false);
    }

    /// Takes its place: it is no longer installed, but its program is kept, and so are its settings and history. False when Windows wouldn't let go of the file; it is off then all the same.
    public bool Remove()
    {
        if (!Installed) return true; TurnOff();
        for (int i = 0; ; i++)
            try { Directory.CreateDirectory(_stay); File.Delete(Kept); File.Move(_exe, Kept); break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (i == 10) return false; Thread.Sleep(300); } // just closed, or an antivirus is looking at it
        Registry.CurrentUser.DeleteSubKeyTree(_apps, false);
        try { string old = Path.Combine(_folder, Other); if (Directory.Exists(old)) Directory.Delete(old, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the copy it kept itself; when that one is running now, Sweep gets it
        try { File.Delete(_link); if (_desk != null) File.Delete(_desk); if (!Directory.EnumerateFileSystemEntries(_folder).Any()) Directory.Delete(_folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return true;
    }

    Process[] Its() => Process.GetProcessesByName(_name).Where(p => { try { return p.Id != Process.GetCurrentProcess().Id && string.Equals(p.MainModule?.FileName, _exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }).ToArray();

    /// Deletes the kept program, when this version is removed.
    public void Forget() { try { if (Directory.Exists(_stay)) Directory.Delete(_stay, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// After a switch: the copy that did it ran from the other one's folder, so what is left there goes once it has closed.
    public void Sweep() => new Thread(() =>
    {
        string old = Path.Combine(_folder, Other); for (int i = 0; i < 20 && !Installed && Directory.Exists(old); i++) try { Directory.Delete(old, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        try { if (!Installed && Directory.Exists(_folder) && !Directory.EnumerateFileSystemEntries(_folder).Any()) Directory.Delete(_folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }) { IsBackground = true }.Start();

    void Close()
    {
        if (Its().Length == 0) return; if (!_test && EventWaitHandle.TryOpenExisting(_name + ".Quit", out var quit)) using (quit) quit.Set(); // lets it save what it is doing
        for (int i = 0; i < 20 && Its().Length > 0; i++) Thread.Sleep(200);
        foreach (var p in Its()) try { p.Kill(); p.WaitForExit(3000); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
