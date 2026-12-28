using System; using System.IO; using System.Linq; using System.Collections.Generic; using DataHud.Reader;
static class Both { public static void Run(string file, params string[] games) {
    var r = new FrameRate(); var got = games.ToDictionary(g => g, _ => new List<double>()); var name = new Dictionary<int, string>(); long next = 0;
    using var s = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); s.ReadLine(); while (s.ReadLine() is { } l) { var c = l.Split(','); if (c.Length < 9 || !long.TryParse(c[1], out long q) || !double.TryParse(c[7], System.Globalization.CultureInfo.InvariantCulture, out double sum) || !int.TryParse(c[6], out int n)) continue;
        if (next == 0) next = q + 8; while (q >= next) { foreach (var (p, f) in r.Everyone(next)) if (got.TryGetValue(name[p], out var g)) g.Add(f); r.Read(next); next += 8; }
        int pid = int.Parse(c[3]); name[pid] = c[2]; r.Add(q, pid, c[2], c[4], n, sum); }
    foreach (var (g, v) in got) { v.Sort(); if (v.Count > 0) Console.WriteLine($"{g}: {v.Count} looks, middle {v[v.Count / 2]:0.0}, 90% between {v[v.Count / 20]:0.0} and {v[v.Count * 19 / 20]:0.0}"); } } }
