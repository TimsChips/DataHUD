using System; using System.IO; using System.Net; using System.Security.Cryptography; using System.Text; using System.Threading.Tasks;
namespace DataHUD;

static partial class Updater
{
    /// Downloads DataHUD Sensors from the newest release and checks its signature, with the same key as updates.
    public static (string Zip, string Sha, string? Wrong) Sensors()
    {
        try
        {
            Release? r; try { r = Read(_local ? File.ReadAllBytes(_feed) : Get(_feed, 4 << 20), false, "Sensors"); } catch (Exception e) when (e is System.Xml.XmlException or FormatException) { r = null; }
            if (r == null) return ("", "", "It can't be downloaded right now. Your internet is fine."); byte[] Load(string from, int most) => _local ? File.ReadAllBytes(from) : Get(from, most);
            if (r.Signature == null || !Signed(r.Version, r.Sha256, Encoding.ASCII.GetString(Load(r.Signature, 4096)), false, "Sensors")) return ("", "", "It isn't signed by DataHUD, so it was not installed.");
            var b = Load(r.Url, 60 << 20); using (var h = SHA256.Create()) if (!BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) return ("", "", "The download arrived damaged.");
            string folder = Path.Combine(Temp, Guid.NewGuid().ToString("N")), zip = Path.Combine(folder, "DataHUD-Sensors.zip"); Directory.CreateDirectory(folder); File.WriteAllBytes(zip, b); return (zip, r.Sha256, null);
        }
        catch (WebException) { return ("", "", "Check your internet connection and try again."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ("", "", "Your drive may be full."); }
    }
}

static partial class Program
{
    /// Adds DataHUD Sensors, or takes it away. Only ever after a click.
    static async Task GetSensors(bool agreed = false)
    {
        if (_card.Working) return; bool newer = SensorSetup.Outdated, on = SensorSetup.Here && !newer;
        if (!agreed && !Ask.Yes(newer ? "Update DataHUD Sensors?" : on ? "Remove DataHUD Sensors?" : "CPU Temperature and FPS", newer ? "It adds new readings. Windows asks for permission once." : on ? "CPU temperature and FPS then come from HWiNFO64, if you have it. Windows asks for permission once." : "Windows doesn't share these. DataHUD Sensors reads them: a small helper that runs only while DataHUD Lite is open. Windows asks for permission once.", newer ? "Update" : on ? "Remove" : "Turn On", _set.Opens)) return;
        if (!_normal) return; // test copies change nothing on this PC
        _card.Note = ""; _card.Working = true; _card.Offer = on ? "Removing…" : "Getting DataHUD Sensors…"; Show(); if (!_card.Visible) OpenFirst(); string? wrong = null; int code;
        if (on) code = await SensorSetup.Ask("remove"); else { var got = await Task.Run(() => Updater.Sensors()); wrong = got.Wrong; code = wrong == null ? await SensorSetup.Ask("install", got.Zip, got.Sha) : SensorSetup.Failed; Updater.Tidy(); }
        if (code == SensorSetup.Done && !on) { _fixing = true; _triedAt = Environment.TickCount64; }
        Say(code == SensorSetup.Done ? on ? "DataHUD Sensors is removed." : "" : wrong ?? (code == SensorSetup.NoPermission ? "Windows needs your permission first." : "That didn't work. You can try again."));
    }
}
