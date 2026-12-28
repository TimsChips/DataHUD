using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DataHUD;

/// The right-click menu, drawn to match the panel instead of the old grey Windows style.
public sealed class DarkMenu : ContextMenuStrip
{
    /// A line with a small picture, a character of Windows' own icon font, in front of it.
    public static ToolStripMenuItem Item(string text, string glyph = "", Action? go = null, string? right = null)
    {
        var m = new ToolStripMenuItem(text) { Tag = glyph, ShortcutKeyDisplayString = right }; if (go != null) m.Click += (_, _) => go(); return m;
    }
    /// A line that opens a menu of its own. With stay, ticking things there leaves it open.
    public static ToolStripMenuItem Sub(string text, string glyph = "", bool stay = false)
    {
        var m = Item(text, glyph); var d = (ToolStripDropDownMenu)m.DropDown; Dress(d, new Look()); d.ShowImageMargin = true;
        // Opens to the side that has room on this monitor. Windows Forms would run on into the next one. A third menu goes on the way the second went, or it would cover the first.
        m.DropDownOpening += (_, _) => { if (m.Owner is { } o) { var a = Screen.FromRectangle(o.Bounds).WorkingArea; int w = d.GetPreferredSize(Size.Empty).Width; bool left = o is ToolStripDropDown { OwnerItem: ToolStripDropDownItem { DropDownDirection: ToolStripDropDownDirection.Left } } && o.Bounds.Left - w >= a.Left; m.DropDownDirection = !left && o.Bounds.Right + w <= a.Right ? ToolStripDropDownDirection.Right : ToolStripDropDownDirection.Left; } };
        if (stay) d.Closing += (_, e) => e.Cancel = e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
        return m;
    }
    /// The name of the app at the top. It does nothing when clicked.
    public static ToolStripMenuItem Head(string text, string right) => new(text) { Tag = HeadMark, ShortcutKeyDisplayString = right, Enabled = false };
    const string HeadMark = "head";
    static bool IsHead(ToolStripItem i) => i.Tag as string == HeadMark;
    static readonly string Icons = new System.Drawing.Text.InstalledFontCollection().Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    static Color Of(string slot) { var c = Theme.Now[slot]; return Color.FromArgb(c.R, c.G, c.B); }
    static Color Back => Of("Card"); static Color Hover => Of("Raised"); static Color Rule => Of("Track"); static Color Ink => Of("Text"); static Color Dim => Of("Dim"); static Color Tick => Of("Accent");

    public DarkMenu()
    {
        Dress(this, new Look());
        Font = new Font("Segoe UI Variable Text", 9.75f);
        if (Font.Name != "Segoe UI Variable Text") Font = new Font("Segoe UI", 9.75f); // Windows 10
    }

    /// Windows closes a menu when the window it was opened from goes away. The numbers can: a monitor is unticked in that very menu, or a preview takes their place.
    /// So a small window that is never seen and always there stands in for them, as Windows' own icons by the clock do it.
    public static void Front()
    {
        if (_front == null) { _front = new NativeWindow(); _front.CreateHandle(new CreateParams { Caption = "DataHUD menu", Style = unchecked((int)0x80000000), ExStyle = 0x80 }); }
        SetForegroundWindow(_front.Handle);
    }
    static NativeWindow? _front; [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    /// Opens a menu at a point and keeps all of it on the monitor of that point, also right beside the next monitor.
    public static void ShowAt(ContextMenuStrip m, Point at)
    {
        void Settle(object? _, EventArgs e) => m.Location = Within(at, m.Size, Screen.FromPoint(at).WorkingArea);
        m.Opened += Settle; try { m.Show(Within(at, m.GetPreferredSize(Size.Empty), Screen.FromPoint(at).WorkingArea)); } finally { m.Opened -= Settle; }
    }
    /// Left of the point or above it when there is no room to the right or below.
    public static Point Within(Point at, Size s, Rectangle a) => new(
        Math.Max(a.Left, Math.Min(at.X + s.Width > a.Right ? at.X - s.Width : at.X, a.Right - s.Width)), Math.Max(a.Top, Math.Min(at.Y + s.Height > a.Bottom ? at.Y - s.Height : at.Y, a.Bottom - s.Height)));

    /// The same look for this menu and the ones that open from it.
    public static void Dress(ToolStripDropDown d, ToolStripRenderer look)
    {
        Steer.Watch(d); d.Renderer = look; d.Padding = new Padding(4, 6, 4, 6);
        d.ItemAdded += (_, e) => { if (e.Item is ToolStripMenuItem m) m.Padding = new Padding(4, 6, 8, 6); };
        d.Opening += (_, _) => { d.BackColor = Back; d.ForeColor = Ink; d.Items[0].Margin = new Padding(0, 6, 0, 0); d.Items[^1].Margin = new Padding(0, 0, 0, 6); };
        d.HandleCreated += (_, _) => { int round = 2; DwmSetWindowAttribute(d.Handle, 33, ref round, 4); }; // Windows 11 rounded corners
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    sealed class Look : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Back);
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using var p = new Pen(Rule); e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; double lit = Glow.Of(e.Item); if (lit > 0) Light(e, lit); if (!IsHead(e.Item)) Glyph(e.Graphics, e.Item, lit);
        }
        static void Glyph(Graphics g, ToolStripItem i, double lit)
        {
            if (i.Tag is not string { Length: 1 } s) return; float k = i.Height / 32f;
            using var f = new Font(Icons, 10.5f); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; var c = i is ToolStripMenuItem { Checked: true } ? Tick : Glow.Mix(Dim, Tick, lit); if (!i.Enabled) c = Rule;
            using var b = new SolidBrush(c); var z = g.MeasureString(s, f, 100, StringFormat.GenericTypographic); g.DrawString(s, f, b, 12 * k + (16 * k - z.Width) / 2, (i.Height - z.Height) / 2 + 0.5f * k, StringFormat.GenericTypographic);
        }
        static void Light(ToolStripItemRenderEventArgs e, double lit)
        {
            var r = new Rectangle(6, 2, Math.Min(e.Item.Width, e.ToolStrip!.Width - e.Item.Bounds.X) - 12, e.Item.Height - 4); int d = 12;
            using var g = new GraphicsPath();
            g.AddArc(r.X, r.Y, d, d, 180, 90); g.AddArc(r.Right - d, r.Y, d, d, 270, 90); g.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); g.AddArc(r.X, r.Bottom - d, d, d, 90, 90); g.CloseFigure();
            using var b = new SolidBrush(Glow.Mix(Back, Hover, lit)); e.Graphics.FillPath(b, g);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using var p = new Pen(Rule); int y = e.Item.Height / 2; e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y); }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool shortcut = e.Item is ToolStripMenuItem m && m.ShortcutKeyDisplayString is { Length: > 0 } k && e.Text == k;
            e.TextColor = shortcut ? Dim : e.Item.Enabled || IsHead(e.Item) ? Ink : Dim; if (IsHead(e.Item) && !shortcut) { var at = e.TextRectangle; at.X -= at.X > 14 ? at.X - 12 : 0; using var bold = new Font("Segoe UI Semibold", 10.5f); TextRenderer.DrawText(e.Graphics, e.Text, bold, new Point(at.X, (e.Item.Height - bold.Height) / 2), Ink); return; } var r = e.TextRectangle; r.X += shortcut ? -8 : 8; r.Y = 0; r.Height = e.Item.Height; e.TextFormat |= TextFormatFlags.VerticalCenter; e.TextRectangle = r; base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Dim; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            if (e.Item.Tag is string { Length: 1 }) return; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle; float u = r.Height / 16f, x = r.X + 7 * u, y = r.Y;
            using var p = new Pen(Tick, 1.9f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.DrawLines(p, new[] { new PointF(x + 3 * u, y + 8.5f * u), new PointF(x + 6.5f * u, y + 12 * u), new PointF(x + 13 * u, y + 4.5f * u) });
        }
    }
}
