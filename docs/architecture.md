# How DataHUD Works

## Data Flow

```mermaid
flowchart TD
  C[Processor<br>through PawnIO] -.-> B[DataHUD Sensors, optional<br>service]
  F[Frames<br>PresentMon] -.-> B
  B -.->|read-only<br>shared memory| A
  H[HWiNFO64<br>shared memory] --> A
  N[NVIDIA driver<br>NVML] --> A
  W[Windows<br>counters, WMI, registry] --> A
  A[DataHUD] --> S[Taskbar strip and panel]
  A --> D[Documents\DataHUD<br>settings, game history, errors]
  L[Game log<br>server address] --> A
  A <--> P[1.1.1.1, router, game server<br>ping]
  A <--> G[GitHub<br>newest DataHUD]
  A <-.-> M[winget<br>newest HWiNFO64, if used]
```

No readings, game history or settings leave the PC. The last hour of readings is kept in memory for the charts. On closing it is written to `recent.json.gz` in the DataHUD folder, without any server or city, so the charts carry on after an update or a quick restart. The next start deletes that file, and uses it only when it is less than ten minutes old.

## Updates

1. DataHUD reads the latest release from GitHub at start and once a day.
2. It accepts only `DataHUD-Setup.zip` from this repository, and only with a SHA-256 fingerprint.
3. Nothing is downloaded until the user chooses Update. From 1.0.6 on, the release must also carry a signature (`DataHUD-Setup.zip.sig`, ECDSA P-256) over its version and SHA-256. The public key is in `SelfUpdate.cs`; the private one is not on GitHub.
4. A download that doesn't match its fingerprint is deleted.
5. The new version closes the old one, replaces it and opens. If that fails, the old one opens again.

The fingerprint comes from GitHub too, so it doesn't protect against someone taking over the account. The signature does: without the maker's private key, a changed release is refused.

## DataHUD Sensors

Optional and in testing. HWiNFO64 is the usual source. Reading the processor needs administrator rights, and DataHUD should not have them. So a small Windows service does it and hands out numbers, nothing else.

- **What it reads.** Temperature four times a second and power once, through the signed modules of PawnIO: AMD Ryzen from family 17h to 1Ah, and Intel Core. The rules follow Linux's `k10temp` and `coretemp`. An unknown processor gives nothing, never a guess.
- **FPS.** PresentMon lists every frame. The service adds them up per quarter of a second and program. DataHUD picks the game in front, or the game that runs beside a browser or chat.
- **How it hands them over.** A sheet of shared memory that only the service can write to. DataHUD uses it only when Windows itself owns it. Readings older than five seconds count as none.
- **When it runs.** DataHUD starts it. It stops a minute after the last DataHUD has closed.
- **Without it** DataHUD uses HWiNFO64 if that runs, and leaves the readings blank otherwise. With both, DataHUD Sensors comes first and HWiNFO64 adds the rest, except after a sensor test: then HWiNFO64 stays first until Work without HWiNFO64 is chosen.
- **The sensor test** (`SensorTest.cs`) compares both for ten minutes in memory and shows the result. It is copied only on a click, and never sent.
- **Installing.** `SensorSetup.cs` checks the signature and the fingerprint, asks Windows for permission, and puts it in Program Files. Uninstalling DataHUD offers to remove it.

## DataHUD Lite

Lite is a program of its own in `lite/`. It shares the rules (`Logic.cs`), the taskbar measuring (`Bars.cs`), the HWiNFO64 setup and the graphics card reading (`Gpu.cs`) with the full version, so a fix there reaches both.

- **Small because of what it doesn't bring.** It runs on the .NET Framework 4.8 that is part of Windows and draws with Windows' own GDI+. Nothing is downloaded besides the program itself.
- **Graphics card.** It asks Windows, the way Task Manager does: temperature and clock from the graphics kernel (`D3DKMTQueryAdapterInfo`), load and memory from the performance counters. That works for every maker without a maker's library. NVIDIA's own library gave the same numbers, but took about 17 MB of memory. The full version uses the same way for AMD and Intel cards while HWiNFO64 is closed.
- **CPU temperature and FPS** come from DataHUD Sensors, or from HWiNFO64 when that is open. Without either, Lite leaves them out instead of showing blanks.
- **Updates** work like the full version's, with `DataHUD-Lite.zip`. Its signature is made over the words "DataHUD Lite", the version and the SHA-256, so neither program can be passed off as the other.
- **One at a time.** Installing either version removes the other but leaves its settings (`OtherOne.cs`). Switch in either menu downloads the other one, checks its signature and lets it take over (`--switch`). The one that leaves is kept in the folder `Other Version` of the one that stays, and is used next time unless a newer one is out. An update of the full one turns Lite off. Lite closes when the full one opens, and doesn't start with Windows when that one does.

## Where Things Are

| File | What it does |
| --- | --- |
| `Sensors.cs` | Reads NVIDIA, Windows and, if it runs, HWiNFO64 |
| `sensors/` | DataHUD Sensors: `core/` reads and counts, `service/` is the Windows service, `tests/` checks both sides |
| `OwnSensors.cs`, `SensorSetup.cs` | Takes the readings of DataHUD Sensors; installs, updates and removes it. Shared with Lite |
| `SensorTest.cs` | The comparison of DataHUD Sensors with HWiNFO64 |
| `DriveHeat.cs`, `OwnMore.cs`, `OwnRaw.cs` | Drive temperatures, more of NVIDIA, and All Data without HWiNFO64 |
| `GameLook.cs` | The color wheel for the numbers over full-screen games |
| `Logic.cs` | Heat, bottleneck, version and sorting rules |
| `Gpu.cs` | Graphics cards of every maker, read through Windows. Shared with Lite |
| `Strip.cs`, `Strips.cs` | The strips of numbers |
| `StripLook.cs` | The four taskbar styles and their spacing |
| `Bars.cs` | Where taskbars, app buttons, the weather and the clock are. Shared with Lite |
| `Panel.cs` and the tab files | The panel |
| `Views.cs`, `Traces.cs` | Glance, Look and Inspect, and the larger charts of Inspect |
| `ViewWay.cs` | Scroll or Tabs: the two buttons, and how the one set of cards moves between the page and the tabs |
| `Scroll.cs`, `ScrollTitles.cs`, `Tiles.cs` | The one page: its sections, which are only drawn while they are on screen, the titles and the switches |
| `PageCards.cs`, `PageSays.cs`, `DeepPage.cs` | The cards and sentences only the page has, and the page of Inspect |
| `Inspect.cs` | The cards of Inspect, and its ten tabs in windows of their own and for people who choose Tabs |
| `Deep.cs`, `WindowsFacts.cs` | The extra readings Inspect needs. They are read only while it is open |
| `GameServer.cs`, `GameLog.cs` | Finds the server a game is connected to, from Windows or the game's own log, and pings it |
| `LiveList.cs` | Lists that sort and scroll |
| `AppTree.cs` | Which app a process belongs to, and the rows of Processes: apps, their programs, single processes |
| `Chips.cs` | Which graphics chip a counter is about, on PCs with two |
| `WindowsParts.cs` | The parts of Windows in the lists of apps: names, a line about each, line icons, and when one is unusually busy |
| `Icons.cs` | Small pictures of programs, read in the background and let go after the panel closes, and the saved copies for games in `game icons` |
| `Links.cs` | Shortcuts to Windows' own settings |
| `Switch.cs` | The change between Glance, Look and Inspect |
| `OwnWindow.cs` | Windows of their own: opening, moving, lining up and remembering them |
| `Widget.cs`, `WidgetBox.cs` | A widget: a small window with one or a few readings. Placing, the X and its options |
| `Widgets.cs`, `WidgetSets.cs` | The open widgets, the sets to choose from, and the set a game has for itself |
| `Gauges.cs` | The readings and apps a widget can follow, with the words, limits and colors the panel has for them |
| `Figure.cs`, `Dial.cs`, `Figures.cs` | Draw the shapes: what they have in common, the round one, and the other five |
| `Degrees.cs` | Celsius or Fahrenheit. Everything is measured and saved in Celsius; only what is shown or typed changes |
| `Traffic.cs` | What each app sent and received, as Windows counts it for its Data Usage page |
| `Menu.cs` | The look of the right-click menu |
| `Glow.cs` | Fades the light on a menu line in and out. Shared with Lite |
| `Steer.cs` | Keeps a submenu open while the mouse is on its way to it. Shared with Lite |
| `GameWatch.cs` | When a game starts and ends, for windows that open only in games |
| `Stutters.cs` | Counts short hitches in a game and what went with them; what is just as common while the game runs smoothly doesn't count |
| `NearPing.cs` | The ping to a Photon server that doesn't answer pings: measured at the last router before it, after three short connections say how far away the server is |
| `PingPlace.cs` | Asks 1.1.1.1 which city it answers from |
| `Choices.cs` | Every row of Settings as data: names, explanations, search words and what each one saves |
| `SettingsPage.cs` | Draws the Settings page, made when it opens and dropped when it closes |
| `TrayMenu.cs` | The right-click menu, and what each row of Settings does in the running app |
| `Tour.cs` | The quick tour and its demo of a warning |
| `Since.cs` | Lowest, average and highest since Reset Readings |
| `Reach.cs` | How far back the charts go, up to an hour |
| `Theme.cs`, `Scene.cs` | The themes, and what moves behind the cards |
| `Steady.cs` | Keeps a theme change from ending DataHUD, because of a fault in WPF |
| `WarnColors.cs`, `Sign.cs` | The warning colors, also for color-blind people, and the shape of each warning. The colors are shared with Lite |
| `HeavyApps.cs` | Notices other programs that keep the CPU or graphics card busy, saves them to `heavy apps.jsonl`, and shows them on Sessions |
| `SessionLog.cs` | Notices games and saves their numbers, unless Save Game History is off |
| `Updates.cs`, `SelfUpdate.cs` | Updates of HWiNFO64 and DataHUD |
| `Installer.cs`, `SetupWindow.cs` | Install and uninstall |
| `Hwinfo.cs`, `HwinfoSetup.cs` | Finds, installs and sets up HWiNFO64. Shared with Lite |
| `OtherOne.cs` | Finds, turns off or removes the other version. Shared with Lite |
| `GameNames.cs` | Programs that draw frames but are no games. Shared with Lite |
| `Carry.cs` | Keeps charts and peaks across an update or a quick restart |
| `GameList.cs` | Manage Games: which games are saved, and deleting them |
| `Plays.cs` | The details of a saved game, and Your Games |
| `Boot.cs` | Developer check: times the steps of a start (`--timing`) |
| `GamePings.cs` | What waits to be sent, for people who said yes, and when it goes |
| `Share.cs` | What is in a shared report, the question, and sending it |
| `Titles.cs` | The games a report may name |
| `Handover.cs` | Lets a new copy wait until the old one has saved |
| `Bios.cs` | Last BIOS time, and what is usual on this PC |
| `Normal.cs` | Compares a saved game with the earlier ones of the same game |
| `ThisPc.cs` | The part names a saved game keeps, and facts about the parts |
| `Memory.cs`, `Signal.cs` | Keep DataHUD small while its panel is closed |
| `Power.cs` | Notices when a laptop runs on battery |
| `Settings.cs` | What is saved in `settings.json` |
| `Fun.cs`, `FunBox.cs` | Fun, which is off until someone turns it on |
| `Critters.cs`, `Romp.cs`, `Gags.cs` | The animals and their acts, how they get around the panel and to the taskbar, and the shenanigans |
| `Rescue.cs` | Reopens after a crash, up to three times in ten minutes |
| `lite/` | DataHUD Lite |

## Known Gaps

- The app isn't signed, so Windows warns when it is first opened.
- Crashes inside native Windows or driver code aren't caught.
- DataHUD Sensors was tried on an AMD Ryzen 9800X3D and, for ten minutes each, on three Intel PCs: a Core i7-13700KF matched in temperature and power, a Core i7-10700K and a Core i7-12700H also in FPS. Intel graphics and separate AMD cards were not tried on a real PC. The AMD graphics built into a processor were.
- Some graphics, mostly older or built-in ones, don't tell Windows their temperature. Lite then shows it only with HWiNFO64.
- Several NVIDIA cards were only simulated. The one with the most memory is shown.
- Traffic per app comes about a minute late, because Windows counts it that way.
- The game server is found only for games that use TCP, name the server in their log, or, on Windows 11, tie their UDP connection to one server, as Photon games such as PEAK can. For other UDP games, which most shooters are, Windows doesn't keep the address. For those DataHUD shows no game ping, because the connections it can see lead to login, lobby or chat servers.
- DataHUD Sensors doesn't read case fans, voltages, the motherboard, RAM temperature or the hot spot of RTX 50 cards.
- Sleep and waking up were only simulated.
- The free HWiNFO64 stops sharing readings after 12 hours, until it is restarted.
