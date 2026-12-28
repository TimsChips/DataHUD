using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// How far back the charts go. They all share it, so they can be compared.
/// Long spans are drawn with one point for several readings, so an hour costs about as much to draw as five minutes.
public static class Reach
{
    public const int Longest = 3600, Usual = 300;
    public static readonly (int seconds, string label, string words)[] Choices =
        { (60, "1m", "Last Minute"), (300, "5m", "Last 5 Minutes"), (900, "15m", "Last 15 Minutes"), (3600, "1h", "Last Hour") };

    static int _seconds = Usual;
    public static int Seconds { get => _seconds; set => _seconds = Choices.Any(c => c.seconds == value) ? value : Usual; }
    public static string Words => Choices.First(c => c.seconds == Seconds).words;
    public static string Start => Words.Replace("Last ", Seconds is 60 or 3600 ? "1 " : "").Replace("Minutes", "Min").Replace("Minute", "Min") + " Ago";

    /// Readings behind each point on a line, and how many points fill the chart.
    public static int Step => Math.Max(1, Seconds / 300);
    public static int Points => Seconds / Step;

    /// Readings taken since the start. Groups are counted from there, so a point keeps its value while it moves left.
    public static int Total;

    /// Seconds without a reading since the last one, for example while the PC slept. A reading that is just late doesn't count. The clock also runs during sleep, and nobody can set it.
    public static int Missed(long last, long now) => last == 0 || now - last < 3000 ? 0 : (int)Math.Min(Longest, (now - last + 500) / 1000 - 1);

    /// How long to wait for the next second. Counted from a fixed beat, so an hour of readings is an hour and not a minute more; after a long break the beat starts anew.
    public static int Wait(ref long due, long now) { due += 1000; if (now - due > 1000) due = now; return (int)Math.Clamp(due - now, 100, 1000); }

    /// Forgets all but the last few seconds, which the headline is worked out from.
    public static void Restart<T>(List<T> all) => all.RemoveRange(0, Math.Max(0, all.Count - 5));

    public static IReadOnlyList<T> Cut<T>(IReadOnlyList<T> all) => all.Count <= Seconds ? all : all.Skip(all.Count - Seconds).ToList();

    /// One value for each group of readings: the middle, or the highest where the spikes are the point.
    public static IReadOnlyList<double?> Thin(IReadOnlyList<double?> v, bool spikes = false)
    {
        int step = Step; if (step == 1) return v;
        var o = new List<double?>(v.Count / step + 2);
        for (int i = 0; i < v.Count;)
        {
            int n = Math.Min(step - (Total - v.Count + i) % step, v.Count - i); double sum = 0, most = double.MinValue; int have = 0;
            for (int k = i; k < i + n; k++) if (v[k] is { } x) { sum += x; most = Math.Max(most, x); have++; }
            o.Add(have == 0 ? null : spikes ? most : sum / have); i += n;
        }
        return o;
    }
}
