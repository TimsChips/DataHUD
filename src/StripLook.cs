using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DataHUD;

/// How the numbers on the taskbar are laid out: four styles and three spacings. Every column is as wide as its text plus the same gap, whatever it says.
public sealed partial class Strip
{
    /// Id, name and what it does. The first is the usual one and is saved as nothing.
    public static readonly (string? Id, string Name, string Tip)[] Styles =
    {
        (null, "Stacked", "Each number above its name."),
        ("Grouped", "Grouped", "Temperature and load side by side, with one name under both."),
        ("Line", "One Line", "Names in front of the numbers, and bigger numbers."),
        ("Bare", "Compact", "Bigger numbers with only a letter: C for CPU, G for GPU, R for RAM."),
    };
    public static readonly (string? Id, string Name)[] Spaces = { ("Tight", "Tight"), (null, "Normal"), ("Roomy", "Roomy") };
    public static string? Known(string? id, bool space = false) => (space ? Spaces.Any(x => x.Id == id) : Styles.Any(x => x.Id == id)) ? id : null;

    static string? _style, _space;
    /// For every strip. Call Restyle on each afterwards.
    public static void Look(string? style, string? space) => (_style, _space) = (Known(style), Known(space, true));
    public void Restyle() { _widest.Clear(); Dress(); if (IsVisible) { UpdateLayout(); Place(); } }

    double Gap => _space switch { "Tight" => 6, "Roomy" => 20, _ => 12 };
    double Column => _space switch { "Tight" => 26, "Roomy" => 40, _ => Pitch };
    const double Between = 5; // the two numbers of a pair

    static readonly Dictionary<(string, string, double, bool, bool), double> _measured = new(); // digits are all equally wide, so there are few of these
    static double Measure(string text, string unit, double size, bool bold, bool name = false)
    {
        var key = (new string(text.Select(c => char.IsAsciiDigit(c) ? '8' : c).ToArray()), unit, size, bold, name); if (_measured.TryGetValue(key, out var w)) return w;
        TextBlock t; if (name) t = new TextBlock { Text = text, FontSize = size }; else { var n = new Num(size, null, bold); n.Set(key.Item1, unit); t = n; }
        t.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        t.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity)); if (_measured.Count > 400) _measured.Clear(); return _measured[key] = t.DesiredSize.Width;
    }

    /// The room a number needs. It grows at once and shrinks after half a minute, so 99 and 100 taking turns don't make the taskbar twitch.
    readonly Dictionary<string, (double W, long At)> _widest = new();
    double Need(string id, Num n)
    {
        var (text, unit) = n.Shown; if (text.Any(char.IsLetter)) { _widest.Remove(id); return Measure(text, unit, n.FontSize, true); }
        double w = Math.Max(Measure(text, unit, n.FontSize, true), Measure("88", unit, n.FontSize, true)); long now = Environment.TickCount64;
        if (_widest.TryGetValue(id, out var was) && was.W > w && now - was.At < 30_000) return was.W;
        _widest[id] = (w, now); return w;
    }

    /// Developer check: every style and spacing, with what the last place can say, on a dark and a light taskbar. pixels: Windows' scale, such as 1.25.
    public static void Looks(string file, double pixels, double big)
    {
        var all = new StackPanel(); var why = new List<string>(); var (style, space) = (_style, _space);
        NetHealth H(string w) => new(w, w == "Drops" ? 3 : 0, w == "Spikes" ? 4 : 0, 30, 9);
        var says = new (string Name, Sample S)[] { ("number", new() { Ping = 9, GamePing = 34, Server = "x", ServerOf = "Game", Played = true }), ("Stable", new() { Ping = 9, ServerOf = "Game", Played = true, NetHealth = H("Stable") }), ("spikes", new() { Ping = 9, ServerOf = "Game", Played = true, NetHealth = H("Spikes") }), ("host", new() { Ping = 9, ServerOf = "Game", Played = true, Hosting = true, NetHealth = H("Stable") }), ("loss", new() { Ping = 9, GamePing = 134, Server = "x", ServerOf = "Game", Played = true, GameHealth = H("Drops") }), ("offline", new() { ServerOf = "Game", Played = true, NetHealth = H("Down") }), ("100%", new() { Ping = 9, GamePing = 8, Server = "x", ServerOf = "Game", Played = true }) };
        foreach (var (id, name, _) in Styles) foreach (var (gap, air) in Spaces)
        {
            Look(id, gap); var line = new WrapPanel { Width = 1900 };
            foreach (var (what, s) in says)
            {
                bool full = what == "100%", light = what == "host"; s.CpuTemp = full ? 101 : 76; s.CpuLoad = full ? 100 : 40; s.GpuTemp = 53; s.GpuLoad = full ? 100 : 88; s.RamUsed = 27; s.RamTotal = 32; s.Fps = full ? 144 : 49; s.InGame = s.PingOn = s.HwinfoOk = true;
                var strip = new Strip(IntPtr.Zero, false) { Wanted = false }; strip._light = light; strip.Recolor(); strip.Big = big; strip.Update(s, new Verdict(full ? Level.Hot : Level.Good, "", "") { Heat = full ? 2 : 0 }, new List<Raw>()); strip.SetHidden(false); strip.Content = null;
                line.Children.Add(new Border { Background = new SolidColorBrush(light ? Color.FromRgb(238, 238, 238) : Color.FromRgb(28, 28, 28)), Height = 48, Margin = new Thickness(0, 0, 4, 0), Child = strip._box }); strip.Close();
                strip._box.UpdateLayout(); foreach (StackPanel b in strip._row.Children) if (b.Visibility == Visibility.Visible) { var (i, it) = strip._items.First(x => x.Value.box == b); double w = Measure(it.value.Shown.Text, it.value.Shown.Unit, it.value.FontSize, true); if (w > b.Width + 0.6 || it.label.Visibility == Visibility.Visible && it.label.RenderTransform == Transform.Identity && Measure(it.label.Text, "", 9.5, false, true) > b.Width + 0.6) why.Add($"cut off: {name}, {air}, {what}, {i}"); }
            }
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background); all.Children.Add(new TextBlock { Text = $"{name}, {air}", FontSize = 11, Margin = new Thickness(4, 5, 0, 2) }); all.Children.Add(line);
        }
        // At the side, and one strip that goes through every style like pointing at the menu does: it has to end up as a new one would.
        Strip Made(bool side, double wide = 48) { var x = new Strip(IntPtr.Zero, false) { Wanted = false }; x._light = false; x.Recolor(); if (side) x.Shape(true, wide); x.Update(says[0].S, new Verdict(Level.Good, "", ""), new List<Raw>()); x.Dress(); return x; }
        void Rest() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background); // lets Windows clear up the closed windows
        string Sizes(Strip x) => string.Join(" ", x._row.Children.Cast<StackPanel>().Select(b => { var it = x._items.First(i => i.Value.box == b).Value; return $"{b.Width}/{b.Orientation}/{b.Children.IndexOf(it.label)}/{it.label.Visibility}/{it.value.FontSize}/{it.value.TextAlignment}/{it.value.Margin.Left}/{it.label.Margin.Left}/{it.label.RenderTransform.Value.OffsetX}"; }));
        var turns = Made(false); var sides = new WrapPanel { Width = 1900 }; var lows = new WrapPanel { Width = 1900 };
        foreach (var way in new[] { 0, 1 }) foreach (var (id, name, _) in way == 0 ? Styles : Styles.Reverse()) foreach (var (gap, air) in Spaces)
        {
            Look(id, gap); turns.Restyle(); var one = Made(false); var same = Sizes(turns) == Sizes(one); one.Close(); Rest(); if (!same) why.Add($"differs after switching: {name}, {air}");
            if (way == 0 && gap == null) foreach (var (wide, what) in new[] { (48.0, 0), (48, 3), (48, 5), (48, 4), (48, 2), (62, 1) }) { var t = Made(true, wide); t.Update(says[what].S, new Verdict(Level.Good, "", ""), new List<Raw>()); t.UpdateLayout(); t.Content = null; var b = new Border { Background = new SolidColorBrush(Color.FromRgb(28, 28, 28)), Width = wide, Margin = new Thickness(0, 0, 8, 0), Child = t._box }; sides.Children.Add(b); b.Measure(new System.Windows.Size(wide, 9999)); foreach (StackPanel c in t._row.Children) if (c.Visibility == Visibility.Visible && c.DesiredSize.Width > wide) why.Add($"too wide at the side: {name}, {what}, {t._items.First(x => x.Value.box == c).Key} {c.DesiredSize.Width:0}"); t.Close(); }
            if (way == 0 && gap == null) foreach (double low in new[] { 32.0, 24 }) { var t = Made(false); t.Shape(false, low); t.UpdateLayout(); t.Content = null; t._box.Measure(new System.Windows.Size(9999, 9999)); if (t._box.DesiredSize.Height > low + 0.5) why.Add($"too tall for a taskbar of {low}: {name} {t._box.DesiredSize.Height:0.0}, numbers {t._row.DesiredSize.Height:0.0}"); lows.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(28, 28, 28)), Height = low, Margin = new Thickness(0, 0, 8, 4), Child = t._box }); t.Close(); }
        }
        all.Children.Add(new TextBlock { Text = "Small taskbars, 32 and 24 high", FontSize = 11, Margin = new Thickness(4, 5, 0, 2) }); all.Children.Add(lows);
        all.Children.Add(new TextBlock { Text = "At the side", FontSize = 11, Margin = new Thickness(4, 5, 0, 2) }); all.Children.Add(sides);
        (_style, _space) = (style, space); System.Windows.Documents.TextElement.SetFontFamily(all, new FontFamily("Segoe UI Variable Text, Segoe UI")); all.Background = System.Windows.Media.Brushes.White;
        all.Measure(new System.Windows.Size(1900, 9999)); all.Arrange(new Rect(all.DesiredSize)); all.UpdateLayout();
        var pic = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(all.ActualWidth * pixels), (int)(all.ActualHeight * pixels), 96 * pixels, 96 * pixels, PixelFormats.Pbgra32); pic.Render(all);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pic)); using (var f = System.IO.File.Create(file)) enc.Save(f);
        System.IO.File.WriteAllLines(file + ".txt", why.Count == 0 ? new[] { "nothing cut off" } : why.ToArray());
    }

    /// Short marks for the style without names: a letter in front, or a unit behind, so every number still says what it is.
    static readonly Dictionary<string, (string Front, string Back)> Marks = new() { ["CPU"] = ("C", ""), ["CPU %"] = ("C", ""), ["GPU"] = ("G", ""), ["GPU %"] = ("G", ""), ["RAM"] = ("R", ""), ["VRAM"] = ("V", ""), ["DRIVE"] = ("D", ""), ["FPS"] = ("", "fps"), ["LOW"] = ("", "low"), ["PING"] = ("", "ms"), ["DOWN"] = ("↓", "") };
    readonly Dictionary<string, (TextBlock Front, TextBlock Back)> _marks = new();
    (TextBlock Front, TextBlock Back) MarksOf(string id)
    {
        if (_marks.TryGetValue(id, out var m)) return m; var words = Marks[id];
        TextBlock One(string t, Thickness at) => new() { Text = t, FontSize = 10.5, Opacity = 0.65, Margin = at, VerticalAlignment = VerticalAlignment.Center };
        return _marks[id] = (One(words.Front, new(0, 0, 3, 0)), One(words.Back, new(3, 0, 0, 0)));
    }

    /// Gives every number its place inside its column, and the column its width.
    void Dress()
    {
        string? style = _style; double gap = Gap; var shown = _row.Children.Cast<StackPanel>().Where(b => b.Visibility == Visibility.Visible).Select(b => _items.First(i => i.Value.box == b)).ToList();
        if (_tall && style == "Line") style = "Bare"; // whole names don't fit beside a number there, letters do
        bool big = style is "Line" or "Bare"; foreach (var (_, it) in shown) it.value.Size = big ? _tall ? 13 : 14 : 12; // all of them first: a pair is measured together
        for (int k = 0; k < shown.Count; k++)
        {
            var (id, (box, value, label)) = shown[k]; bool fix = id == "CPU" && label.Text != "CPU", said = value.Shown.Text.Any(char.IsLetter);
            bool Pair(int a) => style != null && a >= 0 && a + 1 < shown.Count && shown[a + 1].Key == shown[a].Key + " %" && shown[a].Value.label.Text == shown[a].Key; // not while the CPU's name asks to restart HWiNFO64
            bool first = Pair(k), second = Pair(k - 1), alarm = fix || id == "PING" && label.Text is not ("PING" or "NET" or "HOST"); // what a person has to know is never left out
            // A word or a dash says nothing without its name, so those keep it.
            bool marks = style == "Bare" && !alarm && !said && Marks.TryGetValue(id, out var its) && (its.Back == "" || value.Shown.Text != "–"), line = big && !(_tall && (alarm || said || id[0] == '+')), above = _tall && style == "Grouped"; // at the side a pair stands under its name
            double need = Need(id, value), name = Measure(label.Text, "", label.FontSize, false, true); var (front, back) = marks ? MarksOf(id) : default;
            var parts = new List<UIElement>(); if (marks) { if (Marks[id].Front != "" && !(second && !_tall)) parts.Add(front); parts.Add(value); if (Marks[id].Back != "") parts.Add(back); } else if (line || above) { parts.Add(label); parts.Add(value); } else { parts.Add(value); parts.Add(label); }
            if (!box.Children.Cast<UIElement>().SequenceEqual(parts)) { box.Children.Clear(); foreach (var p in parts) box.Children.Add(p); }
            foreach (var p in new[] { front, back }) if (p != null) p.Foreground = Ink;
            box.Orientation = line ? System.Windows.Controls.Orientation.Horizontal : System.Windows.Controls.Orientation.Vertical; box.VerticalAlignment = VerticalAlignment.Center;
            label.VerticalAlignment = line ? VerticalAlignment.Center : VerticalAlignment.Stretch; label.RenderTransform = Transform.Identity; double fit = _tall && !fix ? Math.Max(0.75, Math.Min(1, 44 / name)) : 1; label.LayoutTransform = fit < 1 ? new ScaleTransform(fit, fit) : Transform.Identity; if (_tall && !fix) label.MaxWidth = 44 / fit + 1; // a long name gets a little smaller before it is cut
            label.Visibility = !second || marks ? Visibility.Visible : line || above ? Visibility.Collapsed : Visibility.Hidden;
            value.Margin = new Thickness(0); label.Margin = new Thickness(0); box.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            if (_tall)
            {
                value.TextAlignment = TextAlignment.Center; box.Margin = new Thickness(0, 0, 0, first && above ? 0 : 5); box.Width = double.NaN; box.MinWidth = line ? 0 : fix ? 46 : Math.Min(46, Math.Max(Pitch, need + 4)); continue;
            }
            box.MinWidth = 0; value.TextAlignment = first && !line ? TextAlignment.Right : second || line ? TextAlignment.Left : TextAlignment.Center; value.Margin = second ? new Thickness(Between, 0, 0, 0) : new Thickness(0);
            if (line)
            {
                double before = second ? 0 : gap / 2, extra = 0; foreach (var p in parts) if (p == front) extra += 3 + Measure(front!.Text, "", front.FontSize, false, true); else if (p == back) extra += 3 + Measure(back!.Text, "", back.FontSize, false, true); else if (p == label && label.Visibility == Visibility.Visible) { extra += name + 4; label.Margin = new Thickness(before, 0, 4, 0); }
                if (front != null) front.Margin = new Thickness(before, 0, 3, 0); if (parts[0] == value && !second) value.Margin = new Thickness(before, 0, 0, 0);
                box.Width = Math.Ceiling(before + extra + (second ? Between : 0) + need + (first ? 0 : gap / 2)); continue;
            }
            if (first)
            {
                double other = Need(shown[k + 1].Key, shown[k + 1].Value.value), w = Math.Ceiling(need + gap / 2); box.Width = w; // the name goes under the middle of both
                label.RenderTransform = new TranslateTransform(Math.Round(w - need + (need + Between + other) / 2 - w / 2, 1), 0); continue;
            }
            if (second) { box.Width = Math.Ceiling(Between + need + gap / 2); continue; }
            box.Width = Math.Ceiling(Math.Max(Column, Math.Max(need, name) + (said || alarm || id[0] == '+' ? gap - 2 : 2)));
        }
    }
}
