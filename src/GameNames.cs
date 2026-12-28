using System;
using System.Collections.Generic;

namespace DataHUD;

/// Windows and ordinary apps draw frames too. These are the ones that are no game.
public static class GameNames
{
    public static bool IsGame(string app) => !NotGames.Contains(app);
    internal static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    { "", "explorer", "chrome", "msedge", "firefox", "brave", "opera", "discord", "claude", "code", "steam", "steamwebhelper",
      "DataHUD", "HWiNFO64", "FanControl", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "WindowsTerminal", "powershell", "LockApp", "vlc",
      "obs64", "Spotify", "mpv", "mpc-hc64", "vivaldi", "librewolf", "zen", "Taskmgr", "SystemSettings", "ApplicationFrameHost", "Photos", "DataHUD Setup",
      "SnippingTool", "ScreenClippingHost", "ScreenSketch", "TextInputHost", "Notepad", "mspaint", "CalculatorApp", "winword", "excel", "powerpnt", "outlook", "olk", "ms-teams", "slack",
      // Nothing in front, and parts of Windows
      "Idle", "System", "dwm", "csrss", "Widgets", "WidgetBoard", "PhoneExperienceHost", "GameBar", "GameBarFTServer", "XboxPcApp", "msedgewebview2", "PickerHost", "WWAHost",
      // Code, and work that keeps the graphics card busy
      "python", "pythonw", "py", "node", "deno", "bun", "cmd", "conhost", "OpenConsole", "pwsh", "wezterm-gui", "alacritty", "Cursor", "Windsurf", "Zed", "devenv", "rider64", "pycharm64", "idea64", "webstorm64", "clion64", "goland64",
      "studio64", "sublime_text", "notepad++", "ollama", "ollama app", "LM Studio", "blender", "ffmpeg", "HandBrake", "Resolve", "Photoshop", "AfterFX", "Adobe Premiere Pro", "CapCut", "PBIDesktop", "Ssms", "DataHUD Lite",
      // Launchers, overlays and chat
      "EpicGamesLauncher", "JagexLauncher", "Overwolf", "CurseForge", "MinecraftLauncher", "itch", "Playnite.DesktopApp", "Battle.net", "RiotClientServices", "RiotClientUx", "Riot Client", "LeagueClient", "LeagueClientUx", "LeagueClientUxRender", "EADesktop", "GalaxyClient", "UbisoftConnect", "upc", "NVIDIA App", "NVIDIA Overlay", "RadeonSoftware", "MSIAfterburner", "RTSS", "WhatsApp", "WhatsApp.Root", "Telegram", "Zoom", "Signal",
      "wallpaper32", "wallpaper64", "Lively", "Rainmeter" };
}
