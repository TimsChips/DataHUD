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
    /// Runs after the window is gone, as the last thing the program does.
    public Action? CleanUp;
    bool _first; // nothing of DataHUD was here before, so its last page offers the tour
    readonly bool _fresh = !Hwinfo.Installed; // HWiNFO64 wasn't there when Setup opened
    readonly System.Windows.Threading.DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(2) };
    bool _busy; System.Threading.Tasks.Task<Updates.Found>? _newest; // looked up while the first page shows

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
        Closed += (_, _) => _look.Stop(); _look.Tick += (_, _) => { if (Hwinfo.Installed) Found(); };
        if (stopped != null) { ShowActivated = false; Stopped(stopped); } else if (uninstall) AskRemove(); else Welcome();
    }

    static BitmapSource Picture()
    {
        using var b = TrayIcon.Draw(96, System.Drawing.Color.FromArgb(108, 203, 127), false, true); var h = b.GetHicon();
        try { var s = Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze(); return s; } finally { DestroyIcon(h); }
    }

    void Page(string title, string under) { _look.Stop(); _title.Text = title; _under.Text = under; _body.Children.Clear(); _buttons.Children.Clear(); }

    Button Add(string text, Action go, bool main = false)
    {
        var b = Panel.SmallButton(text); b.FontSize = 13; b.Padding = new Thickness(18, 7, 18, 8); b.Margin = new Thickness(8, 0, 0, 0); b.IsDefault = main;
        if (main) b.Background = Theme.Button;
        b.Click += (_, _) => go(); _buttons.Children.Add(b); return b;
    }

    static Border Card(params UIElement[] rows)
    {
        var p = new StackPanel(); foreach (var r in rows) p.Children.Add(r);
        return new Rounded { Background = Panel.CardBack, Padding = new Thickness(16, 6, 16, 12), Child = p };
    }

    static (UIElement row, TextBlock mark) Row(string mark, string name, string about)
    {
        var m = new TextBlock { Text = mark, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Foreground = Theme.Accent, Width = 28, Margin = new Thickness(0, 3, 0, 0) };
        var a = Panel.T(about, 12, Panel.Dim); a.TextWrapping = TextWrapping.Wrap; a.Margin = new Thickness(0, 1, 0, 0);
        var d = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(m, Dock.Left); d.Children.Add(m); d.Children.Add(new StackPanel { Children = { Panel.T(name, 13.5, Panel.Text, true), a } });
        return (d, m);
    }

    static TextBlock Note(string text) { var t = Panel.T(text, 12, Panel.Dim); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(2, 12, 2, 0); return t; }

    static void Open(string what) => Panel.Go(what);

    // ---- install ----

    const string Chart = "\uE9D9", Chip = "\uE950", Quiet = "\uE708", Check = "\uE73E", Wait = "\uE823", Cross = "\uE711";

    void Welcome()
    {
        bool again = _it.Installed, have = Hwinfo.Installed, ready = have && HwinfoSetup.Ready();
        _first = !again && !_it.Lite.Installed && !File.Exists(Path.Combine(_data, "settings.json")); if (have) _newest = Updates.Check();
        Page(again ? "Update DataHUD" : "Install DataHUD", again ? "Your settings and game history stay as they are." : "CPU and GPU temperature, FPS and more, right on your taskbar.");
        _body.Children.Add(Card(
            Row(Chart, "DataHUD", again ? "Replaces the copy you have with this one." : "Installed just for you, no administrator rights needed. It starts with Windows.").row,
            SensorSetup.Here ? Row(Chip, "DataHUD Sensors", "Already installed, so it's left alone.").row : !have ? Row(Chip, "CPU Temperature and FPS", "Windows doesn't share these. Setup offers to turn them on after this step.").row : Row(Chip, "HWiNFO64", ready ? "Already installed and set up, so it's left alone." : have ? "Already installed. Setup turns on sharing, so DataHUD can read your sensors, and starts it minimized. Windows will ask for permission." : "A free app from another maker that reads your sensors. Setup offers to install it after this step.").row,
            Row(Quiet, "Runs in the Background", have && !SensorSetup.Here ? "HWiNFO64 needs to stay running, but you'll only see a small icon by the clock." : Little).row));
        if (_it.Lite.Installed) _body.Children.Add(Note("DataHUD takes the place of DataHUD Lite. Its settings stay, and you can switch back from the menu."));
        if (!again) _body.Children.Add(Where());
        Add("Cancel", Close).IsCancel = true; Add(again ? "Update" : "Install", () => _ = Install(have, ready), true);
    }

    /// True for someone who has nothing yet and for someone with DataHUD Sensors. What a later page installs, it says itself.
    static string Little => "It reads your PC and changes very little on it. You can remove DataHUD anytime in Windows Settings, Installed Apps." + (SensorSetup.Here ? " PawnIO, the driver its sensors read with, then stays, because other programs may use it." : "");

    /// Where it goes, small, with a link to pick another folder. Most people never need it.
    UIElement Where()
    {
        var t = Note(""); var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Change")) { Foreground = Theme.Accent, Focusable = false };
        void Say(string? wrong) { t.Inlines.Clear(); t.Inlines.Add($"Goes into {_it.Folder}  "); t.Inlines.Add(link); if (wrong != null) { t.Inlines.Add(new System.Windows.Documents.LineBreak()); t.Inlines.Add(new System.Windows.Documents.Run(wrong) { Foreground = Panel.Colors[Level.Warn] }); } }
        link.Click += (_, _) =>
        {
            string from = _it.Folder; while (!Directory.Exists(from) && Path.GetDirectoryName(from) is { } up) from = up;
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Where should DataHUD go?", InitialDirectory = from }; if (d.ShowDialog(this) == true) Say(_it.GoTo(d.FolderName));
        };
        Say(null); return t;
    }

    async Task Install(bool have, bool ready)
    {
        _busy = true; var (stats, _) = Working(ready || SensorSetup.Here ? "Already set up" : have ? "Setting it up comes next" : "Turning them on comes next", ready || SensorSetup.Here, have && !SensorSetup.Here ? "HWiNFO64" : "CPU Temperature and FPS");
        try { await Task.Run(() => _it.Install(true)); }
        catch (Exception e) { _busy = false; Problem("DataHUD wasn't Installed", e is IOException or UnauthorizedAccessException ? "A file couldn't be copied: " + e.Message : e.Message); return; }
        stats.Text = Check; stats.Foreground = Panel.Colors[Level.Good]; _busy = false;
        Process.Start(new ProcessStartInfo(_it.Exe) { UseShellExecute = true, WorkingDirectory = _it.Folder })?.Dispose(); Activate();
        if (have && _newest != null && await Task.WhenAny(_newest, Task.Delay(8000)) == _newest && _newest.Result is { Newest: { } n } f && Logic.FarBehind(f.Have, n)) { Old(f.Have!, n, ready); return; }
        if (ready || SensorSetup.Here) Finished(HwinfoSetup.Done); else if (have) await SetUp(); else Offer();
    }

    /// Turns on sharing and starts HWiNFO64 with Windows. Windows asks for permission first.
    async Task SetUp()
    {
        if (Hwinfo.Find() == null) { Offer(); return; }
        _busy = true; var (stats, _) = Working("Turning on sharing", false); stats.Text = Check; stats.Foreground = Panel.Colors[Level.Good];
        int code = await HwinfoSetup.Ask(_fresh);
        _busy = false; Activate(); Finished(code);
    }

    /// The normal way for someone new: DataHUD's own helper. Only after a click on its button.
    void OfferSensors(string? wrong = null)
    {
        Page(wrong == null ? "One More Step" : "That Didn't Work", wrong ?? "DataHUD is installed. Now turn on CPU temperature and FPS.");
        _body.Children.Add(Card(Row(Chip, "DataHUD Sensors", "A small helper that reads CPU temperature, power and FPS. It is new and has been tried on few PCs. Setup checks that it's really from DataHUD.").row,
            Row(Quiet, "Only While You Use DataHUD", "It has no window, doesn't use the internet and stops when DataHUD closes.").row,
            Row("\uE8D7", "Choose Yes Once", "Windows asks for permission to install it, and PawnIO, the driver it reads with. That adds a Windows service and the driver. If you remove DataHUD later, the driver stays.").row));
        Add("Later", Close); Add("Use HWiNFO64 Instead", () => Offer()); Add("Turn On", () => _ = GetSensors(), true);
    }
    async Task GetSensors()
    {
        _busy = true; var (stats, _) = Working("Downloading and installing", false, "CPU Temperature and FPS"); stats.Text = Check; stats.Foreground = Panel.Colors[Level.Good];
        var (zip, sha, wrong) = await SelfUpdate.Sensors(); int code = wrong == null ? await SensorSetup.Ask("install", zip, sha) : SensorSetup.Failed; SelfUpdate.Tidy(); _busy = false; Activate();
        if (code == SensorSetup.Done) Finished(HwinfoSetup.Done); else OfferSensors(wrong ?? (code == SensorSetup.NoPermission ? "Windows needs your permission first. Try again and choose Yes when it asks." : code == SensorSetup.NoDriver ? "The driver it needs couldn't be installed. Restart the PC and try again." : "Nothing was changed. You can try again, or use HWiNFO64."));
    }

    /// HWiNFO64 isn't there yet. Setup installs it only after a click on its own button.
    void Offer(string? wrong = null)
    {
        Page(wrong == null ? "One More Step" : "HWiNFO64 wasn't Installed", wrong ?? (Hwinfo.Find() != null ? "DataHUD is installed. Only a leftover of HWiNFO64 is on this PC, from when it was uninstalled. Installing it again puts that right." : "DataHUD is installed. CPU temperature, FPS and most sensors come from HWiNFO64, a free app from another maker."));
        _body.Children.Add(Card(Row("\uE896", "Install HWiNFO64", "Windows' own installer (winget) gets the newest version from its maker and checks that it's genuine.").row,
            Row(Chip, "Then It Stays Out of the Way", "It shares its readings with DataHUD and starts with Windows, minimized. You only see its icon by the clock.").row,
            Row("\uE8D7", "Choose Yes Once", "Windows asks for permission to install it and set it up.").row));
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Its license")) { Foreground = Theme.Accent, Focusable = false }; link.Click += (_, _) => Open("https://www.hwinfo.com/files/license.pdf");
        var t = Note("HWiNFO64 is free for personal use. "); t.Inlines.Add(link); t.Inlines.Add(" applies when you install it. ");
        var self = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Get it yourself")) { Foreground = Theme.Accent, Focusable = false }; self.Click += (_, _) => Guide(); t.Inlines.Add(self); _body.Children.Add(t);
        Add("Later", Close); if (SensorSetup.ReadsThisCpu) Add("Try Without It", () => OfferSensors()); Add("Install HWiNFO64", () => _ = GetHwinfo(), true); _look.Start();
    }

    /// A copy from years ago was on this PC already.
    void Old(string have, string newest, bool ready)
    {
        Page("Your HWiNFO64 is Very Old", $"DataHUD is installed. It reads your sensors through HWiNFO64, and this PC has {Logic.Short(have)}. The newest is {newest}.");
        _body.Children.Add(Card(Row("\uE896", "Update HWiNFO64", "Old versions miss sensors of newer hardware. Windows' own installer (winget) puts the newest one in its place.").row,
            Row(Chip, "Then It Stays Out of the Way", "It shares its readings with DataHUD and starts with Windows, minimized. You only see its icon by the clock.").row,
            Row("\uE8D7", "Choose Yes Once", "Windows asks for permission to install it and set it up.").row));
        Add("Keep the Old One", () => { if (ready) Finished(HwinfoSetup.Done); else _ = SetUp(); }); Add("Update HWiNFO64", () => _ = GetHwinfo(), true);
    }

    async Task GetHwinfo()
    {
        _busy = true; var (stats, _) = Working("Downloading, installing and setting it up", false); stats.Text = Check; stats.Foreground = Panel.Colors[Level.Good];
        var (got, code) = await HwinfoSetup.Get(); _busy = false; Activate();
        if (got == true) Finished(code); else if (got == null) Guide(); else Offer(code == HwinfoSetup.NoPermission ? "Windows needs your permission first. Try again and choose Yes when it asks." : "It was stopped, or the download didn't finish. Try again, or get it yourself from its maker's page.");
    }

    /// Getting it by hand: opens the maker's page and waits.
    void Guide()
    {
        Page("Get HWiNFO64 Yourself", "It comes from its maker's page. DataHUD is already installed.");
        _body.Children.Add(Card(Row("\uE896", "Download It", "Choose Open Download Page, then the installer, not the portable version.").row,
            Row("\uE7B8", "Install It", "Open the file you downloaded and keep the choices it suggests.").row,
            Row("\uE72C", "Come Back Here", "Setup notices when it's installed and does the rest.").row));
        Add("Later", Close); Add("Open Download Page", () => Open(Hwinfo.Page), true); _look.Start();
    }

    void Found()
    {
        Page("HWiNFO64 is Installed", "One click left. Let its own installer finish first if it's still open.");
        _body.Children.Add(Card(Row(Chip, "Finish Setup", "Turns on sharing, so DataHUD can read your sensors, and starts HWiNFO64 with Windows, minimized. Windows will ask for permission.").row));
        Add("Later", Close); Add("Finish Setup", () => _ = SetUp(), true);
    }

    (TextBlock, TextBlock) Working(string hwinfo, bool ready, string name = "HWiNFO64")
    {
        Page("Installing…", ready || hwinfo.EndsWith("next", StringComparison.Ordinal) ? "This takes a few seconds." : hwinfo.StartsWith("Downloading", StringComparison.Ordinal) ? "Choose Yes when Windows asks for permission. This can take a minute or two." : "Choose Yes when Windows asks for permission.");
        var a = Row(Wait, "DataHUD", "Copying the program"); var b = Row(ready ? Check : Wait, name, hwinfo);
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
            _body.Children.Add(Card(Row("\uE8B0", "Click the Numbers", "They're on your taskbar, next to the clock. Clicking them opens the full panel.").row, Row("\uE713", "Right-Click for Options", "Hide the numbers, or open Settings for everything else.").row,
                SensorSetup.Here ? Row(Chip, "Nothing Else to Do", "CPU temperature and FPS show up in a few seconds.").row : Row(Chip, "Leave HWiNFO64 Running", "It sits by the clock and reads your sensors for DataHUD. You never need to open it.").row));
            CheckBox Tick(string text, bool on, double above) => new() { Content = Panel.T(text, 13, Panel.Text), IsChecked = on, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(2, above, 0, 0), Cursor = System.Windows.Input.Cursors.Hand };
            var button = Tick("Show an icon on the taskbar, like other apps have", Settings.Load(System.IO.Path.Combine(_data, "settings.json")).TaskbarApp, 12); button.ToolTip = "Click it to open or close DataHUD. To change it later, right-click the numbers and choose Settings, App.";
            button.Click += (_, _) => _it.AskIcon(button.IsChecked == true); _body.Children.Add(button);
            var icon = Tick("Put a shortcut on my desktop", _it.Desktop, 8); icon.Click += (_, _) => _it.Desktop = icon.IsChecked == true; _body.Children.Add(icon); _body.Children.Add(Calm());
            if (_first) { Button go = null!; go = Add("Take a Quick Tour", async () => { go.IsEnabled = false; await TourCall.Ask(); Close(); }); go.ToolTip = "Three short steps on your own taskbar. You can undo everything."; }
            Add("Done", Close, true); return;
        }
        Page("Almost There", "DataHUD is installed, but HWiNFO64 isn't set up. CPU temperature and FPS stay blank until it is.");
        _body.Children.Add(Card(Row(Cross, "HWiNFO64", code switch
        {
            HwinfoSetup.NoPermission => "Windows needs your permission to set it up. Choose Yes when it asks.",
            HwinfoSetup.NotInstalled => "It isn't installed yet.", _ => "Something went wrong while setting it up."
        }).row));
        Add("Later", Close); Add("Try Again", () => _ = SetUp(), true);
    }

    /// What someone wants to know who got this from a friend. Each line has to be strictly true.
    static UIElement Calm()
    {
        var all = new StackPanel { Margin = new Thickness(2, 14, 0, 0) };
        foreach (string line in new[] { "It reads your PC's sensors and never changes your games.", "No results are sent unless you say yes.", "Remove DataHUD anytime in Windows Settings, Installed Apps." })
        {
            var mark = new TextBlock { Text = Check, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Foreground = Panel.Colors[Level.Good], Width = 22, Margin = new Thickness(1, 3, 0, 0) };
            all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3), Children = { mark, Panel.T(line, 12, Panel.Dim) } });
        }
        return all;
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
        _body.Children.Add(also); bool helper = SensorSetup.Here && !_it.Lite.Installed; // Lite uses it too
        var part = new CheckBox { Content = Panel.T("Also remove DataHUD Sensors (Windows asks for permission)", 13, Panel.Text), IsChecked = true, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 8, 0, 0), Cursor = System.Windows.Input.Cursors.Hand }; if (helper) _body.Children.Add(part);
        var said = Note(helper ? "The driver it reads with, PawnIO, stays, because other programs may use it. You can remove it in Windows Settings under Installed Apps." : "HWiNFO64 is a separate app and stays installed. You can remove it in Windows Settings under Installed Apps."); _body.Children.Add(said);
        Add("Cancel", Close).IsCancel = true;
        Button go = null!; go = Add("Uninstall", async () =>
        {
            if (helper && part.IsChecked == true && !_it.Tested)
            {
                _busy = true; go.IsEnabled = false; int code = await SensorSetup.Ask("remove"); _busy = false; go.IsEnabled = true;
                if (code != SensorSetup.Done) { said.Text = code == SensorSetup.NoPermission ? "Windows needs your permission to remove DataHUD Sensors. Try again and choose Yes, or untick it to leave it here. It never runs without DataHUD." : "DataHUD Sensors couldn't be removed. Restart the PC and try again, or untick it to leave it here. It never runs without DataHUD."; return; }
            }
            try { _it.Uninstall(also.IsChecked == true ? _data : null); } catch (Exception e) { Problem("DataHUD wasn't Removed", e.Message); return; }
            Removed(also.IsChecked == true); CleanUp = _it.RemoveSelf;
        }); go.Background = Theme.Danger;
    }

    void Removed(bool data)
    {
        Page("DataHUD was Removed", data ? "Your settings and game history are in the Recycle Bin." : "Your settings and game history are still in Documents, in the " + System.IO.Path.GetFileName(_data) + " folder.");
        if (Hwinfo.Find() != null) _body.Children.Add(Note("If you don't need HWiNFO64 anymore, close it first, then uninstall it in Windows Settings."));
        Add("Open Installed Apps", () => Open("ms-settings:appsfeatures")); Add("Done", Close, true);
    }

    // ---- developer check ----

    public void Show(string page)
    {
        if (page == "old") Old("6.40-4330", "8.70", false); else if (page == "busy") Working("Turning on sharing", false); else if (page == "offer") Offer(); else if (page == "sensors") OfferSensors(); else if (page == "turning") Working("Downloading and installing", false, "CPU Temperature and FPS"); else if (page == "nothing") Offer("It was stopped, or the download didn't finish. Try again, or get it yourself from its maker's page."); else if (page == "getting") Working("Downloading, installing and setting it up", false); else if (page == "guide") Guide(); else if (page == "found") Found(); else if (page == "done") Finished(0); else if (page == "problem") Finished(HwinfoSetup.NoPermission); else if (page == "removed") Removed(false);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
}
