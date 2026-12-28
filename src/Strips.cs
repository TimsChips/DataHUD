using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;

namespace DataHUD;

/// One strip for each taskbar. Follows monitors being plugged in or out, and Explorer restarting.
public sealed partial class Strips
{
    readonly List<Strip> _all = new();
    bool? _overGames; bool _wanted = true, _every = true, _hidden, _colors = true;
    string _ink = "";
    (Sample s, Verdict v, IReadOnlyList<Raw> raw)? _last;
    Layout _layout = new();

    public event Action<Strip>? Clicked, RightClicked, FixClicked;
    public event Action? ToggleClicked;
    public bool Wanted { set { _wanted = value; Sync(); } }
    /// Null decides by the number of monitors.
    public bool? OverGames { set { _overGames = value; Sync(); } }
    bool _fpsAlways; public bool FpsAlways { set { _fpsAlways = value; foreach (var s in _all) s.FpsAlways = value; } }
    public void TakeColors() { foreach (var s in _all) s.TakeColors(); }
    public bool Colors { set { _colors = value; foreach (var s in _all) s.Colors = value; } }
    long? _fixing; /// Says RESTARTING until the numbers are back, or for 45 seconds.
    public bool Fixing { set { _fixing = value ? Environment.TickCount64 : null; foreach (var s in _all) s.Fixing = value; if (value) TriedAt = Environment.TickCount64; } }
    /// Says SWITCHING while the other version is on its way.
    public bool Switching { set { foreach (var s in _all) s.Switching = value; } }
    /// When a restart was last tried without the numbers coming back.
    public long? TriedAt { get; private set; }
    Spot? _gameSpot; string _gameBack = ""; /// Where they go over full-screen games, null for the usual spot, and what is behind them there: Dark, None, or nothing for a faint shade.
    public void InGames(Spot? at, string back, Color ink, Color fill) { _gameSpot = at; _gameBack = back; (_gameInk, _gameFill) = (ink, fill); foreach (var s in _all.Concat(_samples)) { s.GameSpot = at; s.GameBack = back; s.Paint(ink, fill); } }
    Color _gameInk = GameLook.Ink, _gameFill = GameLook.Fill;
    public event Action<Spot>? GameMoved; 
    readonly List<Strip> _samples = new(); DispatcherTimer? _sampled;
    /// Shows for a few seconds how the numbers look over a game, on every monitor that shows them. Not where a game is open: there the real ones just changed.
    /// With hold, until EndPreview. A menu that is open stays in front of them.
    public void Preview(bool hold = false, IntPtr menu = default)
    {
        EndPreview(); if (!_wanted) return;
        foreach (var o in _all.Where(o => !o.InGame).ToList())
        {
            var s = new Strip(o.Bar, IsMain(o.Bar), true) { Spot = _spotOn(Id(o.Bar)) }; s.Arrange(_layout); s.Colors = _colors; s.FpsAlways = _fpsAlways; s.TextColor = _ink; s.Big = _big; s.GameSpot = _gameSpot; s.GameBack = _gameBack; s.Paint(_gameInk, _gameFill); if (_last is { } l) s.Update(l.s, l.v, l.raw);
            s.GameMoved += x => { EndPreview(); GameMoved?.Invoke(x); }; if (_gameSpot == null || _gameSpot.Value.OnBar) o.Aside = true; s.Place(); s.Say("Preview: Full-Screen Games Only"); s.Under(menu); _samples.Add(s);
        }
        if (hold) return; _sampled = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; _sampled.Tick += (_, _) => EndPreview(); _sampled.Start();
    }
    public void EndPreview() { _sampled?.Stop(); _sampled = null; if (_samples.Count == 0) return; foreach (var s in _samples) s.Close(); _samples.Clear(); foreach (var o in _all) o.Aside = false; }

    bool _dark; /// While a game is open and Dark in Games is on.
    public bool Dark { set { if (value == _dark) return; _dark = value; foreach (var s in _all) s.Dark = value; } }
    public string TextColor { set { _ink = value; foreach (var s in _all) s.TextColor = value; } }
    double _big = 1; public double Big { set { _big = value; foreach (var s in _all) s.Big = value; } }
    /// The numbers were dragged on this monitor.
    public event Action<string, Spot>? Moved;
    /// The numbers were dragged from one monitor to another.
    public event Action<string, string, Spot>? Crossed;
    Func<string, Spot> _spotOn = _ => Spot.Clock;
    /// Where they go on each monitor.
    public Func<string, Spot> SpotOn { set { _spotOn = value; foreach (var s in _all) s.Spot = value(Id(s.Bar)); _wantGaps = _all.Any(s => s.Spot is { OnBar: true, X: 0 }); if (_wantGaps) LookTimer.Change(0, -1); } }
    /// The strip on this taskbar's monitor, or the main one, in screen pixels. Null while it is hidden or in its usual spot by the clock.
    /// Where the numbers show right now, or null.
    public System.Drawing.Rectangle? Seen(IntPtr bar) => _hidden ? null : (_all.FirstOrDefault(s => s.Bar == bar && s.IsVisible) ?? _all.FirstOrDefault(s => s.IsVisible))?.Pixels;
    public System.Drawing.Rectangle? Where(IntPtr bar) => (_all.FirstOrDefault(s => s.Bar == bar) ?? _all.FirstOrDefault()) is { } s ? s.Pixels : null;
    ICollection<string> _off = Array.Empty<string>();
    /// Every monitor except these, or only the main one.
    public void On(bool every, ICollection<string>? off) { _every = every; _off = off ?? Array.Empty<string>(); Sync(); }

    public Strips(bool wanted, bool? overGames, bool every, ICollection<string>? off)
    {
        _wanted = wanted; _overGames = overGames; _every = every; _off = off ?? Array.Empty<string>();
        Known(); Sync();
        // At sign-in the taskbar can come later than DataHUD. Until there is one it is looked for more often.
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(_all.Count > 0 ? 2 : 0.25) }; timer.Tick += (_, _) => { Sync(); if (_all.Count > 0 && timer.Interval.TotalSeconds < 2) { timer.Interval = TimeSpan.FromSeconds(2); LookTimer.Change(0, -1); } }; timer.Start();
        LookTimer.Change(0, -1);
    }

    void Sync()
    {
        var bars = new List<IntPtr>();
        var main = FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) bars.Add(main);
        if (_every) bars.AddRange(Others());
        if (_every && _off.Count > 0 && bars.Count > 0) { var ids = bars.Select(Id).ToList(); var on = Logic.ShowOn(ids, true, _off); bars = bars.Where((_, i) => on.Contains(ids[i])).ToList(); }
        foreach (var gone in _all.Where(s => !bars.Contains(s.Bar)).ToList()) { _all.Remove(gone); gone.Close(); }
        foreach (var b in bars.Where(b => _all.All(s => s.Bar != b)))
        {
            var s = new Strip(b, b == main);
            s.Clicked += () => Clicked?.Invoke(s); s.FixClicked += () => FixClicked?.Invoke(s); s.Fixing = _fixing != null; s.RightClicked += () => RightClicked?.Invoke(s); s.ToggleClicked += () => ToggleClicked?.Invoke(); s.Moved += x => Moved?.Invoke(Id(s.Bar), x); s.Spot = _spotOn(Id(b));
            s.Onto += bar => { foreach (var o in _all) if (o != s) o.Aside = o.Bar == bar; };
            s.Crossed += (to, at) => Crossed?.Invoke(Id(s.Bar), Id(to), at);
            s.Arrange(_layout); s.SetHidden(_hidden); s.Colors = _colors; s.FpsAlways = _fpsAlways; s.TextColor = _ink; s.GameSpot = _gameSpot; s.GameBack = _gameBack; s.Paint(_gameInk, _gameFill); s.GameMoved += x => GameMoved?.Invoke(x); s.Dark = _dark; s.Big = _big; if (_last is { } l) s.Update(l.s, l.v, l.raw);
            _all.Add(s);
        }
        foreach (var s in _all) { s.Wanted = _wanted; s.OverGames = _overGames; s.Place(); }
    }

    /// Starts over with new strips, whatever state the old ones were in.
    public void Renew() { foreach (var s in _all) s.Close(); _all.Clear(); Sync(); }

    public void Arrange(Layout l) { _layout = l; foreach (var s in _all) { s.Arrange(l); if (_last is { } x) s.Update(x.s, x.v, x.raw); } }
    /// Another style or spacing, for all of them.
    public void Restyle() { foreach (var s in _all.Concat(_samples)) s.Restyle(); }
    public void Toggle() => ToggleClicked?.Invoke();
    public void SetHidden(bool on) { _hidden = on; foreach (var s in _all) s.SetHidden(on); }
    public void Update(Sample s, Verdict v, IReadOnlyList<Raw> raw) { _last = (s, v, raw); if (s.HwinfoOk) TriedAt = null; if (_fixing is { } t && (s.HwinfoOk || Environment.TickCount64 - t > 45_000)) Fixing = false; foreach (var x in _all) x.Update(s, v, raw); }

    /// What Windows says about each taskbar, and where the numbers are. Only positions, no names. For finding out why they sit in an odd place on some PC.
    public string Positions() => string.Join("\r\n", _all.Select(s => $"{(Notes.TryGetValue(s.Bar, out var n) ? n : "not looked at yet")}\r\n  clock {Edge(s.Bar)?.ToString() ?? "unknown"}, numbers {s.Pixels.Left},{s.Pixels.Top} to {s.Pixels.Right},{s.Pixels.Bottom}, spot {s.Spot.Write()}")) + "\r\n";
}
