using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using Pointer = System.Windows.Forms.Cursor;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace DataHUD;

/// The open widgets: those of the desktop's set, or of the game that is being played when it has one of its own. They come back at the next start, wherever they were.
public sealed class Widgets
{
    public const int Most = 8;
    static readonly List<Widget> All = new(); readonly WidgetSets _sets; readonly Action _save; WidgetBox? _box; IReadOnlyList<Sample> _h = Array.Empty<Sample>(); bool _inFront, _busy; string? _game; IntPtr _front; int _rise, _total;
    public event Action<Widget>? RightClicked;
    /// save is told after every change of the sets.
    public Widgets(WidgetSets sets, Action save)
    {
        _sets = sets; _save = save; var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => ui.BeginInvoke(() => { foreach (var w in All) w.Place(); }); // a monitor came or went
    }
    public IReadOnlyList<Widget> Open => All;
    public string At => _sets.At; public string? Game => _game;
    List<WidgetSpec> Now => All.Select(w => w.Spec).ToList();
    /// What a window can line up with: the other widgets, and the panel's extra windows.
    internal static List<Rectangle> Windows(System.Windows.Window? but) => All.Where(w => w != but && w.IsVisible).Select(w => w.Spot).Concat(Panel.Every.Where(p => p.Own && p != but && p.IsVisible).Select(p => p.Taken)).ToList();

    public void Restore() => Show(_sets.For(_game));

    /// Opens a set in place of the present one. Windows that are there already are used again.
    void Show(List<WidgetSpec> all)
    {
        bool was = _busy; _busy = true;
        try
        {
            _box?.Close(); all = all.Take(Most).ToList(); while (All.Count > all.Count) { var w = All[^1]; All.RemoveAt(All.Count - 1); w.Close(); }
            for (int i = 0; i < all.Count; i++) if (i < All.Count) All[i].Spec = all[i]; else Start(all[i]);
        }
        finally { _busy = was; }
    }
    Widget Start(WidgetSpec s)
    {
        var w = new Widget(s); All.Add(w); w.Closed += (_, _) => All.Remove(w); /* closed by something else; it comes back at the next start */ w.Kept += Changed; w.RightClicked += () => RightClicked?.Invoke(w); w.Shut += () => Shut(w); w.Take(_h, _inFront); w.Open(); return w;
    }

    // ---- changes ----

    /// Keeps what is open now, for the game or the desktop. The first change in a game gives it a set of its own.
    void Changed() { if (_busy) return; _sets.Put(_game, Now); _save(); }

    void Shut(Widget w)
    {
        if (!All.Remove(w)) return; if (_box?.For == w) _box.Close(); w.Close(); Changed();
    }

    /// A new one in the first free spot on the monitor of the game, or else on the one with the mouse. On the desktop its options open too; a game isn't covered with them.
    public void Add()
    {
        if (All.Count >= Most) return; if (_game == null && All.Count == 0 && _sets.In(WidgetSets.Custom).Count == 0) _sets.Slot = null; // the start of an own set, also for someone who chose Basics before
        _busy = true; try { New(WidgetSets.Next(Now, _h)); } finally { _busy = false; } Changed(); if (_game == null) Ask(All[^1]);
    }
    /// Opens its options once the menu is gone, or its closing would close them again.
    internal void Ask(Widget w) => System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => { if (All.Contains(w) && _box?.For != w) Options(w); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); // a game can start in between, and bring other widgets
    /// The widget whose options are open.
    public Widget? Asked => _box?.For;
    /// The monitor for new widgets: the game's, or the one with the mouse when there is no game or its window isn't on any.
    internal static Screen Monitor(string? game, Func<string, Rectangle?> window, System.Drawing.Point mouse) => game != null && window(game) is { } at && Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(at)) ? Screen.FromRectangle(at) : Screen.FromPoint(mouse);
    void New(WidgetSpec s)
    {
        var on = Monitor(_game, GameWatch.WindowOf, Pointer.Position); var spot = OwnWindows.Free(on, new(280, 180), 1, null); var w = Start(s with { X = spot.X + spot.Width / 2, Y = spot.Y + spot.Height / 2 }); /* near its place first: its real size is known once it is open */ spot = OwnWindows.Free(on, w.Pixels.Size, System.Windows.Media.VisualTreeHelper.GetDpi(w).DpiScaleX, w); w.Spec = w.Spec with { X = spot.X + spot.Width / 2, Y = spot.Y + spot.Height / 2 };
    }

    /// Opens one of the sets. On the desktop it is the present one from then on, and what is changed stays in it. During a game that game gets a copy of it.
    public void Choose(string slot)
    {
        var next = _sets.In(slot); bool fresh = next.Count == 0; if (fresh) next = WidgetSets.Start(slot, _h);
        if (_game == null) { if (slot == _sets.At && !fresh) return; _sets.Slot = slot == WidgetSets.Custom ? null : slot; }
        _busy = true; try { Show(fresh ? new() : next); if (fresh) foreach (var s in next) New(s); } finally { _busy = false; } Changed();
    }

    public void RemoveAll()
    {
        if (All.Count == 0) return; Show(new()); Changed();
    }

    /// The game that is being played goes with the desktop again.
    public void UseDesktop()
    {
        if (_game is not { } game || !_sets.Has(game)) return; _sets.Forget(game); _save(); Show(_sets.For(game));
    }

    /// A game was deleted in Manage Games, so its set goes too. Null is all of them.
    public void Forget(string? game) { if (!_sets.Forget(game)) return; _save(); if (_game != null && (game == null || _game == game)) Show(_sets.For(_game)); }

    /// The top of the Extra Windows menu.
    public void Fill(Forms.ToolStripItemCollection d)
    {
        d.Add(new Forms.ToolStripMenuItem("Widgets") { Enabled = false }); bool own = _game != null && _sets.Has(_game);
        foreach (var (name, tip) in WidgetSets.Named.Where(n => n.Name != WidgetSets.Custom || _sets.In(n.Name).Count > 0)) // an empty one would only be a puzzle
        { var m = DarkMenu.Item(name, "", () => Choose(name)); m.Checked = !own && All.Count > 0 && _sets.At == name; m.ToolTipText = tip + (_game == null ? " What you change in it stays." : $" Opens for {_game} only."); d.Add(m); }
        if (own) { var desk = DarkMenu.Item("Use Desktop Widgets", "", UseDesktop); desk.ToolTipText = $"{_game} has widgets of its own. This drops them and shows those of your desktop."; d.Add(desk); }
        if (All.Count > 0) { var ask = DarkMenu.Sub("Widget Options"); foreach (var w in All) ask.DropDownItems.Add(DarkMenu.Item(NameOf(w), "", () => Ask(w))); d.Add(ask); }
        if (All.Count > 0) { var none = DarkMenu.Item("Remove All", "", RemoveAll); none.ToolTipText = "Closes every widget."; d.Add(none); }
        var add = DarkMenu.Item(All.Count < Most ? "Add Widget" : $"Add Widget ({Most} is the Most)", "", Add); add.Enabled = All.Count < Most; add.ToolTipText = "A small window with a reading. You choose what it shows, and can drag it anywhere."; d.Add(add);
    }

    static string NameOf(Widget w) => w.Spec.OwnLabel is { Length: > 0 } own ? own : string.Join(", ", w.Spec.Here.Select(r => r.Gauge.Short));
    /// The lines for the widget that was right-clicked, on top of the menu. Gives back what takes them away again.
    public Action Own(Forms.ToolStripItemCollection d, Widget w)
    {
        var ask = DarkMenu.Item("Widget Options", "\uE70F", () => Ask(w)); ask.ToolTipText = "Its shape, readings and size."; var shut = DarkMenu.Item("Close Widget", "\uE711", () => Shut(w)); var mine = new Forms.ToolStripItem[] { ask, shut, new Forms.ToolStripSeparator() };
        for (int i = 0; i < mine.Length; i++) d.Insert(i, mine[i]); return () => { foreach (var m in mine) { d.Remove(m); m.Dispose(); } };
    }

    // ---- once a second ----

    /// Opens the options beside a widget. They were asked for in the menu, so they may have the keyboard: Esc closes them, and so does a click elsewhere.
    void Options(Widget w)
    {
        _box?.Close(); var box = _box = new WidgetBox(w, _h, _game != null); box.Closed += (_, _) => { if (_box == box) _box = null; }; box.Open(true);
    }

    /// inFront: a game is in front, or something else that fills a screen. game: the one being played, also while something else is in front; null is none.
    public void Take(IReadOnlyList<Sample> h, IReadOnlyList<AppUse> apps, bool inFront, string? game)
    {
        int passed = Math.Clamp(Reach.Total - _total, 1, Reach.Longest); _total = Reach.Total; _h = h; _inFront = inFront;
        if (game != _game && !All.Any(w => w.Held)) { _game = game; var next = _sets.For(game); if (!next.SequenceEqual(Now)) Show(next); } // never out of someone's hand
        Gauge.Follow(apps, All.SelectMany(w => w.Spec.Here).Select(r => r.Track ?? ""), passed); if (All.Count == 0) return;
        foreach (var w in All) w.Take(h, inFront); _box?.Look(inFront);
        var front = GetForegroundWindow(); if (front != _front) { _front = front; _rise = 3; } // a game may need a moment to put itself in front
        if (_rise > 0 && _rise-- > 0 && inFront) { foreach (var w in All) w.Rise(); _box?.Rise(); }
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
}
