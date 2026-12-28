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
    /// Whether the game says others can join the world that runs on this PC.
    public bool Hosting { get; private set; }
    /// While hosting: the ping of each player to this PC, if the game writes that down.
    public double[] Guests { get; private set; } = Array.Empty<double>();
    string _game = "", _file = ""; long _at; bool _league; long _looked = -60_000; string _rest = "";

    /// Games with a log of their own kind. A line with an address is a new server, a line without one means it was left. The whole start of a line is checked, so chat can't pass for it.
    static readonly (string Game, Regex Line)[] Own =
    {
        ("EscapeFromTarkov", Lines(@"[^|]*\|[^|]*\|[^|]*\|network-connection\|(?:Connect \(address: IP:|Disconnect \(|Enter to the 'Disconnected')")),
        ("PathOfExile", Lines(@"\S+ \S+ (?:\S+ \S+ \[\w+ Client \d+\] (?:Connecting to instance server at IP:|Async connecting to |Closing game)|\*{5} LOG FILE OPENING)")),
        ("valheim", Lines(@"\d\S+ \d\S+ (?:Starting to connect to IP:|ZNet Shutdown)")),
        ("ArmaReforger", Lines(@"\d\S+ +(?:NETWORK +: Starting RPL client, connecting to address IP:|ENGINE +: Game destroyed)")),
        ("VRising", Lines(@"(?:Connecting via Steam\w+ - ConnectAddress Steam\w+://(?!10\.|127\.|192\.168\.|172\.(?:1[6-9]|2\d|3[01])\.)(?:IP:)?|Instantiating Loaded UI Prefab\. GameObject: MainMenuCanvas|OnApplicationQuit\(\))")), // a world on this PC has its own home address, and that is no trip
        ("HuntGame", Lines(@"(?:<[\d:]+> )?(?:\[Hunt Online\] ConnectToCoreGame\(\): join command: connect <session>\w+,IP:|CPlayerManager::Client_OnDisconnect\()")),
        ("RobloxPlayerBeta", Lines(@"[^\[]*\[FLog::(?:Network\] UDMUX Address = IP,|Network\] Time to disconnect replication data|SingleSurfaceApp\] leaveUGCGameInternal)")),
    };
    static Regex Lines(string s) => new("^" + s.Replace("IP", @"(\d{1,3}(?:\.\d{1,3}){3})"), RegexOptions.Compiled | RegexOptions.Multiline);
    static Regex? Kind(string game) => Own.FirstOrDefault(o => game.StartsWith(o.Game, StringComparison.OrdinalIgnoreCase)).Line;

    static readonly Regex Travel = new(@"Browse: ""?(?:(\d{1,3}(?:\.\d{1,3}){3}):\d+)?", RegexOptions.Compiled);

    /// Where an Unreal game keeps its log: named after its project, which is mostly the program's name without the ending.
    public static string[] Places(string game, string docs, string local)
    {
        if (game.Equals("RocketLeague", StringComparison.OrdinalIgnoreCase)) return new[] { Path.Combine(docs, "My Games", "Rocket League", "TAGame", "Logs", "Launch.log") };
        string name = Regex.Replace(game, "-(Win64|WinGDK)(-Shipping|-Test)?$", "", RegexOptions.IgnoreCase); if (name == "" || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return Array.Empty<string>();
        var names = name.EndsWith("Client", StringComparison.OrdinalIgnoreCase) ? new[] { name, name[..^6], name[..^6] + "Game" } : new[] { name };
        return names.Where(n => n != "").Select(n => Path.Combine(local, n, "Saved", "Logs", n + ".log")).ToArray();
    }

    /// The same for a running Unreal game, from the folder it runs in: Project\Binaries\Win64. Some keep the log there, and the project's name can differ from the program's.
    public static string[] Beside(string home, string local)
    {
        if (Path.GetFileName(Path.GetDirectoryName(home) ?? "") is not { } b || !b.Equals("Binaries", StringComparison.OrdinalIgnoreCase)) return Array.Empty<string>();
        string project = Path.GetDirectoryName(Path.GetDirectoryName(home)) ?? "", n = Path.GetFileName(project); if (n == "") return Array.Empty<string>();
        return new[] { Path.Combine(project, "Saved", "Logs", n + ".log"), Path.Combine(local, n, "Saved", "Logs", n + ".log") };
    }

    /// The server after these lines: the last one the game went to, or none once it is back in its menu or closed.
    public static IPAddress? After(string text, IPAddress? before, string game = "")
    {
        var own = Kind(game); if ((own ?? Travel).Matches(text).LastOrDefault() is { } m) before = m.Groups[1].Success && IPAddress.TryParse(m.Groups[1].Value, out var ip) && !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any) ? ip : null;
        return own == null && text.Contains("Log file closed") ? null : before;
    }

    /// Whether the last world an Unreal game opened takes players: "?listen" is Unreal's own word for that. Seen in Conan Exiles, also with nobody there yet.
    public static bool Listens(string text, bool before, string game = "")
    {
        if (Kind(game) != null) return false;
        if (World.Matches(text).LastOrDefault() is { } m) before = m.Groups[1].Value.Contains("?listen", StringComparison.OrdinalIgnoreCase);
        return before && !text.Contains("Log file closed");
    }
    static readonly Regex World = new(@"Browse: ([^\r\n]*)", RegexOptions.Compiled);

    /// Enshrouded writes down its own ping every half minute, for each player it is connected to. Only as a guest is that the ping to the server.
    /// Gives the state the game is in (Client_Online, Host_Online, Host_Offline or Lobby), and the ping if these lines have a new one.
    public static (string State, double? Ping) Enshrouded(string text, string state)
    {
        double? ping = null;
        foreach (Match m in Shroud.Matches(text))
            if (m.Groups[1].Success) { state = m.Groups[1].Value; ping = null; }
            else if (state == "Client_Online" && int.TryParse(m.Groups[2].Value, out int ms) && ms is > 0 and < 5000) ping = ms; // the line of this PC itself says 0
        return (state, ping);
    }
    static readonly Regex Shroud = new(@"^\[I [\d:,]+\] (?:\[Session\] started transition from '\w*' to '(\w+)'|  m#\d+\(\d+\): [^\r\n]*, ping (\d{1,6}) ms, \w+)", RegexOptions.Compiled | RegexOptions.Multiline);
    string _state = ""; long _said;

    /// Slay the Spire 2 writes down the ping to everyone it is connected to, every 20 seconds: a guest to the host, the host to each player.
    /// Gives whether this PC hosts, is a guest or neither, and the last list of pings. The same list comes back if there is no newer one.
    public static (string State, double[] Pings) Spire(string text, string state, double[] pings)
    {
        foreach (Match m in Tower.Matches(text))
            if (m.Groups[1].Success) pings = double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ms) && ms is >= 1 and < 5000 ? pings.Append(ms).ToArray() : pings; // the first one can be 0: not measured yet
            else if (m.Value.Contains("statistics")) pings = Array.Empty<double>();
            else { state = m.Value.Contains("Initializing") ? "Host" : m.Value.Contains("Successfully") ? "Guest" : ""; pings = Array.Empty<double>(); }
        return (state, state == "" ? Array.Empty<double>() : pings);
    }
    static readonly Regex Tower = new(@"^\[\w+\] \[(?:NetQualityTracker\] (?:Connection statistics at|\t\d+ - Ping: (\d+(?:\.\d+)?)\. )|SteamHost\] (?:Initializing Steam host|Stopping host)|SteamClient\] (?:Successfully connected to host|Disconnecting from host|Steam connection closed by host))", RegexOptions.Compiled | RegexOptions.Multiline);

    /// League of Legends writes down its own ping every ten seconds. Rows from before the last half minute don't count.
    public static double? League(string text, DateTime now)
    {
        var lines = text.Split('\n'); if (lines[0].Length < 19 || !DateTime.TryParseExact(lines[0][..19], "yyyy-MM-ddTHH-mm-ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var start)) return null;
        for (int i = lines.Length - 2; i > 0; i--) // the last line may be half written
        {
            var c = lines[i].Split(','); if (c.Length < 12 || !long.TryParse(c[0], out long ms) || !double.TryParse(c[8], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ping)) continue;
            return Math.Abs((now - start).TotalSeconds - ms / 1000.0) < 35 && ping is > 0 and < 5000 ? ping : null;
        }
        return null;
    }

    /// The ping League shows on screen, from the table next to that log. The log's own number has one frame added: 50 instead of 43 at 144 FPS.
    public static double? Shown(string table)
    {
        var lines = table.Split('\n'); int at = Array.IndexOf(lines[0].TrimEnd('\r').Split(','), "network.rtt_average"); if (at < 0 || lines.Length < 3) return null;
        var c = lines[^2].Split(','); // the last line may be half written
        return c.Length > at && double.TryParse(c[at], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double s) && s is > 0 and < 5 ? Math.Floor(s * 1000) : null;
    }

    static string Text(string file) { using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return s.Length < 4_000_000 ? new StreamReader(s).ReadToEnd() : ""; }

    public void Forget() { _game = _file = _rest = ""; _at = 0; Server = null; Ping = null; Hosting = false; Guests = Array.Empty<double>(); _state = ""; _looked = -60_000; }

    public void Look(string game)
    {
        if (game != _game) { Forget(); _game = game; _league = game.Equals("League of Legends", StringComparison.OrdinalIgnoreCase); }
        try
        {
            if (Environment.TickCount64 - _looked > 10_000)
            {
                _looked = Environment.TickCount64; string f = Find();
                if (f != _file) { _file = f; _at = 0; _rest = ""; Server = null; Ping = null; Hosting = false; Guests = Array.Empty<double>(); _state = ""; }
            }
            if (_file == "") return;
            using var s = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (_league)
            {
                if (s.Length >= 4_000_000) return;
                Ping = League(new StreamReader(s).ReadToEnd(), DateTime.Now); string table = _file.Replace("_netlog.txt", "_netstats.csv");
                if (Ping != null && File.Exists(table)) Ping = Shown(Text(table)) ?? Ping; // the log says whether it is new
                return;
            }
            if (s.Length < _at) { _at = 0; _rest = ""; Server = null; Hosting = false; Guests = Array.Empty<double>(); _state = ""; } // the game started a new log
            bool shroud = _game.StartsWith("enshrouded", StringComparison.OrdinalIgnoreCase), spire = _game.StartsWith("SlayTheSpire2", StringComparison.OrdinalIgnoreCase); if ((shroud || spire) && Environment.TickCount64 - _said > 75_000) { Ping = null; Guests = Array.Empty<double>(); }
            if (s.Length == _at) return;
            if (s.Length - _at > 32_000_000) _at = s.Length - 32_000_000;
            s.Position = _at; var b = new byte[s.Length - _at]; int n = s.ReadAtLeast(b, b.Length, false); _at += n;
            string text = _rest + Encoding.Latin1.GetString(b, 0, n); int end = text.LastIndexOf('\n') + 1; // a line that is still being written waits for its end
            if (shroud) { (_state, var ping) = Enshrouded(text[..end], _state); Hosting = _state == "Host_Online"; if (ping != null) { Ping = ping; _said = Environment.TickCount64; } else if (_state != "Client_Online") Ping = null; _rest = text[end..]; if (_rest.Length > 20_000) _rest = ""; return; }
            if (spire)
            {
                var was = Ping is { } p ? new[] { p } : Guests; (_state, var now) = Spire(text[..end], _state, was); if (now != was) _said = Environment.TickCount64;
                Hosting = _state == "Host"; Guests = Hosting ? now : Array.Empty<double>(); Ping = !Hosting && now.Length > 0 ? now[0] : null; _rest = text[end..]; if (_rest.Length > 20_000) _rest = ""; return;
            }
            Server = After(text[..end], Server, _game); Hosting = Listens(text[..end], Hosting, _game); _rest = text[end..]; if (_rest.Length > 20_000) _rest = "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// A log nobody has written to since yesterday belongs to an older version of the game.
    static bool Fresh(string f) => File.Exists(f) && DateTime.Now - File.GetLastWriteTime(f) < TimeSpan.FromHours(24);

    /// The newest log of a game that starts a new one each time.
    static string Newest(string folder, string name, string inside = "")
    {
        if (!Directory.Exists(folder)) return ""; var at = new DirectoryInfo(folder);
        if (inside != "") { if (at.GetDirectories(inside).MaxBy(d => d.CreationTimeUtc) is not { } last) return ""; at = last; }
        return at.GetFiles(name).MaxBy(f => f.CreationTimeUtc) is { } f && Fresh(f.FullName) ? f.FullName : "";
    }

    /// The folder the running game was started from.
    static string Home(string game)
    {
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(game)) using (p) if (AppMonitor.PathOf(p.Id) is { } exe) return Path.GetDirectoryName(exe) ?? "";
        return "";
    }

    string Find()
    {
        if (_game.StartsWith("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase)) return Newest(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "logs"), "*Player*.log");
        if (_game.StartsWith("valheim", StringComparison.OrdinalIgnoreCase)) return Newest(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "IronGate", "Valheim"), "Player.log");
        if (_game.StartsWith("ArmaReforger", StringComparison.OrdinalIgnoreCase)) return Newest(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "ArmaReforger", "logs"), "console.log", "logs_*");
        if (_game.StartsWith("VRising", StringComparison.OrdinalIgnoreCase)) return Newest(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Stunlock Studios", "VRising"), "Player.log");
        if (_game.StartsWith("HuntGame", StringComparison.OrdinalIgnoreCase)) return Home(_game) is { Length: > 0 } bin ? Newest(Path.GetFullPath(Path.Combine(bin, "..", "..")), "game.log") : "";
        if (Kind(_game) != null)
        {
            string home = Home(_game); if (home == "") return "";
            if (_game.StartsWith("Escape", StringComparison.OrdinalIgnoreCase)) return Newest(Path.Combine(home, "Logs"), "*network-connection*.log", "log_*");
            string client = Path.Combine(home, "logs", "Client.txt"); return Fresh(client) ? client : "";
        }
        if (_game.StartsWith("enshrouded", StringComparison.OrdinalIgnoreCase)) { string home = Home(_game), f = Path.Combine(home, "enshrouded.log"); return home != "" && Fresh(f) ? f : ""; }
        if (_game.StartsWith("SlayTheSpire2", StringComparison.OrdinalIgnoreCase)) { string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlayTheSpire2", "logs", "godot.log"); return Fresh(f) ? f : ""; }
        if (!_league) return Places(_game, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).FirstOrDefault(Fresh) ?? Beside(Home(_game), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)).FirstOrDefault(Fresh) ?? "";
        string about = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "Metadata", "league_of_legends.live", "league_of_legends.live.product_settings.yaml"); if (!File.Exists(about)) return "";
        string at = Regex.Match(File.ReadAllText(about), "product_install_full_path: \"([^\"]+)\"").Groups[1].Value, logs = at == "" ? "" : Path.Combine(at, "Logs", "GameLogs"); if (logs == "" || !Directory.Exists(logs)) return "";
        string last = Directory.GetDirectories(logs).Max(StringComparer.Ordinal) ?? ""; return last == "" ? "" : Directory.GetFiles(last, "*_netlog.txt").FirstOrDefault(Fresh) ?? "";
    }
}
