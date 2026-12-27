using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// Finds and starts HWiNFO64, which CPU temperature, FPS and most sensors come from.
public static class Hwinfo
{
    public enum State { Fine, NotSharing, Closed, Missing, NoCpuTemp, New }
    public const string Page = "https://www.hwinfo.com/download/";

    public static bool Running { get { var all = Process.GetProcessesByName("HWiNFO64"); foreach (var p in all) p.Dispose(); return all.Length > 0; } }

    public static string? Find()
    {
        var places = new System.Collections.Generic.List<string>();
        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root);
            foreach (var n in k?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var a = k!.OpenSubKey(n);
                if (a?.GetValue("DisplayName") is string name && name.StartsWith("HWiNFO") && a.GetValue("InstallLocation") is string at && at != "") places.Add(at);
            }
        }
        places.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HWiNFO64"));
        return places.Select(p => Path.Combine(p, "HWiNFO64.EXE")).FirstOrDefault(File.Exists);
    }

    /// The version that is installed, or null.
    public static string? Version { get { try { return Find() is { } exe ? FileVersionInfo.GetVersionInfo(exe).FileVersion : null; } catch (IOException) { return null; } } }

    public static State Check(bool sharing, bool cpuTemp) => sharing ? cpuTemp ? State.Fine : State.NoCpuTemp : Running ? State.NotSharing : Find() != null ? State.Closed : State.Missing;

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

public sealed partial class Panel
{
    // ---- when readings are missing ----

    readonly TextBlock _helpTitle = T("", 13, Text, true), _helpWords = T("", 12.5, Theme.Words);
    readonly Button _helpGo = SmallButton(""), _helpPage = SmallButton("Open Download Page");
    Border _help = null!;
    Hwinfo.State _helpFor = Hwinfo.State.Fine;
    bool _fresh; // HWiNFO64 was missing earlier, so it has just been installed
    int _missing, _noTemp; DateTime _startedAt;
    /// Developer check: shows one of the messages whatever is really going on.
    public Hwinfo.State? Pretend;

    Border BuildHelp()
    {
        _helpGo.Background = Theme.Button; _helpGo.Margin = new Thickness(0); _helpPage.Click += (_, _) => OpenPage();
        _helpWords.Margin = new Thickness(0, 4, 0, 0); _helpWords.LineHeight = 18;
        _helpGo.Click += (_, _) =>
        {
            if (_helpFor == Hwinfo.State.NoCpuTemp) _ = CheckUpdates(true, null); else if (_helpFor == Hwinfo.State.Missing) _ = InstallHwinfo(); else _ = Fix(_helpFor);
        };
        return _help = new Border
        {
            Visibility = Visibility.Collapsed, BorderBrush = Colors[Level.Warn], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 10, 13, 11), Margin = new Thickness(0, 12, 0, 0),
            Child = new StackPanel { Children = { _helpTitle, _helpWords, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0), Children = { _helpGo, _helpPage } } } }
        };
    }

    /// Starts, restarts or sets up HWiNFO64, minimized. False when it didn't work; the panel then says why.
    /// Only ever on a click, here or on the strip: its maker wants sharing turned back on by hand in the free version.
    public async Task<bool> Fix(Hwinfo.State was)
    {
        if (_updating || !_helpGo.IsEnabled) return true; // busy with it already
        ShowHelp(was); string label = (string)_helpGo.Content; _helpGo.IsEnabled = false;
        if (was is Hwinfo.State.NotSharing or Hwinfo.State.New)
        {
            _helpGo.Content = was == Hwinfo.State.New ? "Setting Up…" : "Restarting…"; _updating = true;
            int code = await HwinfoSetup.Ask(was == Hwinfo.State.New, was == Hwinfo.State.NotSharing);
            _updating = false; _helpGo.IsEnabled = true; _helpGo.Content = label;
            if (code == HwinfoSetup.Done) { _fresh = false; _startedAt = DateTime.Now; ShowHelp(Hwinfo.State.Fine); return true; }
            _missing = 5; ShowHelp(was);
            _helpWords.Text = code switch
            {
                HwinfoSetup.NoPermission => "Windows needs your permission first. Choose Yes when it asks.",
                HwinfoSetup.NotInstalled => "HWiNFO64 isn't installed anymore.",
                _ => was == Hwinfo.State.New ? "Something went wrong while setting it up. Try again." : "It couldn't be restarted. Right-click the HWiNFO64 icon by the clock, choose Settings, tick Shared Memory Support and choose OK."
            };
            return false;
        }
        _helpGo.Content = "Starting…"; _startedAt = DateTime.Now; bool ok = await Hwinfo.Start();
        if (!ok) { _startedAt = default; _helpWords.Text = "It didn't start. If Windows asked for permission, choose Yes; HWiNFO64 needs it to read your sensors."; }
        _helpGo.IsEnabled = true; _helpGo.Content = label; return ok;
    }

    /// Waits a few seconds before saying anything, so a short gap in the readings doesn't flash a message.
    void CheckHelp(Sample s)
    {
        _missing = s.HwinfoOk ? 0 : _missing + 1; _noTemp = s.HwinfoOk && s.CpuTemp == null ? _noTemp + 1 : 0;
        if (_updating) { ShowHelp(Hwinfo.State.Fine); return; } // it is closed on purpose
        if (Pretend is { } p) { ShowHelp(p); return; }
        if (_missing == 0 && _noTemp < 20) { ShowHelp(Hwinfo.State.Fine); return; }
        if (_missing is > 0 and < 5 || !IsVisible || DateTime.Now - _startedAt < TimeSpan.FromSeconds(25)) return; // it takes a while to start
        if (_helpFor != Hwinfo.State.Fine && (_missing + _noTemp) % 3 != 0) return;
        var now = Hwinfo.Check(_missing == 0, false); if (now == Hwinfo.State.Missing) _fresh = true;
        ShowHelp(_fresh && (now is Hwinfo.State.Closed or Hwinfo.State.NotSharing) ? Hwinfo.State.New : now);
    }

    void ShowHelp(Hwinfo.State now)
    {
        if (now == _helpFor) return;
        _helpFor = now; _help.Visibility = now == Hwinfo.State.Fine ? Visibility.Collapsed : Visibility.Visible;
        (string title, string words, string go) = now switch
        {
            Hwinfo.State.Closed => ("HWiNFO64 isn't Running", "CPU temperature, FPS and most sensors come from it. Start it and they'll be back in a few seconds.", "Start HWiNFO64"),
            Hwinfo.State.Missing => ("HWiNFO64 isn't Installed", "CPU temperature, FPS and most sensors come from this free, widely used app. DataHUD can install it with Windows' own installer and set it up. Windows asks for permission once. It's free for personal use.", "Install HWiNFO64"),
            Hwinfo.State.New => ("HWiNFO64 is Almost Ready", "DataHUD can turn on sharing and start it with Windows, minimized. Let its own installer finish first. Windows will ask for permission.", "Set Up HWiNFO64"),
            Hwinfo.State.NoCpuTemp => ("CPU Temperature is Missing", "HWiNFO64 is working but doesn't list a CPU temperature. A newer version may know your CPU.", "Check for Updates"),
            Hwinfo.State.NotSharing => ("HWiNFO64 Stopped Sharing Its Readings", "The free version does this after 12 hours. Restarting it, minimized, gives you another 12. Windows will ask for permission, and the numbers return in a few seconds.", "Restart HWiNFO64"),
            _ => ("", "", "")
        };
        _helpTitle.Text = title; _helpWords.Text = words; _helpGo.Content = go; _helpGo.Visibility = go == "" ? Visibility.Collapsed : Visibility.Visible; _helpPage.Visibility = now == Hwinfo.State.Missing ? Visibility.Visible : Visibility.Collapsed;
    }
}
