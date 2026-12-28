using System; using System.IO; using System.Windows; using System.Net.Http; using System.Security.Cryptography; using System.Threading.Tasks;
namespace DataHUD;

public static partial class SelfUpdate
{
    /// The package beside Setup, for a PC that can't download it. It needs the same signature, made for this very version. A copy is used, so nobody can swap it later.
    public static async Task<(string Zip, string Sha)?> Beside(string folder)
    {
        string zip = Path.Combine(folder, "DataHUD-Sensors.zip"), sig = zip + ".sig"; if (!File.Exists(zip) || !File.Exists(sig) || new FileInfo(zip).Length > 60 << 20) return null;
        var b = await File.ReadAllBytesAsync(zip); string sha = Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant(); if (!Signed(Mine, sha, await File.ReadAllTextAsync(sig), part: "Sensors")) return null;
        string to = Path.Combine(Temp, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(to); to = Path.Combine(to, "DataHUD-Sensors.zip"); await File.WriteAllBytesAsync(to, b); return (to, sha);
    }

    /// GitHub answers, but the newest release has no DataHUD Sensors. Trying again wouldn't help.
    public const string NotThere = "It can't be downloaded right now. Your internet is fine, and DataHUD keeps working as before.";

    /// Downloads DataHUD Sensors from the newest release and checks its signature. It comes from the same place as updates and needs the same key.
    public static async Task<(string Zip, string Sha, string? Wrong)> Sensors()
    {
        try
        {
            if (await Beside(Path.GetDirectoryName(Environment.ProcessPath) ?? "") is { } here) return (here.Zip, here.Sha, null);
            if (await Check(part: "Sensors") is not { } r) return ("", "", await Check() != null ? NotThere : "It couldn't be found. Check your internet connection and try again.");
            async Task<byte[]> Load(string from, int most) { if (_local) return await File.ReadAllBytesAsync(from); using var web = Web(); web.Timeout = TimeSpan.FromMinutes(3); web.MaxResponseContentBufferSize = most; return await web.GetByteArrayAsync(from); }
            if (r.Signature == null || !Signed(r.Version, r.Sha256, System.Text.Encoding.ASCII.GetString(await Load(r.Signature, 4096)), part: "Sensors")) return ("", "", "It isn't signed by DataHUD, so it was not installed.");
            var b = await Load(r.Url, 60 << 20); if (!Convert.ToHexString(SHA256.HashData(b)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) return ("", "", "The download arrived damaged. Try again.");
            string folder = Path.Combine(Temp, Guid.NewGuid().ToString("N")), zip = Path.Combine(folder, "DataHUD-Sensors.zip"); Directory.CreateDirectory(folder); await File.WriteAllBytesAsync(zip, b); return (zip, r.Sha256, null);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return ("", "", "Check your internet connection and try again."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ("", "", "There may not be enough room on your drive."); }
    }
}

public sealed partial class Panel
{
    /// Adds DataHUD Sensors. Only ever after a click.
    public async Task TurnOnSensors()
    {
        if (await GetSensors(() => _ = TurnOnSensors())) { SetTest("own"); _fresh = false; _startedAt = DateTime.Now; Say("DataHUD Sensors is Ready", "CPU temperature, power and FPS will be here in a few seconds. You don't need HWiNFO64 for them anymore."); }
    }
    /// Only in tests: what installing would have answered. Nothing is downloaded or installed then.
    public static Func<int>? PretendGet;
    /// True when it is installed. Otherwise the panel says why. anyway: what to do with the older one that is still here.
    async Task<bool> GetSensors(Action again, Action? anyway = null)
    {
        if (_updating) return false; _updating = true;
        Say("Getting DataHUD Sensors…", "Choose Yes when Windows asks for permission.", skip: "");
        string? wrong = null; int code; string later = anyway == null ? "Not Now" : "Test Anyway"; if (PretendGet != null) code = PretendGet(); else { (string zip, string sha, wrong) = await SelfUpdate.Sensors(); code = wrong == null ? await SensorSetup.Ask("install", zip, sha) : SensorSetup.Failed; SelfUpdate.Tidy(); } _updating = false;
        if (code == SensorSetup.Done) return true; if (wrong == SelfUpdate.NotThere) { Say("DataHUD Sensors wasn't Installed", wrong, skip: anyway == null ? "OK" : later, onSkip: anyway); return false; }
        Say("DataHUD Sensors wasn't Installed", wrong ?? code switch
        {
            SensorSetup.NoPermission => "Windows needs your permission first. Try again and choose Yes when it asks.", SensorSetup.Damaged => "The download arrived damaged. Try again.",
            SensorSetup.NoDriver => "The driver it needs, PawnIO, couldn't be installed. Restart the PC and try again.", _ => "Something went wrong, and nothing was changed. You can try again."
        }, "Try Again", again, later, anyway); return false;
    }

    /// A newer one in place of the one that is here. Whose numbers DataHUD shows stays as it was.
    async Task UpdateSensors() { if (await GetSensors(() => _ = UpdateSensors())) Say("DataHUD Sensors is Up to Date", "Everything else stays as you set it."); }

    static bool _offered; // answered: once each time DataHUD runs is enough
    /// A newer DataHUD can know more than the DataHUD Sensors that is here. It keeps working, so this waits for the panel to be opened and never insists.
    void OfferSensors() { if (_offered || Own || _updating || _new.Visibility == Visibility.Visible || !SensorSetup.Outdated) return; AskSensorsUpdate(); }
    void AskSensorsUpdate() { Say("DataHUD Sensors Has an Update", $"You have {SensorSetup.Version?.Split('+')[0]}, and this DataHUD was made for {SensorSetup.Newest}. It reads more often. Windows asks for permission once.", "Update", () => { _offered = true; _ = UpdateSensors(); }, "Later", () => { _offered = true; Next(); }); }
    /// Closes the message, and shows what it was in front of.
    void Next() { _new.Visibility = Visibility.Collapsed; OfferSensors(); OfferSharing(); }
    /// The message in the panel and its buttons, for the checks.
    public (string Title, string Words, string Go, string Skip) Message => _new.Visibility != Visibility.Visible ? ("", "", "", "") : (_newTitle.Text, _newWords.Text, _newGo.Content as string ?? "", _newSkip.Content as string ?? "");
    public void PressMessage(bool go) { if (go) _go?.Invoke(); else _skip?.Invoke(); } public void PressThird() => _also?.Invoke(); public string? ThirdButton => _newAlso.Content as string;

    public void AskSensorsOff() => Say("Remove DataHUD Sensors?", "CPU temperature, power and FPS then come from HWiNFO64 again. The driver it uses, PawnIO, stays, because other programs may need it. Windows asks for permission once.", "Remove", () => _ = TurnOffSensors(), "Keep");
    async Task TurnOffSensors()
    {
        if (_updating) return; _updating = true; int code = await SensorSetup.Ask("remove"); _updating = false;
        if (code == SensorSetup.Done && Sensors.Check != null) { Sensors.Check = null; SetTest("no"); } // nothing left to compare
        Say(code == SensorSetup.Done ? "DataHUD Sensors is Removed" : "DataHUD Sensors is Still Here", code == SensorSetup.Done ? "You can add it again in the right-click menu, under Settings." : code == SensorSetup.NoPermission ? "Windows needs your permission first." : "It couldn't be removed. Restart the PC and try again.");
    }
}
