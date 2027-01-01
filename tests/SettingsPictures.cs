using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Imaging;
using DataHUD;

/// Pictures of Settings and the tour, drawn out of sight: dotnet run --project tests -- <folder> --pictures <theme> <scale>
static class SettingsPictures
{
    static void Wait(int ms) { var f = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }

    public static void Take(string folder, string theme, double scale)
    {
        Exception? broke = null; var t = new System.Threading.Thread(() => { try { All(folder, theme, scale); } catch (Exception e) { broke = e; } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join(); Console.WriteLine(broke?.ToString() ?? "pictures taken");
    }
    static void All(string folder, string theme, double scale)
    {
        Panel.OutOfSight = true; _ = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext()); Hover.Init(); System.Windows.Application.Current.Resources = Hover.Style(); Theme.Use(theme); Panel.NeverAsk(); SensorSetup.Pretend = SensorSetup.Newest;
        var set = new Settings(); var screens = new[] { ("A", "Left Monitor", ""), ("B", "Right Monitor", "") }; var does = new Does { Set = set, Screens = () => screens, Missing = () => true, OverNow = () => true, Starts = () => true, OwnSensors = () => true, Version = "You have 1.3.3" };
        var p = new Panel { Can = does, ShowActivated = false, WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -9000, Top = -9000 }; var fun = Fun.Load(folder); fun.Playing = true; fun.Crumbs = 700; fun.Turn("Hamster", true); p.TakeFun(fun); p.Show(); p.Left = p.Top = -9000;
        var s = new Sample { HwinfoOk = true, CpuTemp = 64, GpuTemp = 61, CpuLoad = 38, GpuLoad = 97, RamUsed = 18, RamTotal = 32, Ping = 9, PingOn = true }; p.Update(s, new(Level.Good, "Running Smoothly", "Nothing is holding your PC back."), new List<Sample> { s }, new List<Raw>());
        void Shoot(string name) { Wait(450); p.UpdateLayout(); var b = new RenderTargetBitmap((int)Math.Ceiling(p.ActualWidth * scale), (int)Math.Ceiling(p.ActualHeight * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32); b.Render(p); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = System.IO.File.Create(System.IO.Path.Combine(folder, $"{name}.png")); e.Save(f); }
        int n = 1; foreach (var topic in Enum.GetValues<Topic>()) { p.OpenSettings(topic); Shoot($"{n++} {topic}"); } p.OpenSettings(Topic.Look); p.SearchSettings("temperature"); Shoot("7 Search"); p.SearchSettings("xyzzy"); Shoot("7 Search, nothing");
        p.CloseSettings(); Shoot("0 Panel"); p.Customize(true); Shoot("0 Pencil"); p.Customize(false); p.StartTour(); Shoot("8 Tour 1"); p.PressTour("Next"); p.PressTour("Too Hot"); Shoot("8 Tour 2"); p.PressTour("Next"); p.PressTour("Grouped"); Shoot("8 Tour 3"); p.PressTour("Next"); Shoot("8 Tour end"); p.EndTour(); Wait(200);
        p.Room = 700; p.SetTextSize(130); Wait(300); foreach (var topic in new[] { Topic.Numbers, Topic.App }) { p.OpenSettings(topic); Shoot($"9 Short screen, large text, {topic}"); } p.Close();
    }
}
