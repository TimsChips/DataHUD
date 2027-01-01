using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DataHUD;

/// Kept in Documents\DataHUD Lite as plain lines of name=value. Anything unknown or broken is skipped.
sealed class Settings
{
    readonly string _file;
    public bool Hidden, CheckUpdates = true, Ping = true, F; public bool? OverGames; public string Skipped = "", Theme = "", Opens = "", Warn = "";
    public readonly HashSet<string> Off = new() { "VRAM" }, OffMonitors = new(); public readonly Dictionary<string, double> Spots = new();
    public string Folder => Path.GetDirectoryName(_file)!;

    public Settings(string folder)
    {
        _file = Path.Combine(folder, "settings.txt");
        try
        {
            if (!File.Exists(_file)) return;
            string[] lines; for (int i = 0; ; i++) try { lines = File.ReadAllLines(_file); break; } catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 5) { System.Threading.Thread.Sleep(200); } // in use, for example by a backup: fresh settings would be saved over it
            foreach (var line in lines)
            {
                int i = line.LastIndexOf('='); if (i < 1) continue; string name = line.Substring(0, i), v = line.Substring(i + 1).Trim(); bool on = v == "1";
                switch (name)
                {
                    case "Hidden": Hidden = on; break; case "CheckUpdates": CheckUpdates = on; break; case "Ping": Ping = on; break; case "Fahrenheit": F = on; break;
                    case "OverGames": OverGames = on; break; case "Skipped": Skipped = v; break; case "Opens": Opens = v is "Left" or "Numbers" ? v : ""; break; case "Theme": Theme = v is "Light" or "Dark" ? v : ""; break;
                    case "WarningColors": Warn = v; break;
                    case "NumbersOff": Off.Clear(); Off.UnionWith(v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Where(x => Program.Numbers.Any(n => n.Id == x))); break;
                    default:
                        if (name.StartsWith("MonitorOff ", StringComparison.Ordinal)) { if (on) OffMonitors.Add(name.Substring(11)); }
                        else if (name.StartsWith("Spot ", StringComparison.Ordinal) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && x is >= 0 and <= 1) Spots[name.Substring(5)] = x;
                        break;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Save()
    {
        string B(bool b) => b ? "1" : "0";
        var l = new List<string> { "Hidden=" + B(Hidden), "CheckUpdates=" + B(CheckUpdates), "Ping=" + B(Ping), "Fahrenheit=" + B(F), "Skipped=" + Skipped, "Theme=" + Theme, "WarningColors=" + Warn, "Opens=" + Opens, "NumbersOff=" + string.Join(",", Off) }; if (OverGames is { } o) l.Add("OverGames=" + B(o));
        l.AddRange(OffMonitors.Select(m => "MonitorOff " + m + "=1")); l.AddRange(Spots.Select(s => "Spot " + s.Key + "=" + s.Value.ToString("0.####", CultureInfo.InvariantCulture)));
        try { Directory.CreateDirectory(Folder); File.WriteAllLines(_file + ".new", l); if (File.Exists(_file)) File.Replace(_file + ".new", _file, null); else File.Move(_file + ".new", _file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a full or locked disk; they are kept until the program closes
    }
}
