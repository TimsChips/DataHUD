using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DataHUD;

/// Small pictures of programs, read in the background. A list asks each time it draws a row and gets nothing until the picture is there; Ready says when to ask again.
/// A program without a picture, or whose file Windows keeps to itself, is asked for once and then stays without.
public static class Icons
{
    public const string Neutral = "\uECAA"; // the plain app sign of Windows' own symbols
    const int Most = 150; // of 1 to 9 KB each

    static readonly object Lock = new(); static readonly Dictionary<string, (ImageSource? Icon, long Used)> Kept = new(StringComparer.OrdinalIgnoreCase); static readonly Queue<(string Key, Func<ImageSource?> Load)> Wanted = new(); static readonly HashSet<string> Asked = new(StringComparer.OrdinalIgnoreCase);
    static bool _busy; static long _use;
    /// New pictures are there. Raised on the window's thread.
    public static readonly Signal Ready = new();
    static ImageSource? _sign;
    /// The plain sign as a picture, for lists with many rows. It takes on the color of the theme by itself.
    public static ImageSource Sign => _sign ??= Draw(Neutral);
    static readonly Dictionary<string, ImageSource> Signs = new();
    /// The sign of a part of Windows.
    public static ImageSource Part(string name) => Named(WindowsParts.Glyph(name));
    public static ImageSource Named(string glyph) => Signs.TryGetValue(glyph, out var s) ? s : Signs[glyph] = new DrawingImage(new DrawingGroup { Children = { new GeometryDrawing(System.Windows.Media.Brushes.Transparent, null, new RectangleGeometry(new Rect(1, 1, 22, 22))),
        new GeometryDrawing(null, new System.Windows.Media.Pen(Theme.Accent, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(WindowsParts.Drawing(glyph))) } });
    static ImageSource Draw(string sign)
    {
        var g = new FormattedText(sign, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new Typeface("Segoe Fluent Icons, Segoe MDL2 Assets"), 14, Panel.Dim, 1).BuildGeometry(new System.Windows.Point(1, 1));
        return new DrawingImage(new DrawingGroup { Children = { new GeometryDrawing(System.Windows.Media.Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))), new GeometryDrawing(Panel.Dim, null, g) } });
    }
    /// Developer check: how many files were read.
    public static int Loads;
    public static int Count { get { lock (Lock) return Kept.Count; } }

    /// The picture of a running program, or null while it isn't known.
    public static ImageSource? Of(string name, long pid, int pixels) => Get($"{name}|{pixels}", () => AppMonitor.PathOf(pid) is { } f && Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase) ? Read(f, pixels) : null);

    public static ImageSource? Get(string key, Func<ImageSource?> load)
    {
        lock (Lock)
        {
            if (Kept.TryGetValue(key, out var k)) { Kept[key] = (k.Icon, ++_use); return k.Icon; }
            if (!Asked.Add(key)) return null;
            Wanted.Enqueue((key, load)); if (_busy) return null; _busy = true;
        }
        Task.Run(Work); return null;
    }

    static void Work()
    {
        var since = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            (string Key, Func<ImageSource?> Load) one;
            lock (Lock) if (!Wanted.TryDequeue(out one)) { _busy = false; break; }
            ImageSource? icon = null; try { icon = one.Load(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or COMException or System.ComponentModel.Win32Exception or InvalidOperationException) { }
            Loads++;
            lock (Lock)
            {
                if (Asked.Remove(one.Key)) Kept[one.Key] = (icon, ++_use); // not when it was let go meanwhile
                if (Kept.Count > Most) foreach (var old in Kept.OrderBy(k => k.Value.Used).Take(Most / 5).Select(k => k.Key).ToList()) Kept.Remove(old);
            }
            if (since.ElapsedMilliseconds > 150) { Tell(); since.Restart(); }
        }
        Tell();
        static void Tell() => System.Windows.Application.Current?.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, Ready.Fire);
    }

    /// Lets go of them, some time after the panel closed.
    public static void Clear() { lock (Lock) { Kept.Clear(); Wanted.Clear(); Asked.Clear(); } }
    public static void Forget(string key) { lock (Lock) { Kept.Remove(key); Asked.Remove(key); } }

    /// A program's own picture in the size it is drawn, or null when its file has none.
    public static BitmapSource? Read(string file, int pixels)
    {
        var found = new IntPtr[1]; if (PrivateExtractIcons(file, 0, pixels, pixels, found, null, 1, 0) is 0 or uint.MaxValue || found[0] == IntPtr.Zero) return null;
        try { return Plain(System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(found[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())); } finally { DestroyIcon(found[0]); }
    }
    /// Only the dots: no link to a file or a Windows handle, and usable from any thread.
    static BitmapSource Plain(BitmapSource from)
    {
        var s = new FormatConvertedBitmap(from, PixelFormats.Pbgra32, null, 0); int row = s.PixelWidth * 4; var dots = new byte[row * s.PixelHeight]; s.CopyPixels(dots, row, 0);
        var b = BitmapSource.Create(s.PixelWidth, s.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, dots, row); b.Freeze(); return b;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int w, int h, IntPtr[] icons, uint[]? ids, uint count, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    public static byte[] Png(BitmapSource b) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
    public static BitmapSource Load(string png, int pixels)
    {
        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.StreamSource = new MemoryStream(File.ReadAllBytes(png)); b.DecodePixelWidth = pixels; b.EndInit(); return Plain(b);
    }

    /// How many dots a picture of this size takes on the screen the panel is on.
    public static int Pixels(Visual at, double size)
    {
        double k = VisualTreeHelper.GetDpi(at).DpiScaleX; if (Window.GetWindow(at) is Panel p) k *= p.Zoomed; int want = (int)Math.Ceiling(size * k - 0.1);
        return new[] { 16, 20, 24, 32, 40, 48 }.FirstOrDefault(s => s >= want, 48);
    }

    /// A picture with the plain sign behind it for as long as there is none.
    public static FrameworkElement Small(double size, Func<int, ImageSource?> icon)
    {
        var none = new TextBlock { Text = Neutral, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size - 2, Foreground = Panel.Dim, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var image = new System.Windows.Controls.Image { Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var both = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Children = { none, image } };
        void Look() { if (image.Source != null) return; image.Source = icon(Pixels(both, size)); none.Visibility = image.Source == null ? Visibility.Visible : Visibility.Hidden; }
        both.Loaded += (_, _) => Look(); Ready.On(both, () => { if (both.IsVisible) Look(); }); return both;
    }
}

/// The pictures of saved games. A small copy stays beside the game history, so a game keeps its picture after it is uninstalled. Deleting a game deletes its picture.
public sealed class GameIcons
{
    readonly string _dir; readonly Func<string, bool> _saved; Task<byte[]?>? _taken; string _of = "";
    /// Tests: where a game can be found instead.
    public Func<string, string?> Find = Found;
    public GameIcons(string folder, Func<string, bool> saved) { _dir = Path.Combine(folder, "game icons"); _saved = saved; }

    string? FileOf(string app) => app is "" or "." or ".." || app.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? null : Path.Combine(_dir, app + ".png");

    /// The picture of a game, or null while it isn't known.
    public ImageSource? Of(string app, int pixels) => FileOf(app) is not { } file ? null : Icons.Get($"game {app}|{pixels}", () =>
    {
        if (!File.Exists(file)) { if (Find(app) is not { } exe || Icons.Read(exe, 48) is not { } b) return null; if (!Write(app, Icons.Png(b))) return Icons.Read(exe, pixels); }
        return Icons.Load(file, pixels);
    });

    /// A game started: its program surely exists now. The picture is only written when the game is saved.
    public void Take(string app) { _of = app; _taken = FileOf(app) is not { } f || File.Exists(f) ? null : Task.Run(() => { try { return Find(app) is { } exe && Icons.Read(exe, 48) is { } b ? Icons.Png(b) : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException or InvalidOperationException) { return null; } }); }
    public void Keep(string app) { if (_of == app && _taken is { } t) t.ContinueWith(x => { if (x.Result is { } png) Write(app, png); }, TaskScheduler.Default); _taken = null; }

    readonly object _lock = new();
    bool Write(string app, byte[] png)
    {
        lock (_lock)
            try { if (!_saved(app) || FileOf(app) is not { } f) return false; Directory.CreateDirectory(_dir); File.WriteAllBytes(f + ".new", png); File.Move(f + ".new", f, true); return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// One game's picture, or with null all of them.
    public void Delete(string? app)
    {
        lock (_lock)
            try { foreach (var f in !Directory.Exists(_dir) ? Array.Empty<string>() : app == null ? Directory.GetFiles(_dir, "*.png") : FileOf(app) is { } one ? new[] { one } : Array.Empty<string>()) { File.Delete(f); string n = Path.GetFileNameWithoutExtension(f); foreach (int p in new[] { 16, 20, 24, 32, 40, 48 }) Icons.Forget($"game {n}|{p}"); } if (Directory.Exists(_dir) && !Directory.EnumerateFileSystemEntries(_dir).Any()) Directory.Delete(_dir); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// Where a game is: running now, or in the lists Windows keeps of games, of programs that were opened and of installed ones. Nothing of it is saved.
    public static string? Found(string app)
    {
        bool Its(string? f) => f != null && Path.GetFileNameWithoutExtension(f).Equals(app, StringComparison.OrdinalIgnoreCase) && File.Exists(f);
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(app)) using (p) if (AppMonitor.PathOf(p.Id) is { } f && Its(f)) return f;
        try
        {
            using (var games = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                foreach (var k in games?.GetSubKeyNames() ?? Array.Empty<string>()) { using var g = games!.OpenSubKey(k); if (g?.GetValue("MatchedExeFullPath") is string f && Its(f)) return f; }
            using (var ran = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store"))
                foreach (var v in ran?.GetValueNames() ?? Array.Empty<string>()) if (Its(v)) return v;
            foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine }) // programs that can be uninstalled name a file for their picture
            {
                using var apps = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (var k in apps?.GetSubKeyNames() ?? Array.Empty<string>()) { using var one = apps!.OpenSubKey(k); if (one?.GetValue("DisplayIcon") is string i && i.Split(',')[0].Trim('"') is var f && Its(f)) return f; }
            }
            using var opened = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache");
            foreach (var v in opened?.GetValueNames() ?? Array.Empty<string>()) if (v.LastIndexOf(".exe.", StringComparison.OrdinalIgnoreCase) is > 0 and var i && v[..(i + 4)] is var f && Its(f)) return f;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { }
        return null;
    }
}
