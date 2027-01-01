using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// The way to Settings that everyone sees: a gear with its name at the right end of the panel's header, in every view. Before, there was only a right-click, which nobody could know about.
public sealed partial class Panel
{
    /// Like Tiles beside it. The word always stays: a gear alone is one more small sign to guess.
    readonly Button _door = new() { FontSize = 12, Padding = new Thickness(9, 4, 10, 5), Margin = new Thickness(4, -3, 0, -3), VerticalAlignment = VerticalAlignment.Center, Background = Raised, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand };

    /// Goes into the header first, so it is the one at the far right. An extra window has none, because it has no settings of its own.
    void BuildDoor(DockPanel head)
    {
        if (Own) return;
        var gear = new TextBlock { Text = "\uE713", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        _door.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { gear, new TextBlock { Text = "Settings", VerticalAlignment = VerticalAlignment.Center } } };
        AutomationProperties.SetName(_door, "Settings"); _door.Click += (_, _) => { if (InSettings) CloseSettings(); else OpenSettings(); };
        DockPanel.SetDock(_door, Dock.Right); head.Children.Add(_door);
    }

    /// Looks pressed while Settings is open. A second click goes back.
    void ShowDoor()
    {
        _door.Background = InSettings ? Theme.Button : Raised; _door.ToolTip = InSettings ? "Back to the panel." : "Everything you can change, with a search box.";
        AutomationProperties.SetItemStatus(_door, InSettings ? "Open" : "");
    }

    // ---- for the checks ----

    internal bool HasDoor => _door.Parent != null;
    internal bool DoorPressed => _door.Background == Theme.Button;
    internal void PressDoor() => _door.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    /// The buttons of the header that show, from left to right.
    internal string HeaderNow => string.Join("|", ((DockPanel)_customize.Parent).Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible).Reverse().Select(b => AutomationProperties.GetName(b) is { Length: > 0 } name ? name : b.Content as string));
    /// How wide the headline may be, and how wide it is.
    internal (double Room, double Needs) HeadlineNow
    {
        get
        {
            var t = new TextBlock { Text = _title.Text, FontSize = _title.FontSize, FontWeight = _title.FontWeight, FontFamily = FontFamily }; t.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            return (_title.ActualWidth, t.DesiredSize.Width);
        }
    }
}

public sealed partial class Strip
{
    /// The last line of every number's hover text. Both hold wherever the numbers are: on any monitor, off the taskbar and over a game.
    internal const string Ways = "Click for details. Right-click for Settings.";
    /// Not on the copy that only shows how the numbers would look over a game: a click there does nothing.
    string Told(string says) => _sample ? says : says == "" ? Ways : says + "\n\n" + Ways;

    /// For the checks: what each number that shows says when it is pointed at.
    internal Dictionary<string, string?> TipsNow => _items.Where(i => i.Value.box.Visibility == Visibility.Visible).ToDictionary(i => i.Key, i => i.Value.box.ToolTip as string);
}
