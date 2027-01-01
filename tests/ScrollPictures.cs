using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Imaging;
using DataHUD;

/// Pictures of the one page, drawn out of sight with made-up readings: dotnet run --project tests -- <folder> --page <theme>
static class ScrollPictures
{
    public static void Take(string folder, string theme)
    {
        Exception? broke = null; var t = new System.Threading.Thread(() => { try { All(folder, theme); } catch (Exception e) { broke = e; } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join(); Console.WriteLine(broke?.ToString() ?? "pictures taken");
    }
    static void All(string folder, string theme)
    {
        Panel.OutOfSight = Panel.OnePage = true; string data = System.IO.Path.Combine(folder, "data-" + theme); System.IO.Directory.CreateDirectory(data);
        System.IO.File.WriteAllLines(System.IO.Path.Combine(data, "sessions.jsonl"), Enumerable.Range(0, 9).Select(i => System.Text.Json.JsonSerializer.Serialize(new Session { App = new[] { "Old Kingdom", "Cloud Runner", "Tiny Trains", "Iron Valley" }[i % 4], Start = DateTime.Now.AddDays(i - 9), End = DateTime.Now.AddDays(i - 9).AddMinutes(40 + i * 9), AvgFps = 96 + i * 6, UsualLow = 74 + i * 5, MaxCpu = 68, MaxGpu = 64, MainLimit = "GPU at Full Power" })));
        var log = new SessionLog(data); var p = ScrollTests.Make(theme); p.TakeShared(null!, () => log.Past); p.SetReach(Reach.Usual); p.Show(); p.Left = p.Top = -9000;
        var r = new Random(3); double w = 0; Sample One(int i, bool game)
        {
            w = w * 0.9 + (r.NextDouble() - 0.5); var s = new Sample
            {
                HwinfoOk = true, InGame = game, CpuTemp = (game ? 63 : 44) + w * 3, GpuTemp = (game ? 61 : 38) + w * 1.5, CpuLoad = (game ? 39 : 6) + w * 5, CpuCoreMax = 70, CpuClock = 5.21, CpuPower = 87 + w * 4, GpuLoad = game ? 97 : 4, GpuClock = 2.78, GpuPower = 316 + w * 6, GpuMemTemp = 69, GpuFan = 1380 + w * 30, CpuPowerLimit = 162, GpuPowerLimit = 360,
                RamUsed = 18.6, RamTotal = 31, VramUsed = 10.8, VramTotal = 16, DiskActive = 5, DiskRate = 34, NetDown = 24 + w * 8, NetUp = 3.3, PingOn = true, Ping = 11 + Math.Abs(w) * 3 + (i % 70 == 0 ? 14 : 0), Router = 1, Loss = 0, NetHealth = new("Stable", 0, 0, 60, 11), App = "Sample Game", AppCpu = 31
            };
            s.Drives["C:"] = 47; s.Drives["D:"] = 43; if (game) { s.Fps = 117 + w * 6; s.FpsLow = 91 + w * 8; s.FrameMs = 1000 / s.Fps; s.FrameMsHigh = 1000 / s.FpsLow; s.CpuBusy = 5.1; s.GpuBusy = 8.3; } return s;
        }
        var apps = new List<AppUse> { new("Sample Game", 31, 7.9, 97), new("Browser", 1.9, 2.1, 1.2, 14), new("Chat", 0.8, 0.6, 0.6, 6), new("Cloud Backup", 0.4, 0.4, 0), new("Music", 0.2, 0.3, 0.1, 4), new("Launcher", 0.2, 0.4, 0, 5), new("dwm", 0.4, 0.2, 2.1), new("svchost", 0.4, 0.9, 0, 80) };
        void Say(bool game) { var h = Enumerable.Range(0, 300).Select(i => One(i, game)).ToList(); p.Update(h[^1], game ? new(Level.Info, "GPU at Full Power", "Normal in games. Lower the graphics settings for more FPS.") : new(Level.Good, "All Good", "Nothing is holding your PC back."), h, new List<Raw>()); if (p.Sees(3)) p.ShowApps(game ? apps : apps.Skip(1).ToList(), h[^1]); if (p.Sees(4)) p.ShowSessions(log); p.UpdateLayout(); }
        void Shoot(string name) { ScrollTests.Wait(120); p.UpdateLayout(); var b = new RenderTargetBitmap((int)(p.ActualWidth * 1.5), (int)(p.ActualHeight * 1.5), 144, 144, System.Windows.Media.PixelFormats.Pbgra32); b.Render(p); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = System.IO.File.Create(System.IO.Path.Combine(folder, $"{theme} {name}.png")); e.Save(f); }
        Say(true); ScrollTests.Wait(1500); var names = p.ScrollParts.Select(x => x.Name).ToList(); // This PC is read meanwhile
        foreach (string n in names) { p.ScrollTo(n); Say(true); ScrollTests.Wait(n == "This PC" ? 2500 : 50); p.ScrollTo(n); Say(true); Shoot($"{names.IndexOf(n) + 1} {n}"); }
        p.ScrollTo("Game"); Say(true); double y = p.ScrollY; foreach (int up in new[] { 300, 420, 540 }) { p.ScrollAt(y - up + 300 > 0 ? y + up - 200 : 0); Say(true); Shoot($"8 between, {up}"); }
        p.ScrollTo("Game"); Say(false); ScrollTests.Wait(3200); Say(false); Shoot("9 no game");
        p.PressTiles(); p.ScrollTo("Heat"); Say(true); Shoot("9 tiles"); p.PressTiles(); p.ScrollTo("Heat"); p.Customize(true); Say(true); Shoot("9 pencil"); p.Customize(false);
        p.SetView(View.Inspect); ScrollTests.Wait(300); foreach (string n in names) { p.ScrollTo(n); Say(true); ScrollTests.Wait(n == "This PC" ? 9000 : 50); p.ScrollTo(n); Say(true); Shoot($"Inspect {names.IndexOf(n) + 1} {n}"); }
        p.SelectDeep(6); Say(true); Shoot("Inspect 8 All Processes"); p.Close();
    }
}
