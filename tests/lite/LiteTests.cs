using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DataHUD;

static class LiteTests
{
    static int _bad; static void C(string what, bool ok) { if (!ok) _bad++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} Lite: {what}"); }

    [STAThread]
    static int Main(string[] args)
    { OwnSensors.Sheet = "Local\\DataHUD.None"; // not the sensors that may be installed here

        string dir = args[0]; var none = new HashSet<string>();
        Sample S(double? cpu = 60, double? gpu = 60) => new() { CpuTemp = cpu, CpuLoad = 40, CpuCoreMax = 50, GpuTemp = gpu, GpuLoad = 30, RamUsed = 16, RamTotal = 32, VramUsed = 8, VramTotal = 16, HwinfoOk = true, PingOn = true, Ping = 12 };
        string Ids(List<Cell> c) => string.Join(" ", c.Select(x => x.Id)); Verdict J(Sample s) => Program.Judge(Enumerable.Repeat(s, 5).ToList());

        C("all numbers", Ids(Program.Cells(S(), none, false, false, true)) == "CPU CPU % GPU GPU % RAM VRAM PING");
        var bare = Program.Cells(S(null), none, false, false, true); C("no blank CPU temperature without HWiNFO64", Ids(bare) == "CPU % GPU GPU % RAM VRAM PING" && bare[0].Label == "CPU" && bare.All(c => c.Value != "–"));
        SensorSetup.Pretend = "1.1.1"; C("older sensors: Check for Updates says so", SensorSetup.Outdated && Program.Checked("1.0.0", SensorSetup.Outdated) == "DataHUD Sensors has an update."); SensorSetup.Pretend = SensorSetup.Newest; C("the newest sensors: everything is new", !SensorSetup.Outdated && Program.Checked("1.0.0", SensorSetup.Outdated).StartsWith("You have the newest version", StringComparison.Ordinal)); SensorSetup.Pretend = null;
        C("no temperature at all", Program.Cells(S(null, null), none, false, false, true).First(c => c.Id == "GPU %").Label == "GPU");
        C("HWiNFO64 stopped", Program.Cells(S(null), none, true, false, true)[0].Label == Strip.Broken); C("restarting", Program.Cells(S(null), none, true, true, true)[0].Label == "RESTARTING…");
        C("turned off", Ids(Program.Cells(S(), new() { "CPU %", "GPU %", "VRAM", "PING" }, false, false, true)) == "CPU GPU RAM");
        var game = S(); game.Fps = 141; game.InGame = true; C("FPS in games", Program.Cells(game, none, false, false, true).Any(c => c.Id == "FPS" && c.Value == "141")); C("no FPS after a game", Program.Cells(game, none, false, false, false).All(c => c.Id != "FPS"));
        Look.Theme = "Light"; bool light = Look.AppsLight; Look.Theme = "Dark"; C("light and dark can be chosen", light && !Look.AppsLight); Look.Theme = "";
        var ping = S(); ping.PingOn = false; C("ping off", Program.Cells(ping, none, false, false, true).All(c => c.Id != "PING"));
        Degrees.F = true; C("Fahrenheit", Program.Cells(S(100), none, false, false, true)[0].Value == "212"); Degrees.F = false;

        C("fine", J(S()) is { Title: "Running Smoothly", Detail: "Temperatures are fine." }); C("says only what it knows", J(S(null)).Detail == "The GPU temperature is fine." && J(S(null, null)).Detail == "Nothing is holding your PC back.");
        C("too hot", J(S(99)).Title == "CPU is Overheating" && J(S(null, 95)).Level >= Level.High); C("no HWiNFO64 is no problem", J(S(null)).Level == Level.Good);

        var set = new Settings(dir) { Hidden = true, F = true, OverGames = true, Skipped = "1.2.3", Theme = "Dark", Opens = "Left" }; set.Off.Add("RAM"); set.OffMonitors.Add(@"\\?\DISPLAY#A=B"); set.Spots[@"\\?\DISPLAY#C"] = 0.25; set.Save(); set.Save();
        var got = new Settings(dir); C("settings come back", got is { Hidden: true, F: true, OverGames: true, Skipped: "1.2.3", Theme: "Dark", Opens: "Left", CheckUpdates: true } && got.Off.SetEquals(new[] { "VRAM", "RAM" }) && got.OffMonitors.Contains(@"\\?\DISPLAY#A=B") && got.Spots[@"\\?\DISPLAY#C"] == 0.25);
        File.WriteAllText(Path.Combine(dir, "settings.txt"), "Hidden\n=\nTheme=Pink\nSpot x=9\nSpot y=NaN\nNumbersOff=,,what\n\0\0\u0001=1\nPing=0"); got = new Settings(dir); C("broken settings are skipped", !got.Hidden && got.Spots.Count == 0 && got.Off.Count == 0 && got.Theme == "" && !got.Ping); File.Delete(Path.Combine(dir, "settings.txt"));

        string note = Program.Private($@"at C:\x in {Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}\a.txt on {Environment.MachineName}"); C("the error file doesn't name the account or the PC", note.Contains(@"~\a.txt") && note.EndsWith("(pc)"));

        string sha = new string('a', 64); byte[] Feed(string url, string digest, string sig = "https://github.com/TimsChips/DataHUD/releases/download/v9.0.0/DataHUD-Lite.zip.sig", string name = "DataHUD-Lite.zip") => Encoding.UTF8.GetBytes($$"""{"tag_name":"v9.0.0","assets":[{"name":"DataHUD-Setup.zip","browser_download_url":"x","digest":"y"},{"name":"{{name}}","browser_download_url":"{{url}}","digest":"{{digest}}"},{"name":"DataHUD-Lite.zip.sig","browser_download_url":"{{sig}}"}]}""");
        const string Good = "https://github.com/TimsChips/DataHUD/releases/download/v9.0.0/DataHUD-Lite.zip";
        C("finds its own download", Updater.Read(Feed(Good, "sha256:" + sha)) is { Version: "9.0.0", Signature: not null } r && r.Sha256 == sha); C("a release without Lite", Updater.Read(Feed(Good, "sha256:" + sha, name: "Other.zip")) == null);
        foreach (var bad in new[] { "http://github.com/TimsChips/DataHUD/releases/download/v9/DataHUD-Lite.zip", "https://github.com.evil.com/a/DataHUD/releases/download/v9/DataHUD-Lite.zip", "https://github.com/a/Other/releases/download/v9/DataHUD-Lite.zip", Good + "\\n" }) C("only from the project's releases", Updater.Read(Feed(bad, "sha256:" + sha)) == null);
        C("needs a fingerprint", Updater.Read(Feed(Good, "")) == null && Updater.Read(Feed(Good, "sha256:12")) == null); C("a signature from elsewhere is none", Updater.Read(Feed(Good, "sha256:" + sha, "https://evil.com/DataHUD-Lite.zip.sig"))!.Signature == null);
        // The public 1.0.9 release of the full DataHUD, signed for real.
        const string Small = "7f3f6f56f3e64b9f8a62b027081407d970b1ac67c73b37ef62200f5846eee793", Full = "ec02a560aa8e55e200424f7e0ff3cb1a83067ba07185c6c594883c0b751bec60"; C("a wrong signature", !Updater.Signed("9.0.0", sha, Convert.ToBase64String(new byte[64])) && !Updater.Signed("9.0.0", sha, "?") && !Updater.Signed("9.0.0", sha, null)); C("the full program can't pass as Lite", !Updater.Signed("1.0.9", Full, FullSignature)); C("the key works", Updater.Signed("0.0.1", Small, LiteSignature) && !Updater.Signed("0.0.2", Small, LiteSignature));
        C("newer", Logic.Newer("1.10.0", "1.9.9") && !Logic.Newer("1.1.0", "1.1.0"));

        string ini = Path.Combine(dir, "h.ini"); File.WriteAllLines(ini, new[] { "[Settings]", "SensorsSM=0", "TheirOwn=7" }); HwinfoSetup.Apply(ini, true, true); var l = File.ReadAllText(ini); C("sets up HWiNFO64's sharing and keeps the rest", l.Contains("SensorsSM=1") && l.Contains("TheirOwn=7") && l.Contains("MinimalizeSensors=1"));

        var read = new Reader("DataHUD no such map"); Thread.Sleep(1100); var s = read.Read(); C("reads this PC without HWiNFO64", !read.Sharing && s.RamTotal > 0 && s.RamUsed > 0 && s.RamUsed < s.RamTotal && s.CpuTemp == null && s.CpuLoad is >= 0 and <= 100);
        var tall = Strip.Shot(Program.Cells(S(), none, false, false, true), J(S()), false, false, true, 1); var flat = Strip.Shot(Program.Cells(S(), none, false, false, true), J(S()), true, true, false, 1); C("draws both ways", tall.Height > tall.Width && flat.Width > flat.Height);
        using (var card = new Card()) { card.Fill(new Sample(), J(new Sample()), new List<Sample> { new() }); using var m = card.Shot(false, 1); C("draws with no readings", m.Height > 300); }
        using (var card = new Card()) { var odd = new Sample { RamUsed = 0, RamTotal = 0, VramUsed = 0, VramTotal = 0, CpuTemp = 50, GpuTemp = 50 }; card.Fill(odd, J(odd), new List<Sample> { odd, odd, odd }); using var m = card.Shot(false, 1); C("draws when Windows says there is no memory", m.Height > 300); }
        C("a temperature nothing can have", !Logic.Warmth(6000, "°C") && Logic.Warmth(212, "°F")); C("a processor speed that is no number", Logic.Mhz("abc") == 0 && Logic.Mhz(4700) == 4700);
        string cut = Path.Combine(dir, "cut.json"); foreach (var part in new[] { "", "{", "{\"tag_name\":\"v9", "<html>Sign in to this Wi-Fi</html>", "[1,2", "null" }) { File.WriteAllText(cut, part); C("an update answer that was cut off: " + part, Cut(cut)); }
        Console.WriteLine("failures " + _bad); return _bad;
    }
    static bool Cut(string file) { Updater.Test(file, new string[0]); return Updater.Check() == null; }
    const string FullSignature = "+GqT1PF7xQGHIl62Wnymq6mG3MkwvUGCf4wouHwvn7VStVggJ8+omAR07f7bD8giuLAjIt9GjGMSTobTgTOY+A==", LiteSignature = "WXnfFInsFE2CdVH2QX1h/NQre9HXq0ZcAzeN7WuLnn7cZI1eixay4wu+CqzO4RRJHiPu5dm7UN2Txns00RbcGQ==";
}
