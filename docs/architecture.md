# How DataHUD Works

## Data Flow

```mermaid
flowchart TD
  H[HWiNFO64<br>shared memory] --> A
  N[NVIDIA driver<br>NVML] --> A
  W[Windows<br>counters, WMI, registry] --> A
  A[DataHUD] --> S[Taskbar strip and panel]
  A --> D[Documents\DataHUD<br>settings, game history, errors]
  L[Game log<br>server address] --> A
  A <--> P[1.1.1.1, router, game server<br>ping]
  A <--> G[GitHub<br>newest DataHUD]
  A <--> M[winget<br>newest HWiNFO64]
```

No readings, game history or settings leave the PC. The last hour of readings is kept in memory for the charts and is gone when DataHUD closes.

## Updates

1. DataHUD reads the latest release from GitHub at start and once a day.
2. It accepts only `DataHUD-Setup.zip` from this repository, and only with a SHA-256 fingerprint.
3. Nothing is downloaded until the user chooses Update.
4. A download that doesn't match its fingerprint is deleted.
5. The new version closes the old one, replaces it and opens. If that fails, the old one opens again.

The fingerprint comes from GitHub too, so it doesn't protect against someone taking over the account.

## Where Things Are

| File | What it does |
| --- | --- |
| `Sensors.cs` | Reads HWiNFO64, NVIDIA and Windows |
| `Logic.cs` | Heat, bottleneck, version and sorting rules |
| `Strip.cs`, `Strips.cs` | The strips of numbers and where they sit |
| `Panel.cs` and the tab files | The panel |
| `Views.cs`, `Traces.cs` | Glance, Look and Inspect, and the larger charts of Inspect |
| `Inspect.cs` | The nine tabs of Inspect |
| `Deep.cs`, `WindowsFacts.cs` | The extra readings Inspect needs. They are read only while it is open |
| `GameServer.cs`, `GameLog.cs` | Finds the server a game is connected to, from Windows or the game's own log, and pings it |
| `LiveList.cs` | Lists that sort and scroll |
| `Links.cs` | Shortcuts to Windows' own settings |
| `Switch.cs` | The change between Glance, Look and Inspect |
| `OwnWindow.cs` | Windows of their own: opening, moving, lining up and remembering them |
| `Degrees.cs` | Celsius or Fahrenheit. Everything is measured and saved in Celsius; only what is shown or typed changes |
| `Traffic.cs` | What each app sent and received, as Windows counts it for its Data Usage page |
| `Menu.cs` | The look of the right-click menu |
| `GameWatch.cs` | When a game starts and ends, for windows that open only in games |
| `PingPlace.cs` | Asks 1.1.1.1 which city it answers from |
| `Sections.cs` | Cards, Theme and Taskbar, the three parts of editing |
| `Since.cs` | Lowest, average and highest since Reset Readings |
| `Reach.cs` | How far back the charts go, up to an hour |
| `Theme.cs`, `Scene.cs` | The themes, and what moves behind the cards |
| `SessionLog.cs` | Notices games and saves their numbers, unless Save Game History is off |
| `Updates.cs`, `SelfUpdate.cs` | Updates of HWiNFO64 and DataHUD |
| `Installer.cs`, `SetupWindow.cs` | Install, uninstall and HWiNFO64 setup |
| `Rescue.cs` | Reopens after a crash, up to three times in ten minutes |

## Known Gaps

- The app isn't signed, so Windows warns when it is first opened.
- Crashes inside native Windows or driver code aren't caught.
- Intel processors and AMD cards were simulated, not tried on a real PC.
- Several NVIDIA cards were only simulated. The one with the most memory is shown.
- Traffic per app comes about a minute late, because Windows counts it that way.
- The game server is found only for games that use TCP or name the server in their log. Windows doesn't keep the address for UDP, which most shooters use. For those DataHUD shows no game ping, because the connections it can see lead to login, lobby or chat servers.
- The free HWiNFO64 stops sharing readings after 12 hours, until it is restarted.
