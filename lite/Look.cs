using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DataHUD;

/// Colors, fonts and small drawing helpers, the same looks as the full DataHUD.
sealed class Look
{
    public readonly bool Light; public readonly Color Back, Tile, Edge, Ink, Dim, Lit;
    public static readonly Color Cpu = C("#F2A05C"), Gpu = C("#62B5E5"), Ram = C("#B79DF2"), Net = C("#6CCB7F"), Fps = C("#F28FB1");
    Look(bool light)
    {
        Light = light; (Back, Tile, Edge, Ink, Dim, Lit) = light ? (C("#F3F2F0"), C("#FFFFFF"), C("#DAD8D4"), C("#1B1B1B"), C("#66635E"), C("#E6E4E0")) : (C("#21201E"), C("#2D2C2A"), C("#403E3B"), C("#FFFFFF"), C("#A9A6A0"), C("#3B3A37"));
    }
    static Color C(string s) => ColorTranslator.FromHtml(s);
    static readonly Look OnDark = new(false), OnLight = new(true);
    public static Look For(bool light) => light ? OnLight : OnDark;
    /// Light or Dark, chosen in the menu. Empty follows Windows. The numbers always match the taskbar they lie on.
    public static string Theme = "";
    public static bool AppsLight => Theme == "" ? Setting("AppsUseLightTheme") : Theme == "Light"; public static bool TaskbarLight => Setting("SystemUsesLightTheme");
    static bool Setting(string n) => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", n, 0) is 1;

    public static Color Of(Level l, bool light) => C(WarnColors.Of(l, light));

    /// The dot, in the shape that goes with its color.
    public static void Sign(Graphics g, Level l, bool light, float x, float y, float d)
    {
        using var b = new SolidBrush(Of(l, light)); if (WarnColors.Corners(l) is not { } c) { g.FillEllipse(b, x, y, d, d); return; }
        var p = Array.ConvertAll(c, q => new PointF(x + (float)q.X * d, y + (float)q.Y * d)); using var soft = new Pen(b, (float)WarnColors.Pen(l) * d) { LineJoin = LineJoin.Round }; g.FillPolygon(b, p); g.DrawPolygon(soft, p);
    }

    static readonly Dictionary<(float, bool), Font> Fonts = new();
    static readonly string Family = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI", Strong = Has("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold" : "Segoe UI Semibold";
    static bool Has(string name) { using var f = new Font(name, 10); return f.Name == name; }
    public static Font Type(double px, bool strong = false)
    {
        float s = (float)Math.Round(px * 2) / 2; if (Fonts.TryGetValue((s, strong), out var f)) return f;
        if (Fonts.Count > 60) { foreach (var x in Fonts.Values) x.Dispose(); Fonts.Clear(); } // monitors with many scales
        return Fonts[(s, strong)] = new Font(strong ? Strong : Family, s, GraphicsUnit.Pixel);
    }
    static readonly StringFormat Tight = Make(); static StringFormat Make() { var f = (StringFormat)StringFormat.GenericTypographic.Clone(); f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap; return f; }
    public static float Wide(Graphics g, string s, Font f) => g.MeasureString(s, f, PointF.Empty, Tight).Width;
    /// at: 0 starts at x, 0.5 centers on it, 1 ends there.
    public static float Say(Graphics g, string s, Font f, Color c, double x, double y, double at = 0) { float w = Wide(g, s, f); using var b = new SolidBrush(c); g.DrawString(s, f, b, (float)(x - w * at), (float)y, Tight); return w; }

    public static GraphicsPath Round(RectangleF r, float d)
    {
        var p = new GraphicsPath(); d = Math.Min(d, Math.Min(r.Width, r.Height)); p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static void Fill(Graphics g, RectangleF r, float round, Color c) { using var p = Round(r, round * 2); using var b = new SolidBrush(c); g.FillPath(b, p); }
}

/// The right-click menu in the same dark or light look.
sealed class MenuLook : ToolStripProfessionalRenderer
{
    readonly Look _l;
    public MenuLook(Look l) : base(new Table(l)) { _l = l; RoundedEdges = false; }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        double lit = Glow.Of(e.Item); if (lit <= 0) return; float k = e.Item.Height / 28f; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Look.Fill(e.Graphics, new(4 * k, 1.5f * k, Math.Min(e.Item.Width, e.ToolStrip.Width - e.Item.Bounds.X) - 8 * k, e.Item.Height - 3 * k), 5 * k, Glow.Mix(_l.Tile, _l.Lit, lit));
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? _l.Ink : _l.Dim; var r = e.TextRectangle; e.TextRectangle = new(r.X, 0, r.Width, e.Item.Height); e.TextFormat |= TextFormatFlags.VerticalCenter; base.OnRenderItemText(e); }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = _l.Dim; base.OnRenderArrow(e); }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle; float k = r.Width / 16f; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using var p = new Pen(_l.Ink, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        e.Graphics.DrawLines(p, new[] { new PointF(r.X + 3 * k, r.Y + 8.5f * k), new PointF(r.X + 6.5f * k, r.Y + 12 * k), new PointF(r.X + 13 * k, r.Y + 4.5f * k) });
    }
    sealed class Table : ProfessionalColorTable
    {
        readonly Look _l; public Table(Look l) { _l = l; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => _l.Tile; public override Color ImageMarginGradientBegin => _l.Tile; public override Color ImageMarginGradientMiddle => _l.Tile; public override Color ImageMarginGradientEnd => _l.Tile;
        public override Color MenuBorder => _l.Edge; public override Color MenuItemBorder => _l.Lit; public override Color MenuItemSelected => _l.Lit; public override Color MenuItemSelectedGradientBegin => _l.Lit; public override Color MenuItemSelectedGradientEnd => _l.Lit;
        public override Color SeparatorDark => _l.Edge; public override Color SeparatorLight => _l.Tile;
    }
}
