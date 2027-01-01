using System; using System.Collections.Generic; using System.Linq; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
using DataHud.Reader;
namespace DataHUD;

/// Readings of DataHUD's own background part. What it knows replaces HWiNFO64's number; the rest stays as it was. Without it everything works as before.
public sealed class OwnSensors
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    public static string Sheet = Board.Name; public static Func<System.Security.Principal.SecurityIdentifier, bool>? Trust;     // other values only in tests
    /// The sensor in each group of cores, for All Data.
    public static (double? First, double? Second) Cores { get; private set; }
    public Func<int> InFront = () => { GetWindowThreadProcessId(GetForegroundWindow(), out uint p); return (int)p; };
    Board? _b; FrameRate _rate = new(); long _seen, _tried; int _front, _window; readonly Dictionary<int, (string Name, long At)> _names = new();
    public Func<long> Clock = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); long Utc => Clock();     // another one only in tests

    /// Only Intel processors say in plain words that they slow down, see Hot in sensors/core/Chip.cs. For AMD that needs HWiNFO64.
    public static Func<bool> TellsSlowing = () => Intel.Value; static readonly Lazy<bool> Intel = new(() => SensorSetup.Maker == "GenuineIntel");     // another one only in tests
    /// What the last Fill gave, for saying where a reading came from.
    public bool GaveHeat { get; private set; } public bool GaveFps { get; private set; }
    /// True when the background part gave something.
    public bool Fill(Sample s)
    {
        GaveHeat = GaveFps = false; long now = Utc; Notice? n = _b?.Read(now); if (n == null && _b != null) { System.Threading.Thread.Sleep(5); n = _b.Read(now = Utc); }     // it was just being written
        if (n == null) { if (now - _tried < 5000 && now >= _tried) return false; _tried = now; Wake(now); _b?.Dispose(); _b = Board.Open(Sheet, Trust); n = _b?.Read(now); _seen = 0; _rate = new(); _front = _window = 0; if (n == null) return false; }
        if (n.Quarter < _seen - 8) { _seen = 0; _rate = new(); _front = _window = 0; }     // the PC's clock was set back: what was counted lies in the future now
        if (now - _woke > 1_800_000) _again = 30_000;     // it has run well for a while, so the next stop is a new one
        if (n.Temp is { } t) { s.CpuTemp = t; s.KnowsSlowing |= TellsSlowing(); if (n.Hot) s.CpuThrottle = true; } if (n.Watts is { } w) s.CpuPower = w; Cores = (n.Cores1, n.Cores2);
        foreach (var (q, d) in n.Frames.OrderBy(x => x.Quarter)) if (q > _seen) _rate.Add(q, d.Pid, Name(d.Pid), d.Chain.ToString(), d.Frames, d.SumMs, d.CpuMs, d.GpuMs, d.Slow);
        if (n.Frames.Count > 0) _seen = Math.Max(_seen, n.Frames.Max(x => x.Quarter)); if (_names.Count > 400) _names.Clear();
        int pid = InFront(); if (pid == 0 || pid == Environment.ProcessId) pid = _window;     // a click on DataHUD itself keeps the game
        bool came = pid != _window; _window = pid; s.InFront = Name(pid); int whose = Follow(pid, n.Quarter); if (pid != 0 && (whose != _front || came && whose == pid)) { _front = whose; _rate.Front(whose, Name(whose), now / 250, true); }     // what a game did in the background doesn't count for its slowest frames
        if (n.Frames.Count > 0)
        {
            var r = _rate.Look(n.Quarter); if (r == null && _rate.Steady(_front, n.Quarter) && _rate.Everyone(n.Quarter).FirstOrDefault(x => x.Pid == _front) is { Fps: > 0 } at && GameNames.IsGame(Name(_front))) r = new(at.Fps, 1000 / at.Fps, null, null, null, null, null, _front);     // just clicked: the FPS is known already, the slowest frames follow
            // The own part doesn't measure how long the graphics card works on a frame. When HWiNFO64 watches the same game and has just renewed its numbers, its share of a frame counts, in our frame time.
            double? card = r is { GpuMs: null } && s.GpuBusy > 0 && s.FrameMs > 0 && s.TheirAge <= Fresh && string.Equals(s.Drawing, Name(r.Pid), StringComparison.OrdinalIgnoreCase) && Alike(n.Quarter, s.Drawing!) == 1 ? Math.Min(1, s.GpuBusy.Value / s.FrameMs.Value) * r.Ms : r?.GpuMs;
            s.Fps = r?.Fps; s.FrameMs = r?.Ms; s.FpsLow = r?.Low; s.LowBy = r?.Low == null ? null : "own"; s.FpsLow01 = r?.Low01; s.FrameMsHigh = r?.HighMs; s.CpuBusy = r?.CpuMs; s.GpuBusy = card; s.Drawing = r == null ? null : Name(r.Pid);
            // Two copies of one game, as with two accounts: the one in front, or last in front, keeps the plain name, the others are "RuneLite 2" and so on.
            s.AllFps = _rate.Everyone(n.Quarter).Select(x => (x.Pid, Name: Name(x.Pid), x.Fps)).Where(x => GameNames.IsGame(x.Name) && x.Fps >= 10).GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g.OrderBy(x => x.Pid == _front ? 0 : 1).ThenBy(x => x.Pid).Select((x, i) => (i == 0 ? x.Name : $"{x.Name} {i + 1}", x.Fps))).OrderByDescending(x => x.Fps).ToList();
        }
        GaveHeat = n.Temp != null; GaveFps = n.Frames.Count > 0; return GaveHeat || GaveFps;
    }
    const int Fresh = 5; // seconds; it renews them every two, unless someone chose otherwise
    /// How many programs of this name draw. Of two copies of a game nobody knows which one HWiNFO64 watches.
    int Alike(long quarter, string name) => _rate.Everyone(quarter).Count(x => string.Equals(Name(x.Pid), name, StringComparison.OrdinalIgnoreCase));
    /// Whose FPS to show: the game in front, or else the game that runs beside a browser or a chat, rather than whatever that draws.
    int Follow(int pid, long quarter)
    {
        var games = _rate.Everyone(quarter).Where(x => x.Fps >= 10 && GameNames.IsGame(Name(x.Pid))).ToList(); bool Sure(int p) => Playing.Sure(Name(p) ?? "");
        if (GameNames.IsGame(Name(pid)) && _rate.Drew(pid) && (Sure(pid) || !games.Any(x => Sure(x.Pid)))) return pid; // an app that may be no game doesn't take the place of one that is
        if (games.Any(x => Sure(x.Pid))) games.RemoveAll(x => !Sure(x.Pid));
        return games.Count == 0 ? pid : games.Any(x => x.Pid == _front) ? _front : games.OrderByDescending(x => x.Fps).First().Pid;
    }
    public Func<int, string?>? Called;     // only in tests
    // ---- the background part runs only while DataHUD does, so DataHUD starts it ----
    const string Service = "DataHUDSensors"; long _woke, _again = 30_000;
    void Wake(long now)
    {
        if (Sheet != Board.Name || now - _woke < _again && now >= _woke) return; _woke = now;
        _again = Start() ? Math.Min(_again * 2, 600_000) : 30_000;     // one that keeps stopping is asked less and less
    }
    /// True when Windows was asked to start it. Nothing happens when it isn't on this PC or runs already.
    static bool Start()
    {
        IntPtr m = OpenSCManagerW(null, null, 1), s = m == IntPtr.Zero ? IntPtr.Zero : OpenServiceW(m, Service, 0x14); try { return s != IntPtr.Zero && QueryServiceStatus(s, out var st) && st.State == 1 && StartServiceW(s, 0, IntPtr.Zero); } finally { if (s != IntPtr.Zero) CloseServiceHandle(s); if (m != IntPtr.Zero) CloseServiceHandle(m); }
    }
    [StructLayout(LayoutKind.Sequential)] struct Status { public int Type, State, Takes, Code, Own, Check, Wait; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string? pc, string? db, int access); [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr m, string name, int access);
    [DllImport("advapi32.dll")] static extern bool QueryServiceStatus(IntPtr s, out Status st); [DllImport("advapi32.dll")] static extern bool StartServiceW(IntPtr s, int n, IntPtr args); [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);

    string Name(int pid)
    {
        if (_names.TryGetValue(pid, out var had) && Math.Abs(Utc - had.At) < 20_000) return had.Name;     // Windows gives the numbers of closed programs to new ones
        string? n;
        if (Called?.Invoke(pid) is { } made) n = made;
        else try { using var p = System.Diagnostics.Process.GetProcessById(pid); n = p.ProcessName; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { n = ""; }
        _names[pid] = (n, Utc); return n;
    }
}
