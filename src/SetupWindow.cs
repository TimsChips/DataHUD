using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// The install and uninstall windows, and the one that says DataHUD keeps closing.
public sealed class SetupWindow : Window
{
    readonly Installer _it; readonly string _data;
    readonly TextBlock _title = Panel.T("", 20, Panel.Text, true), _under = Panel.T("", 12.5, Panel.Dim);
    readonly StackPanel _body = new() { Margin = new Thickness(0, 18, 0, 0) }, _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
    bool _busy;

    public SetupWindow(Installer it, string data, bool uninstall, string? stopped = null)
    {
        _it = it; _data = data;
        Title = stopped != null ? "DataHUD" : uninstall ? "Uninstall DataHUD" : "DataHUD Setup"; Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Panel.Back; FontFamily = new FontFamily("Segoe UI"); UseLayoutRounding = true;
        var icon = Picture(); Icon = icon; _under.Margin = new Thickness(0, 2, 0, 0); _under.TextWrapping = _title.TextWrapping = TextWrapping.Wrap;
        var head = new DockPanel(); var image = new System.Windows.Controls.Image { Source = icon, Width = 48, Height = 48, Margin = new Thickness(0, 0, 14, 0) };
        DockPanel.SetDock(image, Dock.Left); head.Children.Add(image); head.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _under } });
        Content = new StackPanel { Background = Panel.Back, Children = { new StackPanel { Margin = new Thickness(24, 22, 24, 22), Children = { head, _body, _buttons } } } };
        SourceInitialized += (_, _) => { int dark = 1; DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4); };
        Closing += (_, e) => e.Cancel = _busy; // not halfway through
        if (stopped != null) { ShowActivated = false; Stopped(stopped); } else if (uninstall) AskRemove(); else Welcome();
    }

    static BitmapSource Picture()
    {
        using var b = TrayIcon.Draw(96, System.Drawing.Color.FromArgb(108, 203, 127), false, true); var h = b.GetHicon();
        try { var s = Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; } finally { DestroyIcon(h); }
    }

    void Page(string title, string under) { _title.Text = title; _under.Text = under; _body.Children.Clear(); _buttons.Children.Clear(); }

    Button Add(string text, Action go, bool main = false)
    {
        var b = Panel.SmallButton(text); b.FontSize = 13; b.Padding = new Thickness(18, 7, 18, 8); b.Margin = new Thickness(8, 0, 0, 0); b.IsDefault = main;
        if (main) b.Background = Theme.Button;
        b.Click += (_, _) => go(); _buttons.Children.Add(b); return b;
    }

    static Border Card(params UIElement[] rows)
    {
        var p = new StackPanel(); foreach (var r in rows) p.Children.Add(r);
        return new Border { Background = Panel.CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 6, 16, 12), Child = p };
    }

    static (UIElement row, TextBlock mark) Row(string mark, string name, string about)
    {
        var m = new TextBlock { Text = mark, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Foreground = Theme.Accent, Width = 28, Margin = new Thickness(0, 3, 0, 0) };
        var a = Panel.T(about, 12, Panel.Dim); a.TextWrapping = TextWrapping.Wrap; a.Margin = new Thickness(0, 1, 0, 0);
        var d = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(m, Dock.Left); d.Children.Add(m); d.Children.Add(new StackPanel { Children = { Panel.T(name, 13.5, Panel.Text, true), a } });
        return (d, m);
    }

    static TextBlock Note(string text) { var t = Panel.T(text, 12, Panel.Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(2, 12, 2, 0); return t; }

    static void Open(string what) => Process.Start(new ProcessStartInfo(what) { UseShellExecute = true });

    // ---- install ----

    const string Chart = "\uE9D9", Chip = "\uE950", Quiet = "\uE708", Check = "\uE73E", Wait = "\uE823", Cross = "\uE711";

    void Welcome()
    {
        bool again = _it.Installed, have = Hwinfo.Find() != null, ready = have && HwinfoSetup.Ready();
        Page(again ? "Update DataHUD" : "Install DataHUD", again ? "Your settings and game history stay as they are." : "CPU and GPU temperature, FPS and more, right on your taskbar.");
        _body.Children.Add(Card(
            Row(Chart, "DataHUD", again ? "Replaces the copy you have with this one." : "Installed just for you, in your own user folder. It starts with Windows.").row,
            Row(Chip, "HWiNFO64", ready ? "Already installed and set up, so it's left alone." : have ? "Already installed. Setup turns on sharing, so DataHUD can read your sensors. Windows will ask for permission." : "A free app that reads your sensors, downloaded from its maker with Windows' own installer. Windows will ask for permission.").row,
            Row(Quiet, "Runs in the Background", "HWiNFO64 needs to stay running, but you'll only see a small icon by the clock.").row));
        if (!have)
        {
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("its license")) { Foreground = Theme.Accent, Focusable = false }; link.Click += (_, _) => Open("https://www.hwinfo.com/files/license.pdf");
            var t = Note(""); t.Inlines.Add("HWiNFO64 is free for personal use. By choosing Install you accept "); t.Inlines.Add(link); t.Inlines.Add("."); _body.Children.Add(t);
        }
        Add("Cancel", Close).IsCancel = true; Add(again ? "Update" : "Install", () => _ = Install(ready), true);
    }

    async Task Install(bool ready)
    {
        _busy = true; var (stats, hw) = Working(ready);
        try { await Task.Run(_it.Install); }
        catch (Exception e) { _busy = false; Problem("DataHUD wasn't Installed", e is IOException or UnauthorizedAccessException ? "A file couldn't be copied: " + e.Message : e.Message); return; }
        stats.Text = Check; stats.Foreground = Panel.Colors[Level.Good];
        int code = ready ? HwinfoSetup.Done : await HwinfoSetup.Ask(false);
        _busy = false; Process.Start(new ProcessStartInfo(_it.Exe) { UseShellExecute = true, WorkingDirectory = _it.Folder })?.Dispose();
        Activate(); Finished(code);
    }

    (TextBlock, TextBlock) Working(bool ready)
    {
        Page("Installing…", ready ? "This takes a few seconds." : "This can take a minute or two. Choose Yes when Windows asks for permission.");
        var a = Row(Wait, "DataHUD", "Copying the program"); var b = Row(ready ? Check : Wait, "HWiNFO64", ready ? "Already set up" : "Downloading and setting it up");
        if (ready) b.mark.Foreground = Panel.Colors[Level.Good];
        _body.Children.Add(Card(a.row, b.row));
        _body.Children.Add(new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 14, 0, 0), Background = Panel.Track, Foreground = Theme.Accent, BorderThickness = new Thickness(0) });
        return (a.mark, b.mark);
    }

    void Finished(int code)
    {
        if (code == HwinfoSetup.Done)
        {
            Page("All Set", "DataHUD is running.");
            _body.Children.Add(Card(Row("\uE8B0", "Click the Numbers", "They're on your taskbar, next to the clock. Clicking them opens the full panel.").row, Row("\uE713", "Right-Click for Options", "Hide the numbers, set heat levels, check for updates and more.").row,
                Row(Chip, "Leave HWiNFO64 Running", "It sits by the clock and reads your sensors.").row));
            Add("Done", Close, true); return;
        }
        Page("Almost There", "DataHUD is installed, but HWiNFO64 isn't set up. CPU temperature and FPS stay blank until it is.");
        _body.Children.Add(Card(Row(Cross, "HWiNFO64", code switch
        {
            HwinfoSetup.NoPermission => "Windows needs your permission to install it.", HwinfoSetup.NoWinget => "Windows' own installer is missing on this PC. Get HWiNFO64 from its download page, then try again.",
            HwinfoSetup.NotInstalled => "The download didn't finish. Check your internet connection.", _ => "Something went wrong while setting it up."
        }).row));
        Add("Later", Close); if (code == HwinfoSetup.NoWinget) Add("Open Download Page", () => Open(Hwinfo.Page)); Add("Try Again", () => _ = Install(false), true);
    }

    void Problem(string title, string words) { Page(title, "Nothing else was changed."); _body.Children.Add(Card(Row(Cross, "What Happened", words).row)); Add("Close", Close, true); }

    // ---- after too many crashes ----

    void Stopped(string file)
    {
        Page("DataHUD Keeps Closing", "It reopened three times and ran into a problem each time, so it stopped trying.");
        _body.Children.Add(Card(Row("\uE8A5", "Send the Error File", "It says what went wrong. Send it to the person who gave you DataHUD. It doesn't include your name or your games.").row,
            Row("\uE777", "Or Try Again", "Restarting your PC first can help.").row));
        Add("Close", Close).IsCancel = true; if (File.Exists(file)) Add("Show Error File", () => Rescue.Show(file));
        Add("Open DataHUD", () => { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true })?.Dispose(); Close(); }, true);
    }

    // ---- uninstall ----

    void AskRemove()
    {
        Page("Uninstall DataHUD?", "It will be removed from this PC and from your taskbar.");
        var also = new CheckBox { Content = Panel.T("Also delete my settings and game history", 13, Panel.Text), IsChecked = false, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand };
        _body.Children.Add(also);
        _body.Children.Add(Note("HWiNFO64 is a separate app and stays installed. You can remove it in Windows Settings under Installed Apps."));
        Add("Cancel", Close).IsCancel = true;
        var go = Add("Uninstall", () =>
        {
            try { _it.Uninstall(also.IsChecked == true ? _data : null); } catch (Exception e) { Problem("DataHUD wasn't Removed", e.Message); return; }
            Removed(also.IsChecked == true); Closed += (_, _) => _it.RemoveSelfAfterExit();
        }); go.Background = Theme.Danger;
    }

    void Removed(bool data)
    {
        Page("DataHUD was Removed", data ? "Your settings and game history are in the Recycle Bin." : "Your settings and game history are still in Documents, in the " + System.IO.Path.GetFileName(_data) + " folder.");
        _body.Children.Add(Note("If you don't need HWiNFO64 anymore, uninstall it in Windows Settings."));
        Add("Open Installed Apps", () => Open("ms-settings:appsfeatures")); Add("Done", Close, true);
    }

    // ---- developer check ----

    public void Show(string page)
    {
        if (page == "busy") Working(false); else if (page == "done") Finished(0); else if (page == "problem") Finished(HwinfoSetup.NoPermission); else if (page == "removed") Removed(false);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
}
