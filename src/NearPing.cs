using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DataHUD;

/// The ping to a server that doesn't answer pings, as those of Photon games don't: it is measured at the last router before it.
/// That router alone can't be trusted. Where the last ones keep silent too, the one that answers can be near your home. So a few short connections to the server
/// say first how far away it really is, and only a router that is just as far counts. After that the server is left alone.
public sealed class NearPing
{
    public sealed record Hop(int Steps, IPAddress At, double Ms);
    const int Door = 4531, Searches = 3; // Door: where Photon's game servers take TCP connections

    readonly IPAddress _to; Task<Hop?> _find; int _missed, _searches = 1;
    public NearPing(IPAddress to) { _to = to; _find = Task.Run(() => Find(to)); }

    /// Nothing near the server answers, so there is no ping to show.
    public bool Failed => _find.IsFaulted || _find.IsCompletedSuccessfully && _find.Result == null; public bool Worked { get; private set; }

    /// Called every two seconds. Routers skip an answer now and then, which says nothing about the connection, so a lost one gives the ping before it.
    public double? Next(double? before)
    {
        if (!_find.IsCompletedSuccessfully || _find.Result is not { } hop) return null;
        if (Step(_to, hop.Steps) is { } got && got.At.Equals(hop.At)) { _missed = 0; Worked = true; return got.Ms; }
        if (++_missed < 5) return before;
        _missed = 0; _find = _searches++ < Searches ? Task.Run(() => Find(_to)) : Task.FromResult<Hop?>(null); return null; // the route changed
    }

    static Hop? Find(IPAddress to)
    {
        double? real = null; for (int i = 0; i < 3; i++) { if (Knock(to) is { } ms) real = Math.Min(real ?? ms, ms); else if (i == 1 && real == null) return null; Thread.Sleep(300); }
        if (real is not { } far) return null;
        var all = Task.WhenAll(Enumerable.Range(1, 30).Select(n => Task.Run(() => Step(to, n)))).Result;
        var last = all.Where(h => h != null).Select(h => h!).OrderByDescending(h => h.Steps).Take(3);
        // Thirty at once disturb each other, so the last few are measured again, one by one.
        return Pick(far, last.Select(h => Enumerable.Range(0, 4).Select(_ => Step(to, h.Steps)).Where(x => x != null && x.At.Equals(h.At)).MinBy(x => x!.Ms)).Where(x => x != null).Select(x => x!));
    }

    /// The router closest to the server that is as far away as the server itself.
    public static Hop? Pick(double real, IEnumerable<Hop> hops) => hops.OrderByDescending(h => h.Steps).FirstOrDefault(h => Math.Abs(h.Ms - real) <= Math.Max(3, real * 0.08));

    /// How long a connection takes to open: one round trip. It is closed at once and nothing is sent over it.
    static double? Knock(IPAddress to)
    {
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); using var stop = new CancellationTokenSource(1500); var clock = Stopwatch.StartNew();
        try { s.ConnectAsync(new IPEndPoint(to, Door), stop.Token).AsTask().Wait(); return clock.Elapsed.TotalMilliseconds; } catch (AggregateException) { return null; }
    }

    /// A ping that may only travel so many steps. The router where it ends says so.
    static Hop? Step(IPAddress to, int steps)
    {
        try
        {
            using var p = new Ping(); var clock = Stopwatch.StartNew(); var r = p.Send(to, 800, new byte[32], new PingOptions(steps, true)); double ms = clock.Elapsed.TotalMilliseconds;
            return r.Status is IPStatus.TtlExpired or IPStatus.TimeExceeded ? new(steps, r.Address, ms) : null;
        }
        catch (Exception e) when (e is PingException or InvalidOperationException) { return null; }
    }
}
