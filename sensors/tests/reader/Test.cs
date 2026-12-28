using System.Globalization; using DataHud.Reader;
if (args.Length > 1 && args[0] == "tool") { Feed.PretendTool(args[1]); return 0; }
if (args.Length > 1 && args[0] == "two") return Two.Run(args[1]);
if (args.Length > 1 && args[0] == "both") { Both.Run(args[1], "RocketLeague.exe", "RuneLite.exe"); return 0; }
if (args.Length > 0) { Replay.Run(args[0]); return 0; }
int bad = 0, n = 0; void Is(string what, object? got, object? want) { n++; bool ok = got is double a && want is double b ? Math.Abs(a - b) < .06 : Equals(got, want); if (!ok) { bad++; Console.WriteLine($"FAILED {what}: {got ?? "nothing"}, wanted {want ?? "nothing"}"); } }
uint Amd(double t, uint flags = 0) => (uint)Math.Round(t * 8) << 21 | flags; Fake F(uint smn = 0, uint target = 0, uint therm = 0, uint unit = 0) => new() { S = { [0x59800] = smn }, M = { [0x1A2] = target, [0x1B1] = therm, [0x606] = unit, [0xC0010299] = unit } };
// pretend processors: (name, chip, registers, what it should say)
foreach (var (name, fam, mod, flags, shown, want) in new[] {
    ("AMD Ryzen 7 1800X", 0x17, 0x01, 0u, 80.0, 60.0), ("AMD Ryzen 5 1600", 0x17, 0x01, 0u, 60.0, 60.0), ("AMD Ryzen 7 2700X", 0x17, 0x08, 0u, 75.0, 65.0), ("AMD Ryzen Threadripper 2950X", 0x17, 0x08, 0u, 95.0, 68.0), ("AMD Ryzen 5 3600", 0x17, 0x71, 0x80000u, 119.0, 70.0),
    ("AMD Ryzen 7 5800X3D", 0x19, 0x21, 0x80000u, 129.5, 80.5), ("AMD Ryzen 7 7800X3D", 0x19, 0x61, 0x80000u, 120.0, 71.0), ("AMD Ryzen 7 7840HS laptop", 0x19, 0x74, 0x30000u, 140.0, 91.0), ("AMD Ryzen 7 9800X3D", 0x1A, 0x44, 0x80000u, 124.25, 75.25), ("AMD Ryzen AI 9 HX 370 laptop", 0x1A, 0x24, 0x80000u, 110.0, 61.0) })
{ var c = new Chip(Maker.Amd, fam, mod, name); Is(name, c.Temperature(F(Amd(shown, flags))), want); Is(name + " module", c.Module, "AMDFamily17"); }
foreach (var (name, mod, limit, below, want) in new[] { ("Core i5-6600K", 0x5E, 100u, 45u, 55.0), ("Core i7-8700K", 0x9E, 100u, 20u, 80.0), ("Core i7-10750H laptop", 0xA5, 100u, 8u, 92.0), ("Core i5-12400F", 0x97, 100u, 61u, 39.0), ("Core i9-14900K", 0xB7, 100u, 0u, 100.0), ("Core Ultra 7 155H laptop", 0xAA, 110u, 30u, 80.0), ("Core Ultra 9 285K", 0xC6, 105u, 40u, 65.0), ("Core Ultra 7 265U laptop", 0xB5, 100u, 33u, 67.0), ("Core Ultra 7 258V laptop", 0xBD, 100u, 50u, 50.0) })
{ var c = new Chip(Maker.Intel, 6, mod, name); Is(name, c.Temperature(F(0, limit << 16, 0x80000000 | below << 16)), want); }
// Intel's families after 6
foreach (var (name, fam, mod) in new[] { ("Nova Lake desktop", 18, 1), ("Nova Lake laptop", 18, 3), ("Razor Lake", 18, 6) }) { var c = new Chip(Maker.Intel, fam, mod, name); Is(name, c.Temperature(F(0, 105u << 16, 0x80000000 | 40u << 16)), 65.0); Is(name + " module", c.Module, "IntelMSR"); }
Is("Pentium 4", new Chip(Maker.Intel, 15, 4, "Pentium 4").Module, null); Is("far below the limit", new Chip(Maker.Intel, 18, 1, "Nova Lake").Temperature(F(0, 105u << 16, 0x80000000 | 130u << 16)), null);
Is("Zen 6 desktop", new Chip(Maker.Amd, 0x1A, 0x80, "Ryzen").Temperature(F(Amd(120, 0x80000))), 71.0);
// not sure: nothing, never a number
var ryzen = new Chip(Maker.Amd, 0x1A, 0x44, "Ryzen"); var core = new Chip(Maker.Intel, 6, 0xB7, "Core"); Is("AMD zero", ryzen.Temperature(F()), null); Is("AMD all ones", ryzen.Temperature(F(uint.MaxValue)), null); Is("AMD below zero", ryzen.Temperature(F(Amd(20, 0x80000))), null); Is("Intel no limit", core.Temperature(F(0, 0, 0x80200000)), null); Is("Intel zero", core.Temperature(F(0, 100u << 16, 0)), null);
Is("old AMD", new Chip(Maker.Amd, 0x15, 2, "FX-8350").Temperature(F(Amd(50))), null); Is("Core 2 without the sensor", new Chip(Maker.Intel, 6, 0x17, "Core 2", false).Temperature(F(0, 100u << 16, 0x80200000)), null); Is("Snapdragon", new Chip(Maker.Other, 8, 1, "Snapdragon X").Temperature(F()), null); Is("a future AMD family", new Chip(Maker.Amd, 0x1B, 1, "Ryzen").Module, null);
Is("Intel at its limit", core.Hot(F(0, 0, 1)), true); Is("step", core.Step(F(0, 0, 0, 14 << 8)), Math.Pow(.5, 14)); Is("no step", core.Step(F()), null);
var pw = new PowerMeter(); double st = Math.Pow(.5, 16); uint J(double j) => (uint)(ulong)(j / st % 4294967296.0); Is("power first", pw.Next(J(100), 1, st), null); Is("power", pw.Next(J(190), 2, st), 90.0); pw.Next(J(65500), 3, st); Is("power over the edge", pw.Next(J(65600), 4, st), 100.0); Is("power after sleep", pw.Next(J(65700), 4000, st), null); Is("power back", pw.Next(J(65770), 4001, st), 70.0); Is("power stuck", pw.Next(J(65770), 4002, st), null);
var here = Driver.Named("AuthenticAMD", "AMD64 Family 26 Model 68 Stepping 0", "AMD Ryzen 7 9800X3D 8-Core Processor            "); Is("Windows' name, AMD", (here.Module, here.Family, here.Model, here.Name.EndsWith("Processor")), ("AMDFamily17", 26, 68, true)); Is("Windows' name, Intel", Driver.Named("GenuineIntel", "Intel64 Family 6 Model 183 Stepping 1", "13th Gen Intel(R) Core(TM) i7-13700K").Module, "IntelMSR"); Is("no name", Driver.Named(null, null, null).Module, null);
// FPS
var f = new FrameRate(); void Draw(FrameRate r, long a, long b, int pid, string app, double fps, string ch = "a") { double left = 0; for (long q = a; q < b; q++) { left += fps / 4; int k = (int)left; left -= k; r.Add(q, pid, app, ch, k, k * 1000 / fps); } }
Draw(f, 0, 100, 7, "Game.exe", 144); f.Front(7, "Game", 0); Is("steady", f.Read(40), 144.0); Is("too early", f.Read(3), null); Draw(f, 40, 60, 9, "Other.exe", 50); f.Front(9, "Other", 45); Is("just switched", f.Read(47), null); Is("after a second", f.Read(50), 50.0); Is("after two", f.Read(54), 50.0); f.Front(7, "Game", 60); Is("back in the first game", f.Read(65), 144.0);
f = new(); Draw(f, 0, 20, 7, "game", 5); Draw(f, 20, 60, 7, "game", 144); f.Front(3, "chat", 0); f.Front(7, "game", 20); Is("slow in the background, fast in front", f.Read(25), 144.0);
f = new(); Draw(f, 0, 20, 7, "game", 100); f.Front(7, "game", 0); Is("frozen for a second", f.Read(24), 50.0); Is("frozen for long", f.Read(40), null);
f = new(); f.Front(1, "claude", 0); Draw(f, 0, 20, 2, "claude.exe", 60); Draw(f, 0, 20, 5, "dwm.exe", 144); Is("draws through a helper", f.Read(20), 60.0); Draw(f, 0, 20, 3, "claude.exe", 30); Is("two helpers: not sure", f.Read(20), null);
f = new(); f.Front(1, "notepad", 0); Draw(f, 0, 20, 2, "game.exe", 60); Is("game behind a quiet program", f.Read(20), null);
f = new(); f.Front(7, "game", 0); Draw(f, 0, 20, 7, "game", 120, "a"); Draw(f, 0, 20, 7, "game", 10, "launcher"); Is("two pictures", f.Read(20), 120.0);
f = new(); f.Front(7, "game", 0); Draw(f, 0, 20, 7, "game", 7); Is("very slow game", f.Read(20), 7.0);
// slowest frames, through the tool's own lines
var fl = new FrameLines(); fl.Line("Application,ProcessID,SwapChainAddress,TimeInMs,MsBetweenPresents,MsCPUBusy,MsGPUBusy", 1e12); var rnd = new Random(5); var all = new List<double>(); double tm = 0; for (int i = 0; i < 330; i++) { double ms = i % 97 == 5 ? 25 + rnd.NextDouble() * 10 : 6 + rnd.NextDouble() * 2; tm += ms; all.Add(ms); fl.Line(FormattableString.Invariant($"g.exe,7,0x1,{tm},{ms},3,{(i % 2 == 0 ? "5" : "NA")}"), 1e12 + tm); }
f = new(); f.Front(7, "", (long)(1e12 / 250) - 9); var tk = fl.Take(1e12 + tm); foreach (var (q, d) in tk.Counts) f.Add(q, d.Pid, "", d.Chain.ToString(), d.Frames, d.SumMs, d.CpuMs, d.GpuMs, d.Slow); long upTo = tk.Quarter; double t0 = 1e12, run0 = 0; var inside = all.Where(x => { run0 += x; long q = (long)((t0 + run0) / 250); return q >= upTo - 8 && q < upTo; }).OrderByDescending(x => x).ToList(); var lk = f.Look(upTo)!;
run0 = 0; var second = all.Where(x => { run0 += x; long q = (long)((t0 + run0) / 250); return q >= upTo - 4 && q < upTo; }).OrderByDescending(x => x).ToList(); Is("slowest 1%, of the last second", lk.Low, 1000 / second.Take((int)Math.Ceiling(second.Count * .01)).Average()); Is("slowest 0.1%", lk.Low01, 1000 / second[0]); Is("99% frame time", lk.HighMs, inside[(int)(inside.Count * .01)]); Is("average frame time", lk.Ms, inside.Average()); Is("processor time", lk.CpuMs, 3.0); Is("card time", lk.GpuMs is > 2.4 and < 2.6, true);
// above 400 FPS the slowest 1% is more than the eight frames kept of each quarter
{ FrameRate Fast(Func<int, int, double> ms, out List<double> sent) { var r = new FrameRate(); r.Front(7, "", 0); sent = new(); for (int q = 10; q < 18; q++) { var v = Enumerable.Range(0, 125).Select(i => ms(q, i)).ToList(); sent.AddRange(v); r.Add(q, 7, "", "a", 125, v.Sum(), slow: v.OrderByDescending(x => x).Take(8).Select(x => (float)x).ToArray()); } return r; }
  var many = Fast((q, i) => 2 + (q * 125 + i) * 7919 % 1000 / 2000.0, out var sent); Is("slowest 1% at 450 FPS", many.Look(18)?.Low, 1000 / sent.Skip(500).OrderByDescending(x => x).Take(5).Average()); Is("99% frame time at 450 FPS", many.Look(18)?.HighMs, sent.OrderByDescending(x => x).ElementAt(10));
  Is("steady 500 FPS", Fast((_, _) => 2, out _).Look(18)?.Low, 500.0); var one = Fast((q, i) => q == 16 && i < 20 ? 9 : 2, out _); Is("slowest frames all in one quarter", one.Look(18)?.Low, 1000 / 9.0); Is("their FPS is", one.Look(18)?.Fps is > 460 and < 500, true); }
// the sheet of shared memory
string me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value, nm = @"Local\DataHUD.Test" + Environment.ProcessId, open = $"D:P(A;;GA;;;{me})", readOnly = $"D:P(A;;GR;;;{me})"; bool Mine(System.Security.Principal.SecurityIdentifier s) => s.Value == me || s.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid);
Is("no service", Board.Open(nm), null);
using (var b = Board.Create(nm, open))
{
    Is("somebody pretending to be the service", Board.Open(nm), null); bool taken = false; try { Board.Create(nm, open).Dispose(); } catch (InvalidOperationException) { taken = true; } Is("name taken", taken, true);
    using var r = Board.Open(nm, Mine)!; b.Write(1000, 50, 71.5f, 88, false, new[] { (50L, new Drawn(7, 1, 36, 250)) }); var g = r.Read(1500)!; Is("temperature across", (double)g.Temp!, 71.5); Is("power across", (double)g.Watts!, 88.0); Is("frames across", g.Frames[0].D.Frames, 36); Is("too old", r.Read(9000), null);
    b.Write(2000, 51, null, float.PositiveInfinity, false, Array.Empty<(long, Drawn)>()); g = r.Read(2000)!; Is("no temperature", g.Temp, null); Is("nonsense power", g.Watts, null);
    int torn = 0, reads = 0, empty = 0; bool run = true; var wr = new Thread(() => { int k = 0; while (run) { k++; b.Write(3000, 60 + k, k % 100 + 1, k % 100 + 1, false, new[] { (60L + k, new Drawn(1, 1, k % 100 + 1, k % 100 + 1)) }); if (k % 50 == 0) Thread.Sleep(0); } }); wr.Start();
    var w = System.Diagnostics.Stopwatch.StartNew(); while (w.ElapsedMilliseconds < 1500) { var x = r.Read(3000); if (x == null || x.Quarter <= 60) { empty++; continue; } reads++; if (x.Temp != x.Watts || x.Frames.Any(z => z.D.Frames != (int)z.D.SumMs)) torn++; } run = false; wr.Join(); Is("half-written readings", torn, 0); Is("reads happened", reads > 100, true); Console.WriteLine($"shared memory: {reads} reads during non-stop writing, {torn} mixed up, {empty} skipped");
}
using (var b = Board.Create(nm + "r", readOnly)) { using var h = Raw.OpenFileMappingW(2, false, nm + "r"); Is("writing refused to readers", h.IsInvalid, true); using var r = Board.Open(nm + "r", Mine); Is("reading allowed", r != null, true); }
// two games at once, only one in front
{ var both = new FrameRate(); both.Front(1, "rocket", 0); for (long q = 0; q < 40; q++) { both.Add(q, 1, "rocket", "a", 36, 250); if (q % 2 == 0) { both.Add(q, 2, "runelite", "a", 12, 240); both.Add(q, 2, "runelite", "overlay", 1, 250); } else both.Add(q, 2, "runelite", "a", 13, 260); } var e = both.Everyone(40); Is("each game its own FPS", e.Count == 2 && Math.Abs(e.First(x => x.Pid == 1).Fps - 144) < .1 && Math.Abs(e.First(x => x.Pid == 2).Fps - 50) < .1, true); Is("a closed game is gone", both.Everyone(60).Count, 0); }
// the sensor in each group of cores
{ Chip Ryzen(int f, int m) => new(Maker.Amd, f, m, "Ryzen"); uint Raw(double t) => (uint)((t + 49) * 8) | 0x800; var r9 = new Cells { [0x59B08] = Raw(68.5), [0x59B0C] = Raw(61) }; Is("Ryzen 9000 cores", Ryzen(0x1A, 0x44).Cores(r9, 0), 68.5); Is("a second group", Ryzen(0x1A, 0x44).Cores(r9, 1), 61.0); Is("one group only", Ryzen(0x1A, 0x44).Cores(new Cells { [0x59B08] = Raw(68.5) }, 1), null);
  Is("Ryzen 5000 cores", Ryzen(0x19, 0x21).Cores(new Cells { [0x59954] = Raw(55) }, 0), 55.0); Is("Ryzen 1000 cores", Ryzen(0x17, 0x01).Cores(new Cells { [0x59954] = Raw(55) }, 0), 55.0); Is("Ryzen 6000 laptop cores", Ryzen(0x19, 0x44).Cores(new Cells { [0x59B00] = Raw(52) }, 0), 52.0); Is("Zen 6 cores not known yet", Ryzen(0x1A, 0x80).Cores(r9, 0), null); Is("a Threadripper gives none", Ryzen(0x17, 0x31).Cores(new Cells { [0x59954] = Raw(55), [0x59958] = Raw(56), [0x5995C] = Raw(57) }, 0), null); Is("an unknown Ryzen gives none", Ryzen(0x1A, 0x24).Cores(r9, 0), null); Is("Intel gives none", new Chip(Maker.Intel, 6, 0x97, "i7").Cores(r9, 0), null);
  using var b = Board.Create(nm + "cores", open); using var rd = Board.Open(nm + "cores", Mine)!; b.Write(1000, 5, 70, 80, false, Array.Empty<(long, Drawn)>(), 68.5f); Is("handed out", rd.Read(1000)!.Cores1, 68.5f); Is("no second group", rd.Read(1000)!.Cores2, null); b.Write(2000, 6, 70, 80, false, Array.Empty<(long, Drawn)>()); Is("an older service has none", rd.Read(2000)!.Cores1, null); }
// the service crashed half-way through writing while DataHUD still has the sheet open
{
    string v = nm + "crash"; var dead = Board.Create(v, open); dead.Write(1000, 50, 71.5f, 88, false, new[] { (50L, new Drawn(7, 1, 36, 250)) }); using var held = Board.Open(v, Mine)!; using (var m = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(v)) using (var a = m.CreateViewAccessor()) a.Write(12, 7); dead.Dispose(); Is("half-written: blank", held.Read(1000), null);
    bool refused = false; try { Board.Create(v, open).Dispose(); } catch (InvalidOperationException) { refused = true; } Is("a stranger's sheet is not taken over", refused, true);
    using var again = Board.Create(v, open, Mine); Is("nothing old after a restart", held.Read(1000), null); again.Write(2000, 60, 55, 44, false, Array.Empty<(long, Drawn)>()); Is("DataHUD goes on after a crash", (double?)held.Read(2000)?.Temp, 55.0); Is("no old frames", held.Read(2000)?.Frames.Count, 0);
}
// other versions and damaged sheets
foreach (var (what, magic, layout, slots, size, ok) in new[] { ("a later version", 0x44554844u, 2, 512, 40000, true), ("a much later one", 0x44554844u, 9, 512, 60000, true), ("not ours", 0x11111111u, 1, 512, 40000, false), ("no layout", 0x44554844u, 0, 512, 40000, false), ("other size", 0x44554844u, 2, 900, 60000, false), ("too short", 0x44554844u, 1, 512, 4000, false) })
{
    string v = nm + "v" + layout + size + slots + magic; using var m = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(v, size); using (var a = m.CreateViewAccessor()) { a.Write(0, magic); a.Write(4, layout); a.Write(8, slots); a.Write(16, 5000L); a.Write(24, 70L); a.Write(32, 64.5f); a.Write(36, 55f); if (size > 33000) a.Write(32840, 0x7FFFFFFFFFFFFFFF); }
    using var o = Board.Open(v, Mine); Is(what, o != null, ok); if (o != null) { var z = o.Read(5000); Is(what + ", temperature", (double?)z?.Temp, 64.5); Is(what + ", no frames", z?.Frames.Count, 0); }
}
Feed.Test(Is, open, Mine);
Console.WriteLine($"{n - bad} of {n} passed"); return bad;

sealed class Fake : IRegisters { public Dictionary<uint, ulong> M = new(); public Dictionary<uint, uint> S = new(); public ulong Msr(uint a) => M.GetValueOrDefault(a); public uint Smn(uint a) => S.GetValueOrDefault(a); }

/// Plays a recording back through the new code and compares it with HWiNFO64's number at the same moment.
static class Replay
{
    public static void Run(string dir)
    {
        var C = CultureInfo.InvariantCulture; List<string[]> R(string f) { using var s = new StreamReader(new FileStream(Path.Combine(dir, f), FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); int k = s.ReadLine()!.Split(',').Length; var l = new List<string[]>(); while (s.ReadLine() is { } x) { var c = x.Split(','); if (c.Length == k) l.Add(c); } return l; }
        var fr = R("frames.csv").Select(c => (at: long.Parse(c[0]), q: long.Parse(c[1]), app: c[2], pid: int.Parse(c[3]), ch: c[4], n: int.Parse(c[6]), sum: double.Parse(c[7], C))).ToList(); long off = fr.Min(x => x.at - x.q * 250);
        var fg = R("front.csv").Select(c => (at: long.Parse(c[0]), pid: int.Parse(c[1]), app: c[2])).ToList(); var hw = R("hw.csv").Select(c => (at: long.Parse(c[0]), poll: c[1], v: double.TryParse(c[10], NumberStyles.Float, C, out var d) ? d : 0)).GroupBy(x => x.poll).Select(g => g.First()).ToList();
        var rate = new FrameRate(); int i = 0, j = 0; var res = new List<(string app, double me, double hw, long at, double settled)>(); int blank = 0; string app = ""; long since = 0;
        foreach (var h in hw)
        {
            long q = (h.at - off) / 250; while (i < fr.Count && fr[i].q < q) { rate.Add(fr[i].q, fr[i].pid, fr[i].app, fr[i].ch, fr[i].n, fr[i].sum); i++; }
            while (j < fg.Count && fg[j].at <= h.at) { rate.Front(fg[j].pid, fg[j].app, (fg[j].at - off) / 250); app = fg[j].app; since = fg[j].at; j++; }
            if (rate.Read(q) is { } v) res.Add((app, v, h.v, h.at, (h.at - since) / 1000.0)); else blank++;
        }
        Console.WriteLine($"{hw.Count} moments, {blank} left blank by the new code");
        foreach (var g in res.GroupBy(x => x.app).OrderByDescending(g => g.Count())) { var o = g.Where(x => x.hw > 0).Select(x => Math.Abs(x.me - x.hw) / x.hw * 100).OrderBy(x => x).ToList(); if (o.Count == 0) continue; var m = g.Select(x => x.me).OrderBy(x => x).ToList(); Console.WriteLine($"{g.Key}: {o.Count} readings, within 2%: {o.Count(x => x <= 2)}, within 5%: {o.Count(x => x <= 5)}, middle gap {o[o.Count / 2]:0.00}%, new {m[0]:0} to {m[^1]:0}, middle {m[m.Count / 2]:0.0}"); foreach (var x in g.Where(x => Math.Abs(x.me - x.hw) / Math.Max(1, x.hw) > .05).Take(6)) Console.WriteLine($"   {DateTimeOffset.FromUnixTimeMilliseconds(x.at).ToLocalTime():HH:mm:ss} new {x.me:0.0} HWiNFO64 {x.hw:0.0}, {x.settled:0} s after switching"); }
    }
}

static class Raw { [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] public static extern Microsoft.Win32.SafeHandles.SafeFileHandle OpenFileMappingW(uint a, bool i, string n); }

sealed class Cells : Dictionary<uint, uint>, IRegisters { public ulong Msr(uint a) => 0; public uint Smn(uint a) => TryGetValue(a, out var v) ? v : 0; }
