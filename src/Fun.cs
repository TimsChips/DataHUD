using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DataHUD;

/// Crumbs. They come by themselves, they are worth nothing, and they are never spent, so there is nothing to miss or to waste.
public sealed class Fun
{
    public const string Name = "fun.json";
    public double Crumbs { get; set; }
    public bool Playing { get; set; } // off until someone finds it and turns it on. Until then nothing is counted, shown or saved
    public List<string> On { get; set => field = value ?? new(); } = new(); // what was let in or turned on
    public string? Before { get; set; } // the theme from before the chaos
    string _file = "";

    public const string Start0 = "start";
    public const string Silly = "Silly Headlines", Stampede = "Stampede", Chaos = "Absolute Chaos", Antics = "Shenanigans", Googly = "Googly Eyes", Party = "Party";
    /// What shows up at how many crumbs. One comes every minute.
    public static readonly (string Name, int At, string Tip)[] All =
    {
        ("Hamster", 15, "Runs through your panel. Knows things about your PC."), (Antics, 15, "Things happen. Nobody knows why."), ("Duck", 60, "Checked your drivers. Quack."), ("Snail", 150, "The slowest 1%."), ("Cat", 300, "Will sit on your numbers."),
        (Googly, 450, "The dot by the headline looks back."), (Silly, 600, "The headline gets honest."), (Party, 800, "Lights, music, everyone."), ("Ghost", 1000, "A background process."), (Stampede, 1500, "Everyone. At once."), (Chaos, 2500, "A theme nobody should use."), ("T. Rex", 4000, "Tiny arms. Can't reach Ctrl+Alt+S.")
    };
    public static bool IsCritter(string name) => name is not (Silly or Stampede or Chaos or Antics or Googly or Party);
    /// Things that happen once, when clicked.
    public static bool IsOnce(string name) => name is Stampede or Party;
    public bool Has(string name) => All.Any(a => a.Name == name && Crumbs >= a.At);
    public bool Uses(string name) => Playing && On.Contains(name) && Has(name);
    public List<string> Critters => All.Where(a => IsCritter(a.Name) && Uses(a.Name)).Select(a => a.Name).ToList();
    public void Turn(string name, bool on) { On.RemoveAll(x => x == name); if (on) On.Add(name); }

    /// Gives crumbs and says what that brought, or null.
    public string? Earn(double n)
    {
        if (!Playing) return null; double was = Crumbs; Crumbs = Math.Min(Crumbs + n, 1e9);
        return All.Where(a => was < a.At && Crumbs >= a.At).Select(a => a.Name).LastOrDefault();
    }

    /// The first time comes with a head start for games already played. The first two are there right away, so something happens.
    public void Start(int games) { Playing = true; if (Crumbs == 0) Earn(Math.Clamp(games * 20, All[0].At, 300)); Turn(All[0].Name, true); Turn(Antics, true); }
    public void Stop() { Playing = false; On.Clear(); }

    public static Fun Load(string folder)
    {
        string file = Path.Combine(folder, Name); Fun? f = null;
        try { if (File.Exists(file)) f = JsonSerializer.Deserialize<Fun>(File.ReadAllText(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        f ??= new();
        if (!double.IsFinite(f.Crumbs) || f.Crumbs < 0) f.Crumbs = 0;
        f.On.RemoveAll(x => x == null); f._file = file; return f;
    }
    public void Save()
    {
        if (!Playing && !File.Exists(_file)) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(_file)!); File.WriteAllText(_file + ".new", JsonSerializer.Serialize(this)); File.Move(_file + ".new", _file, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// Only the headline is silly. The line under it always says what is really going on.
    public static string Headline(string title) => title switch
    {
        "Running Smoothly" => "Purring Like a Toaster", Logic.GpuFull => "GPU Go Brrr", Logic.AtLimit => "CPU is Medium Rare, at its Temperature Limit", "CPU at its Limit" => "CPU is Giving 110%", "Drive at its Limit" => "Drive Needs a Snack",
        "CPU is Running Warm" => "CPU is Getting Toasty", "GPU is Running Warm" => "GPU is Getting Toasty", "CPU is Running Hot" => "CPU is Now a Stove", "GPU is Running Hot" => "GPU is Now a Stove",
        "CPU is Overheating" => "CPU is Soup: Overheating", "GPU is Overheating" => "GPU is Soup: Overheating", "Video Memory is Overheating" => "Video Memory is Soup: Overheating",
        "CPU is Throttling" => "CPU Said No: Throttling", "GPU is Throttling" => "GPU Said No: Throttling", "RAM is Nearly Full" => "RAM Ate Too Much", "Almost Out of Memory" => "Nobody Left Any Memory", "Video Memory is Full" => "Video Memory Ate Too Much",
        "Unstable Connection" => "Internet Held by Tape", "Some Readings are Missing" => "Some Numbers Ran Away", "Starting Up" => "Stretching First", _ => title
    };

    /// What a critter says when it is poked. Mostly about this PC, right now.
    public static string Say(string who, Sample s, int pick)
    {
        string T(double? c) => Degrees.Say(c ?? 0); var l = new List<string>();
        switch (who)
        {
            case "Duck": l.AddRange(new[] { "Quack.", "I checked your drivers. Quack.", "Have you tried bread?" }); break;
            case "Snail": l.AddRange(new[] { "I am the slowest 1%.", "Don't wait up.", "Loading… me." }); break;
            case "Cat": l.AddRange(new[] { "I sat on this number. It's mine.", "Your mouse. Where is it?", "I closed nothing. Prove it." }); break;
            case "Ghost": l.AddRange(new[] { "I'm a background process.", "Boo. Not found.", "I haunt your Recycle Bin." }); break;
            case "T. Rex": l.AddRange(new[] { "Can't reach Ctrl+Alt+S.", "RAWR means 60 FPS.", "I remember Windows 95." }); break;
            default: l.AddRange(new[] { "I only came for the crumbs.", "This wheel has no wheel.", "I run on two frames. Proudly." }); break;
        }
        if (s.App is { Length: > 0 and < 20 } app && s.AppCpu >= 5) l.Add($"{app} is eating {s.AppCpu:0}%. Rude.");
        if (s.RamUsed / s.RamTotal is { } ram) l.Add(ram > 0.8 ? $"RAM is {ram * 100:0}% full. So am I." : $"RAM is {ram * 100:0}% full. Room for me!");
        if (s.CpuTemp is { } c) l.Add(c > 75 ? $"{T(c)}? Who left the oven on?" : $"{T(c)}. Perfect for a nap.");
        if (s.Fps is { } f and > 0) l.Add($"{f:0} FPS? I have two.");
        if (s.Ping is { } p) l.Add(p < 30 ? $"{p:0} ms. I'm still faster." : $"{p:0} ms. I'd walk it quicker.");
        return l[(int)((uint)pick % (uint)l.Count)];
    }
}
