using System.Linq;
using System.Runtime.InteropServices;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;

namespace DataHUD;

/// Quiet shortcuts to the place in Windows where something can be changed. DataHUD only opens it and changes nothing itself.
/// The right-click menu can switch all of them off.
public sealed partial class Panel
{
    sealed record WindowsPage(string Tip, string Open, string With = "");
    static readonly Dictionary<string, WindowsPage> Places = new()
    {
        ["Startup Apps"] = new("Opens Startup in Windows Settings, where you can switch them on and off.", "ms-settings:startupapps"),
        ["Windows Errors"] = new("Opens Event Viewer, with every detail.", "eventvwr.msc"), ["Services"] = new("Opens Windows' own Services window.", "services.msc"),
        ["Volumes"] = new("Opens Storage in Windows Settings, to see what takes up space.", "ms-settings:storagesense"), ["Adapter"] = new("Opens Network in Windows Settings.", "ms-settings:network-status"),
        ["Security"] = new("Opens Windows Security.", "windowsdefender:"), ["Firewall"] = new("Opens the firewall page of Windows Security.", "windowsdefender://network"), ["Antivirus"] = new("Opens the antivirus page of Windows Security.", "windowsdefender://threat"),
        ["Memory Integrity"] = new("Opens Device Security in Windows Security.", "windowsdefender://devicesecurity"), ["Power Plan"] = new("Opens Power Options.", "control.exe", "/name Microsoft.PowerOptions"), ["Fast Startup"] = new("Opens what the power button does, where Fast Startup is.", "control.exe", "/name Microsoft.PowerOptions /page pageGlobalSettings"),
        ["Page File"] = new("Opens Performance Options. The page file is under Advanced.", "SystemPropertiesPerformance.exe"), ["Disks"] = new("Opens Disks & Volumes in Windows Settings.", "ms-settings:disksandvolumes"), ["Data Usage"] = new("Opens Data Usage in Windows Settings.", "ms-settings:datausage"), ["Displays"] = new("Opens Display in Windows Settings.", "ms-settings:display"),
        ["Game Mode"] = new("Opens Game Mode in Windows Settings.", "ms-settings:gaming-gamemode"), ["GPU Scheduling"] = new("Opens Graphics in Windows Settings.", "ms-settings:display-advancedgraphics"), ["Restart Needed"] = new("Opens Windows Update in Windows Settings.", "ms-settings:windowsupdate")
    };

    readonly List<WeakReference<Button>> _links = new(); bool _linksOn = true;
    public bool LinksOn
    {
        get => _linksOn;
        set { _linksOn = value; _links.RemoveAll(w => !w.TryGetTarget(out _)); foreach (var w in _links) if (w.TryGetTarget(out var b)) b.Visibility = value ? Visibility.Visible : Visibility.Hidden; }
    }

    /// A small arrow for a row, or a word for the title row of a card.
    Button Link(string place, string? word = null) => Link(Places[place], word);
    Button Link(WindowsPage p, string? word = null, Action? open = null)
    {
        var b = new Button { Content = word ?? "\uE8A7", FontSize = word == null ? 10 : 11, Foreground = Dim, Background = System.Windows.Media.Brushes.Transparent, Padding = word == null ? new Thickness(5, 3, 5, 3) : new Thickness(7, 2, 7, 3), Margin = word == null ? new Thickness(4, -3, -6, -3) : new Thickness(8, -3, -7, -3), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = p.Tip, Visibility = _linksOn ? Visibility.Visible : Visibility.Hidden };
        if (word == null) b.FontFamily = _customize.FontFamily; System.Windows.Automation.AutomationProperties.SetName(b, p.Tip);
        b.MouseEnter += (_, _) => b.Background = Raised; b.MouseLeave += (_, _) => b.Background = System.Windows.Media.Brushes.Transparent; b.Click += (_, _) => { if (open != null) open(); else Go(p); }; _links.Add(new(b)); return b;
    }

    /// Opens Event Viewer on the errors of one service.
    static WindowsPage ErrorOf(string service) => new("Opens this error in Event Viewer.", "eventvwr.exe", WindowsFacts.Search(service) is { } find ? $"/c:System /f:\"{find}\"" : "/c:System");

    /// Opens Event Viewer on one kind of error, every time it happened.
    static void OpenError(WindowsFacts.Event e) => Go("eventvwr.exe", WindowsFacts.Search(e.Provider, e.Id) is { } find ? $"/c:System /f:\"{find}\"" : "/c:System");

    /// A small menu at the mouse. The panel stays open under it.
    public bool MenuOpen { get; private set; }
    /// Right-clicking an empty spot of the panel opens the same menu as the taskbar numbers.
    public static event Action<Panel>? MenuAsked;
    protected override void OnMouseRightButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e); if (e.Handled || e.OriginalSource is DependencyObject at && Inside<System.Windows.Controls.Primitives.TextBoxBase>(at)) return;
        e.Handled = true; MenuAsked?.Invoke(this);
    }
    static bool Inside<T>(DependencyObject? at) { while (at != null) { if (at is T) return true; at = at is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at); } return false; }
    /// Opens a menu that is used again, and keeps the panel open under it.
    public void Hold(System.Windows.Forms.ContextMenuStrip m)
    {
        MenuOpen = true; void Done(object? _, System.Windows.Forms.ToolStripDropDownClosedEventArgs e) { m.Closed -= Done; MenuOpen = false; if (IsVisible) Activate(); }
        m.Closed += Done; _menu = m; DarkMenu.ShowAt(m, _menuAt ?? System.Windows.Forms.Cursor.Position);
    }
    public void ShowMenu(params (string text, Action? run)[] items)
    {
        var m = new DarkMenu(); foreach (var (text, run) in items) m.Items.Add(new System.Windows.Forms.ToolStripMenuItem(text, null, (_, _) => run?.Invoke()) { Enabled = run != null });
        MenuOpen = true; m.Closed += (_, _) => { MenuOpen = false; Activate(); Dispatcher.BeginInvoke(m.Dispose, System.Windows.Threading.DispatcherPriority.Background); }; _menu = m; DarkMenu.ShowAt(m, _menuAt ?? System.Windows.Forms.Cursor.Position);
    }

    static System.Drawing.Point? _menuAt; static System.Windows.Forms.ContextMenuStrip? _menu;
    /// Developer check: opens the menus off the screen, clicks in them with window messages, and writes down what happened.
    void TryMenus(string file)
    {
        _menuAt = new(-9000, 0); var say = new List<string>();
        void Click(System.Windows.Forms.ToolStripItem i) { var d = i.Owner!; IntPtr at = (IntPtr)((i.Bounds.Y + i.Height / 2) << 16 | (i.Bounds.X + 40)); foreach (int m in new[] { 0x200, 0x201, 0x202 }) SendMessage(d.Handle, m, IntPtr.Zero, at); System.Windows.Forms.Application.DoEvents(); }
        System.Windows.Forms.ToolStripMenuItem In(System.Windows.Forms.ToolStripItemCollection c, string t) => c.OfType<System.Windows.Forms.ToolStripMenuItem>().First(x => x.Text!.StartsWith(t, StringComparison.Ordinal));
        _dot.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Right) { RoutedEvent = System.Windows.Input.Mouse.MouseUpEvent });
        say.Add($"right-click opened the menu: {_menu?.Visible}, panel held open: {MenuOpen}");
        var set = In(_menu!.Items, "Settings"); set.ShowDropDown(); System.Windows.Forms.Application.DoEvents(); var hot = In(set.DropDownItems, "Overheating"); bool was = hot.Checked; Click(hot);
        say.Add($"option changed: {hot.Checked != was}, menu still open: {set.DropDown.Visible && _menu.Visible}"); Click(hot); say.Add($"changed back: {hot.Checked == was}");
        var where2 = In(_menu.Items, "Where the Panel Opens"); where2.ShowDropDown(); System.Windows.Forms.Application.DoEvents(); foreach (var t in new[] { "Left", "By", "Right" }) { Click(In(where2.DropDownItems, t)); say.Add($"opens {t}: ticked {In(where2.DropDownItems, t).Checked}, page shows {_opens.Children.OfType<Button>().Single(b => b.Background == Theme.Button).Content}, saved as {Opens ?? "standard"}, list still open: {where2.DropDown.Visible}"); } where2.HideDropDown();
        var nums = In(_menu.Items, "Taskbar Settings"); nums.ShowDropDown(); System.Windows.Forms.Application.DoEvents();
        string Ticks() => string.Join(" | ", nums.DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().Where(i => i.Enabled).Select(i => (i.Checked ? "[x] " : "[ ] ") + i.Text)) + $"; strips shown {Application.Current.Windows.OfType<Strip>().Count(s => s.IsVisible)}";
        using (var b = new System.Drawing.Bitmap(nums.DropDown.Width, nums.DropDown.Height)) { nums.DropDown.DrawToBitmap(b, new(0, 0, b.Width, b.Height)); b.Save(file + ".png"); }
        var where = nums.DropDownItems.OfType<System.Windows.Forms.ToolStripItem>().TakeWhile(i => i is not System.Windows.Forms.ToolStripSeparator).Where(i => i.Enabled && i.Text != "Missing a Monitor?").ToList();
        say.Add("monitors: " + Ticks()); foreach (var i in where.Concat(where).Append(where[0]).Append(In(nums.DropDownItems, "Bring"))) { Click(i); say.Add($"clicked {i.Text}: {Ticks()}, menu still open: {nums.DropDown.Visible}"); }
        nums.HideDropDown();
        var win = In(_menu.Items, "Extra Windows"); win.ShowDropDown(); System.Windows.Forms.Application.DoEvents(); var only = In(win.DropDownItems, "Open Only"); Click(only); say.Add($"only in games ticked: {only.Checked}, list still open: {win.DropDown.Visible}"); int n = Every.Count(p => p.Own && p.IsVisible);
        Click(In(win.DropDownItems, "Heat")); var w = Every.Last(p => p.Own && p.IsVisible); say.Add($"window from the menu: {Every.Count(p => p.Own && p.IsVisible) - n}, {w.Title}, for games {w.InGames}, menu closed: {!_menu.Visible}");
        w._when.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); System.Windows.Forms.Application.DoEvents(); Click(_menu.Items[0]); say.Add($"changed in its header: for games {w.InGames}, {w._when.Content}");
        _pop.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); System.Windows.Forms.Application.DoEvents(); n = Every.Count(p => p.Own && p.IsVisible); Click(_menu.Items[1]); w = Every.Where(p => p.Own && p.IsVisible).Last(); say.Add($"window from the button: {Every.Count(p => p.Own && p.IsVisible) - n}, for games {w.InGames}, asks for its place: {w._placing.IsVisible}");
        _menuAt = null; System.IO.File.WriteAllLines(file, say);
    }
    /// Developer check: opens the menus beside every edge of every monitor and writes down whether they stay on it.
    void TryEdges(string file)
    {
        var say = new List<string>(); int bad = 0, n = 0; string Of(System.Drawing.Rectangle b) => string.Join("+", System.Windows.Forms.Screen.AllScreens.Where(s => s.Bounds.IntersectsWith(b)).Select(s => s.DeviceName[^1]));
        foreach (var s in System.Windows.Forms.Screen.AllScreens) foreach (int x in new[] { s.WorkingArea.Left + 3, s.WorkingArea.Left + s.WorkingArea.Width / 2, s.WorkingArea.Right - 120, s.WorkingArea.Right - 3 }) foreach (int y in new[] { s.WorkingArea.Top + 40, s.WorkingArea.Bottom - 5 })
        {
            _menuAt = new(x, y); string want = s.DeviceName[^1..]; ShowMenu((Always, null), (ForGames, null)); System.Windows.Forms.Application.DoEvents(); string now = Of(_menu!.Bounds); _menu.Close();
            using var plain = new DarkMenu(); plain.Items.Add(Always); plain.Items.Add(ForGames); plain.Show(_menuAt.Value); System.Windows.Forms.Application.DoEvents(); string old = Of(plain.Bounds); plain.Close();
            MenuAsked?.Invoke(this); System.Windows.Forms.Application.DoEvents(); var subs = new List<string> { Of(_menu.Bounds) };
            foreach (var i in _menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Where(i => i.HasDropDownItems))
            {
                i.ShowDropDown(); System.Windows.Forms.Application.DoEvents(); subs.Add(Of(i.DropDown.Bounds));
                foreach (var j in i.DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().Where(j => j.HasDropDownItems)) {
                    var up = i.DropDown; void Point() { var at = j.Bounds; SendMessage(up.Handle, 0x200, IntPtr.Zero, (IntPtr)((at.Y + at.Height / 2) << 16 | (at.X + 60))); } // as the mouse would, step by step
                    string shut = ""; System.Windows.Forms.ToolStripDropDownClosedEventHandler One(string n) => (_, e) => shut += $" {n} closed: {e.CloseReason};"; var h1 = One("menu"); var h2 = One("second"); var h3 = One("third"); _menu.Closed += h1; up.Closed += h2; j.DropDown.Closed += h3;
                    Point(); j.ShowDropDown(); var wait = Stopwatch.StartNew(); while (wait.ElapsedMilliseconds < 900) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(10); if (wait.ElapsedMilliseconds % 100 < 12) Point(); }
                    say.Add($"  pointed at {j.Text}: it opened {j.DropDown.Visible}, the one before is open {up.Visible}, the menu is open {_menu.Visible}; menu {_menu.Bounds}, {up.Bounds}, {j.DropDown.Bounds};{shut}"); _menu.Closed -= h1; up.Closed -= h2; j.DropDown.Closed -= h3; if (!j.DropDown.Visible || !up.Visible) bad++;
                    subs.Add(Of(j.DropDown.Bounds)); j.HideDropDown();
                }
                i.HideDropDown();
            }
            _menu.Close(); n++; bool ok = now == want && subs.All(x => x == want); if (!ok) bad++; say.Add($"{(ok ? "ok" : "BAD")} monitor {want} at {x},{y}: choice menu {now} (before the fix {old}), main menu and submenus {string.Join(" ", subs)}");
        }
        _menuAt = null; say.Add($"{n} places, {bad} wrong"); System.IO.File.WriteAllLines(file, say);
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    static void Go(WindowsPage p) => Go(p.Open, p.With);
    public static void Go(string open, string with = "")
    {
        try { Process.Start(new ProcessStartInfo(open, with) { UseShellExecute = true })?.Dispose(); } catch (Exception e) when (e is Win32Exception or InvalidOperationException) { } // taken out of Windows, or the question for permission was declined
    }
}
