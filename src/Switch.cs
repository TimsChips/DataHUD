using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DataHUD;

/// Changing between Glance, Look and Inspect. Building the next view and resizing the window takes a moment and would show the old picture in the wrong place.
/// So a still picture of the old view stays in front until the new one is ready behind it, and then melts away.
public sealed partial class Panel
{
    const int Melt = 60;
    Window? _still; readonly System.Windows.Controls.Image _photo = new() { Stretch = Stretch.Fill };
    bool _switching; View? _nextView;
    public Action<string>? Film; // developer check: told where everything is while the views change

    /// Developer check: every change between the views, with the time each part took.
    async void Tour(string file)
    {
        var say = new List<string>(); Phase = say.Add;
        foreach (var v in new[] { View.Look, View.Inspect, View.Look, View.Glance, View.Inspect, View.Glance, View.Look, View.Inspect, View.Look })
        {
            if (v == Showing) continue; say.Add($"{Showing} to {v}"); int late = 0, n = 0; var clock = Stopwatch.StartNew(); long last = 0; EventHandler tick = (_, _) => { long t = clock.ElapsedMilliseconds; if (t != last) { late = Math.Max(late, (int)(t - last)); n++; last = t; } };
            CompositionTarget.Rendering += tick; _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ChooseView(v)); await Rest(5); while (_switching) await Rest(5); CompositionTarget.Rendering -= tick; say.Add($"  total {clock.ElapsedMilliseconds} ms, {n} pictures, longest gap {late} ms"); await Rest(900);
        }
        Phase = null; System.IO.File.WriteAllLines(file, say);
    }
    Action<string>? Phase;

    /// Drawing goes before clicks in Windows' own order of work. Started from a click, each step would wait until the drawing pauses, sometimes most of a second,
    /// so the change runs ahead of the drawing.
    void Morph(View v) => Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => Change(v));

    async void Change(View v)
    {
        if (_switching) { _nextView = v; return; }
        var all = (FrameworkElement)Content;
        if (!IsVisible || !SystemParameters.ClientAreaAnimation) { SetView(v); return; }
        _switching = true; EventHandler? watch = null; var clock = Stopwatch.StartNew();
        try
        {
            if (Film != null) { watch = (_, _) => Film($"{clock.ElapsedMilliseconds} ms  panel {Left:0},{Top:0} {ActualWidth:0}x{ActualHeight:0} seen {all.Opacity:0.00}  still {(_still is { IsVisible: true } g ? $"{g.Left:0},{g.Top:0} {g.ActualWidth:0}x{g.ActualHeight:0} seen {_photo.Opacity:0.00}" : "none")}"); CompositionTarget.Rendering += watch; }
            LightViews(v); ShowStill(); Phase?.Invoke($"  picture taken {clock.ElapsedMilliseconds}"); await Drawn();
            all.Opacity = 0; SetView(v); Phase?.Invoke($"  view set {clock.ElapsedMilliseconds}"); UpdateLayout(); Place(); UpdateLayout(); Place(); Phase?.Invoke($"  laid out {clock.ElapsedMilliseconds}"); await Drawn();
            if (!IsVisible) return;
            // The new view is nearly solid before the old one goes, so little shines through. A see-through panel would look too dark that way, so there the two trade places.
            Phase?.Invoke($"  next view seen from {clock.ElapsedMilliseconds}"); _ = Fade(all, 0, 1, Melt / 2); if (Opacity > 0.995) await Rest(Melt / 3);
            await Fade(_photo, 1, 0, Melt);
        }
        finally
        {
            all.BeginAnimation(OpacityProperty, null); all.Opacity = 1; _still?.Hide(); _photo.Source = null; if (watch != null) CompositionTarget.Rendering -= watch; _switching = false;
            if (_nextView is { } n) { _nextView = null; if (n != Showing) Change(n); else LightViews(n); }
        }
    }

    /// Waits until the next picture goes to the screen.
    static System.Threading.Tasks.Task Drawn()
    {
        var done = new System.Threading.Tasks.TaskCompletionSource(); EventHandler? once = null;
        once = (_, _) => { CompositionTarget.Rendering -= once; done.TrySetResult(); }; CompositionTarget.Rendering += once; return done.Task;
    }

    static System.Threading.Tasks.Task Rest(int ms) => System.Threading.Tasks.Task.Delay(ms);
    static System.Threading.Tasks.Task Fade(UIElement e, double from, double to, int ms)
    {
        e.BeginAnimation(OpacityProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))); return Rest(ms + 10);
    }

    /// Puts a still picture of the panel right in front of it. It is drawn by the panel itself; the screen is not read.
    void ShowStill()
    {
        var d = VisualTreeHelper.GetDpi(this); var p = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(ActualWidth * d.DpiScaleX), (int)Math.Ceiling(ActualHeight * d.DpiScaleY), 96 * d.DpiScaleX, 96 * d.DpiScaleY, PixelFormats.Pbgra32); p.Render(this);
        if (_still == null)
        {
            _still = new Window { Title = "DataHUD frame", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Focusable = false, IsHitTestVisible = false, Content = _photo };
            PassThrough(new WindowInteropHelper(_still).EnsureHandle());
        }
        _photo.BeginAnimation(OpacityProperty, null); _photo.Opacity = 1; _photo.Source = p; _still.Opacity = Opacity;
        _still.Left = Left; _still.Top = Top; _still.Width = ActualWidth; _still.Height = ActualHeight; _still.Show();
        SetWindowPos(new WindowInteropHelper(_still).Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // in front, not moved, not active
    }

    /// No focus, no Alt+Tab, and clicks go through.
    internal static void PassThrough(IntPtr h) => SetWindowLongPtr(h, -20, GetWindowLongPtr(h, -20) | 0x08000000 | 0x80 | 0x20);
    /// In front of everything at this spot in screen pixels, without becoming active.
    internal static void PutOver(IntPtr h, System.Drawing.Rectangle r) => SetWindowPos(h, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x10);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
}
