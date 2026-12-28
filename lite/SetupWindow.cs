using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DataHUD;

/// The one page people see when they open the download.
sealed class SetupWindow : Form
{
    public bool Quiet; protected override bool ShowWithoutActivation => Quiet; // for pictures
    public bool Go, Start = true, Heat;
    public SetupWindow(bool again, bool offerHeat, float k, bool starts = true, bool swap = false, Installer? place = null)
    {
        int more = again || place == null ? 0 : 34; // room for the line that says where it goes
        var l = Look.For(Look.AppsLight); Text = "DataHUD Lite Setup"; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None; BackColor = l.Back; ForeColor = l.Ink; Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); ClientSize = new((int)(430 * k), (int)(((offerHeat ? 292 : 234) + more) * k));
        Label Words(string s, double px, double y, double h, bool strong = false, bool dim = false, double x = 24) { var t = new Label { Text = s, Font = Look.Type(px * k, strong), ForeColor = dim ? l.Dim : l.Ink, UseMnemonic = false, Bounds = new((int)(x * k), (int)(y * k), (int)((430 - 24 - x) * k), (int)(h * k)) }; Controls.Add(t); return t; }
        Words(swap ? "Switch to DataHUD Lite" : again ? "Update DataHUD Lite" : "Install DataHUD Lite", 20, 18, 32, true); Words(swap ? "Takes the place of the full DataHUD and removes it. Your settings and game history stay, so you can switch back." : "The small version: only the numbers on your taskbar and one card. No panel, tabs or game history.", 13, 54, 42, dim: true);
        CheckBox Tick(string s, bool on, double y) { var c = new CheckBox { Text = s, Checked = on, Font = Look.Type(13 * k), Bounds = new((int)(24 * k), (int)(y * k), (int)(380 * k), (int)(26 * k)), FlatStyle = FlatStyle.Standard }; Controls.Add(c); return c; }
        var start = Tick("Start with Windows", starts, 106); CheckBox? heat = null; if (offerHeat) { heat = Tick("Also Show CPU Temperature and FPS", false, 138); Words("Windows doesn't share these. A free program called HWiNFO64 reads them, and Windows asks you once for permission to install it. You can add it later.", 12, 165, 52, dim: true, x: 42); }
        Button Do(string s, double x, bool main, Action go) { var b = new Button { Text = s, Font = Look.Type(13 * k, main), FlatStyle = FlatStyle.Flat, BackColor = main ? Color.FromArgb(0x2F, 0x6F, 0xB2) : l.Tile, ForeColor = main ? Color.White : l.Ink, Bounds = new((int)(x * k), (int)(((offerHeat ? 240 : 182) + more) * k), (int)(96 * k), (int)(34 * k)) }; b.FlatAppearance.BorderColor = main ? b.BackColor : l.Edge; b.Click += (_, _) => go(); Controls.Add(b); return b; }
        if (!again && !swap)
        {
            var full = new LinkLabel { Text = "Get the Full DataHUD", Font = Look.Type(13 * k), LinkColor = Color.FromArgb(0x5A, 0xA9, 0xE6), ActiveLinkColor = l.Ink, LinkBehavior = LinkBehavior.HoverUnderline, TextAlign = ContentAlignment.MiddleLeft, Bounds = new((int)(24 * k), (int)(((offerHeat ? 240 : 182) + more) * k), (int)(176 * k), (int)(34 * k)) }; if (Look.AppsLight) full.LinkColor = Color.FromArgb(0x1F, 0x5F, 0xA0);
            full.LinkClicked += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.Full) { UseShellExecute = true }); Close(); } catch (System.ComponentModel.Win32Exception) { } }; Controls.Add(full);
        }
        if (more > 0)
        {
            var where = new LinkLabel { Font = Look.Type(12 * k), ForeColor = l.Dim, LinkColor = Look.AppsLight ? Color.FromArgb(0x1F, 0x5F, 0xA0) : Color.FromArgb(0x5A, 0xA9, 0xE6), ActiveLinkColor = l.Ink, LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false, AutoEllipsis = true, Bounds = new((int)(24 * k), (int)((offerHeat ? 222 : 138) * k), (int)(382 * k), (int)(38 * k)) }; Controls.Add(where);
            void Say(string? wrong) { string at = wrong ?? "Goes into " + place!.Folder; where.Text = at + "  Change"; where.LinkArea = new(at.Length + 2, 6); }
            where.LinkClicked += (_, _) => { if (FolderPicker.Ask(Handle, "Where should DataHUD Lite go?") is { } to) Say(place!.GoTo(to)); }; Say(null);
        }
        CancelButton = Do("Cancel", 310, false, Close); AcceptButton = Do(swap ? "Switch" : again ? "Update" : "Install", 206, true, () => { Go = true; Start = start.Checked; Heat = heat?.Checked == true; Close(); });
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int dark = Look.AppsLight ? 0 : 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}

/// Windows' normal window for picking a folder. The one .NET Framework brings is a small tree from the nineties.
static class FolderPicker
{
    public static string? Ask(IntPtr owner, string title)
    {
        var d = (IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")));
        try
        {
            d.SetOptions(0x20 | 0x40 | 0x800); d.SetTitle(title); // folders only, real ones, that exist
            if (d.Show(owner) != 0) return null; d.GetResult(out var item); item.GetDisplayName(0x80058000, out var name); return name;
        }
        catch (COMException) { return null; }
        finally { Marshal.ReleaseComObject(d); }
    }
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner); void SetFileTypes(uint n, IntPtr types); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr e, out uint cookie); void Unadvise(uint cookie);
        void SetOptions(uint o); void GetOptions(out uint o); void SetDefaultFolder(IntPtr i); void SetFolder(IntPtr i); void GetFolder(out IntPtr i); void GetCurrentSelection(out IntPtr i);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string s); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string s); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string s); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string s); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetResult(out IShellItem item);
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(IntPtr c, ref Guid h, ref Guid i, out IntPtr p); void GetParent(out IShellItem i); void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
}
