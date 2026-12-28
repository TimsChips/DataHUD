using System; using System.IO; using System.IO.Compression; using System.Linq; using System.Security.Cryptography; using DataHUD;
/// The install without Windows' services: only its files, in a throwaway folder.
static class SetupTest
{
    public static int Run(string zip, string root)
    {
        int bad = 0, n = 0; void Is(string what, bool ok) { n++; if (!ok) bad++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); }
        if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(root); string dir = SensorSetup.Test = Path.Combine(root, "DataHUD Sensors"); string Sha(string f) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)));
        string exe = Path.Combine(dir, "DataHUD Sensors.exe"); bool Clean() => !Directory.Exists(dir + ".new") && !Directory.Exists(dir + ".old");
        Is("another fingerprint is refused", SensorSetup.Run("install", zip, new string('0', 64)) == SensorSetup.Damaged && !Directory.Exists(dir) && Clean());
        Is("installs", SensorSetup.Run("install", zip, Sha(zip)) == SensorSetup.Done && File.Exists(exe) && Clean()); Is("only what it needs", Directory.GetFiles(dir).Length == 4 && !File.Exists(Path.Combine(dir, "PawnIO_setup.exe")));
        File.WriteAllText(exe, "older"); Is("replaces an older one", SensorSetup.Run("install", zip, Sha(zip)) == SensorSetup.Done && new FileInfo(exe).Length > 10000 && Clean());
        string Other(string name, Action<ZipArchive> change) { string f = Path.Combine(root, name); File.Copy(zip, f, true); using (var z = ZipFile.Open(f, ZipArchiveMode.Update)) change(z); return f; }
        void Put(ZipArchive z, string name, string text) { z.GetEntry(name)?.Delete(); using var w = new StreamWriter(z.CreateEntry(name).Open()); w.Write(text); }
        string bare = Other("bare.zip", z => z.GetEntry("PresentMon.exe")!.Delete()); Is("a download with a part missing", SensorSetup.Run("install", bare, Sha(bare)) == SensorSetup.Damaged && File.Exists(exe) && Clean());
        string fake = Other("fake.zip", z => Put(z, "PawnIO_setup.exe", "x")); Is("another driver setup is refused", SensorSetup.Run("install", fake, Sha(fake)) == SensorSetup.Damaged && File.Exists(exe) && Clean());
        string sly = Other("sly.zip", z => { Put(z, "../../evil.txt", "x"); Put(z, "extra.dll", "x"); }); Is("nothing else gets out of the download", SensorSetup.Run("install", sly, Sha(sly)) == SensorSetup.Done && !File.Exists(Path.Combine(root, "evil.txt")) && !File.Exists(Path.Combine(dir, "extra.dll")));
        using (File.Open(Path.Combine(dir, "licenses.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) Is("a file in use: the old one stays whole", SensorSetup.Run("install", zip, Sha(zip)) == SensorSetup.Failed && File.Exists(exe) && Directory.GetFiles(dir).Length == 4);
        Is("no download at all", SensorSetup.Run("install", Path.Combine(root, "none.zip"), "") == SensorSetup.Failed); Is("an unknown job does nothing", SensorSetup.Run("x", "", "") == SensorSetup.Failed && File.Exists(exe));
        Is("removes everything", SensorSetup.Run("remove", "", "") == SensorSetup.Done && !Directory.Exists(dir) && Clean()); Is("removing twice is fine", SensorSetup.Run("remove", "", "") == SensorSetup.Done);
        if (File.Exists(zip + ".sig")) // only with a signed package
        {
            string by = Path.Combine(root, "beside"); Directory.CreateDirectory(by); string z = Path.Combine(by, "DataHUD-Sensors.zip"); (string Zip, string Sha)? Look() => SelfUpdate.Beside(by).GetAwaiter().GetResult();
            Is("nothing beside Setup", Look() == null); File.Copy(zip, z); Is("a package without its signature is left alone", Look() == null); File.Copy(zip + ".sig", z + ".sig");
            var good = Look(); Is("a signed one is used, as a copy", good is { } g && g.Zip != z && g.Sha == Sha(zip).ToLowerInvariant() && SensorSetup.Run("install", g.Zip, g.Sha) == SensorSetup.Done); SensorSetup.Run("remove", "", "");
            var bytes = File.ReadAllBytes(z); bytes[bytes.Length / 2] ^= 1; File.WriteAllBytes(z, bytes); Is("a changed one is not", Look() == null); File.Copy(zip, z, true); File.WriteAllText(z + ".sig", "bm90IGEgc2lnbmF0dXJl"); Is("nor one with a wrong signature", Look() == null); SelfUpdate.Tidy();
        }
        SensorSetup.Test = null; Is("it is on this PC", SensorSetup.Here);
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256); string pub = Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()), h = new('a', 64); string Sig(string t) => Convert.ToBase64String(k.SignData(System.Text.Encoding.UTF8.GetBytes(t), HashAlgorithmName.SHA256));
        Is("signed as DataHUD Sensors", SelfUpdate.Signed("1.2.0", h, Sig("DataHUD Sensors 1.2.0 " + h), pub, part: "Sensors")); Is("DataHUD's own signature doesn't fit it, and the other way round", !SelfUpdate.Signed("1.2.0", h, Sig("DataHUD 1.2.0 " + h), pub, part: "Sensors") && !SelfUpdate.Signed("1.2.0", h, Sig("DataHUD Sensors 1.2.0 " + h), pub));
        string json = "{\"tag_name\":\"v1.2.0\",\"assets\":[" + string.Join(",", new[] { "DataHUD-Setup.zip", "DataHUD-Sensors.zip", "DataHUD-Sensors.zip.sig" }.Select(x => $"{{\"name\":\"{x}\",\"browser_download_url\":\"https://github.com/TimsChips/DataHUD/releases/download/v1.2.0/{x}\",\"digest\":\"sha256:{h}\"}}")) + "]}";
        Is("found in a release", SelfUpdate.Read(json, "", false, "Sensors") is { Signature: not null } r && r.Url.EndsWith("DataHUD-Sensors.zip")); Is("the update is still the update", SelfUpdate.Read(json, "")!.Url.EndsWith("DataHUD-Setup.zip")); Is("a release without it", SelfUpdate.Read(json.Replace("Sensors", "Other"), "", false, "Sensors") == null);
        var page = new byte[512]; page[1] = 48 + 273 & 255; page[2] = 48 + 273 >> 8; page[3] = 100; page[5] = 2; BitConverter.GetBytes(2_000_000UL).CopyTo(page, 48); BitConverter.GetBytes(14800UL).CopyTo(page, 128);
        Is("drive health", DriveHealth.Parse(page) is { LifeLeft: 98, Spare: 100, Hours: 14800, Errors: 0 } dh && Math.Abs(dh.WrittenGB - 953.7) < 0.1); Is("an empty page is no health", DriveHealth.Parse(new byte[512]) == null && DriveHealth.Parse(new byte[10]) == null); page[5] = 130; Is("a drive past its rated life", DriveHealth.Parse(page)!.LifeLeft == 0);
        Is("GeForce kinds", NvMore.Series("NVIDIA GeForce RTX 5080") == 50 && NvMore.Series("GeForce GTX 1660 Ti") == 16 && NvMore.Series("NVIDIA GeForce RTX 4090 Laptop GPU") == 40 && NvMore.Series("NVIDIA GeForce GTX 1080") == null && NvMore.Series("NVIDIA RTX 6000 Ada") == null && NvMore.Series("") == null);
        for (int i = 0; i < 50 && (DriveHealth.Last.Count == 0 || HardwareErrors.Last == null || RamFacts.Last == null); i++) System.Threading.Thread.Sleep(100); Is($"this PC: {string.Join(", ", DriveHealth.Last.Select(x => $"{x.Key} {x.Value.LifeLeft}%"))}, {HardwareErrors.Last} errors, {RamFacts.Last}", DriveHealth.Last.Count > 0 && HardwareErrors.Last != null && RamFacts.Last != null);
        Directory.Delete(root, true); Console.WriteLine($"{n - bad} of {n} passed"); return bad;
    }
}
/// SetupTests.exe DataHUD-Sensors.zip empty-folder
static class SetupTestMain { static int Main(string[] a) => SetupTest.Run(a[0], a[1]); }
