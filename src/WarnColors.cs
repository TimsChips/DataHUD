using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// The colors of good, warm, hot and too hot, and the shape each has, for people who see colors differently. DataHUD Lite uses this file too.
/// The friendly sets were searched for by computer: the four colors stay as far apart as possible for the eyes they are meant for.
public static class WarnColors
{
    public static readonly (string Name, string Tip)[] Sets =
    {
        ("Standard", "Green, yellow, orange and red."), ("Red-Green Friendly", "Blue, pale yellow, orange and red. For the most common color blindness."),
        ("Blue-Yellow Friendly", "Green, yellow, orange and red, further apart. For the rarer kind of color blindness."), ("High Contrast", "Stronger colors that stay apart for every kind of color blindness."),
    };
    public static string Now { get; private set; } = Sets[0].Name;
    public static bool Standard => Now == Sets[0].Name;
    /// An unknown name, such as one from a newer version, gives the standard colors.
    public static string Known(string? name) => Sets.Any(s => s.Name == name) ? name! : Sets[0].Name;
    public static void Use(string? name) => Now = Known(name);

    // Good, Info, Warn, High and Hot on something dark, then on something light.
    static readonly Dictionary<string, string[]> Hex = new()
    {
        ["Standard"] = new[] { "#6CCB7F", "#62B5E5", "#F7C948", "#FF9447", "#FF6B6B", "#1B7A36", "#0B66B0", "#8A6100", "#B84A00", "#C42222" },
        ["Red-Green Friendly"] = new[] { "#489FFA", "#62B5E5", "#FEFEC7", "#FCAB03", "#E44D65", "#3A62AF", "#0B66B0", "#876805", "#783B00", "#500B0E" },
        ["Blue-Yellow Friendly"] = new[] { "#36D870", "#62B5E5", "#FFEF7B", "#FF9B61", "#FE2919", "#016F31", "#0B66B0", "#8E6504", "#CE0001", "#6F1025" },
        ["High Contrast"] = new[] { "#54D2F7", "#54D2F7", "#FDFED2", "#FFC55A", "#FC818D", "#0A3578", "#0A3578", "#5C4F04", "#532200", "#300607" },
    };
    public static string Of(Level l, bool light) => Hex[Now][(int)l + (light ? 5 : 0)];

    /// The glow in place of hidden numbers has only its color to say it with, so in the other sets the dot stays to show its shape.
    public static bool KeepSign(Level l) => !Standard && l >= Level.Warn;

    /// Corners in a square of 1 by 1, or null for a circle. They are drawn with a round pen as thick as Pen says, which makes them soft.
    public static (double X, double Y)[]? Corners(Level l) => l switch
    {
        Level.Warn => new[] { (0.5, 0.04), (0.96, 0.5), (0.5, 0.96), (0.04, 0.5) },
        Level.High => new[] { (0.5, 0.12), (0.94, 0.86), (0.06, 0.86) }, // a triangle says "act on this", so not for the first warning
        Level.Hot => Flame,
        _ => null,
    };
    public static double Pen(Level l) => l == Level.Hot ? 0.02 : 0.18; // a thick pen would fill the gap between the tips of the flame

    // A tall tip and a small one. It reaches a little over the square, or the tips are lost on a small screen.
    static readonly (double X, double Y)[] Flame = Curve(1.2, 0.56, -0.04, 0.60, 0.20, 0.90, 0.36, 0.88, 0.66, 0.87, 0.90, 0.70, 1.02, 0.50, 1.02, 0.28, 1.02, 0.12, 0.88, 0.12, 0.66,
        0.12, 0.46, 0.26, 0.40, 0.30, 0.24, 0.36, 0.34, 0.38, 0.38, 0.42, 0.42, 0.54, 0.30, 0.58, 0.14, 0.56, -0.04);

    /// A start, then curves of three points each (two that pull and the end), as short straight lines, larger by a factor around the middle.
    static (double X, double Y)[] Curve(double size, params double[] p)
    {
        var all = new List<(double, double)>();
        for (int i = 0; i + 7 < p.Length; i += 6)
            for (int k = 0; k < 8; k++)
            {
                double t = k / 8.0, u = 1 - t; double At(int o) => ((u * u * u * p[i + o] + 3 * u * u * t * p[i + 2 + o] + 3 * u * t * t * p[i + 4 + o] + t * t * t * p[i + 6 + o]) - 0.5) * size + 0.5;
                all.Add((At(0), At(1)));
            }
        return all.ToArray();
    }
}
