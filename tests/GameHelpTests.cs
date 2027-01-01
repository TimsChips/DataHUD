using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DataHUD;

/// The note for people whose numbers couldn't be seen in true Fullscreen: when it comes, what it says, and that it waits.
static class GameHelpTests
{
    const long T0 = 1_900_000_000_000;
    static WidgetStatus? Of(string json, long now = T0) => WidgetStatus.Read(Encoding.UTF8.GetBytes(json), now);
    static string Json(long at, bool pinned, bool visible, bool showing) { string B(bool b) => b ? "true" : "false"; return $"{{\"v\":1,\"at\":{at},\"since\":{at - 1000},\"pinned\":{B(pinned)},\"visible\":{B(visible)},\"playing\":true,\"showing\":{B(showing)}}}"; }

    /// A PC that plays: each step is a second.
    sealed class Pc
    {
        public readonly GameHelp Help = new(); public long Now = T0; public List<string>? Seen; public bool Wanted = true, Elsewhere, Free = true; public Func<long, WidgetStatus?> Status = _ => null;
        public (string Cause, string Game)? Play(string game, int seconds, bool full = true) { (string, string)? said = null; for (int i = 0; i < seconds; i++) { Now += 1000; said = Help.Look(new(Now, game, true, full, Wanted, Elsewhere, Status(Now), false), Seen) ?? said; } return said; }
        public (string Cause, string Game)? Desk(int seconds = 5, bool open = false) { (string, string)? said = null; for (int i = 0; i < seconds; i++) { Now += 1000; said = Help.Look(new(Now, "", open, false, Wanted, Elsewhere, Status(Now), Free), Seen); } return said; }
    }
    static Pc New(bool pinned, long age, bool visible = false, bool showing = false) => new() { Status = now => new(now - age, now - age - 1000, pinned, visible, true, showing) };

    public static void Run(string dir, Action<string, bool> C)
    {
        // when, and which one
        var p = New(false, 0); C("game help: nothing during the game", p.Play("RocketLeague", 600) == null); C("game help: not pinned, said after the game", p.Desk() == (GameHelp.Pin, "RocketLeague")); C("game help: it waits until it was seen", p.Desk(500) == (GameHelp.Pin, "RocketLeague"));
        p.Seen = new() { GameHelp.Pin }; C("game help: seen once, never again for that", p.Desk() == null && p.Play("RocketLeague", 60) == null && p.Desk() == null);
        p = New(true, 60_000); p.Play("RocketLeague", 60); C("game help: pinned but not running", p.Desk() == (GameHelp.Bar, "RocketLeague")); p.Seen = new() { GameHelp.Pin }; C("game help: each cause counts for itself", p.Desk() == (GameHelp.Bar, "RocketLeague")); p.Seen = new() { GameHelp.Never }; C("game help: Don't Show Again ends both", p.Desk() == null);
        p = New(false, 60_000); p.Play("a", 60); C("game help: not pinned and long gone is still not pinned", p.Desk() == (GameHelp.Pin, "a"));
        p = New(false, 0); p.Play("a", 60); C("game help: back on the desktop with the game still open is enough", p.Desk(5, true) == (GameHelp.Pin, "a"));
        p = New(false, 0); p.Play("a", 60); C("game help: not in the first two seconds, a game can blink", p.Desk(2) == null && p.Desk(1) != null);
        p = New(false, 0); p.Play("a", 60); p.Free = false; C("game help: not while something else fills a screen", p.Desk(60) == null); p.Free = true; C("game help: but afterwards", p.Desk() != null);

        // the half minute
        p = New(false, 0); p.Play("a", 30); C("game help: under 30 seconds says nothing", p.Desk() == null); p = New(false, 0); p.Play("a", 32); C("game help: over 30 seconds does", p.Desk() != null);
        p = New(false, 0); for (int i = 0; i < 10; i++) { p.Play("a", 20); p.Play("a", 2, false); } C("game help: it has to be 30 seconds in a row", p.Desk() == null); p = New(false, 0); p.Play("a", 600, false); C("game help: Borderless never says anything", p.Desk() == null);
        p = New(false, 0); p.Play("a", 20); p.Now += 3_600_000; p.Play("a", 20); C("game help: an hour asleep is no hour played", p.Desk() == null); p = New(false, 0); p.Play("a", 20); p.Now -= 3_600_000; p.Play("a", 20); C("game help: nor a clock that was set back", p.Desk() == null);

        // what has to be on
        p = New(false, 0); p.Wanted = false; p.Play("a", 60); p.Wanted = true; C("game help: not with the numbers or the setting off", p.Desk() == null); p = New(false, 0); p.Elsewhere = true; p.Play("a", 60); p.Elsewhere = false; C("game help: not when the numbers were on the other monitor", p.Desk() == null);
        p = New(false, 0); p.Elsewhere = true; p.Play("a", 60); p.Elsewhere = false; p.Play("a", 40); C("game help: but when they were gone from there for a while", p.Desk() != null);
        p = new(); p.Play("a", 600); C("game help: a widget that says nothing about itself gets no note", p.Desk(60) == null);

        // the widget showed them
        p = New(false, 0, true, true); p.Play("a", 60); C("game help: not when the widget showed the numbers", p.Desk() == null); p = New(false, 60_000, true, true); p.Play("a", 60); C("game help: what it showed long ago doesn't count", p.Desk() != null);
        p = New(false, 0); p.Play("a", 60); var was = p.Status; p.Status = now => new(now, now - 1, true, true, true, true); p.Play("a", 1); p.Status = was; p.Play("a", 60); C("game help: seen for a moment is seen", p.Desk() == null);
        p = New(true, 0); p.Play("a", 60); C("game help: pinned and running, but not seen: we don't know why, so nothing", p.Desk() == null); p = New(false, 0, true, true); p.Play("a", 60); p.Desk(5, true); p.Status = _ => New(false, 0).Status(p.Now); p.Play("a", 60); C("game help: after a look at the desktop it is still the same game", p.Desk() == null);
        p = New(false, 0, true, true); p.Play("a", 60); p.Status = now => new(now, now - 1, false, false, true, false); p.Play("b", 60); C("game help: the next game counts for itself", p.Desk() == (GameHelp.Pin, "b")); p = New(false, 0); p.Play("a", 60); p.Play("b", 5); C("game help: one game after the other, the first is not forgotten", p.Desk() == (GameHelp.Pin, "a"));

        // what it says
        C("game help: the first note", GameHelp.Words(GameHelp.Pin, "RocketLeague") == "Your numbers were hidden in Rocket League. Press Win+G, open DataHUD and click the pin."); C("game help: the second note", GameHelp.Words(GameHelp.Bar, "RocketLeague") == "Your numbers were waiting for Game Bar. Press Win+G once in the game, then close it.");
        C("game help: an unknown game has its program's name, a long one is cut", GameHelp.Words(GameHelp.Pin, "odd").Contains("hidden in odd.") && GameHelp.Name(new string('x', 200)).Length <= 40); C("game help: the steps have no web page", GameHelp.Steps.Contains("Win+G") && GameHelp.Steps.Contains("pin") && !GameHelp.Steps.Contains("http"));

        // the widget's file
        string good = Json(T0, true, true, true); C("widget status: read", Of(good) == new WidgetStatus(T0, T0 - 1000, true, true, true, true)); C("widget status: more fields are fine", Of(good.Replace("}", ",\"next\":\"x\"}")) != null);
        var broken = new List<string> { "", "{", "[]", "null", "7", "\"x\"", good[..^5], good.Replace("\"v\":1", "\"v\":2"), good.Replace("\"v\":1", "\"v\":\"1\""), good.Replace("\"pinned\":true", "\"pinned\":1"), good.Replace("\"pinned\":true", "\"pinned\":\"true\""), good.Replace("\"pinned\":true,", ""), good.Replace("\"showing\":true", "\"showing\":null"), good.Replace($"\"at\":{T0}", "\"at\":-5"), good.Replace($"\"at\":{T0}", "\"at\":1e300"), good.Replace($"\"at\":{T0}", "\"at\":99999999999999999999"), Json(T0 + 600_000, true, true, true), good.Replace("}", ",\"x\":" + new string('[', 50) + new string(']', 50) + "}"), "{\"x\":\"" + new string('y', 5000) + "\"}", good + good, "\0\0\0\0" };
        C("widget status: anything broken is nothing", broken.All(b => Of(b) == null)); C("widget status: bytes that are no text", WidgetStatus.Read(new byte[] { 0xFF, 0xFE, 0x7B, 0xC3 }, T0) == null);

        // through the file, as the app reads it
        string root = Path.Combine(dir, "gamehelp"), at = Path.Combine(root, "LocalState"), file = Path.Combine(at, "status.json"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(at); long clock = 1_000_000, utc = T0; var g = new GameBarFile(at) { Clock = () => clock, Utc = () => utc, Ask = () => 3 }; var play = new GameBarFile.Moment(true, true, true, false);
        void Second() { clock += 1000; utc += 1000; g.Step(play, "{}"); } g.Step(play, null); C("widget status: none there, none known", g.There && g.Installed && g.Status == null && g.Full);
        File.WriteAllText(file, Json(utc, false, true, false)); for (int i = 0; i < 4; i++) Second(); bool early = g.Status == null; Second(); C("widget status: looked at every five seconds", early && g.Status is { Pinned: false, Visible: true });
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { for (int i = 0; i < 6; i++) Second(); C("widget status: while it is being written the last one counts", g.Status is { Pinned: false }); }
        File.WriteAllText(file, new string('x', 100_000)); for (int i = 0; i < 6; i++) Second(); C("widget status: a huge file is nothing", g.Status == null); File.WriteAllText(file, Json(utc, true, true, true)); for (int i = 0; i < 6; i++) Second(); C("widget status: and a good one counts again", g.Status is { Pinned: true });
        g.Step(new(false, true, false, false), null); C("widget status: DataHUD never deletes or changes it", File.Exists(file) && g.Status != null && !g.Full && !File.Exists(Path.Combine(at, "numbers.json"))); Directory.Delete(root, true);
        clock += 60_000; g.Step(play, "{}"); C("widget status: gone with the widget", !g.There && !g.Installed && g.Status == null && !Directory.Exists(root));
    }

    /// The note itself, out of sight. On the settings checks' thread, because real windows have to stay on one.
    public static void Window(Action<string, bool> C)
    {
        long quiet = 0; HelpNote.Quiet = () => quiet; var seen = new List<string>(); int never = 0; var n = new HelpNote(); n.Seen += seen.Add; n.NeverAgain += () => never++; void Ticks(int k) { for (int i = 0; i < k; i++) n.Tick(); }
        C("help note: takes no focus and isn't in Alt+Tab", (n.Style & 0x08000080) == 0x08000080 && !n.ShowActivated && !n.IsVisible && !HelpNote.Open);
        n.Say(GameHelp.Pin, "RocketLeague"); C("help note: the first one with its buttons", n.IsVisible && HelpNote.Open && !n.IsActive && n.Shown.StartsWith("Your numbers were hidden in Rocket League.") && n.Names.SequenceEqual(new[] { "Show Me How", "Don't Show Again" })); C("help note: the checks stay off the screen", n.Left == -9000 && n.Top == -9000);
        quiet = 60_000; Ticks(500); C("help note: with nobody at the PC it waits, unseen", n.IsVisible && seen.Count == 0); quiet = 0; Ticks(2); C("help note: two seconds aren't seen yet", seen.Count == 0); n.Away(); C("help note: something else comes first", !n.IsVisible && !HelpNote.Open && seen.Count == 0);
        n.Say(GameHelp.Pin, "RocketLeague"); Ticks(3); C("help note: then it comes back and is seen once", seen.SequenceEqual(new[] { GameHelp.Pin })); Ticks(29); bool still = n.IsVisible; Ticks(1); C("help note: and goes away by itself half a minute later", still && !n.IsVisible && seen.Count == 1);
        seen.Clear(); n.Say(GameHelp.Pin, "x"); n.Press("Show Me How"); C("help note: Show Me How has the steps", n.Shown == GameHelp.Steps && n.Names.SequenceEqual(new[] { "Got It" }) && seen.SequenceEqual(new[] { GameHelp.Pin })); Ticks(600); C("help note: the steps stay until they are closed", n.IsVisible); n.Say(GameHelp.Bar, "x"); C("help note: no other note takes their place", n.Shown == GameHelp.Steps); n.Press("Got It"); C("help note: Got It closes them", !n.IsVisible && never == 0);
        seen.Clear(); n.Say(GameHelp.Bar, "x"); C("help note: the second one with its buttons", n.Names.SequenceEqual(new[] { "Got It", "Don't Show Again" })); n.Press("Got It"); C("help note: Got It counts as seen", !n.IsVisible && seen.SequenceEqual(new[] { GameHelp.Bar })); n.Say(GameHelp.Pin, "x"); n.Press("Don't Show Again"); C("help note: Don't Show Again", !n.IsVisible && never == 1);
        seen.Clear(); n.ShowSteps(); C("help note: the steps alone, from Settings", n.IsVisible && n.Shown == GameHelp.Steps && seen.Count == 0); n.Press("Got It"); n.Close(); HelpNote.Quiet = Presence.Quiet; C("help note: closed, the sharing question may come", !HelpNote.Open);
        bool pressed = false; var rows = Choices.All(new Does { Set = new Settings(), WidgetHelp = () => pressed = true, HasWidget = () => false }); var row = (PressRow)rows.First(r => r.Id == "Games/Numbers in Fullscreen"); row.Buttons()[0].Go(); C("help note: Settings opens it, only with the widget there, without a new switch", pressed && !row.When());
        var a = new Panel { ShowActivated = false }; C("help note: a closed panel is in nobody's way", !Panel.Talking || Panel.Every.Any(p => p.IsVisible)); a.Close();
    }

    /// Each note as a picture, out of sight, at 100% and 175%. Alone: dotnet run --project tests -- <folder> --notes
    public static void Pictures(string folder)
    {
        var t = new System.Threading.Thread(() =>
        {
            Panel.OutOfSight = true; HelpNote.Quiet = () => 60_000; _ = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            foreach (var (name, show) in new (string, Action<HelpNote>)[] { ("pin", n => n.Say(GameHelp.Pin, "RocketLeague")), ("long", n => n.Say(GameHelp.Pin, new string('W', 60))), ("bar", n => n.Say(GameHelp.Bar, "RocketLeague")), ("steps", n => n.ShowSteps()) })
            {
                var n = new HelpNote(); show(n); n.UpdateLayout(); var what = (System.Windows.FrameworkElement)n.Content; what.Measure(new System.Windows.Size(n.Width, double.PositiveInfinity)); Console.WriteLine($"{name}: {n.ActualWidth:0} x {n.ActualHeight:0}, wants {what.DesiredSize.Height:0}, {n.Shown.Length} letters");
                foreach (int scale in new[] { 100, 175 })
                {
                    var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(n.ActualWidth * scale / 100), (int)Math.Ceiling(n.ActualHeight * scale / 100), 96.0 * scale / 100, 96.0 * scale / 100, System.Windows.Media.PixelFormats.Pbgra32); b.Render(what);
                    var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using var f = File.Create(Path.Combine(folder, $"note-{name}-{scale}.png")); e.Save(f);
                }
                n.Close();
            }
        }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
    }
}
