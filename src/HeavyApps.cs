using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace DataHUD;

/// One stretch of hard work by a program that is no game: a script, a build, a browser gone wild. Numbers and the program's name only.
public sealed class Work
{
    public string App { get; set; } = "";
    public string Label { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public double AvgCpu { get; set; } // % of the whole processor
    public double AvgGpu { get; set; }
    public double MaxCpu { get; set; }
    public double MaxGpu { get; set; }
    public double MaxRam { get; set; } // GB
    public double? HotCpu { get; set; } // °C, of the PC while it ran
    public double? HotGpu { get; set; }
    public Trail? Trail { get; set; } // its Fps holds CPU use and its Low holds GPU use

    [System.Text.Json.Serialization.JsonIgnore] public double Minutes => Math.Max(1, (End - Start).TotalMinutes);
    [System.Text.Json.Serialization.JsonIgnore] public string Name => string.IsNullOrWhiteSpace(Label) ? App : Label;
    internal int Seconds, Warm; internal double Cpu, Gpu; internal bool On;
}

/// Notices programs that keep the processor or graphics card busy. One starts to count after a minute of it, and ends two minutes after the last of it.
public sealed class HeavyLog
{
    public const int Most = 300, Warm = 60; public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(2);
    /// About one and a half cores, or an eighth of a big processor.
    public static double CpuHard => Math.Clamp(150.0 / Environment.ProcessorCount, 12, 40);
    public const double GpuHard = 25;
    /// Windows itself, and what only shows the numbers.
    static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase) { "", "Idle", "System", "Registry", "MemCompression", "Memory Compression", "Secure System", "csrss", "dwm", "LsaIso", "DataHUD", "DataHUD Setup", "DataHUD Lite", "HWiNFO64" };

    readonly string _file; readonly Dictionary<string, Work> _seen = new(StringComparer.OrdinalIgnoreCase);
    public List<Work> Past { get; } = new();
    public List<Work> Now => _seen.Values.Where(w => w.On).OrderByDescending(w => w.Start).ToList();
    public bool Keep = true;
    bool _unread; // the file was locked at the start, so Past lacks what is in it

    public HeavyLog(string folder)
    {
        _file = Path.Combine(folder, "heavy apps.jsonl");
        try
        {
            if (!File.Exists(_file)) { if (File.Exists(_file + ".new")) File.Move(_file + ".new", _file); else return; } // stopped halfway through a change
            if (Read() is not { } saved) { _unread = true; return; } Past.AddRange(saved);
            if (Past.Count > Most + 100) { Past.RemoveRange(0, Past.Count - Most); Write(false); } // the oldest go, so it never grows without end
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    List<Work>? Read()
    {
        if (SessionLog.Lines(_file) is not { } lines) return null; var all = new List<Work>();
        foreach (var line in lines) try { if (JsonSerializer.Deserialize<Work>(line) is { App.Length: > 0 } w && w.End >= w.Start) all.Add(w); } catch (JsonException) { }
        return all;
    }

    /// Once a second. skip says which programs are games, or never to be saved.
    public void Add(IReadOnlyList<AppUse> apps, Sample s, DateTime now, Func<string, bool> skip)
    {
        if (!Keep || apps.Count == 0) { if (!Keep) _seen.Clear(); return; } // turned off: what was running is dropped
        foreach (var a in apps)
        {
            bool hard = a.Cpu >= CpuHard || a.Gpu >= GpuHard; if (!hard && !_seen.ContainsKey(a.Name) || Skip.Contains(a.Name)) continue;
            if (skip(a.Name)) { _seen.Remove(a.Name); continue; }
            if (!_seen.TryGetValue(a.Name, out var w)) _seen[a.Name] = w = new Work { App = a.Name, Start = now, End = now, Trail = new() };
            w.Warm = hard ? Math.Min(Warm, w.Warm + 1) : w.On ? w.Warm : w.Warm - 2; if (w.Warm <= 0) { _seen.Remove(a.Name); continue; } // a short burst is nothing
            if (hard) w.End = now; w.On |= w.Warm >= Warm; if (!string.IsNullOrWhiteSpace(a.Label)) w.Label = a.Label;
            if (w.On && now - w.End > TimeSpan.FromSeconds(10)) continue; // the quiet minutes at the end don't pull the averages down
            w.Seconds++; w.Cpu += a.Cpu; w.Gpu += a.Gpu; w.AvgCpu = w.Cpu / w.Seconds; w.AvgGpu = w.Gpu / w.Seconds;
            w.MaxCpu = Math.Max(w.MaxCpu, a.Cpu); w.MaxGpu = Math.Max(w.MaxGpu, a.Gpu); w.MaxRam = Math.Max(w.MaxRam, a.Ram);
            if (s.CpuTemp is { } c) w.HotCpu = Math.Max(w.HotCpu ?? 0, c); if (s.GpuTemp is { } g) w.HotGpu = Math.Max(w.HotGpu ?? 0, g); w.Trail!.Add(a.Cpu, a.Gpu, s.CpuTemp, s.GpuTemp);
        }
        foreach (var w in _seen.Values.Where(w => now - w.End > Quiet || now < w.Start).ToList()) { _seen.Remove(w.App); Save(w); }
    }

    public void Finish() { foreach (var w in _seen.Values.ToList()) Save(w); _seen.Clear(); }

    void Save(Work w)
    {
        if (!Keep || !w.On || w.End <= w.Start) return; Past.Add(w);
        try { Directory.CreateDirectory(Path.GetDirectoryName(_file)!); File.AppendAllText(_file, JsonSerializer.Serialize(w) + "\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    bool Write(bool recycle)
    {
        try
        {
            File.WriteAllLines(_file + ".new", Past.Select(w => JsonSerializer.Serialize(w)));
            if (File.Exists(_file)) if (recycle) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(_file, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); else File.Delete(_file);
            File.Move(_file + ".new", _file); return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { return false; }
    }

    /// Deletes one, or all of them with null. The old file goes to the Recycle Bin.
    public bool Delete(Work? one, bool recycle = true)
    {
        if (one != null && _unread && File.Exists(_file)) // writing only what is known would lose the rest
        {
            if (Read() is not { } saved) return false; Past.RemoveAll(p => saved.Any(s => s.App == p.App && s.Start == p.Start)); Past.InsertRange(0, saved); _unread = false;
        }
        var was = Past.ToList(); if (one == null) Past.Clear(); else Past.RemoveAll(p => p == one || p.App == one.App && p.Start == one.Start);
        if (Write(recycle)) return true; Past.Clear(); Past.AddRange(was); return false;
    }
}

/// The Heavy Apps half of the Sessions tab.
public sealed partial class Panel
{
    bool _heavy, _openNewest; DateTime? _openWork; string? _deletingWork; // "" is all of them

    /// Games and Heavy Apps, side by side at the top of Sessions.
    UIElement Halves(SessionLog log)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, 0, 8) };
        void Half(string name, bool heavy, string tip) { var b = SmallButton(name); b.Background = _heavy == heavy ? Theme.Button : Raised; b.ToolTip = tip; System.Windows.Automation.AutomationProperties.SetName(b, name + (_heavy == heavy ? ", chosen" : "")); b.Click += (_, _) => ShowHeavy(log, heavy); row.Children.Add(b); }
        Half("Games", false, "The FPS and temperatures of your games."); Half("Heavy Apps", true, "Other apps that kept your PC busy, such as a script, a build or a browser gone wild."); return row;
    }
    public void ShowHeavy(SessionLog log, bool on) { _heavy = on; _openWork = null; _deletingWork = null; _sessionsShown = null; ShowSessions(log); _sessionsView.ScrollToTop(); }

    void ShowWork(SessionLog log)
    {
        var work = log.Work; var now = work.Now; var all = now.Concat(work.Past.AsEnumerable().Reverse()).ToList(); if (_openNewest && all.Count > 0) { _openNewest = false; _openWork = all[0].Start; }
        // Rebuilding closes an open tooltip, so what runs now is only drawn again twice a minute.
        string key = $"heavy|{_openWork:s}|{_deletingWork}|{Degrees.Unit}|{log.Keep}|{log.Never.Count}|{work.Past.Count}|{_sessionsMost}|{string.Join(",", now.Select(w => w.App + w.Seconds / 30))}"; if (key == _sessionsShown) return;
        _sessionsShown = key; _playing = null; _sessions.Children.Clear(); _sessions.Children.Add(Halves(log)); void Again() { _sessionsShown = null; ShowSessions(log); }
        StackPanel Card(StackPanel p, Action? click = null) { var c = new Rounded { Background = CardBack, Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = p }; if (click != null) { c.Cursor = System.Windows.Input.Cursors.Hand; c.MouseLeftButtonUp += (_, _) => { if (!Customizing) click(); }; } _sessions.Children.Add(c); return p; }
        System.Windows.Controls.Button Small(string s, Action go, string? tip = null, bool danger = false) { var b = SmallButton(s); b.FontSize = 11.5; b.Padding = new Thickness(10, 3, 10, 4); b.VerticalAlignment = VerticalAlignment.Center; b.ToolTip = tip; if (danger) b.Background = Theme.Danger; b.Click += (_, _) => go(); return b; }

        if (all.Count == 0)
        {
            var p = Card(new StackPanel()); p.Children.Add(T(log.Keep ? "No Heavy Apps Yet" : "Game History is Off", 15, Text, true));
            p.Children.Add(T(log.Keep ? "When an app that isn't a game works your PC hard for a minute, it shows up here: a script, a build, a video export, or a browser gone wild. You see how long it ran, what it used and how hot your PC got." : HistoryOff.Replace("New games are", "Heavy apps and new games are"), 12.5, Dim));
            if (log.Keep) p.Children.Add(OnlyNumbers()); return;
        }
        if (work.Past.Count > 0)
        {
            int n = work.Past.Count; var side = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(side, Dock.Right);
            if (_deletingWork == "") { side.Children.Add(Small($"Delete All {n}", () => { bool ok = work.Delete(null); _deletingWork = ok ? null : "failed"; Again(); }, null, true)); side.Children.Add(Small("Cancel", () => { _deletingWork = null; Again(); })); }
            else side.Children.Add(Small("Delete All", () => { _deletingWork = ""; Again(); }, "Deletes all saved heavy apps. Your games stay. The old file goes to the Recycle Bin."));
            _sessions.Children.Add(new DockPanel { Margin = new Thickness(4, 0, 0, 8), Children = { side, T(_deletingWork == "failed" ? "The file is in use. Try again in a moment." : $"{n} Saved" + (n > 4 ? ", Newest First" : ""), 12.5, Dim) } });
        }
        foreach (var w in all.Take(_sessionsMost))
        {
            bool running = now.Contains(w), open = _openWork == w.Start; var p = Card(new StackPanel(), () => { _openWork = open ? null : w.Start; _deletingWork = null; Again(); });
            var arrow = new TextBlock { Text = open ? "\uE70E" : "\uE70D", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 9, Foreground = Dim, Margin = new Thickness(8, 7, 0, 0) };
            var name = T(w.Name, 15, Text, true); name.MaxWidth = 300; name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; if (w.Name != w.App) name.ToolTip = w.App + ".exe";
            p.Children.Add(Cols(new[] { 0.0, 180 }, new StackPanel { Orientation = Orientation.Horizontal, Children = { Icons.Small(18, n => Icons.Get($"heavy {w.App}|{n}", () => WindowsParts.IsPart(w.App) ? Icons.Part(w.App) : GameIcons.Found(w.App) is { } f ? Icons.Read(f, n) : null)), name, arrow } }, H(running ? "Running Now" : w.Start.Year == DateTime.Now.Year ? $"{w.Start:MMM d, h:mm tt}" : $"{w.Start:MMM d yyyy, h:mm tt}")));
            var g = new UniformGridPanel(5) { Margin = new Thickness(0, 4, 0, 0) };
            void Cell(string label, double? v, string unit, string tip, string form = "0") { var n = new Num(16) { TextAlignment = TextAlignment.Left }; var (num, u) = v is { } x ? unit == "°C" ? Degrees.Write(x, "0", unit) : (x.ToString(form), unit) : ("–", ""); n.Set(num, u); var words = T(label, 11, Dim); var tile = new StackPanel { Children = { words, n } }; Hover.Add(tile, words, tip); g.Children.Add(tile); }
            Cell("Length", w.Minutes, "min", "From the start to the last time it worked hard."); Cell("Average CPU", w.AvgCpu, "%", $"How much of the whole processor it used.\nHighest: {w.MaxCpu:0}%."); Cell("Average GPU", w.AvgGpu, "%", $"How much of the graphics card it used.\nHighest: {w.MaxGpu:0}%.");
            Cell("Most RAM", w.MaxRam, "GB", "The most memory it held at once, all of its processes together.", "0.0"); Cell(w.AvgGpu > w.AvgCpu ? "Hottest GPU" : "Hottest CPU", w.AvgGpu > w.AvgCpu ? w.HotGpu : w.HotCpu, "°C", "The highest temperature of your PC while it ran. Other programs can add to it."); p.Children.Add(g);
            if (!open) continue;
            UIElement Legend(string title, params (string name, Brush c)[] keys)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom }; var h = T(title, 12, Text, true); h.Margin = new Thickness(0, 10, 0, 2);
                foreach (var (n, c) in keys) { row.Children.Add(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = c, Margin = new Thickness(10, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(T(n, 11, Dim)); }
                return new Grid { Children = { h, row } };
            }
            if (w.Trail is { Whole: true } t)
            {
                p.Children.Add(Legend("What It Used", ("CPU", CpuC), ("GPU", GpuC))); p.Children.Add(new TrailChart(t.Minutes, "%", ("CPU", t.Fps, CpuC), ("GPU", t.Low, GpuC)));
                if (t.Cpu.Concat(t.Gpu).Any(v => v >= 0)) { p.Children.Add(Legend("Temperature of the PC", ("CPU", CpuC), ("GPU", GpuC))); p.Children.Add(new TrailChart(t.Minutes, true, ("CPU", t.Cpu, CpuC), ("GPU", t.Gpu, GpuC))); }
            }
            var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 10, 0, 0) };
            if (!running) foot.Children.Add(Small("Delete", () => { _openWork = null; if (!work.Delete(w)) _deletingWork = "failed"; Again(); }, "Deletes only this one. The old file goes to the Recycle Bin."));
            foot.Children.Add(Small("Never Save This App", () => { _openWork = null; log.SetNever(w.App, true); Again(); }, $"Leaves out {w.App} from now on. Under Games, Manage Games brings it back.")); p.Children.Add(foot);
        }
        _sessions.Children.Add(log.Keep ? OnlyNumbers() : T(HistoryOff, 12, Dim));
    }
}
