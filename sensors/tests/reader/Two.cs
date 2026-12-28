using DataHud.Reader; using System.Diagnostics;
/// Pretend DataHUD: another program hands out, this one reads, for a minute. Then the other one is killed.
static class Two
{
    public static int Run(string exe)
    {
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value, nm = @"Local\DataHUD.Two" + Environment.ProcessId; bool Mine(System.Security.Principal.SecurityIdentifier s) => s.Value == me || s.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid);
        Process Go(int s) { var p = Process.Start(new ProcessStartInfo(exe, $"{nm} \"D:P(A;;GA;;;{me})\" {s}") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!; Thread.Sleep(1500); return p; }
        using var p = Go(58); using var b = Board.Open(nm, Mine)!; var rate = new FrameRate(); long seen = 0; int looks = 0, blank = 0, badT = 0, badW = 0, badF = 0, fps = 0; int front = 777; double sw = 0, slowest = 0; bool waiting = true; rate.Front(front, "", (long)(Feed.Utc() / 250)); var w = Stopwatch.StartNew(); var spent = new Stopwatch();
        while (w.Elapsed.TotalSeconds < 52)
        {
            Thread.Sleep(250); looks++; if (w.Elapsed.TotalSeconds - sw > 10) { front = front == 777 ? 888 : 777; rate.Front(front, "", (long)(Feed.Utc() / 250)); sw = w.Elapsed.TotalSeconds; waiting = true; }
            spent.Start(); var g = b.Read((long)Feed.Utc()); if (g == null) { spent.Stop(); blank++; continue; } foreach (var (q, d) in g.Frames.OrderBy(x => x.Quarter)) if (q > seen) rate.Add(q, d.Pid, "", d.Chain.ToString(), d.Frames, d.SumMs); if (g.Frames.Count > 0) seen = Math.Max(seen, g.Frames.Max(x => x.Quarter)); var v = rate.Read(g.Quarter); spent.Stop();
            if (w.Elapsed.TotalSeconds > 3) { if (g.Temp is not 71.5f) badT++; if (g.Watts is not (> 85 and < 95)) badW++; } if (v is { } f) { fps++; if (waiting) { waiting = false; slowest = Math.Max(slowest, w.Elapsed.TotalSeconds - sw); } if (Math.Abs(f - (front == 777 ? 144 : 50)) / f > .02) badF++; }
        }
        Console.WriteLine($"two programs: {looks} looks, {blank} blank, wrong: temperature {badT}, power {badW}, FPS {badF} of {fps}; new FPS at most {slowest:0.0} s after switching; {spent.Elapsed.TotalMilliseconds / looks:0.00} ms a look"); Console.WriteLine("the background part: " + p.StandardOutput.ReadToEnd().Trim().Replace("\r\n", ", "));
        b.Dispose(); int Left() => Process.GetProcessesByName("Pretend Sensors").Length; using var k = Go(60); int during = Left(); using var r = Board.Open(nm, Mine); k.Kill(); k.WaitForExit(); Thread.Sleep(5600); Console.WriteLine($"killed: {during} programs before, {Left()} after, reading now {(r?.Read((long)Feed.Utc()) == null ? "blank" : "STILL THERE")}"); return 0;
    }
}
