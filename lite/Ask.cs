using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DataHUD;

/// A small question where the card opens, on the monitor that was clicked. Windows' own box comes up in the middle of the main screen, far from the click.
sealed class Ask : Form
{
    public bool Quiet; protected override bool ShowWithoutActivation => Quiet; // for pictures
    public Ask(string title, string words, string yes, float k)
    {
        const int W = 372; var l = Look.For(Look.AppsLight); Text = "DataHUD Lite"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; BackColor = l.Back; ForeColor = l.Ink;
        var font = Look.Type(12.5 * k); int wide = (int)((W - 36) * k), high = TextRenderer.MeasureText(words, font, new Size(wide, 9999), TextFormatFlags.WordBreak).Height + (int)(6 * k), y = (int)(44 * k) + high + (int)(10 * k);
        Controls.Add(new Label { Text = title, Font = Look.Type(15 * k, true), UseMnemonic = false, Bounds = new((int)(18 * k), (int)(14 * k), wide, (int)(26 * k)) }); Controls.Add(new Label { Text = words, Font = font, ForeColor = l.Dim, UseMnemonic = false, Bounds = new((int)(18 * k), (int)(44 * k), wide, high) });
        Button Do(string s, double x, bool main, DialogResult r) { var b = new Button { Text = s, DialogResult = r, Font = Look.Type(13 * k, main), FlatStyle = FlatStyle.Flat, BackColor = main ? Color.FromArgb(0x2F, 0x6F, 0xB2) : l.Tile, ForeColor = main ? Color.White : l.Ink, Bounds = new((int)(x * k), y, (int)(104 * k), (int)(34 * k)) }; b.FlatAppearance.BorderColor = main ? b.BackColor : l.Edge; Controls.Add(b); return b; }
        AcceptButton = Do(yes, 18, true, DialogResult.Yes); CancelButton = Do("Not Now", 132, false, DialogResult.No); ClientSize = new((int)(W * k), y + (int)(50 * k));
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); }

    /// where: the corner the card opens in. A question that came with a click by the numbers opens there, too.
    public static bool Yes(string title, string words, string yes, string where = "")
    {
        var at = Cursor.Position; var s = Screen.FromPoint(at); uint dpi = GetDpiForMonitor(MonitorFromPoint(at, 2), 0, out uint d, out _) == 0 ? d : 96; using var f = new Ask(title, words, yes, dpi / 96f); var a = s.WorkingArea;
        var (x, y) = Logic.Opens(where, (a.X, a.Y, a.Width, a.Height), (at.X, at.Y, 1, 1), f.Width, f.Height); f.Location = new((int)x, (int)y); return f.ShowDialog() == DialogResult.Yes;
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, int flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int kind, out uint x, out uint y);
}
