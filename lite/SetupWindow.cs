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
    public SetupWindow(bool again, bool offerHeat, float k, bool starts = true, bool swap = false)
    {
        var l = Look.For(Look.AppsLight); Text = "DataHUD Lite Setup"; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None; BackColor = l.Back; ForeColor = l.Ink; Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); ClientSize = new((int)(430 * k), (int)((offerHeat ? 292 : 234) * k));
        Label Words(string s, double px, double y, double h, bool strong = false, bool dim = false, double x = 24) { var t = new Label { Text = s, Font = Look.Type(px * k, strong), ForeColor = dim ? l.Dim : l.Ink, UseMnemonic = false, Bounds = new((int)(x * k), (int)(y * k), (int)((430 - 24 - x) * k), (int)(h * k)) }; Controls.Add(t); return t; }
        Words(swap ? "Switch to DataHUD Lite" : again ? "Update DataHUD Lite" : "Install DataHUD Lite", 20, 18, 32, true); Words(swap ? "Takes the place of the full DataHUD and removes it. Your settings and game history stay, so you can switch back." : "The small version: only the numbers on your taskbar and one card. No panel, tabs or game history.", 13, 54, 42, dim: true);
        CheckBox Tick(string s, bool on, double y) { var c = new CheckBox { Text = s, Checked = on, Font = Look.Type(13 * k), Bounds = new((int)(24 * k), (int)(y * k), (int)(380 * k), (int)(26 * k)), FlatStyle = FlatStyle.Standard }; Controls.Add(c); return c; }
        var start = Tick("Start with Windows", starts, 106); CheckBox? heat = null; if (offerHeat) { heat = Tick("Also Show CPU Temperature and FPS", false, 138); Words("Windows doesn't share these. A free program called HWiNFO64 reads them, and Windows asks you once for permission to install it. You can add it later.", 12, 165, 52, dim: true, x: 42); }
        Button Do(string s, double x, bool main, Action go) { var b = new Button { Text = s, Font = Look.Type(13 * k, main), FlatStyle = FlatStyle.Flat, BackColor = main ? Color.FromArgb(0x2F, 0x6F, 0xB2) : l.Tile, ForeColor = main ? Color.White : l.Ink, Bounds = new((int)(x * k), (int)((offerHeat ? 240 : 182) * k), (int)(96 * k), (int)(34 * k)) }; b.FlatAppearance.BorderColor = main ? b.BackColor : l.Edge; b.Click += (_, _) => go(); Controls.Add(b); return b; }
        if (!again && !swap)
        {
            var full = new LinkLabel { Text = "Get the Full DataHUD", Font = Look.Type(13 * k), LinkColor = Color.FromArgb(0x5A, 0xA9, 0xE6), ActiveLinkColor = l.Ink, LinkBehavior = LinkBehavior.HoverUnderline, TextAlign = ContentAlignment.MiddleLeft, Bounds = new((int)(24 * k), (int)((offerHeat ? 240 : 182) * k), (int)(176 * k), (int)(34 * k)) }; if (Look.AppsLight) full.LinkColor = Color.FromArgb(0x1F, 0x5F, 0xA0);
            full.LinkClicked += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Updater.Full) { UseShellExecute = true }); Close(); } catch (System.ComponentModel.Win32Exception) { } }; Controls.Add(full);
        }
        CancelButton = Do("Cancel", 310, false, Close); AcceptButton = Do(swap ? "Switch" : again ? "Update" : "Install", 206, true, () => { Go = true; Start = start.Checked; Heat = heat?.Checked == true; Close(); });
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int dark = Look.AppsLight ? 0 : 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}
