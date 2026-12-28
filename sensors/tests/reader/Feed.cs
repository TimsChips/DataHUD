using DataHud.Reader; using System.Diagnostics;
/// The background part with pretend sensors: errors, a tool that stops, nobody watching.
static class Feed
{
    sealed class Pc : IRegisters, IDisposable
    {
        static readonly Stopwatch W = Stopwatch.StartNew(); public static volatile bool Broken, Busy; public static int Open, Asked; bool _gone; public Pc() { if (Broken) throw new System.ComponentModel.Win32Exception(31); Open++; }
        void Check() { if (Broken || _gone) throw new System.ComponentModel.Win32Exception(31); }
        public ulong Msr(uint a) { Check(); return a == 0xC0010299 ? 16u << 8 : a == 0xC001029B ? (uint)(ulong)(W.Elapsed.TotalSeconds * 90 * 65536) : 0; } public uint Smn(uint a) { Check(); if (a == 0x59800) Asked++; if (Busy) return 0; return (uint)((71.5 + 49) * 8) << 21 | 0x80000; } public void Dispose() { if (!_gone) { _gone = true; Open--; } }
    }
    public static double Utc() => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;
    /// A second copy of this program pretends to be the FPS tool.
    public static Process? Tool(string how) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "tool " + how) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
    public static void PretendTool(string how)
    {
        var o = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true }; o.WriteLine(how == "strange" ? "Application,ProcessID,Other" : "Application,ProcessID,SwapChainAddress,TimeInMs,MsBetweenPresents"); if (how == "ends") return; var w = Stopwatch.StartNew(); double a = 0, b = 0; var C = System.Globalization.CultureInfo.InvariantCulture;
        while (w.Elapsed.TotalSeconds < 120) { double n = w.Elapsed.TotalMilliseconds; for (; a + 1000 / 144.0 < n; a += 1000 / 144.0) o.WriteLine(string.Format(C, "game.exe,777,0xA,{0},{1}", a, 1000 / 144.0)); for (; b + 20 < n; b += 20) o.WriteLine(string.Format(C, "other.exe,888,0xB,{0},20", b)); Thread.Sleep(15); }
    }
    public static void Test(Action<string, object?, object?> Is, string rights, Func<System.Security.Principal.SecurityIdentifier, bool> mine)
    {
        var chip = new Chip(Maker.Amd, 0x1A, 0x44, "Ryzen"); string nm = @"Local\DataHUD.Feed" + Environment.ProcessId; bool wanted = true; using var board = Board.Create(nm, rights); string how = "good"; var tool = new FrameTool(() => Tool(how), () => { }, Utc) { Longest = 500 };
        var f = new Feeder(chip, () => new Pc(), board, tool, () => wanted, Utc) { IdleSeconds = 7 }; using var stop = new CancellationTokenSource(); var t = new Thread(() => f.Run(stop.Token)); t.Start(); using var r = Board.Open(nm, mine)!; var rate = new FrameRate(); long seen = 0;
        Notice? Look() { var g = r.Read((long)Utc()); if (g != null) { foreach (var (q, d) in g.Frames.OrderBy(x => x.Quarter)) if (q > seen) rate.Add(q, d.Pid, "", d.Chain.ToString(), d.Frames, d.SumMs); if (g.Frames.Count > 0) seen = Math.Max(seen, g.Frames.Max(x => x.Quarter)); } return g; }
        double? Fps(int pid, int ms) { rate.Front(pid, "", (long)(Utc() / 250)); double? v = null; for (var w = Stopwatch.StartNew(); w.ElapsedMilliseconds < ms; Thread.Sleep(100)) { var g = Look(); if (g != null) v = rate.Read(g.Quarter); } return v; }
        Is("fed FPS", Fps(777, 5000), 144.0); var g = Look()!; Is("fed temperature", (double)g.Temp!, 71.5); Is("fed power", g.Watts is > 88 and < 92, true); Is("switching", Fps(888, 4500), 50.0);
        int asked = Pc.Asked; Thread.Sleep(2000); Is("temperature read about four times a second", Pc.Asked - asked is >= 5 and <= 9, true);
        Pc.Busy = true; Thread.Sleep(1000); Is("line busy for a second: the last temperature stays", (double?)Look()?.Temp, 71.5); Is("power goes on meanwhile", Look()?.Watts is > 88 and < 92, true); Thread.Sleep(1900); Is("busy for longer: blank", Look()?.Temp, null); Pc.Busy = false; Thread.Sleep(700); Is("free again", (double?)Look()?.Temp, 71.5);
        Pc.Broken = true; Thread.Sleep(1600); Is("driver error: blank", Look()?.Temp, null); Is("FPS goes on without it", Fps(777, 4500) is > 143 and < 145, true); Pc.Broken = false; Thread.Sleep(9500); Is("driver back", (double?)Look()?.Temp, 71.5); Is("one handle open", Pc.Open, 1);
        int was = tool.Starts; tool.Again(); Thread.Sleep(1800); Is("FPS tool started again", tool.Starts > was, true); Is("FPS back", Fps(777, 5500), 144.0); Is("temperature went on", (double?)Look()?.Temp, 71.5);
        how = "strange"; tool.Again(); Is("unknown columns: blank", Fps(777, 7000), null); Is("temperature still there", (double?)Look()?.Temp, 71.5);
        wanted = false; Is("ends when nobody uses it", t.Join(14000), true); Is("why it ended", f.Ended, "nobody uses it"); Is("sheet blank at the end", Look(), null); Is("driver closed", Pc.Open, 0); tool.Dispose();
    }
}
