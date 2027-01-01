using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using DataHUD;

/// The small file for DataHUD's widget in Windows' Game Bar. Everything happens in a throwaway folder; the real widget's is never touched.
static class GameBarTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool CreateHardLink(string link, string file, IntPtr zero);

    public static void Run(string dir, Action<string, bool> C)
    {
        string root = Path.Combine(dir, "gamebar"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root);
        string Make(string name) { string f = Path.Combine(root, name, "LocalState"); Directory.CreateDirectory(f); return f; }
        long now = 1_000_000; int state = 3, asked = 0; GameBarFile New(string folder) => new(folder) { Clock = () => now, Ask = () => { asked++; return state; } };
        var play = new GameBarFile.Moment(true, true, true, false); var away = play with { Fills = false }; var over = new GameBarFile.Moment(false, true, false, false); const string Words = "{\"v\":1}";
        bool There(string folder) => File.Exists(Path.Combine(folder, "numbers.json")); string Read(string folder) => File.ReadAllText(Path.Combine(folder, "numbers.json"));

        // without the widget
        string none = Path.Combine(root, "none", "LocalState"); var g = New(none); int made = 0; asked = 0; g.Step(play, null); for (int i = 0; i < 59; i++) { now += 1000; g.Step(play, null); }
        C("game bar: without the widget nothing is made and Windows isn't asked", !Directory.Exists(Path.Combine(root, "none")) && asked == 0);
        g.Tell(play, () => { made++; return Words; }); Thread.Sleep(100); C("game bar: without the widget not even the text is made", made == 0);
        Directory.CreateDirectory(none); g.Step(play, Words); C("game bar: the widget is looked for once a minute", !There(none) || now >= 1_060_000); now += 60_000; g.Step(play, Words); g.Step(play, Words); C("game bar: a widget installed later is found", There(none));

        // fullscreen, borderless and in between
        string a = Make("a"); g = New(a); state = 3; g.Step(play, Words); C("game bar: true Fullscreen shows the numbers at once", There(a) && Read(a) == Words && !File.Exists(Path.Combine(a, "numbers.json.new")));
        var raw = File.ReadAllBytes(Path.Combine(a, "numbers.json")); C("game bar: plain UTF-8 without a mark in front", raw[0] == '{');
        state = 7; now += 1000; g.Step(play, "2"); now += 1000; g.Step(play, "3"); C("game bar: a flicker of two seconds doesn't blink", There(a) && Read(a) == "3"); now += 1; g.Step(play, "4"); C("game bar: after that Borderless leaves nothing", !There(a));
        for (int i = 0; i < 20; i++) { now += 1000; g.Step(play, Words); } C("game bar: Borderless stays empty, the taskbar numbers show there", !There(a)); state = 3; now += 1000; g.Step(play, Words); C("game bar: back to Fullscreen, back at once", There(a));
        now += 1000; g.Step(play with { Fills = false, Bar = true }, "bar"); now += 9000; state = 5; g.Step(play with { Fills = false, Bar = true }, "bar"); C("game bar: opening Game Bar over the game keeps the numbers", There(a) && Read(a) == "bar");
        now += 1000; g.Step(away, "away"); now += 2001; g.Step(away, "away"); C("game bar: another program in front takes them away", !There(a)); now += 1000; g.Step(away with { Bar = true }, "bar"); C("game bar: Game Bar over the desktop doesn't bring them", !There(a));
        state = 3; g.Step(play, Words); g.Step(over, null); C("game bar: a game that ends takes them away at once", !There(a)); g.Step(play with { Fills = false }, Words); C("game bar: and the two seconds don't bring them back", !There(a));
        asked = 0; g.Step(over, null); g.Step(play with { Wanted = false }, null); g.Step(away, null); C("game bar: Windows is only asked while a game fills its monitor", asked == 0);

        // the setting, the arrow and two monitors
        g.Step(play, Words); g.Step(play with { Wanted = false }, null); C("game bar: numbers switched off or hidden during a game go at once", !There(a));
        C("game bar: it follows Show over Full-Screen Games", !Logic.StaysOver(false, 1, true, false) && !Logic.StaysOver(true, 1, true, true) && Logic.StaysOver(true, 2, true, false) && Logic.StaysOver(null, 1, true, false) && !Logic.StaysOver(null, 2, true, false));

        // trouble with files
        File.WriteAllText(Path.Combine(a, "numbers.json"), "old"); File.WriteAllText(Path.Combine(a, "numbers.json.new"), "half"); g = New(a); g.Step(over, null); C("game bar: what a crash left behind goes at the start", !There(a) && Directory.GetFiles(a).Length == 0);
        g.Step(play, Words); using (var hold = new FileStream(Path.Combine(a, "numbers.json"), FileMode.Open, FileAccess.Read, FileShare.Read)) { g.Step(play, "5"); g.Step(over, null); C("game bar: a file being read is no error", There(a)); }
        g.Step(over, null); C("game bar: and it is deleted a second later", !There(a) && Directory.GetFiles(a).Length == 0);
        string block = Path.Combine(a, "numbers.json.new"); Directory.CreateDirectory(block); g.Step(play, Words); C("game bar: no room to write is no error", !There(a)); Directory.Delete(block); g.Step(play, Words); C("game bar: and it goes on when there is", There(a)); g.Step(play, new string('x', GameBarFile.MostBytes)); C("game bar: never 16 KB or more", Read(a) == Words);
        string mine = Path.Combine(root, "mine.txt"); File.WriteAllText(mine, "mine"); g.Step(over, null); if (CreateHardLink(block, mine, IntPtr.Zero) && CreateHardLink(Path.Combine(a, "numbers.json"), mine, IntPtr.Zero)) { g.Step(play, Words); C("game bar: a link in place of the file isn't followed", File.ReadAllText(mine) == "mine" && Read(a) == Words); g.Step(over, null); C("game bar: nor deleted through", File.ReadAllText(mine) == "mine"); }
        string real = Path.Combine(root, "real"), way = Path.Combine(root, "linked", "LocalState"); Directory.CreateDirectory(real); Directory.CreateDirectory(Path.GetDirectoryName(way)!); File.WriteAllText(Path.Combine(real, "numbers.json"), "theirs");
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{way}\" \"{real}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!) p.WaitForExit();
        if (Directory.Exists(way)) { var l = New(way); l.Step(play, Words); l.Step(over, null); C("game bar: a link in place of the folder isn't followed", File.ReadAllText(Path.Combine(real, "numbers.json")) == "theirs"); Directory.Delete(way); }

        // as the app does it: off its thread, never twice at once
        string b = Make("b"); state = 3; int inside = 0, most = 0; g = New(b); g.Ask = () => { int n = Interlocked.Increment(ref inside); most = Math.Max(most, n); Thread.Sleep(40); Interlocked.Decrement(ref inside); return 3; }; int caller = Environment.CurrentManagedThreadId; bool other = true; var ask = g.Ask; g.Ask = () => { other &= Environment.CurrentManagedThreadId != caller; return ask(); };
        for (int i = 0; i < 30; i++) { g.Tell(play, () => Words); Thread.Sleep(10); } Thread.Sleep(120); C("game bar: never on the panel's thread, never two at once", other && most == 1 && There(b)); g.Tell(play, () => Words); g.Close(); C("game bar: closing deletes it, also in the middle of a write", !There(b)); g.Tell(play, () => Words); Thread.Sleep(100); C("game bar: and nothing comes after that", !There(b));

        // what is in it
        var layout = new Layout(); layout.StripAdded.Add(new(Layout.ReadingId(1, "GPU Hot Spot Temperature", "S.M.A.R.T.: Secret Drive (SERIAL123) [C:]"), "")); layout.StripAdded.Add(new(Layout.ReadingId(1, "Fan (left)", "Board"), "My very own label that is much too long 🎮"));
        var s = new Sample { CpuTemp = 62, CpuLoad = 41, GpuTemp = 58, GpuLoad = 97, RamUsed = 16, RamTotal = 32, Fps = 144, InGame = true, PingOn = true, Played = true, Ping = 9, GamePing = 34, Server = "203.0.113.7", ServerOf = "SecretGame", PingCity = "Denver", App = "SecretApp", Drives = new() { ["C:"] = 40 } };
        var readings = new List<Raw> { new(1, "S.M.A.R.T.: Secret Drive (SERIAL123) [C:]", "GPU Hot Spot Temperature", "°C", 71, 60, 80, 70) }; string text = New(a).Text(s, Level.High, readings, layout, true, 1234); using (var d = JsonDocument.Parse(text))
        {
            var r = d.RootElement; var items = r.GetProperty("items").EnumerateArray().Select(x => (Id: x.GetProperty("id").GetString()!, Label: x.GetProperty("label").GetString()!, Text: x.GetProperty("text").GetString()!, Level: x.TryGetProperty("level", out var v) ? v.GetInt32() : -1)).ToList();
            C("game bar: version, time and level", r.GetProperty("v").GetInt32() == 1 && r.GetProperty("at").GetInt64() == 1234 && r.GetProperty("level").GetInt32() == 1);
            C("game bar: the taskbar's numbers, names and order", string.Join(" ", items.Take(7).Select(x => $"{x.Id}:{x.Label}:{x.Text}")) == $"cpu:CPU:{Degrees.Show(62):0}° cpuload:UTIL:41% gpu:GPU:{Degrees.Show(58):0}° gpuload:UTIL:97% ram:RAM:50% fps:FPS:144 ping:PING:34" && items.All(x => x.Level == -1));
            C("game bar: own readings with their own names", items.Count == 9 && items[7].Id == "own1" && items[8].Id == "own2" && items[8].Text == "–" && items[8].Label.Length <= GameBarFile.MostLetters && items[8].Label.StartsWith("My very own label"));
            C("game bar: nothing private gets in", new[] { "SERIAL", "Secret", "203.0", "Denver", "S.M.A.R.T", Environment.UserName + "\\" }.All(x => !text.Contains(x, StringComparison.OrdinalIgnoreCase)));
        }
        int Lv(Level l) { using var d = JsonDocument.Parse(New(a).Text(s, l, readings, new(), true, 1)); return d.RootElement.GetProperty("level").GetInt32(); } C("game bar: levels", Lv(Level.Good) == 0 && Lv(Level.Info) == 0 && Lv(Level.Warn) == 1 && Lv(Level.High) == 1 && Lv(Level.Hot) == 2);
        string Ping(Sample x, bool colors) { using var d = JsonDocument.Parse(New(a).Text(x, Level.Good, readings, new(), colors, 1)); var p = d.RootElement.GetProperty("items").EnumerateArray().First(i => i.GetProperty("id").GetString() == "ping"); return p.GetProperty("label").GetString() + "/" + p.GetProperty("text").GetString() + (p.TryGetProperty("level", out var v) ? "/" + v.GetInt32() : ""); }
        var bad = new NetHealth("Drops", 3, 0, 30, 9); C("game bar: PING in warning colors, as on the taskbar", Ping(s with { GameHealth = bad }, true) == "PING LOSS/34/1" && Ping(s with { GameHealth = bad }, false) == "PING LOSS/34" && Ping(s with { GamePing = null, Ping = null, NetHealth = new("Down", 9, 0, 30, null) }, true) == "INTERNET/Offline/2");
        var off = new Layout(); foreach (var (id, _, on) in Layout.StripItems) if (id is not "CPU" && on) off.Off.Add("Strip/" + id); using (var d = JsonDocument.Parse(New(a).Text(s, Level.Good, readings, off, true, 1))) C("game bar: what is switched off stays out", d.RootElement.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetString()).SequenceEqual(new[] { "cpu" }));
        var many = new Layout(); for (int i = 0; i < 40; i++) many.StripAdded.Add(new(Layout.ReadingId(1, "R" + i, "B"), "\u0001<b>" + new string('W', 60))); string full = New(a).Text(s, Level.Good, readings, many, true, long.MaxValue); using (var d = JsonDocument.Parse(full)) C("game bar: twenty at most, far below 16 KB", d.RootElement.GetProperty("items").GetArrayLength() == 20 && full.Length < 8192 && !full.Contains("<b>"));
        var quiet = New(a); string last = ""; for (int i = 0; i < 12; i++) last = quiet.Text(s with { Fps = null, PingOn = false }, Level.Good, readings, new(), true, 1); C("game bar: no pings and no FPS for ten seconds leave their places out", !last.Contains("\"ping\"") && !last.Contains("\"fps\"") && last.Contains("\"cpu\""));

        // what it costs
        string c = Make("c"); g = New(c); using var me = Process.GetCurrentProcess(); me.Refresh(); var cpu = me.TotalProcessorTime; long bytes = GC.GetTotalAllocatedBytes(true); var clock = Stopwatch.StartNew(); const int Times = 1000; for (int i = 0; i < Times; i++) g.Step(play, g.Text(s, Level.Good, readings, layout, true, i)); me.Refresh();
        double ms = clock.Elapsed.TotalMilliseconds / Times, work = (me.TotalProcessorTime - cpu).TotalMilliseconds / Times, kb = (GC.GetTotalAllocatedBytes(true) - bytes) / 1024.0 / Times; C($"game bar: one second of it takes {ms:0.00} ms, {work:0.00} ms of processor time and {kb:0} KB", work < 10 && kb < 200);
        g.Step(over, null); C("game bar: nothing is left", !There(c)); Directory.Delete(root, true);
    }
}
