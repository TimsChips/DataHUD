using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DataHUD;

/// Finds, downloads and installs a newer DataHUD from its GitHub releases. Only ever installs after a click.
public static partial class SelfUpdate
{
    const string Repo = "TimsChips/DataHUD", Asset = "DataHUD-Setup.zip", Program = "DataHUD Setup.exe", Small = "DataHUD-Lite.zip", SmallProgram = "DataHUD Lite.exe";
    public const string Page = "https://github.com/" + Repo + "/releases/latest";
    /// The project's number on GitHub. Unlike the owner's name it never changes, and nobody else can take it.
    static string _feed = "https://api.github.com/repositories/1512116384/releases/latest", _from = "";
    static string[] _test = Array.Empty<string>(); static bool _local;
    static string Temp => Path.Combine(Path.GetTempPath(), "DataHUD Update"); static string SmallTemp => Path.Combine(Path.GetTempPath(), "DataHUD Lite Update"); // the names both versions use, so whichever is left tidies up
    public static string Note = "";

    /// The public half of the key that signs releases. The private half never leaves its maker's PC, so a stolen GitHub account can't send anyone an update.
    const string Key = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAER95z5Vtmt8vVyzaUq3cik4cjX2XxmjG8WPivZpB45pU+/JZ4F1J3BXnfSkGRJg4cFijZyeaFRfzLetHQ/C/huA==";

    public sealed record Release(string Version, string Url, long Size, string Sha256, string? Signature = null);
    public static string Mine { get; } = typeof(SelfUpdate).Assembly.GetName().Version!.ToString(3);

    /// Null when GitHub can't be reached or its answer makes no sense. lite: looks for DataHUD Lite, to switch to it.
    public static async Task<Release?> Check(bool lite = false, string? part = null)
    {
        try
        {
            string json;
            if (_local) json = File.ReadAllText(_feed);
            else { using var web = Web(); web.Timeout = TimeSpan.FromSeconds(20); json = await web.GetStringAsync(_feed); }
            return Read(json, _from, lite, part);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// The answer already comes from this project's number, so any owner name is fine, but only on GitHub and only a DataHUD release.
    static bool Ours(string url, string from, bool lite, string? part = null) => from != "" ? url.StartsWith(from, StringComparison.Ordinal) : System.Text.RegularExpressions.Regex.IsMatch(url, @"\Ahttps://github\.com/[A-Za-z0-9-]+/DataHUD/releases/download/[^/\\]+/DataHUD-" + (part ?? (lite ? "Lite" : "Setup")) + @"\.zip\z");

    /// The version is signed too, so an older release can't be passed off as a new one.
    public static bool Signed(string version, string sha256, string? signature, string key = Key, bool lite = false, string? part = null)
    {
        try
        {
            using var k = ECDsa.Create(); k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _);
            return k.VerifyData(System.Text.Encoding.UTF8.GetBytes($"DataHUD{(part != null ? " " + part : lite ? " Lite" : "")} {version} {sha256.ToLowerInvariant()}"), Convert.FromBase64String((signature ?? "").Trim()), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return false; }
    }

    /// Only accepts a file from this project's own releases, with a fingerprint to check it against.
    public static Release? Read(string json, string from, bool lite = false, string? part = null)
    {
        string name = part != null ? $"DataHUD-{part}.zip" : lite ? Small : Asset;
        using var d = JsonDocument.Parse(json); var r = d.RootElement;
        string S(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        string version = S(r, "tag_name").TrimStart('v'); if (!System.Version.TryParse(version, out _) || !r.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        string? sig = null; foreach (var a in assets.EnumerateArray()) if (S(a, "name") == name + ".sig" && S(a, "browser_download_url") is var at && at.EndsWith(".sig", StringComparison.Ordinal) && Ours(at[..^4], from, lite, part)) sig = at;
        foreach (var a in assets.EnumerateArray())
            if (S(a, "name") == name && S(a, "browser_download_url") is var url && Ours(url, from, lite, part) && S(a, "digest") is var sha && sha.StartsWith("sha256:", StringComparison.Ordinal) && sha.Length == 71)
                return new(version, url, a.TryGetProperty("size", out var n) && n.TryGetInt64(out long size) ? size : 0, sha[7..], sig);
        return null;
    }

    static HttpClient Web() { var w = new HttpClient(); w.DefaultRequestHeaders.UserAgent.ParseAdd("DataHUD/" + Mine); return w; }

    const string Unsigned = "This update isn't signed by DataHUD, so it was not installed.";
    const long Most = 500L << 20; // a real one is a fraction of this
    /// Downloads and checks the new version and starts it. It closes this copy itself. Returns what went wrong, or null.
    /// lite: it is DataHUD Lite, which then takes this one's place. starts: whether it should start with Windows, as this one did.
    public static async Task<string?> Get(Release r, IProgress<double> progress, bool lite = false, bool starts = true)
    {
        string program = lite ? SmallProgram : Program, folder = Path.Combine(lite ? SmallTemp : Temp, Guid.NewGuid().ToString("N")), zip = Path.Combine(folder, lite ? Small : Asset), exe = Path.Combine(folder, program);
        try
        {
            if (r.Signature == null) return Unsigned;
            string sign;
            if (_local) sign = File.ReadAllText(r.Signature);
            else { using var web = Web(); web.Timeout = TimeSpan.FromSeconds(20); web.MaxResponseContentBufferSize = 4096; sign = await web.GetStringAsync(r.Signature); }
            if (!Signed(r.Version, r.Sha256, sign, lite: lite)) return Unsigned; // before the big download; the file has to match this fingerprint below
            Directory.CreateDirectory(folder);
            using (var to = File.Create(zip))
            {
                if (_local) { using var f = File.OpenRead(r.Url); await f.CopyToAsync(to); }
                else
                {
                    using var web = Web(); web.Timeout = Timeout.InfiniteTimeSpan;
                    using var answer = await web.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead); answer.EnsureSuccessStatusCode();
                    using var body = await answer.Content.ReadAsStreamAsync(); var b = new byte[1 << 17]; long done = 0; int shown = -1;
                    while (true)
                    {
                        using var stuck = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                        int n = await body.ReadAsync(b, stuck.Token); if (n == 0) break;
                        await to.WriteAsync(b.AsMemory(0, n)); done += n; if (done > Most) return "The download is much too big.";
                        if (r.Size > 0 && (int)(done * 100 / r.Size) is var now && now != shown && now < 100) progress.Report((shown = now) / 100.0);
                    }
                }
            }
            string sha; using (var f = File.OpenRead(zip)) sha = Convert.ToHexString(await SHA256.HashDataAsync(f));
            if (!sha.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) { Tidy(); return "The download arrived damaged."; }
            using (var z = ZipFile.OpenRead(zip))
            {
                if (z.Entries.FirstOrDefault(e => e.Name == program) is not { } found) { Tidy(); return "The download has no installer in it."; }
                await Task.Run(() => found.ExtractToFile(exe));
            }
            progress.Report(1);
            return await Start(exe, lite, starts);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { Tidy(); return "Check your internet connection and try again."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception) { Tidy(); return e is IOException ? "There may not be enough room on your drive." : "Windows wouldn't let the new version start."; }
    }

    /// Starts a program that takes this one's place. Returns only when that went wrong.
    public static async Task<string?> Start(string exe, bool lite, bool starts)
    {
        try
        {
            var go = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) };
            foreach (var a in (lite ? new[] { "--switch", starts ? "1" : "0" } : new[] { "--apply", Mine }).Concat(_test)) go.ArgumentList.Add(a);
            using var p = Process.Start(go);
            if (p == null) return "The new version couldn't be started.";
            await p.WaitForExitAsync(); // normally this copy is closed long before that
            return "The new version couldn't be installed.";
        }
        catch (System.ComponentModel.Win32Exception) { return "Windows wouldn't let the new version start."; }
    }

    /// Runs in the new version: takes the old one's place, then opens it. If that fails, the old one opens again.
    public static void Apply(string old, string? root, string? key, string? data)
    {
        var it = new Installer(root, key); string said = old;
        try { it.Install(false); } catch (Exception) { said = "failed"; }
        if (!File.Exists(it.Exe)) return;
        var go = new ProcessStartInfo(it.Exe) { UseShellExecute = false, WorkingDirectory = it.Folder }; go.ArgumentList.Add("--updated"); go.ArgumentList.Add(said);
        if (root != null && data != null) { go.ArgumentList.Add("--data"); go.ArgumentList.Add(data); }
        Process.Start(go)?.Dispose();
    }

    /// Runs in a fresh download that DataHUD Lite started: takes Lite's place, then opens. If it can't be copied, Lite is still there.
    public static void Switch(bool starts, string? root, string? key, string? data)
    {
        var it = new Installer(root, key);
        try { it.Install(true); it.Starts = starts; } catch (Exception) { if (!it.Installed) { Environment.ExitCode = 1; return; } }
        var go = new ProcessStartInfo(it.Exe) { UseShellExecute = false, WorkingDirectory = it.Folder }; go.ArgumentList.Add("--switched");
        if (root != null && data != null) foreach (var a in new[] { "--data", data, "--test-root", root, "--test-key", key! }) go.ArgumentList.Add(a);
        Process.Start(go)?.Dispose();
    }

    /// Deletes the downloads. The installer may still be closing, so it tries for a little while.
    public static void Tidy() => Task.Run(() =>
    {
        foreach (var temp in new[] { Temp, SmallTemp }) for (int i = 0; i < 10 && Directory.Exists(temp); i++) try { Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(1000); }
    });

    /// Developer check: installs into a test folder, and takes updates from a file on this PC unless the feed is "github".
    public static void Test(string feed, string? root, string? key, string data)
    {
        if (feed != "github") { _local = true; _feed = feed; _from = Path.GetDirectoryName(feed)!; }
        Note = Path.Combine(data, "update.txt");
        _test = new[] { "--test-root", root ?? throw new ArgumentException("--test-root"), "--test-key", key ?? throw new ArgumentException("--test-key"), "--data", data };
    }
}
