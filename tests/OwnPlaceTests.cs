using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using DataHUD;

/// Extra windows and monitors that come and go: the user's place is kept, and until its monitor is back the window stays in reach.
static class OwnPlaceTests
{
    public static void Run(Action<string, bool> C)
    {
        static (Rectangle, Rectangle) S(int x, int y, int w, int h, int bar = 48) => (new(x, y, w, h), new(x, y, w, h - bar)); (Rectangle Bounds, Rectangle Work) main = S(0, 0, 3840, 2160, 84), left = S(-3840, 0, 3840, 2160, 84), small = S(3840, 300, 1920, 1080);
        (int, int) at = (-200, 120); const int W = 787, H = 1400; var both = new List<(Rectangle, Rectangle)> { main, left }; var home = Logic.OwnPlace(at, W, H, both); C("extra window: at its own place, on its own monitor", home == (1, -987, 120));
        var gone = Logic.OwnPlace(at, W, H, new[] { main }); C("extra window: its monitor is gone, so it is on the other one, all of it in reach", gone == (0, 0, 120)); C("extra window: the monitor is back, and so is the window", Logic.OwnPlace(at, W, H, both) == home && Logic.OwnPlace(at, W, H, new[] { left, main }) == (0, -987, 120));
        bool reach = true; foreach (var all in new[] { new[] { main }, new[] { left }, new[] { small }, new[] { main, left, small }, new[] { small, main } }) foreach (var p in new[] { (-200, 120), (3800, 2150), (5700, 400), (-30000, -30000), (30000, 30000), (0, 0) }) foreach (var (w, h) in new[] { (787, 1400), (450, 300), (2500, 1500) })
        {
            var (i, x, y) = Logic.OwnPlace(p, w, h, all.ToList()); var a = all[i].Item2; reach &= x >= a.Left && y >= a.Top && (x + w <= a.Right || w > a.Width) && (y + h <= a.Bottom || h > a.Height) && x < a.Right && y < a.Bottom;
        }
        C("extra window: always in reach, whatever is plugged in", reach); C("extra window: the closest monitor takes it", Logic.OwnPlace((5700, 400), 450, 300, new[] { left, main }).Screen == 1 && Logic.OwnPlace((5700, 400), 450, 300, new[] { left, main, small }).Screen == 2);
        C("extra window: another scale moves the taskbar, not the place", Logic.OwnPlace((3800, 1900), 787, 600, new[] { S(0, 0, 3840, 2160, 48) }) == (0, 3013, 1512) && Logic.OwnPlace((3800, 1900), 787, 600, new[] { S(0, 0, 3840, 2160, 96) }) == (0, 3013, 1464));
    }

    /// Where new windows and widgets open.
    public static void Fresh(Action<string, bool> C)
    {
        Rectangle room = new(0, 0, 3840, 2076), left = new(-1920, 200, 1920, 1032), small = new(0, 0, 1366, 720), none = default; Size big = new(787, 1100), little = new(300, 170); var strip = new Rectangle(3000, 2090, 500, 60); var no = Array.Empty<Rectangle>();
        List<Rectangle> Open(int n, Rectangle panel, Rectangle numbers, params (Rectangle, Size)[] on) { var l = new List<Rectangle> { panel }; for (int i = 0; i < n; i++) l.Add(Logic.FreeSpot(l, new[] { numbers }, on)); l.RemoveAt(0); return l; }
        bool Apart(List<Rectangle> l, params Rectangle[] others) => l.All(a => l.Count(b => b.IntersectsWith(a)) == 1 && !others.Any(o => o.IntersectsWith(a)));
        var corner = Open(3, new(3041, 964, 787, 1100), strip, (room, little)); C("new window: in the upper left, and the next ones below it", corner.SequenceEqual(new Rectangle[] { new(12, 12, 300, 170), new(12, 188, 300, 170), new(12, 364, 300, 170) }));
        foreach (var (where, n) in new[] { ("on a taskbar at the top", new Rectangle(20, -60, 500, 50)), ("on a taskbar at the left", new Rectangle(-80, 40, 70, 300)), ("on the desktop", new Rectangle(8, 8, 500, 50)) })
        { var l = Open(3, none, n, (room, little)); C($"new window: with the numbers in the upper left, {where}, it starts in the upper right", l[0] == new Rectangle(3528, 12, 300, 170) && l[1] == new Rectangle(3528, 188, 300, 170) && Apart(l, n)); }
        C("new window: numbers anywhere else, or on another monitor, leave it in the upper left", new Rectangle[] { new(20, 2090, 500, 60), new(1700, -60, 500, 50), new(3300, 8, 500, 50), new(-1900, 210, 400, 50), none }.All(n => Open(1, none, n, (room, little))[0].Location == new Point(12, 12)));
        bool clear = true; foreach (var size in new[] { big, little }) foreach (var p in new Rectangle[] { new(12, 12, 787, 900), new(3041, 12, 787, 900), new(12, 1164, 787, 900), new(3041, 1164, 787, 900) }) clear &= Open(3, p, strip, (room, size)) is var l && Apart(l, p, strip) && l.All(room.Contains);
        C("new window: never on the panel, whichever corner that is in", clear);
        var two = Open(6, new(3041, 964, 787, 1100), strip, (room, big), (left, new(450, 629))); C("new window: the other monitor when the first is full, in the size it has there", Apart(two, new Rectangle(3041, 964, 787, 1100)) && two.Take(3).All(room.Contains) && two.Skip(3).All(a => left.Contains(a) && a.Width == 450));
        var full = Open(6, new(874, 12, 480, 696), none, (small, new(700, 690))); C("new window: without room all of it is on the screen, and none exactly on another", full.All(small.Contains) && full.Select(a => a.Location).Distinct().Count() == 6 && full[0].Left < 100);
        {
            var all = System.Windows.Forms.Screen.AllScreens; Point Middle(System.Windows.Forms.Screen s) => new(s.Bounds.X + s.Bounds.Width / 2, s.Bounds.Y + s.Bounds.Height / 2); var mouse = Middle(all[0]); string? asked = null; string On(string? game, Rectangle? at) => Widgets.Monitor(game, g => { asked = g; return at; }, mouse).DeviceName;
            C($"new widget: on the game's monitor, tried on {all.Length}", all.All(s => On("game", new(Middle(s), new(200, 200))) == s.DeviceName) && asked == "game"); asked = null;
            C("new widget: on the mouse's without a game, and when the game is minimized or on no monitor", On(null, new(Middle(all[^1]), new(200, 200))) == all[0].DeviceName && asked == null && On("game", null) == all[0].DeviceName && On("game", new(-32000, -32000, 300, 300)) == all[0].DeviceName); C("new widget: a game without a window has no place", GameWatch.WindowOf("no such game") == null);
        }
        C("new window: larger than the screen, it fills it", Logic.FreeSpot(no, no, new[] { (small, new Size(2000, 1500)) }) == small); C("new window: no monitor for a moment breaks nothing", Logic.FreeSpot(no, no, Array.Empty<(Rectangle, Size)>()) == none);
    }

    /// With a real panel, out of sight. On the settings checks' thread.
    public static void Window(Action<string, bool> C)
    {
        var p = new Panel { ShowActivated = false }; int saves = 0; var o = new OwnWindows(p, _ => { }, _ => saves++, true); (int soon, int later) = (OwnWindows.Soon, OwnWindows.Later); OwnWindows.Soon = 40; OwnWindows.Later = 60;
        void Wait(int ms) { var f = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }
        for (int i = 0; i < 20; i++) o.Changed(); Wait(500); C("extra window: many changes at once are looked at twice, then it stops", o.Looks == 2); C("extra window: monitors that change save nothing", saves == 0); o.Changed(); Wait(500); C("extra window: the next change counts again", o.Looks == 4 && saves == 0);
        (OwnWindows.Soon, OwnWindows.Later) = (soon, later); p.Close();
    }
}
