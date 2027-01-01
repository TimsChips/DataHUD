using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// The switches under each title. A tile is a card of the one page; on or off is saved in the layout, like a card the pencil hides.
public sealed partial class Panel
{
    /// Whether the switches show. Only until DataHUD closes; it is no setting.
    bool _tilesOpen { get => _sheet?.Switches == true; set { if (_sheet != null) _sheet.Switches = value; } }
    readonly Button _tiles = new() { Content = "Tiles", FontSize = 12, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(6, -3, 0, -3), VerticalAlignment = VerticalAlignment.Center, Background = Raised, Foreground = Text, Template = Pill(), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Choose which tiles are on the page. A section without any leaves it." };

    /// What a tile is called where its card's own name isn't enough: next to others with the same name, or on its own.
    static readonly Dictionary<string, string> TileNames = new()
    {
        [CpuDial] = "CPU", [GpuDial] = "GPU", ["Overview/CPU"] = "CPU Details", ["Overview/GPU"] = "GPU Details", ["Gaming/Frame Rate"] = "Frame Rate Details", [HeatRoom] = "Room Before Too Hot", [AppTable] = "Apps by Use", ["Apps/CPU"] = "Apps by CPU", ["Apps/RAM"] = "Apps by RAM", ["Apps/GPU"] = "Apps by GPU",
        ["Overview/Game"] = "Game Summary", ["Overview/Temperature"] = "Temperature Chart", ["Overview/Network"] = "Network Summary",
        ["Graphs/Game"] = "Game Graphs", ["Graphs/CPU"] = "CPU Graphs", ["Graphs/GPU"] = "GPU Graphs", ["Graphs/System"] = "System Graphs", ["Device/Device"] = "Hardware and Windows", ["CPU/Sensors"] = "CPU Sensors", ["GPU/Sensors"] = "GPU Sensors"
    };
    internal static string TileName(string id) => TileNames.TryGetValue(id, out var n) ? n : id[(id.IndexOf('/') + 1)..];

    void BuildTiles()
    {
        var head = (DockPanel)_customize.Parent; DockPanel.SetDock(_tiles, Dock.Right); head.Children.Insert(head.Children.IndexOf(_pop) + 1, _tiles); // docked from the right, so it stands left of the extra window's button
        _tiles.Click += (_, _) => ShowSwitches(!_tilesOpen);
        ShowTiles();
    }
    /// The switches of the page that was just made.
    void AddSwitches()
    {
        foreach (var s in _sections)
        {
            foreach (string id in s.Standard) { var b = SwitchOf(s, id); s.Buttons[id] = b; s.Chips.Children.Add(b); }
            s.Nothing.Margin = new Thickness(2, 0, 0, 10); var inside = Inside(s); s.Says.Margin = new Thickness(0, 0, 0, 11); s.Says.Visibility = Visibility.Collapsed; inside.Children.Insert(0, s.Says); inside.Children.Insert(1, s.Chips); inside.Children.Insert(2, s.Nothing); s.Flow.CanBeEmpty = true; s.Flow.Changed += ShowTiles;
        }
    }

    Button SwitchOf(Section s, string id)
    {
        var dot = new Ellipse { Width = 9, Height = 9, StrokeThickness = 1.5, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center }; var words = T(TileName(id), 12, Dim);
        var edge = new Border { CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1), Padding = new Thickness(9, 3, 11, 4), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, words } } };
        var b = new Button { Content = edge, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 6), Template = Pill(), Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, Tag = (Action<bool>)(on =>
        {
            edge.Background = on ? Raised : Brushes.Transparent; edge.BorderBrush = on ? Raised : Theme.Edge; words.Foreground = on ? Text : Dim; dot.Stroke = on ? Theme.Accent : Dim; dot.Fill = on ? Theme.Accent : Brushes.Transparent;
        }) };
        b.Click += (_, _) => FlipTile(s, id); return b;
    }

    /// Switches one tile on or off.
    void FlipTile(Section s, string id)
    {
        if (s.Flow.Pieces.FirstOrDefault(p => p.Id == id) is not { } p) return;
        s.Flow.Flip(p); s.Flow.Editing = s.Flow.Editing; // the first saves it, the second shows or hides it
        ShowTiles(); if (p.On) { Freshen(s); Redraw(); }
    }

    void ShowSwitches(bool on) { if (!Scrolling || Customizing || _alone) return; _tilesOpen = on; ShowTiles(); }

    /// A section without tiles leaves the page and the row of names, except while the switches show or cards are being edited.
    void ShowTiles()
    {
        if (!Scrolls) { OfferTiles(); return; } if (_sections.Count == 0 || _alone) return;
        bool Has(Section s) => s.Flow.Pieces.Any(p => p.On); // also one that waits for a game
        if (!_sections.Any(Has)) _tilesOpen = true; // or there would be no way back
        bool all = _tilesOpen || Customizing;
        for (int i = 0; i < _sections.Count; i++)
        {
            var s = _sections[i]; bool has = Has(s), here = has || all;
            s.Nap.Visibility = If(here); s.Chips.Visibility = If(_tilesOpen && !Customizing); s.Nothing.Visibility = If(!has && !Customizing); s.Says.Visibility = If(s.Says.Text != "");
            foreach (var p in s.Flow.Pieces) if (s.Buttons.TryGetValue(p.Id, out var b)) { ((Action<bool>)b.Tag)(p.On); System.Windows.Automation.AutomationProperties.SetName(b, $"{TileName(p.Id)}, {(p.On ? "On" : "Off")}"); }
            _rowNames[i].Visibility = If(here); _nameRow.ColumnDefinitions[i].Width = here ? new GridLength(RowNames[i].Length + 4, GridUnitType.Star) : new GridLength(0);
        }
        OfferTiles(); _tiles.Foreground = _tilesOpen ? Theme.Accent : Text;
        Tend(); PlaceTitles(); Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => LightNames(false)); // once the row is laid out again
        static Visibility If(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The button is only there while the page itself shows.
    void OfferTiles() => _tiles.Visibility = Scrolling && !Customizing && !InSettings && !InTour ? Visibility.Visible : Visibility.Collapsed;
    internal bool TilesOffered => _tiles.Visibility == Visibility.Visible;

    /// Developer check: the switches as they are now.
    internal (bool Shown, string[] On, string[] Off) TilesNow(string section) { var s = _sections.First(x => x.Name == section); return (s.Chips.Visibility == Visibility.Visible, s.Flow.Pieces.Where(p => p.On).Select(p => p.Id).ToArray(), s.Flow.Pieces.Where(p => !p.On).Select(p => p.Id).ToArray()); }
    internal void PressTiles() => _tiles.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    internal void PressTile(string section, string id) => _sections.First(x => x.Name == section).Buttons[id].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
}
