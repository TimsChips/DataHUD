using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DataHUD;

/// (On top through its style, because the TopMost property would pull focus out of a game.)
/// What a click on the numbers opens: one small card with everything on it and the last five minutes as lines.
sealed class Card : Form
{
    public const int Minutes = 5; Look _l = Look.For(false); float _k = 1; Sample _s = new(); Verdict _v = new(Level.Good, "Starting Up", "Collecting the first readings."); IReadOnlyList<Sample> _h = new List<Sample>();
    public bool Sharing, Working; public string Offer = "", Update_ = "", Note = ""; int _over = -1; readonly List<(RectangleF At, Action Do)> _buttons = new();
    public event Action? Heat, Newer; public DateTime HiddenAt;
    public Card() { Text = "DataHUD Lite"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; KeyPreview = true; }
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80 | 0x8; c.ClassStyle |= 0x20000; return c; } }
    bool _focus = true; protected override bool ShowWithoutActivation => !_focus;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Close_(); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close_(); base.OnKeyDown(e); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Close_(); } base.OnFormClosing(e); }
    public void Close_() { if (!Visible) return; Hide(); HiddenAt = DateTime.Now; }

    public void Fill(Sample s, Verdict v, IReadOnlyList<Sample> history) { _s = s; _v = v; _h = history; if (Visible) { Fit(); Invalidate(); } }

    /// Where it opens, see Logic.Opens.
    public string Opens = ""; IntPtr _bar; Rectangle _strip;
    public void Open(IntPtr bar, Rectangle strip, bool focus)
    {
        _bar = bar; _strip = strip; _focus = focus; _l = Look.For(Look.AppsLight); BackColor = _l.Back; _k = GetDpiForWindow(bar) is > 0 and var d ? d / 96f : 1; _ = Handle; Fit(); Show(); if (focus) Activate();
    }
    void Fit()
    {
        var w = Strips.ScreenOf(_bar).WorkingArea; if (w.Height < 100) return; int wide = (int)(Wide * _k), high = (int)(High * _k); if (high > w.Height - 24) { _k *= (w.Height - 24f) / high; wide = (int)(Wide * _k); high = (int)(High * _k); } // a very low screen
        var (x, y) = Logic.Opens(Opens, (w.X, w.Y, w.Width, w.Height), (_strip.X, _strip.Y, _strip.Width, _strip.Height), wide, high); var to = new Rectangle((int)x, (int)y, wide, high); if (Bounds != to) Bounds = to;
    }
    const float Wide = 372; bool Asks => !Sharing || Working; float High => 366 + (Asks ? 44 : 0) + (Update_ != "" ? 44 : 0) + (Note != "" ? 44 : 0);

    protected override void OnPaint(PaintEventArgs e) => Paint_(e.Graphics);
    void Paint_(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.Clear(_l.Back); float k = _k; _buttons.Clear();
        using (var dot = new SolidBrush(Look.Of(_v.Level, _l.Light))) g.FillEllipse(dot, 18 * k, 22 * k, 9 * k, 9 * k);
        Look.Say(g, _v.Title, Look.Type(16 * k, true), _l.Ink, 36 * k, 14 * k); Look.Say(g, Cut(g, _v.Detail, Look.Type(12 * k), 318 * k), Look.Type(12 * k), _l.Dim, 36 * k, 37 * k);
        const float A = 12, B = 190, W = 170, H = 92; string D(double? t) => t is { } x ? $"{Degrees.Show(x):0}" : "–"; string deg = Degrees.F ? "°F" : "°C";
        string P(double? v) => v is { } x ? $"{x:0}%" : "–"; string Ghz(double? v) => v is > 0 and var x ? $"{x:0.00} GHz" : "";
        bool heat = _s.CpuTemp != null;
        Tile(g, A, 66, W, H, "CPU", heat ? D(_s.CpuTemp) : P(_s.CpuLoad).TrimEnd('%'), heat ? deg : "%", heat ? $"{P(_s.CpuLoad)} used" : "Load", Ghz(_s.CpuClock), Look.Cpu, h => heat ? h.CpuTemp : h.CpuLoad, heat ? 30 : 0, 100, heat ? Logic.HeatLevel(_s.CpuTemp, Logic.CpuWarm, Logic.CpuHot) : Level.Good);
        bool warm = _s.GpuTemp != null;
        Tile(g, B, 66, W, H, "GPU", warm ? D(_s.GpuTemp) : P(_s.GpuLoad).TrimEnd('%'), warm ? deg : _s.GpuLoad == null ? "" : "%", warm ? $"{P(_s.GpuLoad)} used" : _s.GpuLoad == null ? "Not read" : "Load", Ghz(_s.GpuClock), Look.Gpu, h => warm ? h.GpuTemp : h.GpuLoad, warm ? 30 : 0, 100, warm ? Logic.HeatLevel(_s.GpuTemp, Logic.GpuWarm, Logic.GpuHot) : Level.Good);
        double? ram = _s.RamUsed / _s.RamTotal * 100, vram = _s.VramUsed / _s.VramTotal * 100;
        Tile(g, A, 166, W, H, "RAM", ram is { } r ? $"{r:0}" : "–", "%", $"{_s.RamUsed:0.0} of {_s.RamTotal:0} GB", "", Look.Ram, h => h.RamUsed / h.RamTotal * 100, 0, 100, ram >= 92 ? Level.Warn : Level.Good);
        Tile(g, B, 166, W, H, "Video Memory", vram is { } m ? $"{m:0}" : "–", vram == null ? "" : "%", vram == null ? _s.GpuLoad != null ? "Shares the RAM" : "Not read" : $"{_s.VramUsed:0.0} of {_s.VramTotal:0} GB", "", Look.Gpu, h => h.VramUsed / h.VramTotal * 100, 0, 100, vram >= 95 ? Level.Warn : Level.Good);
        bool game = _s.InGame && _s.Fps > 0; var word = _s.NetHealth?.Word ?? "";
        Tile(g, A, 266, W, H, "FPS", game ? $"{_s.Fps:0}" : "–", "", game ? _s.FpsLow is { } low ? $"{low:0} at the slowest" : "" : Sharing ? "No game open" : "Needs HWiNFO64", "", Look.Fps, h => h.InGame ? h.Fps : null, 0, null, Level.Good);
        Tile(g, B, 266, W, H, "Ping", _s.Ping is { } p ? $"{p:0}" : "–", _s.Ping == null ? "" : "ms", !_s.PingOn ? "Turned off" : word == "" ? "No answer yet" : word, "", Look.Net, h => h.Ping, 0, null, word is "Down" or "Drops" ? Level.High : word is "Spikes" or "Slow" ? Level.Warn : Level.Good, 40);
        float y = 366;
        if (Note != "") { Line(g, y, Note, "", null); y += 44; }
        if (Asks) { Line(g, y, Working ? Offer : Offer == "" ? "Show CPU Temperature and FPS" : Offer, Working ? "" : "Free", Working ? null : () => Heat?.Invoke()); y += 44; }
        if (Update_ != "") Line(g, y, Update_, "Update", () => Newer?.Invoke());
        using var edge = new Pen(_l.Edge); g.DrawRectangle(edge, 0.5f, 0.5f, ClientSizeOf.Width - 1, ClientSizeOf.Height - 1);
    }
    Size? _shot; Size ClientSizeOf => _shot ?? ClientSize;

    void Line(Graphics g, float y, string text, string right, Action? go)
    {
        float k = _k; var r = new RectangleF(12 * k, y * k, 348 * k, 36 * k); int n = _buttons.Count; Look.Fill(g, r, 7 * k, go != null && _over == n ? _l.Lit : _l.Tile); Look.Say(g, Cut(g, text, Look.Type(12.5 * k), (right == "" ? 326 : 270) * k), Look.Type(12.5 * k), _l.Ink, 24 * k, (y + 9.5) * k);
        if (right != "") Look.Say(g, right, Look.Type(12.5 * k, true), Look.Of(Level.Info, _l.Light), 348 * k, (y + 9.5) * k, 1); if (go != null) _buttons.Add((r, go));
    }

    void Tile(Graphics g, float x, float y, float w, float h, string name, string value, string unit, string left, string right, Color color, Func<Sample, double?> of, double lo, double? top, Level level, double least = 10)
    {
        float k = _k; Look.Fill(g, new(x * k, y * k, w * k, h * k), 8 * k, _l.Tile); Look.Say(g, name, Look.Type(11.5 * k), _l.Dim, (x + 12) * k, (y + 8) * k);
        var ink = level is Level.Good or Level.Info ? _l.Ink : Look.Of(level, _l.Light); float n = Look.Say(g, value, Look.Type(23 * k, true), ink, (x + 12) * k, (y + 23) * k); Look.Say(g, unit, Look.Type(12.5 * k), _l.Dim, (x + 14) * k + n, (y + 34.5) * k);
        Look.Say(g, left, Look.Type(11.5 * k), _l.Dim, (x + 12) * k, (y + 65) * k); if (right != "") Look.Say(g, right, Look.Type(11.5 * k), _l.Dim, (x + w - 12) * k, (y + 65) * k, 1);
        // The last five minutes, newest at the right edge.
        var a = new RectangleF((x + 82) * k, (y + 14) * k, (w - 94) * k, 42 * k); int all = Minutes * 60; var v = _h.Select(of).ToList(); double max = top ?? Math.Max(least, v.Max() * 1.15 ?? least); var run = new List<PointF>();
        void Flush()
        {
            if (run.Count > 1)
            {
                using (var p = new GraphicsPath()) { p.AddLines(run.ToArray()); p.AddLine(run[run.Count - 1].X, a.Bottom, run[0].X, a.Bottom); p.CloseFigure(); using var b = new LinearGradientBrush(new RectangleF(a.X, a.Y - 1, a.Width, a.Height + 2), Color.FromArgb(70, color), Color.FromArgb(6, color), 90f); g.FillPath(b, p); }
                using var pen = new Pen(color, 1.5f * k) { LineJoin = LineJoin.Round }; g.DrawLines(pen, run.ToArray());
            }
            run.Clear();
        }
        for (int i = 0; i < v.Count; i++) if (v[i] is { } q) run.Add(new((float)(a.Right - (v.Count - 1 - i) * a.Width / (all - 1)), (float)(a.Bottom - Math.Clamp((q - lo) / (max - lo), 0, 1) * a.Height))); else Flush();
        Flush();
    }
    static string Cut(Graphics g, string s, Font f, float w) { if (Look.Wide(g, s, f) <= w) return s; while (s.Length > 1 && Look.Wide(g, s + "…", f) > w) s = s[..^1]; return s.TrimEnd() + "…"; }

    int At(Point p) => _buttons.FindIndex(b => b.At.Contains(p));
    protected override void OnMouseMove(MouseEventArgs e) { int n = At(e.Location); if (n != _over) { _over = n; Cursor = n >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { if (_over >= 0) { _over = -1; Invalidate(); } base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left && At(e.Location) is >= 0 and var n) { var go = _buttons[n].Do; BeginInvoke(go); } base.OnMouseUp(e); }

    /// For pictures.
    public Bitmap Shot(bool light, float k) { _l = Look.For(light); _k = k; _shot = new((int)(Wide * k), (int)(High * k)); var m = new Bitmap(_shot.Value.Width, _shot.Value.Height); using var g = Graphics.FromImage(m); Paint_(g); return m; }

    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
}
