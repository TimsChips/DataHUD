using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// Looks up the newest HWiNFO64 with Windows' own installer (winget), and installs it when asked.
public static class Updates
{
    public sealed record Found(string? Have, string? Newest);

    public static async Task<Found> Check()
    {
        string? have = Hwinfo.Find() is { } exe ? FileVersionInfo.GetVersionInfo(exe).FileVersion : null, newest = null;
        try
        {
            using var p = Process.Start(new ProcessStartInfo("winget.exe", "show --id REALiX.HWiNFO --exact --source winget --disable-interactivity --accept-source-agreements")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 });
            if (p != null)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                p.ErrorDataReceived += (_, _) => { }; p.BeginErrorReadLine();
                try { newest = Logic.FindVersion(await p.StandardOutput.ReadToEndAsync(limit.Token)); }
                catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } }
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException) { } // no winget on this PC
        return new(have, newest);
    }
}

public sealed partial class Panel
{
    // ---- updates ----

    readonly TextBlock _newTitle = T("", 13, Text, true), _newWords = T("", 12.5, Theme.Words);
    readonly Button _newGo = SmallButton(""), _newSkip = SmallButton("");
    Border _new = null!;
    Action? _go, _skip;
    bool _updating;
    public event Action<string>? UpdateSkipped, StatsSkipped;

    Border BuildUpdates()
    {
        _newWords.Margin = new Thickness(0, 4, 0, 0); _newWords.LineHeight = 18; _newGo.Background = Theme.Button; _newGo.Margin = _newSkip.Margin = new Thickness(0, 0, 8, 0);
        _newGo.Click += (_, _) => _go?.Invoke(); _newSkip.Click += (_, _) => _skip?.Invoke();
        return _new = new Border
        {
            Visibility = Visibility.Collapsed, BorderBrush = Theme.Frame, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 10, 13, 11), Margin = new Thickness(0, 12, 0, 0),
            Child = new StackPanel { Children = { _newTitle, _newWords, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0), Children = { _newGo, _newSkip } } } }
        };
    }

    void Say(string title, string words, string go = "", Action? onGo = null, string skip = "OK", Action? onSkip = null)
    {
        void Close() => _new.Visibility = Visibility.Collapsed;
        _newTitle.Text = title; _newWords.Text = words; _newGo.Content = go; _newSkip.Content = skip; _go = onGo; _skip = onSkip ?? Close;
        _newGo.Visibility = go == "" ? Visibility.Collapsed : Visibility.Visible; _newSkip.Visibility = skip == "" ? Visibility.Collapsed : Visibility.Visible;
        _new.Visibility = Visibility.Visible;
    }
    /// Waits in the panel until it is opened next.
    public void SayReopened(string file) => Say("DataHUD Reopened Itself", "It ran into a problem and closed, so it started again. If this keeps happening, send the error file to the person who gave you DataHUD.",
        System.IO.File.Exists(file) ? "Show Error File" : "", () => Rescue.Show(file));

    static void OpenPage() => Process.Start(new ProcessStartInfo(Hwinfo.Page) { UseShellExecute = true });

    /// asked: the user chose Check for Updates, so always answer. Otherwise only speak up when there is something new.
    /// DataHUD itself comes first. HWiNFO64 gets its turn the next time.
    public async Task CheckUpdates(bool asked, string? skipped, string? skippedStats = null, Updates.Found? pretend = null)
    {
        if (_updating) return;
        if (asked) Say("Checking for Updates…", "Looking up the newest DataHUD and HWiNFO64.", skip: "");
        _statsFailed = false;
        if (pretend == null)
        {
            var mine = await SelfUpdate.Check(); _statsFailed = mine == null;
            if (_updating) return;
            if (mine != null && Logic.Newer(mine.Version, SelfUpdate.Mine) && (asked || mine.Version != skippedStats)) { ShowStats(mine); return; }
        }
        ShowUpdate(pretend ?? await Updates.Check(), asked, skipped);
    }
    bool _statsFailed;

    void ShowStats(SelfUpdate.Release r) => Say($"DataHUD {r.Version} is Available", $"You have {SelfUpdate.Mine}. Updating takes under a minute and keeps your settings and game history. DataHUD closes and opens again by itself.",
        "Update", () => _ = UpdateStats(r), "Skip This Version", () => { _new.Visibility = Visibility.Collapsed; StatsSkipped?.Invoke(r.Version); });

    async Task UpdateStats(SelfUpdate.Release r)
    {
        _updating = true;
        Say($"Updating DataHUD to {r.Version}…", "Downloading.", skip: "");
        string? wrong = await SelfUpdate.Get(r, new Progress<double>(p => _newWords.Text = p < 1 ? $"Downloading, {p * 100:0}%." : "Installing. DataHUD will open again in a few seconds."));
        _updating = false;
        if (wrong != null) Say("DataHUD didn't Update", wrong + " The version you have still works.", "Try Again", () => _ = UpdateStats(r));
    }

    /// Developer check: presses Update as soon as there is one.
    public async Task UpdateNow() { if (await SelfUpdate.Check() is { } r && Logic.Newer(r.Version, SelfUpdate.Mine)) await UpdateStats(r); if (_newWords.Text != "") System.IO.File.WriteAllText(SelfUpdate.Note, _newTitle.Text + " | " + _newWords.Text); }

    public void SayUpdated(string from)
    {
        if (from == "failed") Say("DataHUD didn't Update", "The new version couldn't be copied, so you still have the old one. Right-click the numbers and choose Check for Updates to try again.");
        else Say($"DataHUD was Updated to {SelfUpdate.Mine}", "Your settings and game history are as you left them.", "What's New", () => { _new.Visibility = Visibility.Collapsed; Process.Start(new ProcessStartInfo(SelfUpdate.Page) { UseShellExecute = true }); });
    }

    void ShowUpdate(Updates.Found f, bool asked, string? skipped)
    {
        if (f.Have == null) { if (asked) Say("HWiNFO64 isn't Installed", "DataHUD needs this free app for CPU temperature, FPS and most sensors. Windows will ask for permission.", "Install HWiNFO64", () => _ = Install(f)); return; }
        if (f.Newest == null) { if (asked) Say("Couldn't Check for Updates", "Check your internet connection and try again.", "Try Again", () => _ = CheckUpdates(true, null)); return; }
        if (!Logic.Newer(f.Newest, f.Have)) { if (asked) { if (_statsFailed) Say("Couldn't Check for DataHUD", $"HWiNFO64 {Logic.Short(f.Have)} is the newest one, but the DataHUD page didn't answer. Check your internet connection and try again.", "Try Again", () => _ = CheckUpdates(true, null)); else Say("Everything is Up to Date", $"DataHUD {SelfUpdate.Mine} and HWiNFO64 {Logic.Short(f.Have)} are the newest versions."); } return; }
        if (!asked && f.Newest == skipped) return;
        Say($"HWiNFO64 {f.Newest} is Available", $"HWiNFO64 is the free app that reads your sensors, and you have {Logic.Short(f.Have)}. " + "Updating takes a minute or two and keeps your settings. Temperatures and FPS go blank while it runs.",
            "Update", () => _ = Install(f), "Skip This Version", () => { _new.Visibility = Visibility.Collapsed; UpdateSkipped?.Invoke(f.Newest); });
    }

    async Task Install(Updates.Found f)
    {
        _updating = true;
        bool fresh = f.Have == null;
        Say(fresh ? "Installing HWiNFO64…" : $"Updating HWiNFO64 to {f.Newest}…", "Choose Yes when Windows asks for permission. This can take a minute or two.", skip: "");
        int code = await HwinfoSetup.Ask(!fresh);
        _updating = false; _startedAt = DateTime.Now; // it needs a moment to start again
        if (code == HwinfoSetup.Done) Say(fresh ? "HWiNFO64 is Installed" : "HWiNFO64 is Up to Date", (fresh ? "" : $"Updated to {f.Newest}. ") + "Your numbers will be back in a few seconds.");
        else if (code == HwinfoSetup.NoPermission) Say("Nothing was Changed", "Windows needs your permission first. Choose Yes when it asks.", "Try Again", () => _ = Install(f));
        else if (code == HwinfoSetup.NoWinget) Say("HWiNFO64 Needs a Manual Install", "Windows' own installer is missing on this PC, so it has to come from its maker's page.", "Open Download Page", OpenPage);
        else Say(fresh ? "HWiNFO64 wasn't Installed" : "HWiNFO64 didn't Update", (fresh ? "" : "The version you have still works. ") + "Check your internet connection and try again.", "Try Again", () => _ = Install(f));
    }
}
