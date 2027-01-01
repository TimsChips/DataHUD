using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// The quick tour: three small steps in the panel, and the real numbers on the taskbar change along. Offered once by Setup after a first install, and in Settings. It never starts by itself.
public sealed partial class Panel
{
    /// The day someone last took the tour. The sharing question then waits for another day; nothing else about it changes.
    public static DateTime? TourDay; static bool ToursToday => TourDay is { } d && d.Date == GamePings.Today().Date;
    TourView? _tour; public bool InTour => _tour != null;

    public void StartTour()
    {
        if (Own || Can is not { } d) return; EndTour(); CloseSettings(); Customize(false); CameFrom(-1); var t = _tour = new TourView(this, d); t.Step(0); Hint();
        Swap(() => { if (_tour != t) return; _pageBox.Child = t; _pageBox.Visibility = Visibility.Visible; _main.Visibility = Visibility.Collapsed; Width = Wide * _zoom; });
    }
    /// What was chosen on the way stays, because it is an ordinary choice. The demo ends at once.
    public void EndTour()
    {
        if (_tour is not { } t) return; _tour = null; t.Leave();
        Swap(() => { if (_tour != null || _page != null) return; _pageBox.Child = null; _pageBox.Visibility = Visibility.Collapsed; _main.Visibility = Visibility.Visible; Width = Wide * _zoom; Hint(); Redraw(); Arrive(); });
    }

    /// For the checks: the title of the step, and a press on one of its buttons.
    public string TourShown => _tour?.Title ?? "";
    public bool PressTour(string button) => _tour?.Press(button) == true;

    sealed class TourView : StackPanel
    {
        readonly Panel _p; readonly Does _d; readonly string? _layout, _style, _space; int _step; public string Title { get; private set; } = "";
        string? Mine() => _p._layout.IsStandard ? null : System.Text.Json.JsonSerializer.Serialize(_p._layout);
        bool Changed => Mine() != _layout || _d.Set.StripStyle != _style || _d.Set.StripSpacing != _space;

        public TourView(Panel p, Does d) { _p = p; _d = d; _layout = Mine(); _style = d.Set.StripStyle; _space = d.Set.StripSpacing; Margin = new Thickness(0, 13, 0, 12); }

        public void Leave() { Rest(); _p._chips.Margin = default; (_p._chips.Parent as System.Windows.Controls.Panel)?.Children.Remove(_p._chips); }
        void Rest() { _d.Demo(null); _d.Try(_d.Set.StripStyle, _d.Set.StripSpacing); }

        public void Step(int n)
        {
            Rest(); (_p._chips.Parent as System.Windows.Controls.Panel)?.Children.Remove(_p._chips); Children.Clear(); _step = n;
            var box = new StackPanel(); void Words(string s) { var t = T(s, 13, Dim); t.LineHeight = 19; t.Margin = new Thickness(0, 4, 0, 12); box.Children.Add(t); }
            void Head(string s) { Title = s; box.Children.Add(T(s, 17, Text, true)); }
            if (n < 3) { var at = T($"Step {n + 1} of 3", 11.5, Dim); at.Margin = new Thickness(0, 0, 0, 2); box.Children.Add(at); }
            if (n == 0)
            {
                Head("Choose Your Numbers"); Words("Click one to show or hide it, and watch your taskbar. Drag to reorder." + (_d.Set.Strip ? "" : " Your numbers are off right now: right-click the DataHUD icon by the clock and choose Show Numbers to see them.")); _p.FillChips(true); _p._chips.Margin = new Thickness(0, 0, 0, 6); box.Children.Add(_p._chips);
            }
            else if (n == 1)
            {
                Head("See What Too Hot Looks Like"); Words("Click through these and watch the number on your taskbar. This is only a demo with made-up temperatures, and nothing is saved or sent.");
                var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; var all = new[] { ("Fine", Level.Good), ("Warm", Level.Warn), ("Hot", Level.High), ("Too Hot", Level.Hot) };
                foreach (var (name, level) in all)
                {
                    var sign = new Sign { Level = level, Fill = Colors[level], Width = 11, Height = 11, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                    var b = Small(new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, T(name, 12.5, Text) } }, name); b.Click += (_, _) => { _d.Demo(level); foreach (Button o in row.Children) o.Background = o == b ? Theme.Button : Raised; }; row.Children.Add(b);
                }
                box.Children.Add(row);
            }
            else if (n == 2)
            {
                Head("Try a Style"); Words("Point at one to see it on your taskbar, and click the one you like."); var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; var space = _d.Set.StripSpacing;
                void Mark() { foreach (Button o in row.Children) o.Background = (string?)o.Tag == Strip.Known(_d.Set.StripStyle) ? Theme.Button : Raised; }
                foreach (var (id, name, tip) in Strip.Styles)
                {
                    var b = Small(T(name, 12.5, Text), name); b.Tag = id; b.ToolTip = tip; b.MouseEnter += (_, _) => _d.Try(id, space); b.MouseLeave += (_, _) => _d.Try(_d.Set.StripStyle, space); b.Click += (_, _) => { _d.Set.StripStyle = id; _d.Save(); _d.Try(id, space); Mark(); }; row.Children.Add(b);
                }
                Mark(); box.Children.Add(row);
            }
            else { Head("That's It"); Words("Click the numbers for details. Right-click them for Settings, where you can change all of this and more."); }
            Children.Add(new Rounded { Background = CardBack, Padding = new Thickness(16, 13, 16, 9), Child = box });

            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
            Button Foot(string text, Action go, bool main) { var b = Small(T(text, 12.5, Text), text); b.Margin = new Thickness(main ? 8 : 0, 0, main ? 0 : 8, 0); if (main) b.Background = Theme.Button; b.Click += (_, _) => go(); DockPanel.SetDock(b, main ? Dock.Right : Dock.Left); foot.Children.Add(b); return b; }
            if (n < 3) { Foot("Skip Tour", Skip, false); Foot("Next", () => Step(n + 1), true); }
            else if (Changed) { Foot("Undo My Changes", () => { Undo(); _p.EndTour(); }, false); Foot("Keep Them", _p.EndTour, true); }
            else Foot("Done", _p.EndTour, true);
            Children.Add(foot);
        }

        /// To the end when something was changed, so it can still be undone. Otherwise the tour just closes.
        public void Skip() { if (_step < 3 && Changed) Step(3); else _p.EndTour(); }

        void Undo()
        {
            var back = _layout == null ? null : System.Text.Json.JsonSerializer.Deserialize<Layout>(_layout); if (Mine() != _layout) { _p.Arrange(back); _p.LayoutChanged?.Invoke(back); }
            (_d.Set.StripStyle, _d.Set.StripSpacing) = (_style, _space); _d.Save(); _d.Try(_style, _space);
        }

        static Button Small(object what, string name) { var b = SmallButton(""); b.Content = what; b.Margin = new Thickness(0, 0, 6, 6); System.Windows.Automation.AutomationProperties.SetName(b, name); return b; }
        public bool Press(string name)
        {
            Button? Find(DependencyObject at) { foreach (var c in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>()) { if (c is Button b && System.Windows.Automation.AutomationProperties.GetName(b) == name) return b; if (Find(c) is { } x) return x; } return null; }
            if (Find(this) is not { } hit) return false; hit.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return true;
        }
    }
}

public sealed partial class Strips
{
    Level? _demo;
    /// The tour shows on the numbers what a warning looks like. Only what is drawn on the taskbar changes: the readings, the history, the alert, the icon by the clock and the reports never see it. Null ends it.
    public void Demo(Level? level)
    {
        if (_demo == level) return; _demo = level; var (s, v) = Acted(_last?.s ?? new Sample { RamTotal = 1 }, _last?.v ?? new Verdict(Level.Good, "", ""));
        foreach (var x in _all) { if (level != null || _last != null) x.Update(s, v, _last?.raw ?? Array.Empty<Raw>()); x.Note(level == null ? null : "Demo: Not Your Real Temperature"); }
    }
    (Sample, Verdict) Acted(Sample s, Verdict v) => _demo is { } level ? Act(s, level, _layout.IsOn("Strip/CPU")) : (s, v);
    /// A copy with a made-up temperature. The sample it was made from stays as it is.
    public static (Sample S, Verdict V) Act(Sample s, Level level, bool cpu)
    {
        var l = Logic.LevelsFor(cpu ? "CPU" : "GPU"); double t = Math.Round(level switch { Level.Warn => l.Warm + 1, Level.High => Logic.Halfway(l.Warm, l.Hot) + 1, Level.Hot => l.Hot + 2, _ => l.Warm - 20 });
        return (cpu ? s with { HwinfoOk = true, CpuTemp = t } : s with { HwinfoOk = true, GpuTemp = t }, new Verdict(level, "", "") { Heat = level switch { Level.Warn => 1, Level.High => 2, Level.Hot => 3, _ => 0 } });
    }
}

public sealed partial class Strip
{
    /// A small line over the numbers, or none.
    public void Note(string? what)
    {
        if (_says != null) { _says.IsOpen = false; _says = null; } if (what != null && IsVisible) Say(what);
    }
}

public static class TourCall
{
    /// Setup isn't the running app, so it asks that one to start the tour. It may still be starting. False when it never answered.
    public static Task<bool> Ask() => Task.Run(() =>
    {
        AllowSetForegroundWindow(-1); // so the panel may come in front of Setup
        for (int i = 0; i < 40; i++) { if (EventWaitHandle.TryOpenExisting("DataHUD.Tour", out var ask)) { using (ask) ask.Set(); return true; } Thread.Sleep(250); }
        return false;
    });
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
}
