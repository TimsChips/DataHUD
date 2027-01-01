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

/// Looks up the newest HWiNFO64 with Windows' own installer (winget). It only looks. A first install is in Hwinfo.Install; newer versions come from its maker's page.
public static class Updates
{
    public sealed record Found(string? Have, string? Newest);

    public static async Task<Found> Check()
    {
        string? have = Hwinfo.Version, newest = null;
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
    readonly Button _newGo = SmallButton(""), _newSkip = SmallButton(""), _newAlso = SmallButton("");
    readonly ScrollViewer _newRoll = new() { MaxHeight = 400, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; // only a long report scrolls
    Border _new = null!;
    Action? _go, _skip;
    bool _updating;
    public event Action<string>? UpdateSkipped, StatsSkipped;

    Border BuildUpdates()
    {
        _newRoll.Content = _newWords; _newWords.Margin = new Thickness(0, 4, 0, 0); _newWords.LineHeight = 18; _newGo.Background = Theme.Button; _newGo.Margin = _newSkip.Margin = _newAlso.Margin = new Thickness(0, 0, 8, 0); _newAlso.Click += (_, _) => _also?.Invoke();
        _newGo.Click += (_, _) => _go?.Invoke(); _newSkip.Click += (_, _) => _skip?.Invoke();
        return _new = new Border
        {
            Visibility = Visibility.Collapsed, BorderBrush = Theme.Frame, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 10, 13, 11), Margin = new Thickness(0, 12, 0, 0),
            Child = new StackPanel { Children = { _newTitle, _newRoll, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 9, 0, 0), Children = { _newGo, _newAlso, _newSkip } } } }
        };
    }

    void Say(string title, string words, string go = "", Action? onGo = null, string skip = "OK", Action? onSkip = null, string also = "", Action? onAlso = null)
    {
        if (_noteOpen) _noteOpen = _askedShare = false; // another message takes the place of the sharing question: that is no answer, so it comes back afterwards
        void Close() => _new.Visibility = Visibility.Collapsed;
        _newTitle.Text = title; _newWords.Text = words; _newGo.Content = go; _newSkip.Content = skip; _go = onGo; _skip = onSkip ?? Close;
        _newGo.Visibility = go == "" ? Visibility.Collapsed : Visibility.Visible; _newSkip.Visibility = skip == "" ? Visibility.Collapsed : Visibility.Visible;
        if (BarStyle is { } bar) _newRoll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = bar; _newRoll.ScrollToTop();
        _newGo.Background = Theme.Button; _newGo.MinWidth = _newAlso.MinWidth = 0; _newAlso.Content = also; _also = onAlso; _newAlso.Visibility = also == "" ? Visibility.Collapsed : Visibility.Visible;
        _new.Visibility = Visibility.Visible;
    }
    Action? _also;
    /// Waits in the panel until it is opened next.
    public void SayReopened(string file) => Say("DataHUD Reopened Itself", "It ran into a problem and closed, so it started again. If this keeps happening, send the error file to the person who gave you DataHUD.",
        System.IO.File.Exists(file) ? "Show Error File" : "", () => Rescue.Show(file));

    static void OpenPage() => Go(Hwinfo.Page);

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
            while (!asked && _noteOpen && IsVisible) await Task.Delay(1000); // someone is reading the sharing question
            if (mine != null && Logic.Newer(mine.Version, SelfUpdate.Mine) && (asked || mine.Version != skippedStats)) { ShowStats(mine); return; }
        }
        var found = pretend ?? await Updates.Check(); while (!asked && _noteOpen && IsVisible) await Task.Delay(1000);
        ShowUpdate(found, asked, skipped);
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
        if (from == "failed") Say("DataHUD didn't Update", "The new version couldn't be copied, so you still have the old one. Right-click the numbers and choose Settings, App, Check for Updates to try again.");
        else Say($"DataHUD was Updated to {SelfUpdate.Mine}", (Scrolls && Logic.Newer("1.4.0", from) ? "The panel now scrolls. If you like tabs better, click Tabs at the bottom of it. " : "") + "Your settings and game history are as you left them.", "What's New", () => { Go(SelfUpdate.Page); Next(); }, onSkip: Next); // the update of DataHUD Sensors comes right after
    }

    public void SaySwitched() => Say("You Now Have the Full DataHUD", "It took the place of DataHUD Lite. To go back, right-click the numbers and choose Settings, App, Switch to Lite.");

    /// Switches to DataHUD Lite: to the copy kept from last time, or to a download when there is none or a newer one. starts: whether this one starts with Windows, so Lite does the same. False when it didn't work; the panel then says why.
    public async Task<bool> SwitchNow(bool starts, OtherOne lite)
    {
        if (_updating) return false; _updating = true; string? wrong; var look = SelfUpdate.Check(true); var kept = lite.KeptVersion;
        if (kept != null) await Task.WhenAny(look, Task.Delay(4000)); // no waiting for a slow connection when it is here already
        var r = kept != null && !look.IsCompleted ? null : await look;
        if (kept != null && (r == null || !Logic.Newer(r.Version, kept))) wrong = await SelfUpdate.Start(lite.Kept, true, starts);
        else if (r == null) wrong = "The DataHUD page didn't answer. Check your internet connection."; else if (Logic.Newer(SelfUpdate.Mine, r.Version)) wrong = "There is no Lite for this version yet.";
        else wrong = await SelfUpdate.Get(r, new Progress<double>(_ => { }), true, starts);
        _updating = false; if (wrong == null) return true;
        Say("DataHUD didn't Switch", wrong + " You still have the full version.", "Try Again", () => _ = SwitchNow(starts, lite)); if (SelfUpdate.Note != "") System.IO.File.WriteAllText(SelfUpdate.Note, wrong); return false;
    }

    /// Installs HWiNFO64 and sets it up, after a click.
    async Task InstallHwinfo()
    {
        if (_updating) return;
        _updating = true; Say("Installing HWiNFO64…", "Choose Yes when Windows asks for permission. It then downloads and installs by itself, which can take a minute or two.", skip: "");
        var (got, code) = await HwinfoSetup.Get();
        _updating = false;
        if (got == null) Say("HWiNFO64 Needs a Manual Install", "Windows' own installer is missing on this PC. Get the installer, not the portable version, from its maker's page. DataHUD then offers to set it up.", "Open Download Page", OpenPage);
        else if (got == false) Say("HWiNFO64 wasn't Installed", code == HwinfoSetup.NoPermission ? "Windows needs your permission first. Try again and choose Yes when it asks." : "It was stopped, or the download didn't finish. You can try again.");
        else if (code == HwinfoSetup.Done) { _fresh = false; _startedAt = DateTime.Now; Say("HWiNFO64 is Installed", "Your numbers will be here in a few seconds."); } // it needs a moment to start
        else { _fresh = true; _new.Visibility = Visibility.Collapsed; } // the message about missing readings offers the rest
    }

    void ShowUpdate(Updates.Found f, bool asked, string? skipped)
    {
        void After() { if (asked && SensorSetup.Outdated) AskSensorsUpdate(); else Next(); } // DataHUD Sensors comes after HWiNFO64, and nothing is called up to date before that
        if (f.Have == null && SensorSetup.Here) { if (asked && SensorSetup.Outdated) AskSensorsUpdate(); else if (asked) Say("Everything is Up to Date", $"You have DataHUD {SelfUpdate.Mine} and DataHUD Sensors {SensorSetup.Version?.Split('+')[0]}."); return; }
        if (f.Have == null) { if (asked) Say("HWiNFO64 isn't Installed", "DataHUD needs this free app for CPU temperature, FPS and most sensors. DataHUD can install it with Windows' own installer and set it up. Windows asks for permission once.", "Install HWiNFO64", () => _ = InstallHwinfo(), "Open Download Page", OpenPage); return; }
        if (f.Newest == null) { if (asked && SensorSetup.Outdated) AskSensorsUpdate(); else if (asked) Say("Couldn't Check for Updates", "Check your internet connection and try again.", "Try Again", () => _ = CheckUpdates(true, null)); return; }
        if (!Logic.Newer(f.Newest, f.Have)) { if (asked) { if (_statsFailed) Say("Couldn't Check for DataHUD", $"HWiNFO64 {Logic.Short(f.Have)} is the newest one, but the DataHUD page didn't answer. Check your internet connection and try again.", "Try Again", () => _ = CheckUpdates(true, null)); else if (SensorSetup.Outdated) AskSensorsUpdate(); else Say("Everything is Up to Date", $"DataHUD {SelfUpdate.Mine} and HWiNFO64 {Logic.Short(f.Have)} are the newest versions."); } return; }
        if (!asked && f.Newest == skipped) return;
        if (Logic.FarBehind(f.Have, f.Newest)) { Say("Your HWiNFO64 is Very Old", $"You have {Logic.Short(f.Have)}, and {f.Newest} is out. Old versions miss sensors of newer hardware. DataHUD can replace it with Windows' own installer. Windows asks for permission once.", "Update HWiNFO64", () => _ = InstallHwinfo(), "Skip This Version", () => { UpdateSkipped?.Invoke(f.Newest); After(); }); return; }
        Say($"HWiNFO64 {f.Newest} is Available", $"HWiNFO64 is the free app that reads your sensors, and you have {Logic.Short(f.Have)}. " + "Get the new installer from its maker's page and run it. Temperatures and FPS go blank until HWiNFO64 is open again.",
            "Open Download Page", () => { OpenPage(); After(); }, "Skip This Version", () => { UpdateSkipped?.Invoke(f.Newest); After(); });
    }
}
