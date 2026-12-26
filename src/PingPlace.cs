using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

namespace DataHUD;

/// Asks 1.1.1.1 which of its locations answers. It names the nearest airport, which is turned into a city here.
public sealed class PingPlace
{
    public string City { get; private set; } = "";
    long _next; bool _busy;

    /// Asked again every six hours, since a laptop travels, or after ten minutes when there was no answer.
    public void Look()
    {
        if (_busy || Environment.TickCount64 < _next) return; _busy = true;
        Task.Run(async () =>
        {
            try { using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 10_000 }; City = CityOf(await web.GetStringAsync("https://1.1.1.1/cdn-cgi/trace")); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { City = ""; }
            _next = Environment.TickCount64 + (City == "" ? 10 : 360) * 60_000L; _busy = false;
        });
    }

    public static string CityOf(string answer)
    {
        foreach (var line in answer.Split('\n'))
            if (line.StartsWith("colo=", StringComparison.Ordinal) && line.Trim()[5..] is { Length: 3 } code) return Cities.GetValueOrDefault(code, "");
        return "";
    }

    static readonly Dictionary<string, string> Cities = new()
    {
        ["ATL"] = "Atlanta", ["AUS"] = "Austin", ["BNA"] = "Nashville", ["BOS"] = "Boston", ["BUF"] = "Buffalo", ["CLE"] = "Cleveland", ["CLT"] = "Charlotte", ["CMH"] = "Columbus", ["DEN"] = "Denver", ["DFW"] = "Dallas", ["DTW"] = "Detroit", ["EWR"] = "Newark", ["HNL"] = "Honolulu", ["IAD"] = "Ashburn", ["IAH"] = "Houston", ["IND"] = "Indianapolis", ["JAX"] = "Jacksonville", ["LAS"] = "Las Vegas", ["LAX"] = "Los Angeles", ["MCI"] = "Kansas City", ["MEM"] = "Memphis", ["MIA"] = "Miami", ["MSP"] = "Minneapolis", ["OKC"] = "Oklahoma City", ["OMA"] = "Omaha", ["ORD"] = "Chicago", ["ORF"] = "Norfolk", ["PDX"] = "Portland", ["PHL"] = "Philadelphia", ["PHX"] = "Phoenix", ["PIT"] = "Pittsburgh", ["RDU"] = "Durham", ["RIC"] = "Richmond", ["SAN"] = "San Diego", ["SAT"] = "San Antonio", ["SEA"] = "Seattle", ["SFO"] = "San Francisco", ["SJC"] = "San Jose", ["SLC"] = "Salt Lake City", ["SMF"] = "Sacramento", ["STL"] = "St. Louis", ["TPA"] = "Tampa",
        ["YUL"] = "Montreal", ["YVR"] = "Vancouver", ["YYC"] = "Calgary", ["YYZ"] = "Toronto", ["MEX"] = "Mexico City", ["QRO"] = "Querétaro", ["GRU"] = "São Paulo", ["GIG"] = "Rio de Janeiro", ["EZE"] = "Buenos Aires", ["SCL"] = "Santiago", ["BOG"] = "Bogotá", ["LIM"] = "Lima",
        ["AMS"] = "Amsterdam", ["ARN"] = "Stockholm", ["ATH"] = "Athens", ["BCN"] = "Barcelona", ["BER"] = "Berlin", ["BRU"] = "Brussels", ["BUD"] = "Budapest", ["CDG"] = "Paris", ["CPH"] = "Copenhagen", ["DUB"] = "Dublin", ["DUS"] = "Düsseldorf", ["EDI"] = "Edinburgh", ["FCO"] = "Rome", ["FRA"] = "Frankfurt", ["HAM"] = "Hamburg", ["HEL"] = "Helsinki", ["IST"] = "Istanbul", ["LHR"] = "London", ["LIS"] = "Lisbon", ["MAD"] = "Madrid", ["MAN"] = "Manchester", ["MRS"] = "Marseille", ["MUC"] = "Munich", ["MXP"] = "Milan", ["OSL"] = "Oslo", ["OTP"] = "Bucharest", ["PRG"] = "Prague", ["VIE"] = "Vienna", ["WAW"] = "Warsaw", ["ZRH"] = "Zurich",
        ["BKK"] = "Bangkok", ["BOM"] = "Mumbai", ["CGK"] = "Jakarta", ["DEL"] = "Delhi", ["DXB"] = "Dubai", ["HKG"] = "Hong Kong", ["ICN"] = "Seoul", ["KIX"] = "Osaka", ["KUL"] = "Kuala Lumpur", ["MNL"] = "Manila", ["NRT"] = "Tokyo", ["SIN"] = "Singapore", ["TLV"] = "Tel Aviv", ["TPE"] = "Taipei", ["AKL"] = "Auckland", ["BNE"] = "Brisbane", ["MEL"] = "Melbourne", ["PER"] = "Perth", ["SYD"] = "Sydney", ["CPT"] = "Cape Town", ["JNB"] = "Johannesburg",
    };
}
