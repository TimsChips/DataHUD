using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace DataHUD;

/// Finds, downloads and installs a newer DataHUD Lite from the project's GitHub releases. Only ever installs after a click, and only what is signed with the maker's key.
static class Updater
{
    const string Asset = "DataHUD-Lite.zip", Exe = "DataHUD Lite.exe"; public const string Page = "https://github.com/TimsChips/DataHUD/releases/latest";
    /// The project's number on GitHub. Unlike the owner's name it never changes, and nobody else can take it.
    static string _feed = "https://api.github.com/repositories/1512116384/releases/latest", _from = ""; static string[] _test = new string[0]; static bool _local;
    /// The public half of the key that signs releases, the same one as in the full DataHUD.
    const string Key = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAER95z5Vtmt8vVyzaUq3cik4cjX2XxmjG8WPivZpB45pU+/JZ4F1J3BXnfSkGRJg4cFijZyeaFRfzLetHQ/C/huA==";
    static string Temp => Path.Combine(Path.GetTempPath(), "DataHUD Lite Update");
    public static readonly string Mine = typeof(Updater).Assembly.GetName().Version.ToString(3);
    public sealed record Release(string Version, string Url, string Sha256, string? Signature);

    static bool Ours(string url) => _from != "" ? url.StartsWith(_from, StringComparison.Ordinal) : Regex.IsMatch(url, @"\Ahttps://github\.com/[A-Za-z0-9-]+/DataHUD/releases/download/[^/\\]+/DataHUD-Lite\.zip(\.sig)?\z");

    public static Release? Check()
    {
        try { return Read(_local ? File.ReadAllBytes(_feed) : Get(_feed, 4 << 20)); }
        catch (Exception e) when (e is WebException or IOException or XmlException or FormatException or UnauthorizedAccessException) { return null; }
    }

    public static Release? Read(byte[] json)
    {
        using var r = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max); var root = XElement.Load(r); string S(XElement e, string n) => (string?)e.Element(n) ?? "";
        string version = S(root, "tag_name").TrimStart('v'); if (!Version.TryParse(version, out _)) return null; var files = root.Element("assets")?.Elements().ToList() ?? new List<XElement>();
        var zip = files.FirstOrDefault(f => S(f, "name") == Asset); var sig = files.FirstOrDefault(f => S(f, "name") == Asset + ".sig"); if (zip == null) return null;
        string url = S(zip, "browser_download_url"), sha = S(zip, "digest"), at = sig == null ? "" : S(sig, "browser_download_url");
        return Ours(url) && Regex.IsMatch(sha, @"\Asha256:[0-9a-fA-F]{64}\z") ? new(version, url, sha.Substring(7), at.EndsWith(".sig", StringComparison.Ordinal) && Ours(at) ? at : null) : null;
    }

    /// Says "DataHUD Lite" as well as the version, so neither the full program nor an older one can be passed off as this one.
    public static bool Signed(string version, string sha256, string? signature)
    {
        try
        {
            var blob = new byte[] { 0x45, 0x43, 0x53, 0x31, 0x20, 0, 0, 0 }.Concat(Convert.FromBase64String(Key).Skip(27)).ToArray(); using var k = CngKey.Import(blob, CngKeyBlobFormat.EccPublicBlob); using var e = new ECDsaCng(k) { HashAlgorithm = CngAlgorithm.Sha256 };
            return e.VerifyData(Encoding.UTF8.GetBytes($"DataHUD Lite {version} {sha256.ToLowerInvariant()}"), Convert.FromBase64String((signature ?? "").Trim()));
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return false; }
    }

    static byte[] Get(string url, int most)
    {
        var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "DataHUD-Lite/" + Mine; q.Timeout = q.ReadWriteTimeout = 20_000; using var a = q.GetResponse(); using var from = a.GetResponseStream(); using var to = new MemoryStream(); var b = new byte[1 << 16];
        for (int n; (n = from.Read(b, 0, b.Length)) > 0;) { to.Write(b, 0, n); if (to.Length > most) throw new IOException("too big"); }
        return to.ToArray();
    }

    /// Downloads and checks the new version and starts it. It closes this copy itself. Returns what went wrong, or null.
    public static string? Apply(Release r)
    {
        const string Unsigned = "This update isn't signed by DataHUD, so it was not installed."; string folder = Path.Combine(Temp, Guid.NewGuid().ToString("N"));
        try
        {
            if (r.Signature == null || !Signed(r.Version, r.Sha256, Encoding.ASCII.GetString(_local ? File.ReadAllBytes(r.Signature) : Get(r.Signature, 4096)))) return Unsigned;
            var zip = _local ? File.ReadAllBytes(r.Url) : Get(r.Url, 50 << 20); using (var h = SHA256.Create()) if (!BitConverter.ToString(h.ComputeHash(zip)).Replace("-", "").Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) return "The download arrived damaged.";
            Directory.CreateDirectory(folder); string exe = Path.Combine(folder, Exe);
            using (var z = new ZipArchive(new MemoryStream(zip))) { if (z.Entries.FirstOrDefault(e => e.Name == Exe) is not { } found) return "The download has no program in it."; found.ExtractToFile(exe); }
            using var p = Process.Start(new ProcessStartInfo(exe, "--apply " + string.Join(" ", _test.Select(a => a.StartsWith("--") ? a : "\"" + a + "\""))) { UseShellExecute = false, WorkingDirectory = folder });
            if (p.WaitForExit(60_000)) { } return "The new version couldn't be installed."; // normally this copy is closed long before that
        }
        catch (WebException) { return "Check your internet connection and try again."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception) { return "Windows wouldn't let the new version start, or your drive is full."; }
    }

    public static void Tidy() { try { if (Directory.Exists(Temp)) Directory.Delete(Temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// Developer check: takes updates from a file on this PC, unless the feed is "github".
    public static void Test(string feed, string[] more) { _test = more; if (feed != "github") { _local = true; _feed = feed; _from = Path.GetDirectoryName(feed)!; } }
}
