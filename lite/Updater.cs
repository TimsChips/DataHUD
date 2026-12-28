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
static partial class Updater
{
    const string Asset = "DataHUD-Lite.zip", Exe = "DataHUD Lite.exe", FullAsset = "DataHUD-Setup.zip", FullExe = "DataHUD Setup.exe"; public const string Page = "https://github.com/TimsChips/DataHUD/releases/latest", Full = "https://github.com/TimsChips/DataHUD#install";
    /// The project's number on GitHub. Unlike the owner's name it never changes, and nobody else can take it.
    static string _feed = "https://api.github.com/repositories/1512116384/releases/latest", _from = ""; static string[] _test = new string[0]; static bool _local;
    /// The public half of the key that signs releases, the same one as in the full DataHUD.
    const string Key = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAER95z5Vtmt8vVyzaUq3cik4cjX2XxmjG8WPivZpB45pU+/JZ4F1J3BXnfSkGRJg4cFijZyeaFRfzLetHQ/C/huA==";
    static string Temp => Path.Combine(Path.GetTempPath(), "DataHUD Lite Update"); static string FullTemp => Path.Combine(Path.GetTempPath(), "DataHUD Update"); // the names both versions use, so whichever is left tidies up
    public static readonly string Mine = typeof(Updater).Assembly.GetName().Version.ToString(3);
    public sealed record Release(string Version, string Url, string Sha256, string? Signature);

    static bool Ours(string url, bool full, string? part = null) => _from != "" ? url.StartsWith(_from, StringComparison.Ordinal) : Regex.IsMatch(url, @"\Ahttps://github\.com/[A-Za-z0-9-]+/DataHUD/releases/download/[^/\\]+/DataHUD-" + (part ?? (full ? "Setup" : "Lite")) + @"\.zip(\.sig)?\z");

    /// full: looks for the full DataHUD, to switch to it.
    public static Release? Check(bool full = false)
    {
        try { return Read(_local ? File.ReadAllBytes(_feed) : Get(_feed, 4 << 20), full); }
        catch (Exception e) when (e is WebException or IOException or XmlException or FormatException or UnauthorizedAccessException or IndexOutOfRangeException or InvalidOperationException) { return null; } // the last two: .NET's own reader does that with an answer that was cut off
    }

    public static Release? Read(byte[] json, bool full = false, string? part = null)
    {
        string name = part != null ? $"DataHUD-{part}.zip" : full ? FullAsset : Asset;
        using var r = JsonReaderWriterFactory.CreateJsonReader(json, XmlDictionaryReaderQuotas.Max); var root = XElement.Load(r); string S(XElement e, string n) => (string?)e.Element(n) ?? "";
        string version = S(root, "tag_name").TrimStart('v'); if (!Version.TryParse(version, out _)) return null; var files = root.Element("assets")?.Elements().ToList() ?? new List<XElement>();
        var zip = files.FirstOrDefault(f => S(f, "name") == name); var sig = files.FirstOrDefault(f => S(f, "name") == name + ".sig"); if (zip == null) return null;
        string url = S(zip, "browser_download_url"), sha = S(zip, "digest"), at = sig == null ? "" : S(sig, "browser_download_url");
        return Ours(url, full, part) && Regex.IsMatch(sha, @"\Asha256:[0-9a-fA-F]{64}\z") ? new(version, url, sha.Substring(7), at.EndsWith(".sig", StringComparison.Ordinal) && Ours(at, full, part) ? at : null) : null;
    }

    /// Says "DataHUD Lite" as well as the version, so neither the full program nor an older one can be passed off as this one.
    public static bool Signed(string version, string sha256, string? signature, bool full = false, string? part = null)
    {
        try
        {
            var blob = new byte[] { 0x45, 0x43, 0x53, 0x31, 0x20, 0, 0, 0 }.Concat(Convert.FromBase64String(Key).Skip(27)).ToArray(); using var k = CngKey.Import(blob, CngKeyBlobFormat.EccPublicBlob); using var e = new ECDsaCng(k) { HashAlgorithm = CngAlgorithm.Sha256 };
            return e.VerifyData(Encoding.UTF8.GetBytes($"DataHUD{(part != null ? " " + part : full ? "" : " Lite")} {version} {sha256.ToLowerInvariant()}"), Convert.FromBase64String((signature ?? "").Trim()));
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return false; }
    }

    static byte[] Get(string url, int most) { using var to = new MemoryStream(); Get(url, most, to, null); return to.ToArray(); }
    static void Get(string url, int most, Stream to, Action<int>? percent)
    {
        var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "DataHUD-Lite/" + Mine; q.Timeout = q.ReadWriteTimeout = 20_000; using var a = q.GetResponse(); using var from = a.GetResponseStream(); var b = new byte[1 << 16]; int shown = -1;
        for (int n; (n = from.Read(b, 0, b.Length)) > 0;) { to.Write(b, 0, n); if (to.Length > most) throw new IOException("too big"); if (a.ContentLength > 0 && (int)(to.Length * 100 / a.ContentLength) is var now && now != shown && now < 100) percent?.Invoke(shown = now); }
    }

    /// Starts a program that takes this one's place. Returns only when that went wrong.
    public static string Start(string exe, bool full, bool starts)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, (full ? "--switch " + (starts ? "1 " : "0 ") : "--apply ") + string.Join(" ", _test.Select(a => a.StartsWith("--", StringComparison.Ordinal) ? a : "\"" + a + "\""))) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
            p.WaitForExit(60_000); return "The new version couldn't be installed."; // normally this copy is closed long before that
        }
        catch (System.ComponentModel.Win32Exception) { return "Windows wouldn't let the new version start."; }
    }

    /// Downloads and checks the new version and starts it. It closes this copy itself. Returns what went wrong, or null.
    /// full: it is the full DataHUD, which then takes this one's place. starts: whether it should start with Windows, as this one did.
    public static string? Apply(Release r, bool full = false, bool starts = true, Action<int>? percent = null)
    {
        const string Unsigned = "This isn't signed by DataHUD, so it was not installed."; string folder = Path.Combine(full ? FullTemp : Temp, Guid.NewGuid().ToString("N")), zip = Path.Combine(folder, "download.zip"), name = full ? FullExe : Exe;
        try
        {
            if (r.Signature == null || !Signed(r.Version, r.Sha256, Encoding.ASCII.GetString(_local ? File.ReadAllBytes(r.Signature) : Get(r.Signature, 4096)), full)) return Unsigned;
            Directory.CreateDirectory(folder); using (var to = File.Create(zip)) if (_local) { using var f = File.OpenRead(r.Url); f.CopyTo(to); } else Get(r.Url, full ? 300 << 20 : 50 << 20, to, percent); // to the drive, so the full one's 61 MB don't pass through memory
            using var held = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read); using (var h = SHA256.Create()) if (!BitConverter.ToString(h.ComputeHash(held)).Replace("-", "").Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) return "The download arrived damaged.";
            held.Position = 0; string exe = Path.Combine(folder, name); percent?.Invoke(100);
            using (var z = new ZipArchive(held, ZipArchiveMode.Read, true)) { if (z.Entries.FirstOrDefault(e => e.Name == name) is not { } found) return "The download has no program in it."; found.ExtractToFile(exe); }
            return Start(exe, full, starts);
        }
        catch (WebException) { return "Check your internet connection and try again."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception) { return "Windows wouldn't let the new version start, or your drive is full."; }
    }

    public static void Tidy() { foreach (var temp in new[] { Temp, FullTemp }) try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// Developer check: takes updates from a file on this PC, unless the feed is "github".
    public static void Test(string feed, string[] more) { _test = more; if (feed != "github") { _local = true; _feed = feed; _from = Path.GetDirectoryName(feed)!; } }
}
