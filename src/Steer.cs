using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DataHUD;

/// Keeps an open submenu open while the mouse is on its way to it. The straight way there crosses the lines below, and Windows Forms would then close it.
/// Once the mouse stops, or turns away, the line under it counts as usual.
public sealed class Steer : NativeWindow
{
    const int Rest = 250; // how long the mouse may stand still on the way, in milliseconds
    const int Shake = 6; // how far an unsteady hand may stray, in pixels
    readonly ToolStripDropDown _menu; readonly Timer _rest = new() { Interval = Rest }; Point _from, _last; IntPtr _held; bool _way, _left; // _left: the mouse went another way

    Steer(ToolStripDropDown menu)
    {
        _menu = menu; if (menu.IsHandleCreated) AssignHandle(menu.Handle);
        menu.HandleCreated += (_, _) => AssignHandle(menu.Handle); menu.HandleDestroyed += (_, _) => ReleaseHandle();
        menu.Closed += (_, _) => Arrived(); menu.Disposed += (_, _) => _rest.Dispose();
        _rest.Tick += (_, _) => { _rest.Stop(); if (!_way) return; _way = false; _left = true; _from = _last; if (_menu.IsHandleCreated && _menu.Visible) PostMessage(_menu.Handle, 0x200, IntPtr.Zero, _held); };
    }
    /// Watches a menu for as long as it lives.
    public static void Watch(ToolStripDropDown menu) => _ = new Steer(menu);

    /// Whether a point lies in the triangle between where the mouse left its line and the near side of the submenu. All in screen pixels.
    public static bool Toward(Point from, Point now, Rectangle to)
    {
        bool right = to.Left + to.Width / 2 > from.X; int side = right ? to.Left : to.Right; double all = Math.Abs(side - from.X), gone = right ? now.X - from.X : from.X - now.X;
        if (all < 1 || gone < -Shake || gone > all) return false; double part = Math.Max(0, gone / all);
        return now.Y >= from.Y + (to.Top - from.Y) * part - Shake && now.Y <= from.Y + (to.Bottom - from.Y) * part + Shake;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x2A3) Arrived(); // the mouse left this menu
        if (m.Msg == 0x200)
        {
            if (_waiting != this) _waiting?.Arrived(); // or is in the next one already
            bool before = _way; if (Hold(m.LParam)) { if (!before) Again(m); return; }
        }
        base.WndProc(ref m);
    }
    static Steer? _waiting; // the menu that holds a line back
    void Arrived() { _rest.Stop(); _way = false; if (_waiting == this) _waiting = null; }

    /// A step the wrong way, as in any unsteady hand, may have reached the line below and started its wait. Pointing at the open line again ends that wait.
    void Again(Message m)
    {
        if (Open is not { Selected: false } open) return; var b = open.Bounds;
        m.LParam = (IntPtr)((b.Y + b.Height / 2) << 16 | (b.X + b.Width / 2)); base.WndProc(ref m);
    }
    ToolStripMenuItem? Open => _menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.HasDropDownItems && i.DropDown.Visible);
    bool Hold(IntPtr l)
    {
        var p = new Point((short)((long)l & 0xFFFF), (short)((long)l >> 16 & 0xFFFF)); var now = _menu.PointToScreen(p);
        var open = Open;
        if (open == null || open.Bounds.Contains(p)) { _way = _left = false; _rest.Stop(); _from = _last = now; return false; }
        if (now == _last) return _way; // Windows repeats the last place now and then
        _last = now; _held = l; _rest.Stop(); bool to = Toward(_from, now, open.DropDown.Bounds);
        _way = to && (!_left || Math.Abs(now.X - _from.X) > Shake); // after a turn, only a clear move back counts
        if (_way) { _left = false; _waiting = this; _rest.Start(); } else if (!to) { _left = true; _from = now; }
        return _way;
    }
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
}
