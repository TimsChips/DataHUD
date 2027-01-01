using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DataHUD;

/// One number on the strip.
sealed record Cell(string Id, string Value, string Unit, string Label, string Tip);

/// The numbers on one taskbar: a small see-through window kept on top of it, drawn only when something changed.
sealed class Strip : Form
{
    public const string Name_ = "DataHUD Lite strip", Broken = "CLICK TO RESTART HWINFO64";
    public readonly IntPtr Bar; public readonly string Id; readonly bool _main;
    public event Action? Opened, MenuWanted, Toggled, Fixed; public event Action<double>? Moved;
    public double Spot = 1; public bool OverGames;
    List<Cell> _cells = new(); Verdict _v = new(Level.Good, "", ""); bool _hidden, _peek, _light, _overToggle, _tall; string _drawn = ""; double _heat; HashSet<string> _tucked = new(); bool _bare; // not even room for the "+6"
    int _dpi = 96; double _big = 1; float[] _ends = new float[0]; float _toggleAt; Size _size; long _tuckedAt = -100_000, _lookedAt = -100_000, _changedAt = Environment.TickCount64; bool _says; RECT _barAt;
    IntPtr _covered; int _rise;
    readonly Timer _soon = new() { Interval = 90 }; int _more; bool _off; // _off: beside a taskbar that lies in a layer above them, on a background of their own. The taskbar can move a moment after Start opens
    readonly Timer _timer = new() { Interval = 500 }; readonly WinEventProc _front; readonly IntPtr _hook; readonly int _shell; readonly ToolTip _tip = new() { ShowAlways = true, OwnerDraw = true, UseAnimation = false, UseFading = false }; readonly Timer _wait = new() { Interval = 450 }; int _at; string _said = "";

    public Strip(IntPtr bar, string id, bool main)
    {
        Bar = bar; Id = id; _main = main; Text = Name_; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; _light = _says = Look.TaskbarLight;
        _ = Handle; _soon.Tick += (_, _) => { if (--_more <= 0) _soon.Stop(); Place(); }; _front = (_, _, _, _, _, _, _) => { Place(); _more = 4; _soon.Start(); }; _hook = SetWinEventHook(3, 3, IntPtr.Zero, _front, 0, 0, 0); // the taskbar rises above us when clicked
        _shell = RegisterWindowMessage("SHELLHOOK"); RegisterShellHookWindow(Handle);
        _wait.Tick += (_, _) => { _wait.Stop(); Tell(); }; _tip.Popup += (_, e) => e.ToolTipSize = TipSize(); _tip.Draw += (_, e) => DrawTip(e.Graphics, e.Bounds);
        _timer.Tick += (_, _) => { Place(); int ms = Environment.TickCount64 - _tuckedAt < 60_000 ? 120 : 500; if (_timer.Interval != ms) _timer.Interval = ms; }; _timer.Start(); // quicker while the taskbar hides itself
    }
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80000 | 0x08000000 | 0x80 | 0x8; return c; } } // see-through, never takes focus, not in Alt+Tab, on top
    protected override bool ShowWithoutActivation => true;
    protected override void Dispose(bool all) { if (all) { _timer.Dispose(); _soon.Dispose(); _wait.Dispose(); _tip.Dispose(); UnhookWinEvent(_hook); DeregisterShellHookWindow(Handle); } base.Dispose(all); }

    public Rectangle Pixels => GetWindowRect(Handle, out var r) ? Rectangle.FromLTRB(r.L, r.T, r.R, r.B) : default;
    bool _shown; void Put(bool on) { if (on == _shown) return; _shown = on; ShowWindow(Handle, on ? 8 : 0); if (!on) Hush(); }
    public bool Shown_ => _shown;

    public void Update(List<Cell> cells, Verdict v, bool hidden)
    {
        _cells = cells; _v = v; if (hidden != _hidden) { _hidden = hidden; _peek = false; }
        _heat += (v.Heat - _heat) * 0.2; Place();
    }

    // ---- where it goes ----

    double K => _dpi / 96.0;
    static bool IsTall(RECT b) => Logic.Tall(b.R - b.L, b.B - b.T);

    /// The stretch of taskbar the strip can sit on, for its left edge, or its top edge on a taskbar at the side.
    (double From, double To) Along(RECT b, double size)
    {
        bool tall = IsTall(b); double k = K, from = tall ? b.T : b.L, end = tall ? b.B : b.R, middle = (from + end) / 2;
        double right = _main && GetWindowRect(FindWindowEx(Bar, IntPtr.Zero, "TrayNotifyWnd", null), out var t) && (tall ? t.T : t.L) is var tray && tray > from && tray < end ? tray
            : !_main && Strips.Edge(Bar) is { } e && e > middle && e <= end ? e : end - (int)((_main ? 230 : 110) * k);
        if (_main) Strips.Clock(Bar, right); var weather = Strips.Weather(Bar);
        return (from + 8 * k, (_main ? Logic.End(right, middle, weather) : Logic.EndBeside(right, middle, weather)) - 6 * k - size);
    }

    double SizeOf(IEnumerable<Cell> cells) { double n = cells.Sum(Room); return _tall ? 7 + 12 + n + 24 : 7 + 11 + n + 24; }
    double Room(Cell c) => _tall ? 33 : c.Label == Broken ? 142 : c.Label.Length > 6 ? 58 : 32;

    public void Place()
    {
        if (_moving || IsDisposed) return; var cover = IntPtr.Zero;
        if (!GetWindowRect(Bar, out var b) || b.R - b.L < 12 || b.B - b.T < 12 || _cells.Count == 0) { Put(false); return; } // while monitors change, Windows can say a taskbar has no size
        var screen = Strips.ScreenOf(Bar).Bounds; bool away = Logic.Tucked(Rectangle.FromLTRB(b.L, b.T, b.R, b.B), screen); if (away) _tuckedAt = Environment.TickCount64;
        else if (Environment.TickCount64 - _tuckedAt > 1000 && !b.Equals(_barAt)) { bool first = _barAt.Equals(default(RECT)); _barAt = b; if (!first) Strips.Changed(Bar); }
        if (away || (cover = Covered(b, screen)) != IntPtr.Zero && (!OverGames || _hidden || !GameNames.IsGame(ProgramOf(cover)))) { Put(false); return; }
        _dpi = GetDpiForWindow(Bar) is > 0 and var d ? d : 96; _tall = IsTall(b); double k = K, thick = (_tall ? b.R - b.L : b.B - b.T) / k; _big = Math.Min(1, _tall ? thick / 38 : Math.Max(0.8, thick / 31));
        var (lo, hi) = Along(b, 0); double far = hi; // for the end of the strip
        var now = new HashSet<string>(); _bare = false;
        if (Spot == 1 && Strips.Taken(Bar) is { } taken)
        {
            double rest = _tall ? 43 : 42, room = (Logic.Room(lo, hi, taken) - 6 * k) / (k * _big) - rest, all = _cells.Sum(Room); if (_tucked.Count > 0) room -= 6;
            if (room < all * 3) Strips.Tight[Bar] = true; else Strips.Tight.TryRemove(Bar, out _);
            now = Logic.Tuck(_cells.Select(c => (c.Id, Room(c))).ToList(), room, 18); _bare = now.Count > 0 && now.Count == _cells.Count && room < 18;
        }
        _tucked = now;
        if (Look.TaskbarLight != _says) { _says = !_says; _changedAt = Environment.TickCount64; } // the taskbar can take a while to get its new color
        if (Environment.TickCount64 - _lookedAt > (Environment.TickCount64 - _changedAt < 40_000 ? 2000 : 20_000)) { _lookedAt = Environment.TickCount64; if (_shown && !_off && Behind(b) is { } l) _light = _light ? l > 0.42 : l > 0.5; else if (!_shown) _light = Look.TaskbarLight; }
        _off = cover == IntPtr.Zero && Strips.Lifted(Bar); try { Draw(thick); } catch (Exception e) when (e is ArgumentException or ExternalException) { _drawn = ""; Put(false); return; } // Windows had no room for the picture; the next try is half a second away
        double size = _tall ? _size.Height : _size.Width; hi = far - size; var (dx, dy) = Logic.Drift(Environment.TickCount64 / 60000); // moves a little now and then, so nothing burns into the screen
        double x = lo + Spot * (hi - lo); if (Spot == 0) x = Strips.Taken(Bar) is { } full ? Logic.Gap(lo, far, size, full) ?? hi : lo; x += x >= hi ? -dx : dx;
        if (!_tall && _size.Height > b.B - b.T - 6) dy = 0;
        double px = _tall ? (b.L + b.R - _size.Width) / 2 : (int)x, py = _tall ? (int)x : (b.T + b.B - _size.Height) / 2 + dy; if (_off) (px, py) = Logic.OffBar((b.L, b.T, b.R, b.B), (screen.Left, screen.Top, screen.Right, screen.Bottom), px, py, _size.Width, _size.Height, 6 * k, Strips.OpenInFront());
        Go((int)px, (int)py); Put(true);
        if (cover != _covered) { _covered = cover; _rise = cover == IntPtr.Zero ? 0 : 6; } // a game that comes back can change what lies on top for a moment
        if (_rise > 0) { _rise--; SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
        else for (var up = GetWindow(Handle, 3); up != IntPtr.Zero; up = GetWindow(up, 3)) if (up == Bar || up == cover) { SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); break; } // is the taskbar or the game above us?
    }
    void Go(int x, int y) { if (GetWindowRect(Handle, out var r) && r.L == x && r.T == y) return; SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x15); }

    IntPtr Covered(RECT b, Rectangle s)
    {
        var front = GetForegroundWindow(); if (Fills(front, s)) return front;
        var over = GetAncestor(WindowFromPoint(new POINT { X = b.L + 4, Y = (b.T + b.B) / 2 }), 2); return Fills(over, s) ? over : IntPtr.Zero;
    }
    static bool Fills(IntPtr f, Rectangle s)
    {
        if (f == IntPtr.Zero || !GetWindowRect(f, out var r) || !(r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom)) return false;
        var c = new StringBuilder(64); GetClassName(f, c, 64);
        return c.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") && !Logic.JustMaximized(IsZoomed(f), GetWindowLongPtr(f, -16).ToInt64());
    }
    /// A game or video that covers a whole monitor is in front.
    public static bool GameInFront() => GetForegroundWindow() is var f && Screen.AllScreens.Any(s => Fills(f, s.Bounds));
    static IntPtr _of; static string _ofName = "";
    public static string ProgramOf(IntPtr h)
    {
        if (h == _of) return _ofName; _of = h; GetWindowThreadProcessId(h, out uint pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); _ofName = p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { _ofName = ""; }
        return _ofName;
    }
    public static string FrontProgram() => ProgramOf(GetForegroundWindow());
    public static uint FrontId() { GetWindowThreadProcessId(GetForegroundWindow(), out uint pid); return pid; }

    /// Brightness from 0 to 1 of the taskbar just next to the strip: a see-through taskbar over a light picture needs dark text.
    double? Behind(RECT b)
    {
        try
        {
            var p = Pixels; int n = _tall ? p.Height : p.Width; if (n < 8) return null; using var m = _tall ? new Bitmap(1, n) : new Bitmap(n, 1);
            using (var g = Graphics.FromImage(m)) g.CopyFromScreen(_tall ? b.R - 5 : p.X, _tall ? p.Y : b.B - 3, 0, 0, m.Size);
            return Enumerable.Range(0, 16).Average(i => { var c = _tall ? m.GetPixel(0, i * (n - 1) / 15) : m.GetPixel(i * (n - 1) / 15, 0); return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException) { return null; } // the screen is locked
    }

    // ---- drawing ----

    void Draw(double thick)
    {
        bool veil = _hidden && !_peek; var cells = _cells.Where(c => !_tucked.Contains(c.Id)).ToList();
        string key = $"{WarnColors.Now} {_dpi} {_big:0.00} {_tall} {thick:0} {_light} {_off} {veil} {_hidden} {_overToggle} {_tucked.Count} {_bare} {_v.Level} {(veil ? Math.Round(_heat, 1) : 0)} " + (veil ? SizeOf(cells).ToString() : string.Join("|", cells.Select(c => c.Value + c.Unit + c.Label)));
        if (key == _drawn) return; _drawn = key;
        using var m = Picture(cells, veil, (float)(K * _big), Math.Max(8, (int)Math.Round(_tall ? thick * K : Math.Min(40, thick) * K))); _size = m.Size; Set(m);
    }

    Bitmap Picture(List<Cell> cells, bool veil, float k, int across)
    {
        double along = SizeOf(cells) + (_tucked.Count > 0 && !_bare ? 18 : 0); int len = (int)Math.Ceiling(along * k); var m = _tall ? new Bitmap(across, len, PixelFormat.Format32bppPArgb) : new Bitmap(len, across, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(m); g.Clear(Color.FromArgb(1, 128, 128, 128)); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        bool light = _light && !_off; if (_off) Look.Fill(g, new RectangleF(0, 0, m.Width, m.Height), 6 * k, Color.FromArgb(225, 24, 24, 28));
        var ink = light ? Color.FromArgb(0x1B, 0x1B, 0x1B) : Color.White; Color Soft(double a) => Color.FromArgb((int)(255 * a), ink); float mid = across / 2f, at = 7 * k;
        if (!veil || WarnColors.KeepSign(_v.Level)) { float d = 7 * k; if (_tall) Look.Sign(g, _v.Level, light, mid - d / 2, at, d); else Look.Sign(g, _v.Level, light, at, mid - d / 2, d); }
        at += (_tall ? 12 : 11) * k; float start = at; _ends = new float[cells.Count];
        for (int i = 0; i < cells.Count; i++)
        {
            var c = cells[i]; float room = (float)Room(c) * k; _ends[i] = at + room;
            if (!veil)
            {
                Font big = Look.Type(12 * k, true), small = Look.Type(9.5 * k), unit = Look.Type(10 * k); float cx = _tall ? mid : at + room / 2, top = _tall ? at : mid - 15.5f * k, w = Look.Wide(g, c.Value, big), u = Look.Wide(g, c.Unit, unit);
                Look.Say(g, c.Value, big, ink, cx - (w + u) / 2, top); if (c.Unit != "") Look.Say(g, c.Unit, unit, Soft(0.75), cx - (w + u) / 2 + w, top + 1.6 * k);
                string label = _tall && c.Label.Length > 8 ? "RESTART" : c.Label; Look.Say(g, label, small, Soft(0.65), cx, top + 16 * k, 0.5);
            }
            at += room;
        }
        if (veil) Glow(g, _tall ? new RectangleF(mid - 16 * k, start + (at - start) * 0.12f, 32 * k, (at - start) * 0.76f) : new RectangleF(start + (at - start) * 0.12f, mid - 16 * k, (at - start) * 0.76f, 32 * k), ink);
        if (_tucked.Count > 0 && !_bare) { if (!veil) { var f = Look.Type(9.5 * k); if (_tall) Look.Say(g, "+" + _tucked.Count, f, Soft(0.65), mid, at, 0.5); else Look.Say(g, "+" + _tucked.Count, f, Soft(0.65), at + 9 * k, mid - 7 * k, 0.5); } at += 18 * k; }
        _toggleAt = at; float cen = at + 12 * k;
        if (_overToggle) Look.Fill(g, _tall ? new RectangleF(6 * k, at + 2 * k, across - 12 * k, 20 * k) : new RectangleF(at + 2 * k, 6 * k, 20 * k, across - 12 * k), 4 * k, Color.FromArgb(28, ink));
        using var pen = new Pen(Soft(_overToggle ? 1 : 0.5), 1.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }; float a = 4.5f * k, h = 2.5f * k * (_hidden ? -1 : 1);
        g.DrawLines(pen, _tall ? new[] { new PointF(mid - a, cen - h), new PointF(mid, cen + h), new PointF(mid + a, cen - h) } : new[] { new PointF(cen - h, mid - a), new PointF(cen + h, mid), new PointF(cen - h, mid + a) });
        return m;
    }

    /// White when cool, then the colors of warm, hot and too hot as the heat goes from 1 to 3.
    void Glow(Graphics g, RectangleF r, Color ink)
    {
        var steps = _light ? new[] { Color.FromArgb(44, ink), Color.FromArgb(120, 214, 150, 0), Color.FromArgb(120, 226, 98, 0), Color.FromArgb(120, 214, 40, 40) } : new[] { Color.FromArgb(50, ink), Color.FromArgb(56, 255, 214, 90), Color.FromArgb(64, 255, 150, 70), Color.FromArgb(74, 255, 84, 84) };
        if (!WarnColors.Standard) for (int n = 1; n < 4; n++) steps[n] = Color.FromArgb(_light ? 120 : 74, Look.Of(Level.Info + n, _light));
        int i = Math.Clamp((int)_heat, 0, 2); double f = Math.Clamp(_heat - i, 0, 1); int Mix(int x, int y) => (int)Math.Round(x + (y - x) * f); var (a, b) = (steps[i], steps[i + 1]); double[] fade = { 0, 0.13, 0.37, 0.66, 0.9, 1 };
        using var p = new GraphicsPath(); p.AddEllipse(r); using var brush = new PathGradientBrush(p) { InterpolationColors = new ColorBlend { Positions = new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f }, Colors = fade.Select(x => Color.FromArgb((int)(Mix(a.A, b.A) * x), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B))).ToArray() } };
        g.FillPath(brush, p);
    }

    void Set(Bitmap m)
    {
        IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), pic = m.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, pic);
        try { var size = new POINT { X = m.Width, Y = m.Height }; var from = default(POINT); var mix = new Blend { Alpha = 255, Format = 1 }; UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, dc, ref from, 0, ref mix, 2); }
        finally { SelectObject(dc, old); DeleteObject(pic); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
    }

    /// For pictures: the strip as it would be on a taskbar of this color.
    public static Bitmap Shot(List<Cell> cells, Verdict v, bool hidden, bool light, bool tall, float k)
    {
        using var s = new Strip(IntPtr.Zero, "", true) { _light = light, _tall = tall, _hidden = hidden, _v = v, _heat = v.Heat }; s._timer.Stop(); return s.Picture(cells, hidden, k, (int)((tall ? 48 : 40) * k));
    }

    // ---- the mouse ----

    POINT? _grab; Rectangle _from; bool _moving; long _dragged;
    protected override void WndProc(ref Message m)
    {
        long l = m.LParam.ToInt64(); int x = (short)(l & 0xFFFF), y = (short)(l >> 16 & 0xFFFF), at = _tall ? y : x;
        switch (m.Msg)
        {
            case 0x21: m.Result = new IntPtr(3); return; // a click never takes focus from the app in front
            case 0x201: Hush(); _grab = Screen_(x, y); _from = Pixels; SetCapture(Handle); return;
            case 0x200:
                if (_grab is { } g && (m.WParam.ToInt64() & 1) != 0) { Drag(g, Screen_(x, y)); return; }
                Hover(at); break;
            case 0x2A3: _overToggle = _peek = false; Hush(); Place(); break;
            case 0x202:
                if (_moving) { LetGo(); return; }
                _grab = null; ReleaseCapture(); var what = at >= _toggleAt ? Toggled : CellAt(at) is { Label: Broken } ? Fixed : Opened; BeginInvoke(new Action(() => what?.Invoke())); return; // after the click is over
            case 0x215: if (_moving) LetGo(); break;
            case 0x205: Hush(); BeginInvoke(new Action(() => { SetForegroundWindow(Handle); MenuWanted?.Invoke(); })); return;
        }
        if (_shell != 0 && m.Msg == _shell && m.WParam.ToInt64() is 1 or 2) Strips.Crowded(); // a window opened or closed
        base.WndProc(ref m);
    }
    POINT Screen_(int x, int y) { var p = new POINT { X = x, Y = y }; ClientToScreen(Handle, ref p); return p; }
    Cell? CellAt(int at) { if (_hidden && !_peek) return null; var cells = _cells.Where(c => !_tucked.Contains(c.Id)).ToList(); int i = Array.FindIndex(_ends, e => at < e); return i >= 0 && i < cells.Count ? cells[i] : null; }

    void Hover(int at)
    {
        var t = new Track { Size = Marshal.SizeOf<Track>(), Flags = 2, Window = Handle }; TrackMouseEvent(ref t);
        bool toggle = at >= _toggleAt, peek = _hidden && !toggle; if (toggle != _overToggle || peek != _peek) { _overToggle = toggle; _peek = peek; Place(); }
        string say = toggle ? _hidden ? "Show Numbers" : "Hide Numbers" : at >= (_ends.Length > 0 ? _ends[_ends.Length - 1] : 0) ? "No room on the taskbar for: " + string.Join(", ", _cells.Where(c => _tucked.Contains(c.Id)).Select(c => c.Tip.Split('\n')[0])) + "." : CellAt(at)?.Tip ?? $"{_v.Title}\n{_v.Detail}";
        if (say != _said) { bool open = _said != "" && !_wait.Enabled; _said = say; _at = at; _wait.Stop(); if (open) Tell(); else _wait.Start(); } // no wait when going from one number to the next
    }

    // What a number means, above the numbers instead of over them, in the same look as the card.
    void Tell() { if (_said == "" || _moving || !_shown) return; var z = TipSize(); var s = Strips.ScreenOf(Bar).Bounds; var p = Pixels; int gap = (int)(8 * K); _tip.Show(_said, this, _tall ? p.X < s.X + s.Width / 2 ? p.Width + gap : -z.Width - gap : Math.Max(s.X - p.X, Math.Min(s.Right - p.X - z.Width - gap, _at - z.Width / 2)), _tall ? Math.Min(_at - z.Height / 2, s.Bottom - p.Y - z.Height - gap) : p.Y > s.Y + s.Height / 2 ? -z.Height - gap : p.Height + gap); }
    void Hush() { _wait.Stop(); _said = ""; _tip.Hide(this); }
    Size TipSize() { using var m = new Bitmap(1, 1); using var g = Graphics.FromImage(m); var f = Look.Type(12.5 * K); var l = _said.Split('\n'); return new((int)(l.Max(x => Look.Wide(g, x, f)) + 20 * K), (int)((l.Length * 17 + 14) * K)); }
    void DrawTip(Graphics g, Rectangle r)
    {
        var look = Look.For(Look.AppsLight); g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.Clear(look.Tile); using (var p = new Pen(look.Edge)) g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1); var l = _said.Split('\n');
        for (int i = 0; i < l.Length; i++) Look.Say(g, l[i], Look.Type(12.5 * K), i == 0 ? look.Ink : look.Dim, 10 * K, (6 + i * 17) * K);
    }

    void Drag(POINT from, POINT to)
    {
        double k = K; int dx = to.X - from.X, dy = to.Y - from.Y; if (!_moving && Math.Max(Math.Abs(dx), Math.Abs(dy)) < 8 * k || !GetWindowRect(Bar, out var b)) return; // still a click
        _moving = true; _dragged = Environment.TickCount64; double size = _tall ? _size.Height : _size.Width; var (lo, hi) = Along(b, size); double at = Math.Max(lo, Math.Min(hi, _tall ? _from.Y + dy : _from.X + dx));
        Spot = Logic.Share(at, lo, hi, 20 * k, false); Go(_tall ? _from.X : (int)at, _tall ? (int)at : _from.Y); // also beside a taskbar that Start holds above them: it only slides along
    }
    void LetGo() { _moving = false; _grab = null; ReleaseCapture(); Place(); Moved?.Invoke(Spot); }

    struct POINT { public int X, Y; } struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    struct Track { public int Size, Flags; public IntPtr Window; public int Time; }
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Track t);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, IntPtr at, ref POINT size, IntPtr dc, ref POINT from, int key, ref Blend mix, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint kind);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc f, uint pid, uint tid, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string c, string? n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
}
