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

public sealed partial class Panel
{
    // ---- when readings are missing ----

    readonly TextBlock _helpTitle = T("", 13, Text, true), _helpWords = T("", 12.5, Theme.Words);
    readonly Button _helpGo = SmallButton(""), _helpPage = SmallButton("Try Without It");
    Border _help = null!;
    Hwinfo.State _helpFor = Hwinfo.State.Fine;
    bool _fresh; // HWiNFO64 was missing earlier, so it has just been installed
    int _missing, _noTemp; DateTime _startedAt;
    /// Developer check: shows one of the messages whatever is really going on.
    public Hwinfo.State? Pretend;

    Border BuildHelp()
    {
        _helpGo.Background = Theme.Button; _helpGo.Margin = new Thickness(0); _helpPage.Click += (_, _) => _ = TurnOnSensors();
        _helpWords.Margin = new Thickness(0, 4, 0, 0); _helpWords.LineHeight = 18;
        _helpGo.Click += (_, _) =>
        {
            if (_helpFor == Hwinfo.State.NoCpuTemp) _ = CheckUpdates(true, null); else if (_helpFor is Hwinfo.State.Missing or Hwinfo.State.Leftover) _ = InstallHwinfo(); else _ = Fix(_helpFor);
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
                HwinfoSetup.NotInstalled => Hwinfo.Running ? "This HWiNFO64 runs without being installed, so DataHUD can't restart it. Right-click its icon by the clock, choose Settings, tick Shared Memory Support and choose OK, then close HWiNFO64 and open it again. Or only close it, and DataHUD offers to install it." : "HWiNFO64 isn't installed anymore.",
                _ => was == Hwinfo.State.New ? "Something went wrong while setting it up. Try again." : "It couldn't be restarted. Right-click the HWiNFO64 icon by the clock, choose Settings, tick Shared Memory Support and choose OK, then close HWiNFO64 and open it again."
            };
            return false;
        }
        _helpGo.Content = "Starting…"; _startedAt = DateTime.Now; bool ok = await Hwinfo.Start();
        if (!ok) { _startedAt = default; _helpWords.Text = "It didn't start. If Windows asked for permission, choose Yes; HWiNFO64 needs it to read your sensors."; }
        _helpGo.IsEnabled = true; _helpGo.Content = label; return ok;
    }

    bool? _ownHeat; internal const int NoTempAfter = 20; // _ownHeat: whether the last CPU temperature was from the own sensors; null when there was none yet
    /// This PC gave a CPU temperature before, or its own sensors are made for this processor. A PC that never had one needs no alarm.
    internal static bool HeatExpected => Given.Had("CpuTemp") || Sensors.Alone && SensorSetup.ReadsThisCpu;
    static int _noHeat;
    /// Once a second, before the readings are judged.
    internal static void SeeHeat(Sample s) { _noHeat = s.HwinfoOk && s.CpuTemp == null ? _noHeat + 1 : 0; Logic.HeatGone = _noHeat >= NoTempAfter && HeatExpected; }
    /// For the checks: what the box says now, or nothing.
    internal string HelpNow => _help.Visibility == Visibility.Visible ? _helpTitle.Text + "|" + _helpGo.Content : "";
    /// What to say when it isn't about HWiNFO64, by who gave the last CPU temperature and not by what is installed. Null: it is about HWiNFO64. nothing: no readings at all; otherwise only the CPU temperature is missing. alone: HWiNFO64 gives nothing.
    internal static Hwinfo.State? AboutOwn(bool nothing, bool? own, bool alone, bool expected, bool readsThis) =>
        nothing ? own == true ? Hwinfo.State.OwnStopped : null
        : !alone || own == false ? null
        : own == null && !expected ? Hwinfo.State.Fine
        : own == true || readsThis ? Hwinfo.State.OwnNoTemp : null;

    /// Waits a few seconds before saying anything, so a short gap in the readings doesn't flash a message.
    void CheckHelp(Sample s)
    {
        if (s.CpuTemp != null) _ownHeat = s.OwnHeat; _missing = s.HwinfoOk ? 0 : _missing + 1; _noTemp = s.HwinfoOk && s.CpuTemp == null ? _noTemp + 1 : 0;
        if (_updating) { ShowHelp(Hwinfo.State.Fine); return; } // it is closed on purpose
        if (Pretend is { } p) { ShowHelp(p); return; }
        if (_missing == 0 && _noTemp < NoTempAfter) { ShowHelp(Hwinfo.State.Fine); return; }
        if (_missing is > 0 and < 5 || !IsVisible || DateTime.Now - _startedAt < TimeSpan.FromSeconds(25)) return; // it takes a while to start
        if (_helpFor != Hwinfo.State.Fine && (_missing + _noTemp) % 3 != 0) return;
        bool? own = _ownHeat == true && !SensorSetup.Here ? null /* removed since */ : _ownHeat ?? (_missing > 0 && SensorSetup.Here && !Sensors.KeepHwinfo && !Hwinfo.Running && Hwinfo.Find() == null ? true : null); // nothing has come yet, and there is only one it could come from
        if (AboutOwn(_missing > 0, own, Sensors.Alone, HeatExpected, SensorSetup.ReadsThisCpu) is { } mine) { ShowHelp(mine); return; }
        var now = PretendState?.Invoke() ?? Hwinfo.Check(_missing == 0 && !Sensors.Alone, false); if (now is Hwinfo.State.Missing or Hwinfo.State.Leftover) _fresh = true;
        ShowHelp(_fresh && (now is Hwinfo.State.Closed or Hwinfo.State.NotSharing) ? Hwinfo.State.New : now);
    }

    void ShowHelp(Hwinfo.State now)
    {
        if (now == _helpFor) return;
        _helpFor = now; _help.Visibility = now == Hwinfo.State.Fine ? Visibility.Collapsed : Visibility.Visible;
        (string title, string words, string go) = now switch
        {
            Hwinfo.State.Closed => ("HWiNFO64 isn't Running", "CPU temperature, FPS and most sensors come from it. Start it and they'll be back in a few seconds.", "Start HWiNFO64"),
            Hwinfo.State.Missing when !SensorSetup.ReadsThisCpu => ("CPU Temperature and FPS are Off", "DataHUD can't read this processor by itself. HWiNFO64 can, a free app that many people use. DataHUD installs it with Windows' own installer. Windows asks for permission once.", "Install HWiNFO64"),
            Hwinfo.State.Missing => ("HWiNFO64 isn't Installed", "CPU temperature and FPS come from this free, widely used app. DataHUD can install it with Windows' own installer. Or try DataHUD's own sensors, which are new and don't need it. Windows asks for permission once.", "Install HWiNFO64"),
            Hwinfo.State.Leftover => ("HWiNFO64 isn't Fully Installed", "Only its program file is left on this PC, so you won't find it in Start. That happens when it is uninstalled while it runs. DataHUD can install it again with Windows' own installer. Windows asks for permission once.", "Install HWiNFO64"),
            Hwinfo.State.New => ("HWiNFO64 is Almost Ready", "DataHUD can turn on sharing and start it with Windows, minimized. Let its own installer finish first. Windows will ask for permission.", "Set Up HWiNFO64"),
            Hwinfo.State.NoCpuTemp => ("CPU Temperature is Missing", "HWiNFO64 is working but doesn't list a CPU temperature. A newer version may know your CPU.", "Check for Updates"),
            Hwinfo.State.NotSharing => ("HWiNFO64 Stopped Sharing Its Readings", "The free version does this after 12 hours. Restarting it, minimized, gives you another 12. If you close and open it yourself, sharing can stay off; this button turns it on. Windows will ask for permission, and the numbers return in a few seconds.", "Restart HWiNFO64"),
            Hwinfo.State.OwnStopped => ("DataHUD's Own Sensors Stopped", "CPU temperature and FPS come from them. DataHUD starts them again by itself, which can take a few minutes. If they don't come back, restart the PC.", ""),
            Hwinfo.State.OwnNoTemp => ("CPU Temperature is Missing", "DataHUD's own sensors are working but give no CPU temperature right now, so overheating can't be noticed. If it doesn't come back, restart the PC.", ""),
            _ => ("", "", "")
        };
        _helpTitle.Text = title; _helpWords.Text = words; _helpGo.Content = go; _helpGo.Visibility = go == "" ? Visibility.Collapsed : Visibility.Visible; _helpPage.Visibility = now == Hwinfo.State.Missing && SensorSetup.ReadsThisCpu ? Visibility.Visible : Visibility.Collapsed;
    }
}
