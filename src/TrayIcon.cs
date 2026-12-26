using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DataHUD
{
    /// A monitor with a bar chart on it. The bars show the current status color.
    /// Everything sits on whole pixels, so the edges stay sharp at taskbar size.
    public static class TrayIcon
    {
        /// tile: the dark rounded square behind the app's own icon, so it shows up on any background.
        public static Bitmap Draw(int size, Color bars, bool lightTaskbar, bool tile)
        {
            var b = new Bitmap(size, size);
            using (var g = Graphics.FromImage(b))
            using (var body = new SolidBrush(lightTaskbar ? Color.FromArgb(45, 46, 50) : Color.FromArgb(240, 240, 240)))
            using (var middle = new SolidBrush(bars))
            {
                int n = size, at = 0;
                if (tile)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using (var back = new SolidBrush(Color.FromArgb(32, 33, 37))) using (var p = Round(size, size * 0.2f)) g.FillPath(back, p);
                    g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Default;
                    at = Math.Max(1, (int)Math.Round(size * 0.14)); n = size - 2 * at;
                }
                int u = Math.Max(1, (int)Math.Round(n / 16.0)), top = at + u / 2, h = n - 3 * u - u / 2; // u: line width, h: height of the screen
                g.FillRectangle(body, at, top, n, u); g.FillRectangle(body, at, top + h - u, n, u);
                g.FillRectangle(body, at, top, u, h); g.FillRectangle(body, at + n - u, top, u, h);
                int neck = 2 * u + n % 2, foot = 8 * u + n % 2;
                g.FillRectangle(body, at + (n - neck) / 2, top + h, neck, u);
                g.FillRectangle(body, at + (n - foot) / 2, top + h + u, foot, u + u / 2);
                // The middle bar is tallest: bars that only rise look like a signal meter. Spare pixels keep the row even on both sides.
                int room = n - 4 * u - 2 * u, side = room / 3 + (room % 3 == 2 ? 1 : 0), mid = room - 2 * side, tall = h - 4 * u + u / 2;
                int[] wide = { side, mid, side }; double[] high = { 0.5, 1, 0.72 };
                for (int i = 0, x = at + 2 * u; i < 3; x += wide[i] + u, i++)
                {
                    int y = (int)Math.Round(tall * high[i]);
                    g.FillRectangle(middle, x, top + h - 2 * u - y, wide[i], y);
                }
            }
            return b;
        }

        static GraphicsPath Round(float n, float r)
        {
            var p = new GraphicsPath(); r *= 2;
            p.AddArc(0, 0, r, r, 180, 90); p.AddArc(n - r, 0, r, r, 270, 90); p.AddArc(n - r, n - r, r, r, 0, 90); p.AddArc(0, n - r, r, r, 90, 90);
            p.CloseFigure(); return p;
        }
    }
}
