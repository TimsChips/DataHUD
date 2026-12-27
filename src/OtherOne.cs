using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace DataHUD;

/// The other version of DataHUD on this PC: DataHUD Lite, seen from the full one, and the other way around. Only one of them is used at a time, so installing one takes the place of the other.
/// Its settings and history are never touched, so switching back finds everything as it was.
public sealed class OtherOne
{
    readonly string _name, _folder, _exe, _run, _apps, _link, _stay; readonly string? _desk; readonly bool _test;

    /// from: the folder of the version that asks. The other one's program is kept in there after a switch, so switching back needs no download.
    public OtherOne(string name, string from, string? testRoot, string? testKey)
    {
        _stay = Path.Combine(from, Other); Kept = Path.Combine(_stay, name + ".exe");
        _name = name; _test = testRoot != null; _folder = _test ? Path.Combine(testRoot!, name) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", name); _exe = Path.Combine(_folder, name + ".exe");
        string at = _test ? testKey + "\\" : @"Software\Microsoft\Windows\CurrentVersion\"; _run = at + "Run"; _apps = at + @"Uninstall\" + name;
        _link = Path.Combine(_test ? Path.Combine(testRoot!, "Start Menu") : Environment.GetFolderPath(Environment.SpecialFolder.Programs), name + ".lnk"); _desk = _test ? null : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk");
    }

    const string Other = "Other Version"; public readonly string Kept;
    public string? KeptVersion => File.Exists(Kept) ? FileVersionInfo.GetVersionInfo(Kept).ProductVersion : null;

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
