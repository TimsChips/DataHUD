using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DataHUD;

/// Developer check: saves pictures of the strip and the card with made-up readings.
static class Shots
{
    public static void Save(string to)
    {
        Directory.CreateDirectory(to);
        void Of(System.Windows.Forms.Control c, string name) { using var m = new Bitmap(c.Width, c.Height); c.DrawToBitmap(m, new(0, 0, c.Width, c.Height)); m.Save(Path.Combine(to, name)); }
        using (var menu = Program.Sample(Path.Combine(to, "none"))) { menu.PerformLayout(); menu.Size = menu.PreferredSize; Of(menu, "menu.png"); var sub = ((System.Windows.Forms.ToolStripMenuItem)menu.Items[3]).DropDown; sub.PerformLayout(); sub.Size = sub.PreferredSize; Of(sub, "numbers.png"); sub = System.Linq.Enumerable.First(System.Linq.Enumerable.OfType<System.Windows.Forms.ToolStripMenuItem>(menu.Items), i => i.Text == "Theme").DropDown; sub.PerformLayout(); sub.Size = sub.PreferredSize; Of(sub, "theme.png"); }
        using (var w = new SetupWindow(false, true, 2, place: new Installer(@"C:\Test", @"Software\DataHUDNone")) { Quiet = true }) { w.Location = new(-9000, -9000); w.StartPosition = System.Windows.Forms.FormStartPosition.Manual; w.Show(); System.Windows.Forms.Application.DoEvents(); Of(w, "setup.png"); }
        using (var w = new SetupWindow(false, false, 2, true, true) { Quiet = true }) { w.Location = new(-9000, -9000); w.StartPosition = System.Windows.Forms.FormStartPosition.Manual; w.Show(); System.Windows.Forms.Application.DoEvents(); Of(w, "setup-switch.png"); }
        using (var w = new Ask("CPU Temperature and FPS", "Windows doesn't share these. HWiNFO64 reads them: a separate program, free for personal use. It installs through Windows' own installer, starts with Windows and stays minimized. Windows asks for permission once.", "Install", 2) { Quiet = true }) { w.TopMost = false; w.Location = new(-9000, -9000); w.Show(); System.Windows.Forms.Application.DoEvents(); Of(w, "ask.png"); }
        var off = new HashSet<string> { "VRAM" };
        foreach (var (name, heat, hot) in new[] { ("full", true, 0), ("bare", false, 0), ("warm", true, 1), ("hot", true, 2) })
        {
            var h = new List<Sample>(); var dice = new Random(4);
            for (int i = 0; i < 300; i++)
            {
                double w = Math.Sin(i / 23.0) + Math.Sin(i / 61.0) * 0.7, n = dice.NextDouble();
                h.Add(new() { CpuTemp = heat ? 68 + w * 5 + n * 3 + hot * 13 : null, CpuLoad = 44 + w * 12 + n * 9, CpuClock = 5.05, CpuCoreMax = 60, GpuTemp = 61 + w * 3 + n, GpuLoad = 82 + w * 6 + n * 4, GpuClock = 2.81, RamUsed = 15.2 + w * 0.3, RamTotal = 32, VramUsed = 7.4 + w * 0.2, VramTotal = 16, Fps = heat ? 141 + w * 9 + n * 6 : null, FpsLow = heat ? 104 : null, InGame = heat, HwinfoOk = true, Ping = 11 + n * 3, PingOn = true, NetHealth = new("Stable", 0, 0, 30, 12) });
            }
            var last = h[299]; if (hot > 0) last = h[299] = last with { CpuTemp = hot == 1 ? 86 : 96 }; var tail = new List<Sample> { last }; var v = Program.Judge(tail); var cells = Program.Cells(last, off, false, false, true);
            foreach (bool light in new[] { false, true })
            {
                string end = name + (light ? "-light" : "") + ".png"; using (var card = new Card { Sharing = heat }) { card.Fill(last, v, h); if (light && heat) card.Note = name == "full" ? "This isn't signed by DataHUD, so it was not installed." : "Couldn't reach the DataHUD page. Try again later."; using var m = card.Shot(light, 2); m.Save(Path.Combine(to, "card-" + end)); }
                foreach (var (kind, hidden, tall) in new[] { ("strip-", false, false), ("hidden-", true, false), ("tall-", false, true) }) { using var s = Strip.Shot(cells, v, hidden, light, tall, 2); using var m = new Bitmap(s.Width + 40, s.Height + (tall ? 40 : 16), PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(m)) { g.Clear(light ? Color.FromArgb(238, 238, 240) : Color.FromArgb(32, 31, 30)); g.DrawImage(s, 20, tall ? 20 : 8, s.Width, s.Height); } m.Save(Path.Combine(to, kind + end)); }
            }
        }
    }
}
