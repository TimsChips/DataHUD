using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// Rows in the lists of apps that are parts of Windows, with a plain line about each. People ask what they are, and whether something is wrong.
public static class WindowsParts
{
    /// What Windows itself calls "Memory Compression" or "MemCompression". It is no app: its size is other programs' memory, squeezed.
    public const string Packed = "Windows Memory Compression";
    public const string PackedLine = "Packs away data your apps aren't using. It counts in the RAM in use.";
    public const string PackedHelp = "Not an app. When RAM fills up, Windows squeezes data your apps haven't used for a while, so more fits. This is its size after squeezing, and it counts in the RAM in use. Getting it back is much faster than reading it from a drive.\nYou can't close it, and it isn't a problem by itself. If it's often large and your PC feels slow, close apps you don't need.";
    public static bool IsPacked(string name) => name.Equals("Memory Compression", StringComparison.OrdinalIgnoreCase) || name.Equals("MemCompression", StringComparison.OrdinalIgnoreCase);
    /// What can be named as the busiest or biggest app.
    public static IEnumerable<AppUse> Apps(this IEnumerable<AppUse> all) => all.Where(a => !IsPacked(a.Name));

    /// "dwm", the Desktop Window Manager. DataHUD called it "Windows Desktop Display" up to 1.2.3, and people wondered what it was.
    public const string Desktop = "Windows Desktop";
    static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase) { ["dwm"] = "Windows Desktop Display, Desktop Window Manager", ["audiodg"] = "Windows Audio", ["svchost"] = "Windows Services", ["MsMpEng"] = "Microsoft Defender", ["lsass"] = "Windows Sign-In" };
    /// What goes into the one row "Windows" on the Apps tab: parts that run by themselves, with a few words about each. Not Windows Explorer, Edge or a command window, which people open.
    static readonly Dictionary<string, string> Short = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dwm"] = "Draws your screen. Always running.", ["audiodg"] = "Plays your sound.", ["svchost"] = "Background services.", ["System"] = "Windows itself and its drivers.", ["MsMpEng"] = "Virus protection.", ["MpDefenderCoreService"] = "Virus protection.", ["NisSrv"] = "Virus protection for the network.", ["SecurityHealthService"] = "Watches over security.",
        ["Registry"] = "Settings of Windows.", ["Secure System"] = "A protected part.", ["LsaIso"] = "Protects sign-in details.", ["lsass"] = "Checks sign-ins.", ["csrss"] = "A core part.", ["smss"] = "Starts Windows.", ["wininit"] = "Starts Windows.", ["winlogon"] = "Signing in and out.", ["services"] = "Starts the services.", ["fontdrvhost"] = "Fonts.", ["sihost"] = "Parts of the desktop.", ["taskhostw"] = "Small tasks.", ["conhost"] = "Behind command-line programs.",
        ["SearchIndexer"] = "Makes searching fast.", ["SearchProtocolHost"] = "Makes searching fast.", ["SearchFilterHost"] = "Makes searching fast.", ["SearchHost"] = "The search window.", ["StartMenuExperienceHost"] = "The Start menu.", ["ShellExperienceHost"] = "Parts of the taskbar.", ["ShellHost"] = "Parts of the taskbar.", ["TextInputHost"] = "Typing and emoji.", ["ctfmon"] = "Typing and languages.",
        ["RuntimeBroker"] = "Checks what store apps may do.", ["ApplicationFrameHost"] = "Windows of store apps.", ["backgroundTaskHost"] = "Tasks of store apps.", ["dllhost"] = "Runs small helpers.", ["WmiPrvSE"] = "Tells programs about the PC.", ["WUDFHost"] = "Runs drivers.", ["dasHost"] = "Finds devices.", ["spoolsv"] = "Printing.", ["smartscreen"] = "Checks downloads.", ["TiWorker"] = "Installs updates.", ["TrustedInstaller"] = "Installs updates.", ["MoUsoCoreWorker"] = "Looks for updates."
    };
    static readonly Dictionary<string, string> Called = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dwm"] = Desktop, ["audiodg"] = "Windows Audio", ["svchost"] = "Windows Services", ["System"] = "Windows System", ["MsMpEng"] = "Microsoft Defender", ["MpDefenderCoreService"] = "Defender Service", ["NisSrv"] = "Defender Network", ["SecurityHealthService"] = "Windows Security", ["Registry"] = "Windows Registry", ["Secure System"] = "Secure System", ["LsaIso"] = "Sign-In Vault", ["lsass"] = "Windows Sign-In",
        ["csrss"] = "Windows Core", ["smss"] = "Windows Start", ["wininit"] = "Windows Start", ["winlogon"] = "Windows Sign-In", ["services"] = "Service Manager", ["fontdrvhost"] = "Windows Fonts", ["sihost"] = "Windows Shell", ["taskhostw"] = "Windows Tasks", ["conhost"] = "Console Windows", ["SearchIndexer"] = "Windows Search", ["SearchProtocolHost"] = "Windows Search", ["SearchFilterHost"] = "Windows Search", ["SearchHost"] = "Search Window",
        ["StartMenuExperienceHost"] = "Start Menu", ["ShellExperienceHost"] = "Windows Shell", ["ShellHost"] = "Windows Shell", ["TextInputHost"] = "Text Input", ["ctfmon"] = "Text Input", ["RuntimeBroker"] = "App Permissions", ["ApplicationFrameHost"] = "App Windows", ["backgroundTaskHost"] = "Background Tasks", ["dllhost"] = "Windows Helper", ["WmiPrvSE"] = "PC Information", ["WUDFHost"] = "Driver Host", ["dasHost"] = "Device Finder",
        ["spoolsv"] = "Printing", ["smartscreen"] = "SmartScreen", ["TiWorker"] = "Windows Update", ["TrustedInstaller"] = "Windows Update", ["MoUsoCoreWorker"] = "Windows Update"
    };
    /// A name for people, for every part. Pointing at it shows the file.
    public static string? Name(string name) => Called.GetValueOrDefault(name);
    public static bool IsPart(string name) => Short.ContainsKey(name);
    public static string? Few(string name) => Short.GetValueOrDefault(name);
    public const string WindowsHelp = "Parts of Windows that run in the background. You usually don't need to do anything about them. Click to see them.";

    /// The parts that Windows makes itself, without a file. A program can take their name, but never without ".exe" and never as a child of the core.
    static readonly HashSet<string> Fileless = new(StringComparer.OrdinalIgnoreCase) { "System", "Registry", "Secure System", "Memory Compression", "MemCompression" };
    /// Whether a process really is the part of Windows it is named after: made by the core, or from a folder that only Windows and administrators can write to. An unknown place counts as real, so a refused answer accuses nobody.
    public static bool Real(string name, bool exe, long id, long parent, Func<string?> place)
    {
        if (Fileless.Contains(name)) return !exe && (id == 4 || parent is 4 or 0);
        if (!IsPart(name) || place() is not { Length: > 0 } f) return true;
        int at = f.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase) ? f.IndexOf('\\', 8) : f.Length > 2 && f[1] == ':' ? 2 : -1; // \Device\HarddiskVolume3\Windows\System32\svchost.exe
        return at < 0 || Homes.Any(h => f.AsSpan(at).StartsWith(h, StringComparison.OrdinalIgnoreCase));
    }
    static readonly string[] Homes = new[] { (Environment.SpecialFolder.Windows, @"\"), (Environment.SpecialFolder.ProgramFiles, @"\Windows Defender\"), (Environment.SpecialFolder.CommonApplicationData, @"\Microsoft\Windows Defender\") }.Select(h => (Of: Environment.GetFolderPath(h.Item1), h.Item2)).Where(h => h.Of.Length > 2).Select(h => h.Of[2..] + h.Item2).ToArray();

    /// From where a part of Windows is unusually busy: share of the processor or of the graphics card in %, or GB of its own. A judgment: on a strong PC all of Windows together took about 2% of the processor, on a weak laptop drawing the desktop took 18% of its graphics.
    public static double High(string by) => by switch { "CPU" => 10, "GPU" => 30, _ => 1.5 };
    public static string? Cause(string name) => name.ToLowerInvariant() switch
    {
        "dwm" => "Unusually busy now. Often a fast or second monitor, video, moving windows or a moving wallpaper.", "audiodg" => "Unusually busy now. Often sound effects or noise removal, which you can switch off in the sound settings.", "system" => "Unusually busy now. Often a driver, or copying large files.",
        "svchost" => "Unusually busy now. Often Windows is updating or looking after itself.", "msmpeng" => "Unusually busy now. Often a scan, which ends by itself.", "searchindexer" => "Unusually busy now. It is reading new files, which ends by itself.", "tiworker" or "trustedinstaller" => "Unusually busy now. An update is being installed.", _ => null
    };

    /// Line drawings on 24 by 24, one for what each part does. Change them here.
    static readonly Dictionary<string, string> Drawings = new()
    {
        ["screen"] = "M5,4H19A2,2 0 0 1 21,6V14A2,2 0 0 1 19,16H5A2,2 0 0 1 3,14V6A2,2 0 0 1 5,4Z M12,16V20 M8,20H16", ["sound"] = "M4,10V14H8L12,18V6L8,10Z M16.5,9A4,4 0 0 1 16.5,15 M19,6.5A8,8 0 0 1 19,17.5",
        ["chip"] = "M8,6H16A2,2 0 0 1 18,8V16A2,2 0 0 1 16,18H8A2,2 0 0 1 6,16V8A2,2 0 0 1 8,6Z M9,3V6 M15,3V6 M9,18V21 M15,18V21 M3,9H6 M3,15H6 M18,9H21 M18,15H21", ["pack"] = "M4,12H20 M12,3V9 M9,6.5L12,9L15,6.5 M12,21V15 M9,17.5L12,15L15,17.5",
        ["gear"] = "M12,9A3,3 0 1 1 12,15A3,3 0 1 1 12,9Z M12,5.5A6.5,6.5 0 1 1 12,18.5A6.5,6.5 0 1 1 12,5.5Z M12,2.5V5.5 M12,18.5V21.5 M2.5,12H5.5 M18.5,12H21.5 M5.3,5.3L7.4,7.4 M16.6,16.6L18.7,18.7 M18.7,5.3L16.6,7.4 M7.4,16.6L5.3,18.7", ["shield"] = "M12,3L19,5.5V11C19,15.5 16,19 12,21C8,19 5,15.5 5,11V5.5Z M9,12L11.2,14.2L15.2,9.8",
        ["rest"] = "M5.5,11.5A0.5,0.5 0 1 1 5.5,12.5A0.5,0.5 0 1 1 5.5,11.5Z M12,11.5A0.5,0.5 0 1 1 12,12.5A0.5,0.5 0 1 1 12,11.5Z M18.5,11.5A0.5,0.5 0 1 1 18.5,12.5A0.5,0.5 0 1 1 18.5,11.5Z",
        [Row] = "M6,4H18A2,2 0 0 1 20,6V18A2,2 0 0 1 18,20H6A2,2 0 0 1 4,18V6A2,2 0 0 1 6,4Z M4,9H20"
    };
    public const string Row = "window";
    public static string Glyph(string name) => IsPacked(name) ? "pack" : name.ToLowerInvariant() switch { "dwm" => "screen", "audiodg" => "sound", "system" => "chip", "svchost" or "services" => "gear", "msmpeng" or "mpdefendercoreservice" or "nissrv" or "securityhealthservice" or "smartscreen" => "shield", _ => Row };
    public static string Drawing(string glyph) => Drawings[glyph];
    public static bool Signed(string name) => IsPacked(name) || IsPart(name);

    public const string RestHelp = "What is left of the RAM in use: smaller apps, Windows itself, drivers, and memory that programs share.";
    /// What is left of the RAM in use after the rows above, so that the numbers as shown add up. The rounding of all rows ends up in it, at most 0.05 GB for each.
    /// Null when nothing is left, or when the rows make more than there is, so a reading is off.
    public static double? Rest(double? used, IEnumerable<double> rows)
    {
        if (used is not { } all) return null; var l = rows.ToList(); decimal Seen(double v) => Math.Round((decimal)v, 1, MidpointRounding.AwayFromZero);
        decimal left = Seen(all) - l.Sum(Seen); return all - l.Sum() < 0.05 || left < 0.1m ? null : (double)left;
    }

    /// The name in the lists of processes: the program's own, except where that says too little.
    public static string Title(string name) => IsPacked(name) ? Packed : name;
    /// Whether a search finds it: by its own name, by the one shown, or by the one DataHUD used before.
    public static bool Named(string name, string find) => name.Contains(find, StringComparison.OrdinalIgnoreCase) || IsPacked(name) && (Packed.Contains(find, StringComparison.OrdinalIgnoreCase) || "Compressed Memory".Contains(find, StringComparison.OrdinalIgnoreCase)) || find.Length > 2 && Known.TryGetValue(name, out var other) && other.Contains(find, StringComparison.OrdinalIgnoreCase);

    static readonly Dictionary<string, string> Lines = new(StringComparer.OrdinalIgnoreCase)
    {
        ["svchost"] = "Runs many of Windows' background services, such as sound and updates. Dozens at once are normal.", ["System"] = "The core of Windows and its drivers. If it stays busy for a long time, a driver may be the reason.",
        ["dwm"] = "Draws your desktop, windows and effects on the screen, so it's always running. Its full name is Desktop Window Manager. It works harder with several or fast monitors, video and moving windows. You can't close it.", ["Registry"] = "Keeps Windows' settings in RAM, so they can be looked up quickly.", ["Secure System"] = "A protected part of Windows that other programs can't look into.",
        ["MsMpEng"] = "The virus protection that comes with Windows. It gets busy while it scans.", ["explorer"] = "The taskbar and the windows that show your folders.", ["csrss"] = "A part that Windows can't run without. More than one is normal.", ["audiodg"] = "Mixes the sound of your apps. Sound effects and noise removal run in it too, and some of those use the graphics card.",
        ["lsass"] = "Checks sign-ins for Windows.", ["LsaIso"] = "Keeps sign-in details apart from everything else.", ["services"] = "Starts and stops Windows' services.", ["smss"] = "Gets Windows going when the PC starts.", ["wininit"] = "Gets Windows going when the PC starts.", ["winlogon"] = "Takes care of signing in and out.",
        ["fontdrvhost"] = "Handles fonts for Windows.", ["sihost"] = "Looks after parts of the desktop, such as the Start menu.", ["taskhostw"] = "Runs small tasks of Windows in the background.", ["conhost"] = "Goes with command-line programs, one for each. Many are normal while such programs run."
    };
    /// A line for pointing at the row, or null for ordinary programs.
    public static string? Help(string name) => IsPacked(name) ? PackedHelp : Lines.GetValueOrDefault(name);

    /// Pointing at a name on the Apps tab: the file, how many run, and what it is. Some parts of Windows have no file.
    public static string About(string name, int count) => (name.EndsWith(".exe") ? $"{name}, {count} running" : name is "System" or "Registry" or "Secure System" ? "Part of Windows" : $"{name}.exe, {count} running") + ((Help(name) ?? (name.EndsWith(".exe") ? "Has the name of a part of Windows, but isn't in the folder of Windows." : null)) is { } h ? "\n" + h : "");
}

/// Brings an unusually busy part of Windows up among the apps, and back when it is quiet again. Both take a while, so rows don't jump back and forth.
public sealed class Calm
{
    public const double Wait = 10; readonly Dictionary<string, (bool Up, double Since)> _of = new();
    /// Asked every second with the time in seconds. "Since" is when it began to look like the other state.
    public bool Up(string name, double value, double high, double now)
    {
        var (up, since) = _of.GetValueOrDefault(name, (false, double.NaN)); bool other = up ? value < high * 0.7 : value >= high;
        if (!other) since = double.NaN; else if (double.IsNaN(since)) since = now; else if (now - since >= Wait) { up = !up; since = double.NaN; }
        _of[name] = (up, since); return up;
    }
}
