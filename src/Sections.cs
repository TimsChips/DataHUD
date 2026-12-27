using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace DataHUD;

/// The pencil opens one of these at a time. All of them together were taller than the screen, which shrank the whole panel.
public enum Section { Cards, Theme, Taskbar, Fun }

public sealed partial class Panel
{
    Section _section; Border _themeBox = null!;
    readonly Dictionary<Section, Button> _sections = new();
    static readonly Dictionary<Section, string> SectionTips = new()
    {
        [Section.Cards] = "Move, hide and edit the cards on each tab. Heat levels are on the Heat tab.",
        [Section.Theme] = "Colors, and how see-through the panel is.", [Section.Taskbar] = "Which numbers show on the taskbar, where they go and their color.", [Section.Fun] = "Not useful at all."
    };

    UIElement BuildSections()
    {
        var g = new UniformGrid { Rows = 1, Width = 290 };
        foreach (var s in Enum.GetValues<Section>())
        {
            var b = _sections[s] = new Button { Content = s.ToString(), FontSize = 12, Padding = new Thickness(4, 4, 4, 5), Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = SectionTips[s] };
            b.Click += (_, _) => ChooseSection(s); g.Children.Add(b);
        }
        return new Border { Child = g, Background = CardBack, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left };
    }

    /// Under the pencil and on All Data.
    internal Button BuildFresh()
    {
        var b = new Button { Content = "Reset Readings", FontSize = 11.5, MinWidth = 104, Padding = new Thickness(8, 4, 8, 5), Margin = new Thickness(0, 6, 0, -2), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Background = Raised, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Starts peaks, charts, ping stats and the lowest, average and highest on All Data fresh from now. Your layout and game history stay." };
        var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; back.Tick += (_, _) => { back.Stop(); b.Content = "Reset Readings"; };
        b.Click += (_, _) => { ResetReadings(); b.Content = "Started Fresh"; back.Stop(); back.Start(); }; return b;
    }

    public void ChooseSection(Section s)
    {
        if (Picking) Pick(false);
        if (_card != null) EditCard(null);
        // Keeps the height the cards had, so these buttons stay under the mouse.
        if (_section == Section.Cards && s != _section) _editor.MinHeight = Math.Min(900, _editor.ActualHeight + (_body.IsVisible ? _body.ActualHeight : 0) + (_glance.IsVisible ? _glance.ActualHeight : 0) + (_deepBody.IsVisible ? _deepBody.ActualHeight : 0)); // clicks faster than the drawing would add these up
        if (s == Section.Cards) _editor.MinHeight = 0;
        _section = s; ShowSection(); Hint();
    }

    /// Shows the chosen part of the editor, and the cards only when they are what is being edited. Clicking a tab goes back to its cards.
    void ShowSection()
    {
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
        _desk.Visibility = If(_section != Section.Cards); bool cards = _section == Section.Cards, glance = Showing == View.Glance, deep = Showing == View.Inspect;
        foreach (var (k, b) in _sections) { b.Foreground = k == _section ? Text : Dim; b.Background = k == _section ? Raised : System.Windows.Media.Brushes.Transparent; }
        _themeBox.Visibility = If(_section == Section.Theme); _stripBox.Visibility = If(_section == Section.Taskbar); _funBox.Visibility = If(_section == Section.Fun); ShowFun();
        _body.Visibility = If(cards && !deep); _tabBar.Visibility = If(!glance && !deep); _deepBar.Visibility = If(deep); _deepBody.Visibility = If(cards && deep); LightTabs(); _glance.Visibility = If(cards && glance); _editor.Margin = new Thickness(0, glance && !cards ? 12 : 0, 0, 0); ShowLevels();
    }
}
