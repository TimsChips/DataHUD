using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace DataHUD;

/// The TCP connections Windows knows about, and which program owns each.
public static class Tcp
{
    public sealed record Link(uint Owner, bool Listening, IPAddress To, int Port);

    public static List<Link> Read()
    {
        var all = new List<Link>();
        foreach (var (family, size, state, to, len, port, owner) in new[] { (2, 24, 0, 12, 4, 16, 20), (23, 56, 48, 24, 16, 44, 52) })
        {
            int room = 0; GetExtendedTcpTable(IntPtr.Zero, ref room, false, family, 5, 0); if (room == 0) continue;
            room += 4096; var b = new byte[room]; if (GetExtendedTcpTable(b, ref room, false, family, 5, 0) != 0) continue;
            for (int i = 0, at = 4; i < BitConverter.ToInt32(b, 0) && at + size <= b.Length; i++, at += size)
            {
                int s = BitConverter.ToInt32(b, at + state); if (s is not (2 or 5)) continue; // listening or connected
                var ip = new IPAddress(b.AsSpan(at + to, len)); if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
                all.Add(new(BitConverter.ToUInt32(b, at + owner), s == 2, ip, b[at + port] << 8 | b[at + port + 1]));
            }
        }
        return all;
    }

    /// Whether one of these programs has a UDP socket open to the network. Windows doesn't say which server it talks to.
    /// With a port, only a socket on that one counts.
    static byte[]? Table(int family)
    {
        if (Pretend != null) return Pretend(family); int room = 0; GetExtendedUdpTable(null, ref room, false, family, 1, 0); if (room == 0) return null;
        room += 4096; var b = new byte[room]; return GetExtendedUdpTable(b, ref room, false, family, 1, 0) == 0 ? b : null;
    }
    /// Only in tests: Windows' list for IPv4 (2) or IPv6 (23). Opening a real port there makes Windows Firewall ask the person at the PC.
    public static Func<int, byte[]?>? Pretend;
    public static bool Udp(ICollection<uint> owners, int port = 0)
    {
        foreach (var (family, size, len, owner) in new[] { (2, 12, 4, 8), (23, 28, 16, 24) })
        {
            if (Table(family) is not { } b) continue;
            for (int i = 0, at = 4; i < BitConverter.ToInt32(b, 0) && at + size <= b.Length; i++, at += size)
                if (owners.Contains(BitConverter.ToUInt32(b, at + owner)) && (port == 0 || port == (b[at + owner - 4] << 8 | b[at + owner - 3])) && !IPAddress.IsLoopback(new IPAddress(b.AsSpan(at, len)))) return true;
        }
        return false;
    }

    static bool _no = Environment.OSVersion.Version.Build < 22621; // the layout below is the one in Microsoft's headers from this Windows 11 on

    /// UDP sockets tied to one server. Windows 11 lists where those go, as netstat shows. Most games don't tie theirs, so they are not in here.
    public static List<Link> Tied()
    {
        var all = new List<Link>(); if (_no) return all; IntPtr heap = GetProcessHeap(), table = IntPtr.Zero;
        try
        {
            if (InternalGetUdpTable2(out table, heap, 0) != 0 || table == IntPtr.Zero) return all;
            int n = Marshal.ReadInt32(table); if (n is < 0 or > 20_000) return all;
            for (int i = 0, at = 8; i < n; i++, at += 168)
            {
                var ip = new IPAddress(BitConverter.GetBytes(Marshal.ReadInt32(table, at + 160))); if (ip.Equals(IPAddress.Any)) continue;
                all.Add(new((uint)Marshal.ReadInt32(table, at + 8), false, ip, Marshal.ReadByte(table, at + 164) << 8 | Marshal.ReadByte(table, at + 165)));
            }
        }
        catch (EntryPointNotFoundException) { _no = true; }
        finally { if (table != IntPtr.Zero) HeapFree(heap, 0, table); }
        return all;
    }

    [DllImport("iphlpapi.dll")] static extern int InternalGetUdpTable2(out IntPtr table, IntPtr heap, uint flags);
    [DllImport("kernel32.dll")] static extern IntPtr GetProcessHeap();
    [DllImport("kernel32.dll")] static extern bool HeapFree(IntPtr heap, uint flags, IntPtr what);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedUdpTable(byte[]? table, ref int size, bool order, int family, int cls, int zero);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int cls, int zero);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(byte[] table, ref int size, bool order, int family, int cls, int zero);
}

/// Finds the server the open game is connected to and pings it. It reads the game's own log and Windows' list of connections; the game itself is never touched.
/// That list has no servers of games that use UDP, as most shooters do. Unless their log names it, there is no game ping.
public sealed class GameServer
{
    public string Name { get; private set; } = ""; public double? Ping { get; private set; } readonly PingHealth _health = new(); public NetHealth? Health => _at == null || _near.ContainsKey(_at) ? null : _health.Now(); // routers skip answers, which is no loss
    readonly Dictionary<IPAddress, NearPing> _near = new(); // servers that don't answer themselves
    /// Whether the game runs its match on this PC, so there is no server to ping.
    public bool Hosting { get; private set; }
    /// How the ping was found, as GamePings.cs knows it, and counters since the game was opened: pings sent, lost, and changes of server.
    public string Way { get; private set; } = "none"; public int Sent { get; private set; } public int Lost { get; private set; } public int Moves { get; private set; } IPAddress? _before;
    /// While hosting, the players' ping to this PC, from the few games that write it down.
    public double[] Guests => _log.Guests;
    /// An Unreal game without a log that hosts takes players on port 7777, on the PC of whoever opened the lobby. Seen in Abyssus: the port opens when someone joins.
    public static bool Hosts(string game, ICollection<uint> owners) => Unreal(game) && Tcp.Udp(owners, 7777);
    static bool Unreal(string game) => System.Text.RegularExpressions.Regex.IsMatch(game, "-(Win64|WinGDK)-Shipping$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// Whether the game is still running.
    public bool Open => _ids.Length > 0;
    IPAddress? _at, _silent; int _missed; long _tried; readonly HashSet<IPAddress> _spoke = new(); readonly Waking _wake = new(); uint[] _ids = Array.Empty<uint>(); string _game = ""; long _asked; readonly GameLog _log = new(); Task<string>? _name;

    /// What people read about the server. In some games it is another player's PC, and its address or the name their provider gave it can say where they live, also in a stream or a picture.
    /// So it is only ever a company's name in plain words, and only when that is sure: the address has a name, the name leads back to the same address (whoever owns an address can call it anything), and it is on this short list.
    public static string Shown(IPAddress at, Func<IPAddress, string> nameOf, Func<string, IPAddress[]> addressesOf)
    {
        try
        {
            string name = nameOf(at).TrimEnd('.'); var who = Companies.FirstOrDefault(c => name.Equals(c.Ends, StringComparison.OrdinalIgnoreCase) || name.EndsWith("." + c.Ends, StringComparison.OrdinalIgnoreCase)).Says;
            return who != null && addressesOf(name).Any(a => a.Equals(at)) ? who : Hidden;
        }
        catch (Exception e) when (e is SocketException or ArgumentException) { return Hidden; }
    }
    public const string Hidden = "address hidden, it may be a player's home";
    /// Add one only after seeing it on a real server.
    static readonly (string Ends, string Says)[] Companies = { ("amazonaws.com", "Amazon's cloud"), ("googleusercontent.com", "Google's cloud"), ("contaboserver.net", "a rented server at Contabo"), ("runescape.com", "Jagex"), ("huntshowdown.com", "Hunt: Showdown's own") };

    /// Web pages, shops and chat use these; a game's own server hardly ever does.
    static bool Ordinary(int port) => port is 80 or 443 or 8080 or 8443 or 5222 or 5223 or 1119; // 1119 is the Battle.net app

    /// The game's server among everything it is connected to: the one already known if it is still there, otherwise the first that isn't a web page.
    public static IPAddress? Pick(IEnumerable<Tcp.Link> links, ICollection<uint> owners, IPAddress? now, IPAddress? not = null)
    {
        var some = links.Where(l => !l.Listening && owners.Contains(l.Owner) && !Ordinary(l.Port) && !IPAddress.IsLoopback(l.To) && !l.To.Equals(IPAddress.Any) && !l.To.Equals(not)).Select(l => l.To).ToList();
        return now != null && some.Contains(now) ? now : some.FirstOrDefault();
    }

    /// The room a game made with Photon is in. Photon's own list of ports says which server is the game's: 5056 or 27002. The others are for logging in and finding a room.
    public static IPAddress? Room(IEnumerable<Tcp.Link> tied, ICollection<uint> owners, IPAddress? now, IPAddress? not = null) => Pick(tied.Where(l => l.Port is 5056 or 27002), owners, now, not);

    /// Games that are known to play over an ordinary connection, which Windows lists. In any other game what is listed can just as well be its login, lobby or chat, often far away,
    /// and its ping would pass for the game's: Nightreign's matchmaking server was picked that way. So those get a word and no number. RuneLite was checked against the ping it shows; the others are not tried yet.
    static readonly HashSet<string> Plain = new(StringComparer.OrdinalIgnoreCase) { "RuneLite", "osclient", "rs2client", "Wow", "WowClassic", "ffxiv_dx11", "Gw2-64", "swtor", "Terraria" };

    /// Whether the connections Windows lists include the game's own server. One that also opens UDP may play over that instead.
    public static bool Listed(string game, bool udp) => Plain.Contains(game) && (!udp || game.Equals("RuneLite", StringComparison.OrdinalIgnoreCase));

    public void Look(string game, Func<string, double?> send)
    {
        Hosting = false; Way = "none";
        if (game == "") { Forget(); _log.Forget(); _game = ""; _ids = Array.Empty<uint>(); return; }
        if (game != _game || Environment.TickCount64 - _asked > 10_000)
        {
            if (game != _game) { Forget(); _silent = null; _near.Clear(); _spoke.Clear(); Sent = Lost = Moves = 0; _before = null; }
            _game = game; _asked = Environment.TickCount64; var found = Process.GetProcessesByName(game); _ids = found.Select(p => (uint)p.Id).ToArray(); foreach (var p in found) p.Dispose();
        }
        if (_ids.Length == 0) { Forget(); _log.Forget(); return; }
        _log.Look(game); if (_log.Ping is { } own) { Forget(); Ping = own; Way = "own"; Sent++; return; } // no name: the game measured it
        if (_log.Hosting) { Forget(); Hosting = true; Way = "host"; return; }
        // The internet can have been away for a while. So a server that kept silent gets another try, and so does one that was measured at the router before it.
        if (Waking.Clock() - _tried > Again) { _tried = Waking.Clock(); _silent = null; foreach (var x in _near.Where(x => x.Value.Failed && x.Value.Worked).Select(x => x.Key).ToList()) _near.Remove(x); }
        IPAddress? room = null;
        if ((_log.Server is { } said && !said.Equals(_silent) ? said : (room = Room(Tcp.Tied().Where(l => !(_near.TryGetValue(l.To, out var x) && x.Failed)), _ids, _at, _silent)) != null ? room : Listed(game, Tcp.Udp(_ids)) ? Pick(Tcp.Read(), _ids, _at, _silent) : null) is not { } to) { Forget(); Hosting = _log.Hosting || _log.Server == null && Hosts(game, _ids); Way = Hosting ? "host" : _silent != null ? "silent" : "none"; return; }
        if (!to.Equals(_before)) { if (_before != null) Moves++; _before = to; }
        if (!to.Equals(_at)) { Forget(); _at = to; _name = Task.Run(() => Shown(to, a => Dns.GetHostEntry(a).HostName, Dns.GetHostAddresses)); }
        Name = _name is { IsCompletedSuccessfully: true } n ? n.Result : Hidden;
        if (room != null && _near.TryGetValue(to, out var near)) { Name += " (measured at the last router before it)"; Ping = near.Next(Ping); Way = "near"; Sent++; if (Ping == null) Lost++; return; }
        var got = send(to.ToString()); Sent++; if (got == null) Lost++; Heard(to, got, room != null); Way = Ping == null ? "silent" : room != null ? "photon" : _log.Server != null && _log.Server.Equals(to) ? "log" : "list";
    }

    const int Again = 120_000;
    /// What a ping to the game's server said. Many servers never answer: then try another, or go back to the internet ping. One that did answer is only out of reach for now.
    public void Heard(IPAddress to, double? got, bool room)
    {
        _at = to; _health.Add(got); if (_wake.See(got).Skip) return;
        if (got is { } ms) { Ping = ms; _missed = 0; _spoke.Add(to); }
        else if (++_missed == 2 && room && Ping == null && !_spoke.Contains(to)) _near[to] = new(to);
        else if (_missed >= 5) { if (!_spoke.Contains(to)) { _silent = to; _tried = Waking.Clock(); } Forget(); }
    }
    public bool Silent(IPAddress to) => to.Equals(_silent);

    void Forget() { _at = null; _name = null; Name = ""; Ping = null; _missed = 0; _health.Clear(); }
}
