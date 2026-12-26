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
    public static bool Udp(ICollection<uint> owners)
    {
        foreach (var (family, size, len, owner) in new[] { (2, 12, 4, 8), (23, 28, 16, 24) })
        {
            int room = 0; GetExtendedUdpTable(null, ref room, false, family, 1, 0); if (room == 0) continue;
            room += 4096; var b = new byte[room]; if (GetExtendedUdpTable(b, ref room, false, family, 1, 0) != 0) continue;
            for (int i = 0, at = 4; i < BitConverter.ToInt32(b, 0) && at + size <= b.Length; i++, at += size)
                if (owners.Contains(BitConverter.ToUInt32(b, at + owner)) && !IPAddress.IsLoopback(new IPAddress(b.AsSpan(at, len)))) return true;
        }
        return false;
    }

    [DllImport("iphlpapi.dll")] static extern int GetExtendedUdpTable(byte[]? table, ref int size, bool order, int family, int cls, int zero);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int cls, int zero);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(byte[] table, ref int size, bool order, int family, int cls, int zero);
}

/// Finds the server the open game is connected to and pings it. It reads the game's own log and Windows' list of connections; the game itself is never touched.
/// That list has no servers of games that use UDP, as most shooters do. Unless their log names it, there is no game ping.
public sealed class GameServer
{
    public string Name { get; private set; } = ""; public double? Ping { get; private set; } readonly PingHealth _health = new(); public NetHealth? Health => _at == null ? null : _health.Now();
    /// Whether the game is still running.
    public bool Open => _ids.Length > 0;
    IPAddress? _at, _silent; int _missed; uint[] _ids = Array.Empty<uint>(); string _game = ""; long _asked; readonly GameLog _log = new(); Task<string>? _name;

    /// Web pages, shops and chat use these; a game's own server hardly ever does.
    static bool Ordinary(int port) => port is 80 or 443 or 8080 or 8443 or 5222 or 5223;

    /// The game's server among everything it is connected to: the one already known if it is still there, otherwise the first that isn't a web page.
    public static IPAddress? Pick(IEnumerable<Tcp.Link> links, ICollection<uint> owners, IPAddress? now, IPAddress? not = null)
    {
        var some = links.Where(l => !l.Listening && owners.Contains(l.Owner) && !Ordinary(l.Port) && !IPAddress.IsLoopback(l.To) && !l.To.Equals(IPAddress.Any) && !l.To.Equals(not)).Select(l => l.To).ToList();
        return now != null && some.Contains(now) ? now : some.FirstOrDefault();
    }

    /// Whether the connections Windows lists can include the game's own server. A game that uses UDP plays over that,
    /// so what is listed is its login, lobby or chat, often far away. Unreal games always use UDP. RuneLite was checked against the ping it shows.
    public static bool Listed(string game, bool udp) => game.Equals("RuneLite", StringComparison.OrdinalIgnoreCase)
        || !udp && !System.Text.RegularExpressions.Regex.IsMatch(game, "-(Win64|WinGDK)-Shipping$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public void Look(string game, Func<string, double?> send)
    {
        if (game == "") { Forget(); _log.Forget(); _game = ""; _ids = Array.Empty<uint>(); return; }
        if (game != _game || Environment.TickCount64 - _asked > 10_000)
        {
            if (game != _game) { Forget(); _silent = null; }
            _game = game; _asked = Environment.TickCount64; var found = Process.GetProcessesByName(game); _ids = found.Select(p => (uint)p.Id).ToArray(); foreach (var p in found) p.Dispose();
        }
        if (_ids.Length == 0) { Forget(); _log.Forget(); return; }
        _log.Look(game); if (_log.Ping is { } own) { Forget(); Ping = own; return; } // no name: the game measured it
        if ((_log.Server is { } said && !said.Equals(_silent) ? said : Listed(game, Tcp.Udp(_ids)) ? Pick(Tcp.Read(), _ids, _at, _silent) : null) is not { } to) { Forget(); return; }
        if (!to.Equals(_at)) { Forget(); _at = to; _name = Task.Run(() => { try { return Dns.GetHostEntry(to).HostName; } catch (Exception e) when (e is SocketException or ArgumentException) { return ""; } }); }
        Name = _name is { IsCompletedSuccessfully: true, Result: { Length: > 0 } n } ? n : to.ToString();
        var got = send(to.ToString()); _health.Add(got); if (got is { } ms) { Ping = ms; _missed = 0; }
        else if (++_missed >= 5) { _silent = to; Forget(); } // many servers never answer; try another, or go back to the internet ping
    }

    void Forget() { _at = null; _name = null; Name = ""; Ping = null; _missed = 0; _health.Clear(); }
}
