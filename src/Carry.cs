using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace DataHUD;

/// Charts and peaks normally start empty. After an update or a quick restart they carry on instead.
public static class Carry
{
    public const string Name = "recent.json.gz";
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    static readonly JsonSerializerOptions How = new() { IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault };

    /// Shape tells whether the peaks still belong to the same numbers.
    public sealed record Kept(DateTime At, string Shape, List<double?> Peaks, List<Sample> History);

    /// Numbers are only ever added at the end while running, so one list may be longer. Anything else means the panel has changed.
    public static bool Fits(string a, string b) => (a + ",").StartsWith(b + ",", StringComparison.Ordinal) || (b + ",").StartsWith(a + ",", StringComparison.Ordinal);

    public static void Save(string folder, IEnumerable<Sample> history, string shape, List<double?> peaks)
    {
        try
        {
            string file = Path.Combine(folder, Name); Directory.CreateDirectory(folder);
            // Which server a game used is nobody's business later on.
            var clean = history.Select(s => s with { Server = "", ServerOf = "", PingCity = "", Drawing = null, Net = null, FrontGame = "", AllFps = null, InFront = "", Hosting = false, Guests = Array.Empty<double>() }).ToList(); if (clean.Count < 30) return;
            using (var f = File.Create(file + ".new")) using (var z = new GZipStream(f, CompressionLevel.Fastest)) JsonSerializer.Serialize(z, new Kept(DateTime.UtcNow, shape, peaks, clean), How);
            File.Move(file + ".new", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { }
    }

    /// The seconds in between stay empty, so the charts keep their time. Used once, then deleted.
    public static Kept? Load(string folder)
    {
        string file = Path.Combine(folder, Name);
        try
        {
            if (!File.Exists(file)) return null;
            Kept? k; using (var f = File.OpenRead(file)) using (var z = new GZipStream(f, CompressionMode.Decompress)) k = JsonSerializer.Deserialize<Kept>(z, How);
            var gap = DateTime.UtcNow - (k?.At ?? default);
            if (k?.History == null || k.Peaks == null || gap < TimeSpan.Zero || gap > Fresh || k.History.Count > Reach.Longest || k.History.Any(s => s == null)) return null;
            foreach (var s in k.History) { s.Drives ??= new(); s.Server ??= ""; s.ServerOf ??= ""; s.PingCity ??= ""; s.FrontGame ??= ""; }
            for (int i = 0; i < (int)gap.TotalSeconds; i++) k.History.Add(new Sample());
            if (k.History.Count > Reach.Longest) k.History.RemoveRange(0, k.History.Count - Reach.Longest);
            return k;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or NotSupportedException) { return null; }
        finally { try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}
