using System;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using DataHUD;

/// Every color that changes in place has to keep more than 150 users, or a theme change can end DataHUD, see Steady.cs.
static class SteadyTests
{
    static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => file;
    public static void Run(Action<string, bool> check)
    {
        var p = ScrollTests.Make(); Panel.OnePage = true; Theme.Hold(); p.Close(); p = ScrollTests.Make(); p.Show(); ScrollTests.Wait(200); int lowest = int.MaxValue;
        void Look(string when)
        {
            ScrollTests.Wait(60); var l = Theme.InUse.ToList(); var low = l.Where(x => x.Users < Steady.Limit + 10).ToList(); lowest = Math.Min(lowest, l.Min(x => x.Users));
            check($"steady: {when}, no color has too few users{(low.Count == 0 ? "" : ": " + string.Join(", ", low.Select(x => $"{x.Slot} {x.Users}")))}", l.Count >= 25 && low.Count == 0);
        }
        Look("open"); foreach (var v in new[] { View.Inspect, View.Glance, View.Look }) { p.SetView(v); Look(v.ToString()); } foreach (var t in new[] { "Aurora", "Light", "Sapphire", "Graphite" }) Theme.Use(t); Look("after other themes");
        p.OpenSettings(Topic.Look); ScrollTests.Wait(500); Look("in Settings"); p.CloseSettings(); ScrollTests.Wait(500); p.Hide(); Look("closed");
        for (int i = 0; i < 16; i++) Memory.Tidy(false); Look("after the closed panel was tidied away"); p.Close(); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Look("without any window"); Console.WriteLine($"steady: the lowest was {lowest}");
        string src = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Here())!, "..", "src", "Program.cs")); int first = src.IndexOf("Theme.Hold();", StringComparison.Ordinal);
        check("steady: it comes before the numbers and the panel at the start", first > 0 && new[] { "new Strips(", "new Panel()", "new Widgets(", "_tray = new", "BuildTray(app)" }.All(w => src.IndexOf(w, StringComparison.Ordinal) is var at && (at < 0 || at > first)));
        string number = "DataHUD " + typeof(SelfUpdate).Assembly.GetName().Version!.ToString(3), menu = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Here())!, "..", "src", "TrayMenu.cs"));
        foreach (bool page in new[] { true, false })
        {
            Panel.OnePage = page; var q = ScrollTests.Make(); q.Show(); ScrollTests.Wait(200); foreach (var v in new[] { View.Look, View.Glance, View.Inspect }) { q.SetView(v); ScrollTests.Wait(60); q.UpdateLayout(); double tall = q.ActualHeight; bool there = q.Version.IsVisible && q.Version.Text == number && q.Version.ActualHeight > 0; q.Version.Visibility = System.Windows.Visibility.Collapsed; q.UpdateLayout(); check($"version: {number} at the bottom, {(page ? "scroll" : "tabs")}, {v}, and it makes nothing taller", there && Math.Abs(q.ActualHeight - tall) < 0.01); q.Version.Visibility = System.Windows.Visibility.Visible; }
            q.OpenSettings(Topic.App); ScrollTests.Wait(500); check($"version: also in Settings, {(page ? "scroll" : "tabs")}", q.Version.IsVisible); q.Close();
        }
        Panel.OnePage = true; check("version: Settings, App says it from the program", menu.Contains("Version = \"DataHUD \" + SelfUpdate.Mine"));
        check("the missing CPU temperature is counted before the readings are judged", src.IndexOf("Panel.SeeHeat(s);", StringComparison.Ordinal) is > 0 and var seen && src.IndexOf("Logic.Judge(History", StringComparison.Ordinal) > seen);
        // A shared color that isn't one of the theme's would not be covered. One that never changes is frozen, and then it has no list.
        var loose = typeof(Theme).Assembly.GetTypes().Where(t => !t.ContainsGenericParameters).SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)).Where(f => typeof(Brush).IsAssignableFrom(f.FieldType))
            .Where(f => f.GetValue(null) is Brush { IsFrozen: false } b && !Theme.Covers(b)).Select(f => f.DeclaringType!.Name + "." + f.Name).ToList();
        check("steady: every shared color is covered or never changes" + (loose.Count == 0 ? "" : ": " + string.Join(", ", loose)), loose.Count == 0);
    }
}
