using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DataHUD;

/// Small pixel animals, drawn from text: two pictures each, a few hundred bytes.
public static class Sprites
{
    static readonly Dictionary<char, uint> Ink = new() { ['.'] = 0, ['k'] = 0xFF1B1412, ['w'] = 0xFFFFF6E8, ['o'] = 0xFFE59A4B, ['b'] = 0xFFB86F2C, ['p'] = 0xFFFF9FB2, ['y'] = 0xFFFFD84A, ['r'] = 0xFFFF7A2F, ['g'] = 0xFF6FBF5B, ['d'] = 0xFF3F8A45, ['s'] = 0xFFC98A5A, ['n'] = 0xFF8D5A3B, ['l'] = 0xFFBFD8F5, ['c'] = 0xFF8C93A8, ['e'] = 0xFF666D82 };
    static readonly Dictionary<string, (string[] body, string[] a, string[] b)> Art = new()
    {
        ["Hamster"] = (new[] { "...........oo...", "..........oppo..", "....ooooooooooo.", "..oooooooooookoo", ".ooobboooowwwwwp", ".oobbbooowwwwww.", ".ooooooowwwwww..", "..ooowwwwwwww..." }, new[] { "...pp......pp..." }, new[] { ".....pp..pp....." }),
        ["Duck"] = (new[] { "..........yyy...", ".........yyyyy..", ".........yykyrrr", ".........yyyyrr.", ".y.......yyyy...", ".yyyyyyyyyyyy...", ".yyybbbbyyyyy...", "..yyyyyyyyyy....", "...yyyyyyyy....." }, new[] { "....r.....r.....", "....rr....rr...." }, new[] { "......r.r.......", "......rrrr......" }),
        ["Snail"] = (new[] { "....nnnn.....k.k", "...nsssnn....g.g", "..nsnnnsnn...g.g", "..nsnssnsn...ggg", "..nsnnssnn..ggkg", "..nnsssnnn.ggggg", "...nnnnnn.gggggg" }, new[] { ".gggggggggggggg." }, new[] { "ggggggggggggggg." }),
        ["Cat"] = (new[] { ".c.........c..c.", "c..........cccc.", "c..........ckck.", "c..........cccpc", ".cccccccccccccc.", "..cecceccccccc..", "..cecceccccccc..", "..cccccccccccc.." }, new[] { "..cc.cc..cc.cc..", "..c...c..c...c.." }, new[] { "...cccc..cccc...", "....cc....cc...." }),
        ["Ghost"] = (new[] { "....llllllll....", "...lwwwwwwwwl...", "..lwwwwwwwwwwl..", "..lwwwwkkwwkkl..", "..lwwwwkkwwkkl..", "..lwwwwwwwwwwl..", "..lwwppwwkkwpl..", "..lwwwwwwwwwwl..", "..lwwwwwwwwwwl.." }, new[] { "..lwlwwlwwlwwl..", "..l..ll..ll..l.." }, new[] { "..lwwlwwlwwlwl..", "...ll..ll..ll..." }),
        ["T. Rex"] = (new[] { "........ddddddd.", "........dkgggggg", "........gggggggg", "........ggggwwww", "d.......ggggg...", "dg.....gggggg...", "dgg...ggggggpp..", ".gggggggggggp...", "..ggggggggggg...", "...gggggggggg...", "....gggggggg....", ".....ggg.ggg...." }, new[] { ".....gg...gg....", ".....ggg..ggg..." }, new[] { "......gg.gg.....", "......ggggggg..." }),
        ["Cow"] = (new[] { "............k..k", "...........wwww.", ".wwwkkwwwwwwkwkw", "k.wwkkwwkkwwwwww", "k.wwwwwwkkwwwppp", "..wwwwwwwwwwwppp", "..wwpwwwwwww...." }, new[] { "..w..w...w..w...", "..k..k...k..k..." }, new[] { "...ww.....ww....", "...kk.....kk...." }),
        ["Ufo"] = (new[] { "......llll......", ".....lwwlll.....", "....llllllll....", ".cccccccccccccc.", "cceccecceccecccc", ".cccccccccccccc." }, new[] { "...y...y...y...." }, new[] { ".....r...r...r.." }),
        ["Weed"] = (new[] { "....bb.bbb......", "..bb.nn.b.bb....", ".b.b..bb.n.bb...", ".bn.bb..b.b.nb..", "b.b.n.bn.bb..b..", "bb.b.b..n..b.b..", ".bn..nb.b.bb.b..", ".b.bb..b.n..b...", "..bb.nb..bbb....", "....bbbbb......." }, new[] { "................" }, new[] { "................" }),
        ["Rocket"] = (new[] { ".......rr.......", "......rrrr......", ".....wwwwww.....", ".....wwllww.....", ".....wwllww.....", ".....wwwwww.....", ".....wwwwww.....", "....rwwwwwwr....", "...rrwwwwwwrr...", "...rr.cccc.rr..." }, new[] { "......yrry......" , ".......yy......." }, new[] { "......ryyr......", "......r..y......" })
    };
    /// The ones that can be let in. The others only have small parts.
    public static readonly string[] Names = Acts.Of.Keys.ToArray();
    static readonly Dictionary<(string, int), BitmapSource> Made = new();

    public static BitmapSource Get(string name, int step)
    {
        if (Made.TryGetValue((name, step & 1), out var have)) return have;
        var (body, a, b) = Art[name]; var rows = body.Concat((step & 1) == 0 ? a : b).ToArray(); int w = rows[0].Length;
        var px = rows.SelectMany(r => r.Select(c => (int)Ink[c])).ToArray();
        var pic = BitmapSource.Create(w, rows.Length, 96, 96, PixelFormats.Bgra32, null, px, w * 4); pic.Freeze(); return Made[(name, step & 1)] = pic;
    }
    /// Every picture is complete: rows of one length, in known colors.
    public static bool Whole(string name) { var (x, a, b) = Art[name]; return a.Length == b.Length && x.Concat(a).Concat(b).All(r => r.Length == 16 && r.All(Ink.ContainsKey)); }
    public static System.Windows.Controls.Image Picture(string name, double dot = 3)
    {
        var p = Get(name, 0); var i = new System.Windows.Controls.Image { Source = p, Width = p.PixelWidth * dot, Height = p.PixelHeight * dot, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.NearestNeighbor); return i;
    }
}

/// What each of them does on the way: a pose for every moment. All start and end standing normally, so nobody jumps.
public static class Acts
{
    /// Width, height, turn in degrees, height above the floor, how solid, and how fast it moves on compared with walking.
    public readonly record struct Pose(double W, double H, double Turn, double Up, double Solid, double Pace) { public static readonly Pose Walk = new(1, 1, 0, 0, 1, 1), Stand = Walk with { Pace = 0 }; }

    public static readonly Dictionary<string, (string act, double seconds, string? words)[]> Of = new()
    {
        ["Hamster"] = new (string, double, string?)[] { ("snack", 1.8, "nom nom"), ("roll", 1.2, null), ("look", 1.6, "?") },
        ["Duck"] = new (string, double, string?)[] { ("shake", 1.0, null), ("egg", 1.6, null), ("look", 1.4, "quack") },
        ["Snail"] = new (string, double, string?)[] { ("hide", 3.0, "…"), ("dash", 0.7, "!!!") },
        ["Cat"] = new (string, double, string?)[] { ("nap", 4.0, "z z z"), ("pounce", 0.8, null), ("look", 1.6, "…") },
        ["Ghost"] = new (string, double, string?)[] { ("vanish", 1.8, null), ("boo", 1.2, "boo") },
        ["T. Rex"] = new (string, double, string?)[] { ("roar", 1.6, "RAWR"), ("reach", 1.8, "almost…") }
    };

    /// What anyone may do.
    public static readonly (string act, double seconds, string? words)[] Any = { ("dance", 2.4, null), ("love", 1.6, null), ("jump", 1.4, null), ("spin", 0.9, null), ("trip", 1.8, "oof"), ("sneeze", 1.5, "achoo!") };
    /// What floats up from their head meanwhile.
    public static (string sign, uint ink)? Sign(string? act) => act switch { "dance" => ("♪", 0xFF7FC8FF), "love" => ("♥", 0xFFFF6F91), "jump" => ("!", 0xFFFFD84A), "spin" => ("✦", 0xFFC9A2FF), "trip" => ("★", 0xFFFFD84A), "nap" => ("z", 0xFF9FB4C8), "snack" => ("•", 0xFFE5B57A), "shake" => ("•", 0xFF7FC8FF), _ => null };

    /// p goes from 0 to 1 during the act.
    public static Pose At(string act, double p)
    {
        double rise = Math.Sin(Math.PI * p), held = Math.Min(1, rise * 2.2), ease = p * p * (3 - 2 * p); var s = Pose.Stand;
        return act switch
        {
            "snack" => s with { W = 1 + 0.14 * held, H = 1 - 0.05 * held * Math.Abs(Math.Sin(p * Math.PI * 8)) },
            "roll" => new(1, 1, 720 * ease, 4 * rise, 1, 1.6),
            "look" => s with { W = p is > 0.25 and < 0.75 ? -1 : 1 },
            "shake" => s with { Turn = 14 * rise * Math.Sin(p * Math.PI * 10) },
            "egg" => s with { H = 1 - 0.22 * rise, W = 1 + 0.1 * rise },
            "hide" => s with { H = 1 - 0.42 * held, W = 1 - 0.2 * held },
            "dash" => s with { W = 1 + 0.25 * rise, Pace = 16 * rise },
            "nap" => s with { H = 1 - 0.38 * held + 0.05 * held * Math.Sin(p * Math.PI * 6), W = 1 + 0.08 * held },
            "pounce" => new(1 + 0.1 * rise, 1, -20 * Math.Sin(2 * Math.PI * p), 34 * rise, 1, 2.4),
            "vanish" => s with { Solid = 1 - held, Pace = p is > 0.35 and < 0.65 ? 3 : 0 },
            "boo" => s with { W = 1 + 0.5 * rise, H = 1 + 0.5 * rise },
            "roar" => s with { W = 1 + 0.12 * held, H = 1 + 0.12 * held, Turn = -7 * held + 1.5 * held * Math.Sin(p * Math.PI * 24) },
            "reach" => s with { Up = 16 * Math.Abs(Math.Sin(p * Math.PI * 3)) },
            "dance" => s with { Turn = 13 * held * Math.Sin(p * Math.PI * 8), Up = 7 * held * Math.Abs(Math.Sin(p * Math.PI * 8)) },
            "love" => s with { H = 1 + 0.1 * held * Math.Abs(Math.Sin(p * Math.PI * 4)), W = 1 + 0.06 * held * Math.Abs(Math.Sin(p * Math.PI * 4)) },
            "jump" => s with { Up = 26 * Math.Abs(Math.Sin(p * Math.PI * 3)) },
            "spin" => s with { Turn = -720 * ease, Up = 14 * rise },
            "trip" => s with { Turn = 88 * held },
            "sneeze" => p < 0.6 ? s with { Turn = -12 * Math.Sin(Math.PI * p / 0.6), H = 1 + 0.12 * Math.Sin(Math.PI * p / 0.6) } : s with { Turn = 20 * Math.Sin(Math.PI * (p - 0.6) / 0.4), Pace = -4 * Math.Sin(Math.PI * (p - 0.6) / 0.4) },
            _ => Pose.Walk
        };
    }
}
