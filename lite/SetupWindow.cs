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
    public SetupWindow(bool again, bool offerHeat, float k, bool starts = true)
    {
        var l = Look.For(Look.AppsLight); Text = "DataHUD Lite Setup"; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None; BackColor = l.Back; ForeColor = l.Ink; Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); ClientSize = new((int)(430 * k), (int)((offerHeat ? 292 : 234) * k));
        Label Words(string s, double px, double y, double h, bool strong = false, bool dim = false, double x = 24) { var t = new Label { Text = s, Font = Look.Type(px * k, strong), ForeColor = dim ? l.Dim : l.Ink, UseMnemonic = false, Bounds = new((int)(x * k), (int)(y * k), (int)((430 - 24 - x) * k), (int)(h * k)) }; Controls.Add(t); return t; }
        Words(again ? "Update DataHUD Lite" : "Install DataHUD Lite", 20, 18, 32, true); Words("Your PC's temperatures, load and ping on the Windows taskbar. Small, and light on memory.", 13, 54, 42, dim: true);
        CheckBox Tick(string s, bool on, double y) { var c = new CheckBox { Text = s, Checked = on, Font = Look.Type(13 * k), Bounds = new((int)(24 * k), (int)(y * k), (int)(380 * k), (int)(26 * k)), FlatStyle = FlatStyle.Standard }; Controls.Add(c); return c; }
        var start = Tick("Start with Windows", starts, 106); CheckBox? heat = null; if (offerHeat) { heat = Tick("Also Show CPU Temperature and FPS", false, 138); Words("Windows doesn't share these. A free program called HWiNFO64 reads them, and Windows asks you once for permission to install it. You can add it later.", 12, 165, 52, dim: true, x: 42); }
        Button Do(string s, double x, bool main, Action go) { var b = new Button { Text = s, Font = Look.Type(13 * k, main), FlatStyle = FlatStyle.Flat, BackColor = main ? Color.FromArgb(0x2F, 0x6F, 0xB2) : l.Tile, ForeColor = main ? Color.White : l.Ink, Bounds = new((int)(x * k), (int)((offerHeat ? 240 : 182) * k), (int)(96 * k), (int)(34 * k)) }; b.FlatAppearance.BorderColor = main ? b.BackColor : l.Edge; b.Click += (_, _) => go(); Controls.Add(b); return b; }
        CancelButton = Do("Cancel", 310, false, Close); AcceptButton = Do(again ? "Update" : "Install", 206, true, () => { Go = true; Start = start.Checked; Heat = heat?.Checked == true; Close(); });
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int dark = Look.AppsLight ? 0 : 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}
