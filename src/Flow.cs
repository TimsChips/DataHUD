using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Button = System.Windows.Controls.Button;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;
using Size = System.Windows.Size;

namespace DataHUD;

/// Something that can be dragged to a new place or hidden.
public sealed class Piece : Grid
{
    public required string Id;
    public bool Extra; // added by the user, so a click takes it away again
    public bool Half, On = true, Here = true; // Here: this PC has it
    public Rect At;
    public readonly TranslateTransform Shift = new();
    public Action? Look; // redraws the on/off state
    public Piece() { RenderTransform = Shift; }
}

/// Lays pieces out and lets them be dragged while Editing. The others slide out of the way.
public abstract class Flow : System.Windows.Controls.Panel
{
    protected const double Gap = 8, Least = 4 * Gap; // a flow that isn't on screen, such as one the cards just left, can be laid out without any width. Two halves and the gap between them then need some, or DataHUD ends
    public readonly List<Piece> Pieces = new();
    public event Action? Changed;
    public bool CanBeEmpty;
    bool _editing, _slide;
    Piece? _held; Point _grab; Vector _by; bool _moving;

    public bool Editing
    {
        get => _editing;
        set { _editing = value; LetGo(); foreach (var p in Pieces) { p.Visibility = (_only == null ? p.Here && (value || p.On) : p == _only) ? Visibility.Visible : Visibility.Collapsed; p.Look?.Invoke(); } InvalidateMeasure(); }
    }

    /// Shows just this piece, for editing what is in it.
    public Piece? Only { get => _only; set { _only = value; Editing = _editing; } }
    Piece? _only;
    public void Redraw() { foreach (var p in Pieces) p.Look?.Invoke(); }

    protected abstract Rect[] Slots(IReadOnlyList<Piece> order, double width);
    protected virtual double SlotWidth(IReadOnlyList<Piece> order, int i, double width) => width;
    protected abstract void Clicked(Piece p);
    List<Piece> Shown => Pieces.Where(p => _only == null ? p.Here && (_editing || p.On) : p == _only).ToList();

    protected void Put(Piece p) { Pieces.Add(p); Children.Add(p); }
    /// Moves a piece here from the flow it is in. Its handle and buttons ask for the flow it is in, so they go along.
    public void Adopt(Piece p) { HomeOf(p).Take(p); Put(p); }
    protected Flow HomeOf(Piece p) => p.Parent as Flow ?? this;

    /// Applies a saved order and what is switched off.
    public void Apply(IReadOnlyList<string> order, Func<string, bool> on)
    {
        Pieces.Sort((a, b) => IndexOf(order, a.Id).CompareTo(IndexOf(order, b.Id)));
        foreach (var p in Pieces) p.On = on(p.Id);
        _slide = IsVisible; Editing = _editing;
    }
    static int IndexOf(IReadOnlyList<string> l, string id) { for (int i = 0; i < l.Count; i++) if (l[i] == id) return i; return int.MaxValue; }

    /// Hides or shows a piece. The last one left always stays, unless the whole flow can go.
    public void Flip(Piece p)
    {
        if (!CanBeEmpty && p.On && Pieces.Count(x => x.On && x.Here) == 1) return;
        p.On = !p.On; p.Look?.Invoke(); Changed?.Invoke();
    }

    public void Remove(Piece p)
    {
        if (p.On && Pieces.Count(x => x.On && x.Here) == 1) return;
        Take(p); _slide = true; Changed?.Invoke();
    }
    public void Take(Piece p) { Pieces.Remove(p); Children.Remove(p); }

    protected override Size MeasureOverride(Size room)
    {
        double w = double.IsInfinity(room.Width) ? 446 : Math.Max(Least, room.Width); var l = Shown;
        for (int i = 0; i < l.Count; i++) l[i].Measure(new Size(SlotWidth(l, i, w), double.PositiveInfinity));
        var s = Slots(l, w);
        return new Size(w, s.Length == 0 ? 0 : s.Max(r => r.Bottom) + Gap);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var l = Shown; var s = Slots(l, Math.Max(Least, size.Width));
        for (int i = 0; i < l.Count; i++)
        {
            var p = l[i]; var was = p.At; p.At = s[i]; p.Arrange(s[i]);
            if (p == _held && _moving) Follow();
            else if (_slide && was.Width > 0 && was.TopLeft != s[i].TopLeft) Slide(p, was.X + p.Shift.X - s[i].X, was.Y + p.Shift.Y - s[i].Y);
        }
        _slide = false;
        return size;
    }

    static void Slide(Piece p, double x, double y)
    {
        void Go(DependencyProperty d, double from) => p.Shift.BeginAnimation(d, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        Go(TranslateTransform.XProperty, x); Go(TranslateTransform.YProperty, y);
    }

    // ---- dragging ----

    Point _from;
    void Follow()
    {
        var p = _held!; var at = _from + _by;
        p.Shift.BeginAnimation(TranslateTransform.XProperty, null); p.Shift.BeginAnimation(TranslateTransform.YProperty, null);
        p.Shift.X = at.X - p.At.X; p.Shift.Y = at.Y - p.At.Y;
    }

    public void Grab(Piece p, Point at) { if (!_editing) return; _held = p; _grab = at; _from = p.At.TopLeft; _by = default; _moving = false; }

    public void Drag(Point to)
    {
        if (_held is not { } p) return;
        _by = to - _grab;
        if (!_moving && _by.Length < 5) return; // still a click
        if (!_moving) { _moving = true; SetZIndex(p, 9); p.Opacity = 0.88; }
        var all = Shown; int from = all.IndexOf(p); if (from < 0) return; var c = _from + _by;
        int best = Layout.Best(all, from, c.X + p.At.Width / 2, c.Y + p.At.Height / 2, o => Slots(o, ActualWidth).Select(r => (r.X, r.Y, r.Width, r.Height)).ToArray());
        if (best != from) { var next = all[best]; Pieces.Remove(p); Pieces.Insert(Pieces.IndexOf(next) + (best > from ? 1 : 0), p); _slide = true; InvalidateMeasure(); }
        Follow();
    }

    public void LetGo()
    {
        if (_held is not { } p) return;
        bool moved = _moving; _held = null; _moving = false;
        SetZIndex(p, 0); p.Opacity = 1;
        if (moved) { UpdateLayout(); Slide(p, _from.X + _by.X - p.At.X, _from.Y + _by.Y - p.At.Y); Changed?.Invoke(); }
        else Clicked(p);
    }

    /// Makes an element the handle that drags its piece.
    protected void Handle(FrameworkElement h, Piece p)
    {
        h.MouseLeftButtonDown += (_, e) => { var f = HomeOf(p); f.Grab(p, e.GetPosition(f)); h.CaptureMouse(); e.Handled = true; };
        h.MouseMove += (_, e) => { if (h.IsMouseCaptured) { var f = HomeOf(p); f.Drag(e.GetPosition(f)); } };
        h.MouseLeftButtonUp += (_, e) => { HomeOf(p).LetGo(); h.ReleaseMouseCapture(); e.Handled = true; };
        h.LostMouseCapture += (_, _) => { var f = HomeOf(p); if (f._moving) f.LetGo(); else f._held = null; };
    }
}

public sealed class CardFlow : Flow
{
    public Func<string, bool> CanEdit = _ => false, IsChanged = _ => false, CanUndo = _ => false;
    public Action<string>? Edit, Reset;

    /// Puts a card in the flow with a cover that is only there while customizing.
    public void Add(string id, bool half, UIElement card, UIElement? note)
    {
        var p = new Piece { Id = id, Half = half };
        var edge = new Rectangle { RadiusX = 8, RadiusY = 8, Stroke = Theme.Accent, StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 4, 3 }, Opacity = 0.7 };
        Button Small(string text, Action click)
        {
            var b = new Button { Content = text, Template = Panel.Pill(), FontSize = 11, Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(4, 0, 0, 0), Background = Panel.Raised, Foreground = Panel.Text, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += (_, _) => click(); return b;
        }
        Button reset = Small("Reset", () => Reset?.Invoke(id)), edit = Small("Edit", () => Edit?.Invoke(id)), hide = Small("Hide", () => HomeOf(p).Flip(p));
        var tools = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0), Children = { reset, edit, hide } };
        var cover = new Grid { Background = System.Windows.Media.Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeAll, Children = { edge } };
        p.Children.Add(card); p.Children.Add(cover); p.Children.Add(tools);
        p.Look = () =>
        {
            var home = HomeOf(p); bool on = home.Editing && home.Only == null;
            reset.Content = CanUndo(id) ? "Undo" : "Reset"; reset.Visibility = IsChanged(id) || CanUndo(id) ? Visibility.Visible : Visibility.Collapsed; edit.Visibility = CanEdit(id) ? Visibility.Visible : Visibility.Collapsed;
            cover.Visibility = tools.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (note != null) note.Visibility = on ? Visibility.Hidden : Visibility.Visible; // the button sits there
            hide.Content = p.On ? "Hide" : "Show"; card.Opacity = !on ? 1 : p.On ? 0.8 : 0.25;
        };
        p.Look(); Handle(cover, p); Put(p);
    }

    protected override void Clicked(Piece p) { }
    protected override double SlotWidth(IReadOnlyList<Piece> l, int i, double width) => Layout.Cards(l.Select(p => (p.Half, 1.0)).ToList(), width, Gap)[i].w;
    protected override Rect[] Slots(IReadOnlyList<Piece> l, double width) => Layout.Cards(l.Select(p => (p.Half, p.DesiredSize.Height)).ToList(), width, Gap).Select(r => new Rect(r.x, r.y, r.w, r.h)).ToArray();
}

/// Small labels, used to arrange the taskbar numbers. Click to switch one on or off.
public sealed class ChipFlow : Flow
{
    public void Add(string id, string name, bool extra = false)
    {
        var p = new Piece { Id = id, Extra = extra };
        var text = new TextBlock { Text = extra ? name + "  \u00D7" : name, FontSize = 11.5, MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis };
        var chip = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(9, 3, 9, 4), Child = text, Cursor = System.Windows.Input.Cursors.Hand };
        p.Children.Add(chip);
        p.Look = () =>
        {
            chip.Background = p.On ? Panel.Raised : System.Windows.Media.Brushes.Transparent; chip.BorderBrush = p.On ? Theme.Accent : Panel.Track; text.Foreground = p.On ? Panel.Text : Panel.Dim;
        };
        p.Look(); Handle(chip, p); Put(p);
    }

    protected override void Clicked(Piece p) { if (p.Extra) Remove(p); else Flip(p); }
    protected override double SlotWidth(IReadOnlyList<Piece> l, int i, double width) => double.PositiveInfinity;
    protected override Rect[] Slots(IReadOnlyList<Piece> l, double width) => Layout.Chips(l.Select(p => (p.DesiredSize.Width, p.DesiredSize.Height)).ToList(), width, 6).Select(r => new Rect(r.x, r.y, r.w, r.h)).ToArray();
}
