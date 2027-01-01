using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;

namespace DataHUD;

/// A searchable list of every HWiNFO reading, each with a word that says whether it is added already.
public sealed class Picker : StackPanel
{
    readonly ObservableCollection<AllData.Item> _items = new();
    readonly System.Windows.Controls.TextBox _seek;
    readonly AllData _all;
    readonly Func<int, bool> _added;
    readonly Action<int> _toggle;

    public Picker(AllData all, double height, Func<int, bool> added, Action<int> toggle)
    {
        _all = all; _added = added; _toggle = toggle; Resources.MergedDictionaries.Add(all.Resources);
        _seek = new() { FontSize = 13, Padding = new Thickness(8, 6, 8, 6), Background = Panel.Raised, Foreground = Panel.Text, CaretBrush = Panel.Text, BorderBrush = Theme.Edge, BorderThickness = new Thickness(1) };
        System.Windows.Automation.AutomationProperties.SetName(_seek, "Search readings to add");
        var hint = new TextBlock { Text = "Search, for example voltage, fan or SSD", FontSize = 13, Foreground = Panel.Dim, Margin = new Thickness(12, 7, 0, 0), IsHitTestVisible = false };
        _seek.TextChanged += (_, _) => { hint.Visibility = _seek.Text == "" ? Visibility.Visible : Visibility.Hidden; Fill(); };
        var list = all.List(_items, "Pick"); list.Height = height; list.Margin = new Thickness(0, 6, -6, 6);
        list.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, e) => { if ((e.OriginalSource as Button)?.DataContext is AllData.Item it) Press(it); }));
        Children.Add(new Grid { Children = { _seek, hint } }); Children.Add(list);
        all.Reshaped += Fill; all.Refreshed += () => { if (IsVisible) foreach (var p in _items) if (!p.Head) p.Set(_all.Raw[p.Index]); };
        IsVisibleChanged += (_, _) => { if (IsVisible) { _seek.Text = ""; Fill(); _seek.Focus(); } else _items.Clear(); };
    }

    void Press(AllData.Item it) { _toggle(it.Index); Mark(); }

    void Fill()
    {
        _items.Clear(); if (!IsVisible) return;
        var words = _seek.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries); string group = "\0"; var have = new HashSet<string>();
        for (int i = 0; i < _all.Raw.Count; i++)
        {
            var r = _all.Raw[i];
            if (!AllData.Matches(r, words) || !have.Add(AllData.IdOf(r))) continue;
            if (r.Sensor != group) { group = r.Sensor; _items.Add(new() { Name = Layout.Shown(group), Head = true }); }
            var it = new AllData.Item { Name = AllData.Say(r.Label), Tip = AllData.Explain(r.Label, $"{r.Label}, from {Layout.Shown(r.Sensor)}"), Index = i }; it.Set(r); _items.Add(it);
        }
        if (_items.Count == 0) _items.Add(new() { Name = _all.Raw.Count == 0 ? "No data from HWiNFO" : "Nothing matches.", Head = true });
        Mark();
    }

    /// Updates the Add and Added words without losing the scroll position.
    public void Mark()
    {
        if (IsVisible) foreach (var it in _items) if (!it.Head) { it.Act = _added(it.Index) ? "Added" : "Add"; it.Set(_all.Raw[it.Index]); }
    }

    public static Button Opener(string text, Action click)
    {
        var b = new Button { FontSize = 12, Padding = new Thickness(11, 4, 11, 5), Margin = new Thickness(0, 2, 0, 8), Foreground = Panel.Text, Template = Panel.Pill(), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand };
        b.Tag = text; Show(b, false); b.Click += (_, _) => click(); return b;
    }
    public static void Show(Button opener, bool open) { opener.Content = open ? "Close List" : opener.Tag; opener.Background = open ? Panel.Raised : Theme.Button; }

    /// Developer check: presses the first reading whose name starts with this.
    public void Press(string search, string name)
    {
        _seek.Text = search;
        foreach (var it in _items) if (!it.Head && it.Name.StartsWith(name, StringComparison.Ordinal)) { Press(it); return; }
        throw new InvalidOperationException($"no reading {name}");
    }
}
