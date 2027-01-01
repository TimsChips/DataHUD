using System;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

public sealed partial class Panel
{
    /// In Settings and on All Data.
    internal Button BuildFresh(string words = "Reset Readings")
    {
        var b = new Button { Content = words, FontSize = 11.5, MinWidth = words == "Reset" ? 0 : 104, Padding = new Thickness(8, 4, 8, 5), Margin = new Thickness(0, 6, 0, -2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Background = Raised, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Starts peaks, charts, ping stats and the lowest, average and highest on All Data fresh from now. Your layout and game history stay." };
        var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; back.Tick += (_, _) => { back.Stop(); b.Content = words; };
        b.Click += (_, _) => { ResetReadings(); b.Content = "Started Fresh"; back.Stop(); back.Start(); }; return b;
    }

    /// Shows the pages of the view that is open, with the pencil's bar above them.
    void ShowSection()
    {
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        bool glance = Showing == View.Glance, deep = Showing == View.Inspect;
        _body.Visibility = If(!deep && !Scrolls); ShowScroll(Scrolls && !glance && !(deep && Listing)); _tabBar.Visibility = If(!glance && !deep && !Scrolls); _deepBar.Visibility = If(deep && !Scrolls); _deepBody.Visibility = If(deep && (!Scrolls || Listing)); LightTabs(); _glance.Visibility = If(glance);
    }
}
