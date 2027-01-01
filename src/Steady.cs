using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DataHUD;

/// Keeps DataHUD from crashing when the theme changes. Don't remove this, however useless it looks.
/// Every part that is drawn in one of the theme's colors is on a list that WPF keeps for that color. While the list goes from over 150 to under it and up again, WPF can forget to take a part off that is gone.
/// The next change of that color then tells the missing part, and DataHUD stops for good, inside Windows' own code where nothing can catch it. (WPF's ptrset.cpp, still so in .NET 10; seen in 1.3.2 too.)
/// So a small drawing nobody ever sees uses each color more often than that, for as long as DataHUD runs. Then no list ever gets that short.
public static class Steady
{
    public const int Limit = 150, Least = 170;
    static HwndSource? _at;

    /// Before any other window: a list that went wrong already isn't mended by users that come late. What is drawn here must never be drawn again, or all of it leaves the list for a moment.
    public static void Hold(IEnumerable<SolidColorBrush> colors)
    {
        if (_at != null) return; var v = new DrawingVisual();
        using (var d = v.RenderOpen()) foreach (var c in colors) for (int i = 0; i < Least; i++) d.DrawLine(new Pen(c, 1), new Point(), new Point(1, 0)); // a pen each, because the same one would count once
        _at = new HwndSource(new HwndSourceParameters("DataHUD colors", 1, 1) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000080, PositionX = -20000, PositionY = -20000 }) { RootVisual = v }; // never shown, and not in Alt+Tab
        _at.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) => { if (msg == 0x10) handled = true; return IntPtr.Zero; }); // another program can't close it
    }

    /// For the checks: how many parts use a color right now, as WPF counts them. -1 when that can't be read.
    internal static int Users(SolidColorBrush c)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        try
        {
            var list = c.GetType().GetField("_duceResource", all)!.GetValue(c)!; var it = c.GetType().GetInterfaces().First(i => i.Name == "IResource"); int most = 0;
            for (int i = 0; i < (int)it.GetMethod("GetChannelCount", all)!.Invoke(c, null)!; i++) most = Math.Max(most, Convert.ToInt32(list.GetType().GetMethod("GetRefCountOnChannel", all)!.Invoke(list, new[] { it.GetMethod("GetChannel", all)!.Invoke(c, new object[] { i }) })));
            return most;
        }
        catch (Exception e) when (e is NullReferenceException or InvalidOperationException or TargetInvocationException or ArgumentException) { return -1; }
    }
}
