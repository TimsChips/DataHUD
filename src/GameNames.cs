using System;
using System.Collections.Generic;
using System.Linq;

namespace DataHUD;

/// Windows and ordinary apps draw frames too. These are the ones that are no game.
public static class GameNames
{
    public static bool IsGame(string app) => !NotGames.Contains(app) && !Browsers.Value.Contains(app);
    /// The browsers Windows knows on this PC: a page can draw and fill the screen like a game, and there are too many of them for a list.
    static readonly Lazy<HashSet<string>> Browsers = new(() =>
    {
        var l = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
            try
            {
                using var all = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
                foreach (var one in all?.GetSubKeyNames() ?? new string[0]) { using var k = all!.OpenSubKey(one + @"\shell\open\command"); if (ProgramIn(k?.GetValue(null) as string) is { Length: > 0 } name) l.Add(name); }
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return l;
    });
    /// The program in a command line such as "C:\a b\chrome.exe" --new, without its folder and ending.
    internal static string ProgramIn(string? command)
    {
        if (command == null) return ""; int end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (end < 0) return "";
        return command.Substring(0, end).Trim('"', ' ').Split('\\', '/').Last();
    }
    internal static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    { "", "explorer", "chrome", "msedge", "firefox", "brave", "opera", "discord", "claude", "code", "steam", "steamwebhelper",
      "DataHUD", "HWiNFO64", "FanControl", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "WindowsTerminal", "powershell", "LockApp", "vlc",
      "obs64", "Spotify", "mpv", "mpc-hc64", "vivaldi", "librewolf", "zen", "Taskmgr", "SystemSettings", "ApplicationFrameHost", "Photos", "DataHUD Setup",
      "SnippingTool", "ScreenClippingHost", "ScreenSketch", "TextInputHost", "Notepad", "mspaint", "CalculatorApp", "winword", "excel", "powerpnt", "outlook", "olk", "ms-teams", "slack",
      "iexplore", "Arc", "Dia", "Comet", "DuckDuckGo", "waterfox", "floorp", "chromium", "thorium", "palemoon", "seamonkey", "maxthon", "browser",
      // Nothing in front, and parts of Windows
      "Idle", "System", "dwm", "csrss", "Widgets", "WidgetBoard", "PhoneExperienceHost", "GameBar", "GameBarFTServer", "XboxPcApp", "msedgewebview2", "PickerHost", "WWAHost",
      // Code, and work that keeps the graphics card busy
      "python", "pythonw", "py", "node", "deno", "bun", "cmd", "conhost", "OpenConsole", "pwsh", "wezterm-gui", "alacritty", "Cursor", "Windsurf", "Zed", "devenv", "rider64", "pycharm64", "idea64", "webstorm64", "clion64", "goland64",
      "studio64", "sublime_text", "notepad++", "ollama", "ollama app", "LM Studio", "blender", "ffmpeg", "HandBrake", "Resolve", "Photoshop", "AfterFX", "Adobe Premiere Pro", "CapCut", "PBIDesktop", "Ssms", "DataHUD Lite",
      // Launchers, overlays and chat
      "EpicGamesLauncher", "JagexLauncher", "Overwolf", "CurseForge", "MinecraftLauncher", "itch", "Playnite.DesktopApp", "Battle.net", "RiotClientServices", "RiotClientUx", "Riot Client", "LeagueClient", "LeagueClientUx", "LeagueClientUxRender", "EADesktop", "GalaxyClient", "UbisoftConnect", "upc", "NVIDIA App", "NVIDIA Overlay", "RadeonSoftware", "MSIAfterburner", "RTSS", "WhatsApp", "WhatsApp.Root", "Telegram", "Zoom", "Signal",
      "wallpaper32", "wallpaper64", "Lively", "Rainmeter" };
}
