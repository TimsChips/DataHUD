using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DataHUD;

/// Many games use UDP, and Windows doesn't keep the address of those servers. Some of them write it in their own log file, which is read here.
/// Only the server's address or the ping is taken from the log. Nothing else in it is kept, shown or sent.
public sealed class GameLog
{
    /// The server the game says it is on, or the ping it measured itself.
    public IPAddress? Server { get; private set; } public double? Ping { get; private set; }
    string _game = "", _file = ""; long _at; bool _league; long _looked = -60_000; string _rest = "";

    static readonly Regex Travel = new(@"Browse: ""?(?:(\d{1,3}(?:\.\d{1,3}){3}):\d+)?", RegexOptions.Compiled);

    /// Where an Unreal game keeps its log: named after its project, which is mostly the program's name without the ending.
    public static string[] Places(string game, string docs, string local)
    {
        if (game.Equals("RocketLeague", StringComparison.OrdinalIgnoreCase)) return new[] { Path.Combine(docs, "My Games", "Rocket League", "TAGame", "Logs", "Launch.log") };
        string name = Regex.Replace(game, "-(Win64|WinGDK)(-Shipping|-Test)?$", "", RegexOptions.IgnoreCase); if (name == "" || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return Array.Empty<string>();
        var names = name.EndsWith("Client", StringComparison.OrdinalIgnoreCase) ? new[] { name, name[..^6], name[..^6] + "Game" } : new[] { name };
        return names.Where(n => n != "").Select(n => Path.Combine(local, n, "Saved", "Logs", n + ".log")).ToArray();
    }

    /// The server after these lines: the last one the game went to, or none once it is back in its menu or closed.
    public static IPAddress? After(string text, IPAddress? before)
    {
        if (Travel.Matches(text).LastOrDefault() is { } m) before = m.Groups[1].Success && IPAddress.TryParse(m.Groups[1].Value, out var ip) && !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any) ? ip : null;
        return text.Contains("Log file closed") ? null : before;
    }

    /// League of Legends writes down its own ping every ten seconds. Rows from before the last half minute don't count.
    public static double? League(string text, DateTime now)
    {
        var lines = text.Split('\n'); if (lines[0].Length < 19 || !DateTime.TryParseExact(lines[0][..19], "yyyy-MM-ddTHH-mm-ss", null, System.Globalization.DateTimeStyles.None, out var start)) return null;
        for (int i = lines.Length - 2; i > 0; i--) // the last line may be half written
        {
            var c = lines[i].Split(','); if (c.Length < 12 || !long.TryParse(c[0], out long ms) || !double.TryParse(c[8], out double ping)) continue;
            return Math.Abs((now - start).TotalSeconds - ms / 1000.0) < 35 && ping is > 0 and < 5000 ? ping : null;
        }
        return null;
    }

    public void Forget() { _game = _file = _rest = ""; _at = 0; Server = null; Ping = null; _looked = -60_000; }

    public void Look(string game)
    {
        if (game != _game) { Forget(); _game = game; _league = game.Equals("League of Legends", StringComparison.OrdinalIgnoreCase); }
        try
        {
            if (Environment.TickCount64 - _looked > 10_000)
            {
                _looked = Environment.TickCount64; string f = Find();
                if (f != _file) { _file = f; _at = 0; _rest = ""; Server = null; Ping = null; }
            }
            if (_file == "") return;
            using var s = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (_league) { if (s.Length < 4_000_000) Ping = League(new StreamReader(s).ReadToEnd(), DateTime.Now); return; }
            if (s.Length < _at) { _at = 0; _rest = ""; Server = null; } // the game started a new log
            if (s.Length == _at) return;
            if (s.Length - _at > 32_000_000) _at = s.Length - 32_000_000;
            s.Position = _at; var b = new byte[s.Length - _at]; int n = s.ReadAtLeast(b, b.Length, false); _at += n;
            string text = _rest + Encoding.Latin1.GetString(b, 0, n); int end = text.LastIndexOf('\n') + 1; // a line that is still being written waits for its end
            Server = After(text[..end], Server); _rest = text[end..]; if (_rest.Length > 20_000) _rest = "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// A log nobody has written to since yesterday belongs to an older version of the game.
    static bool Fresh(string f) => File.Exists(f) && DateTime.Now - File.GetLastWriteTime(f) < TimeSpan.FromHours(24);

    string Find()
    {
        if (!_league) return Places(_game, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).FirstOrDefault(Fresh) ?? "";
        string about = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "Metadata", "league_of_legends.live", "league_of_legends.live.product_settings.yaml"); if (!File.Exists(about)) return "";
        string at = Regex.Match(File.ReadAllText(about), "product_install_full_path: \"([^\"]+)\"").Groups[1].Value, logs = at == "" ? "" : Path.Combine(at, "Logs", "GameLogs"); if (logs == "" || !Directory.Exists(logs)) return "";
        string last = Directory.GetDirectories(logs).Max(StringComparer.Ordinal) ?? ""; return last == "" ? "" : Directory.GetFiles(last, "*_netlog.txt").FirstOrDefault(Fresh) ?? "";
    }
}
