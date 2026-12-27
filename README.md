# DataHUD

Your PC's temperatures, frame rate and bottlenecks, always in view on the Windows taskbar.

![The strip of numbers on a dark and on a light taskbar](docs/images/strip.png)

A slim strip shows CPU and GPU temperature and load, RAM, FPS and ping. In a game, the ping is the one to the game's own server. Click it for a panel that shows what is hot, what is holding the PC back and how your last game ran.

## Install

### [⬇ Download DataHUD](https://github.com/TimsChips/DataHUD/releases/latest/download/DataHUD-Setup.zip)

1. Right-click **DataHUD-Setup.zip**, the file you just downloaded, and choose **Extract All**.
2. Open **DataHUD Setup** in the new folder and choose **Install**.
3. If you don't have HWiNFO64 yet, choose **Install HWiNFO64** on the next page, and Yes when Windows asks for permission.

The link always gets the newest version straight from this project's [releases](https://github.com/TimsChips/DataHUD/releases/latest), where you can also read what's new.

*Only want the numbers, with no panel, tabs or game history? There is a smaller, separate version: [DataHUD Lite](#two-versions).*

### Windows Will Probably Warn You Once

When you open DataHUD Setup or DataHUD Lite, a blue box may say **Windows protected your PC**. That is expected. Windows shows it for apps it doesn't know yet. DataHUD is made by one person, isn't signed, and few people have downloaded it. The box doesn't mean Windows found a virus.

If you downloaded it from this page and want to go on, choose **More info**, then **Run anyway**:

![Drawing of the Windows warning in two steps: choose More info, then Run anyway](docs/images/warning.png)

*This is a drawing. Yours may look a little different.* You should see it only when you first install; updates come through DataHUD itself.

**If your antivirus says it found a threat,** that is something else. Leave it blocked, don't turn your antivirus off, and tell the person who sent you DataHUD.

### Good to Know

- **What it installs:** DataHUD, and HWiNFO64 if you choose it. CPU temperature and FPS come from [HWiNFO64](https://www.hwinfo.com/), a separate program with its own license, free for personal use. *Setup offers to install it with Windows' own installer, and does so only when you choose Install HWiNFO64. The link is only there if you want to read what it is.* Setup then turns on its sensor sharing, also if you already have it.
- **Both start with Windows.** HWiNFO64 has to stay running and sits by the clock.
- **HWiNFO64 may warn about an "EC sensor"** on some PCs. Choose Do not monitor this sensor. DataHUD's main numbers don't need it.
- **Updates:** DataHUD offers new versions itself and installs one only when you choose Update. From 1.0.6 on it also refuses an update that isn't signed with its maker's private key.
- **Needs** 64-bit Windows 10 or 11. Lite needs Windows 10 from version 1903 on. Both have been used on Windows 11 with an AMD processor and an NVIDIA card. Lite also read the AMD graphics built into that processor. Other hardware has only been simulated.

## The Dot and the Glow

The dot changes color when something is worth a look. Prefer a clean taskbar? Click the small arrow to hide the numbers behind a soft glow, which changes color too. Rest the mouse on the glow to peek at them.

| | Numbers showing | Numbers hidden |
|---|---|---|
| **All good** | <img src="docs/images/strip-good.png" width="320" alt="Numbers with a green dot"> | <img src="docs/images/strip-good-hidden.png" width="320" alt="A soft white glow instead of the numbers"> |
| **Worth a look** | <img src="docs/images/strip-warn.png" width="320" alt="Numbers with a yellow triangle, CPU at 87 degrees"> | <img src="docs/images/strip-warn-hidden.png" width="320" alt="A soft yellow glow"> |
| **Overheating** | <img src="docs/images/strip-hot.png" width="320" alt="Numbers with a red square, CPU at 96 degrees"> | <img src="docs/images/strip-hot-hidden.png" width="320" alt="A soft red glow"> |

## Two Versions

**DataHUD** is the one most people want: the numbers, the full panel and everything on this page.

**DataHUD Lite** is only the numbers on the taskbar, and one card with the last five minutes when you click them. It is for PCs where every bit of memory counts. Nothing else on this page is in it.

![DataHUD Lite: its card right after installing, with HWiNFO64, and with an overheating CPU, and its numbers on the taskbar](docs/images/lite.png)

| | DataHUD | DataHUD Lite |
|---|---|---|
| **Download** | 61 MB | **0.1 MB** |
| **Memory in use*** | about 80 to 105 MB | **about 20 MB** |
| **CPU and GPU load, RAM, GPU temperature, ping** | Yes | Yes |
| **CPU temperature and FPS** | With HWiNFO64, which Setup offers | With HWiNFO64, only if you want them |
| **Warning colors, hidden glow, light and dark** | Yes | Yes |
| **Themes** | 40 | Light, Dark or Windows Theme |
| **Any taskbar: bottom, top, side, small, self-hiding, several monitors** | Yes | Yes |
| **Updates itself after a click, signed** | Yes | Yes |
| **Game history, heavy apps, game ping, every sensor, apps, Inspect, themes, alerts, extra windows** | Yes | No |

\* Measured side by side on one Windows 11 PC, with the panel closed. That is roughly 75 to 80% less for Lite, counted the way Task Manager does. It varies a little from PC to PC. HWiNFO64 is separate and used about 26 MB there.

To get Lite, download [DataHUD-Lite.zip](https://github.com/TimsChips/DataHUD/releases/latest/download/DataHUD-Lite.zip), extract it, open **DataHUD Lite** and choose Install.

**Switching:** right-click the numbers and choose **Switch to DataHUD Lite** or **Switch to the Full DataHUD**. The first time it downloads the other one, which takes the place of the one you have. Your settings and game history stay, so you can switch back any time. Installing the other one by hand does the same. The program you leave is kept (about 150 MB for the full one), so switching back takes seconds and works without internet. Uninstalling removes both.

## Three Ways to Look

![Glance, Look and Inspect side by side](docs/images/views.png)

- **Glance** shows six numbers in everyday words.
- **Look** has all eight tabs.
- **Inspect** is a wider page with nine tabs of its own, for people who want every detail.

Set the charts to the last 1, 5, 15 or 60 minutes with one click.

## Inspect

![The CPU, Processes and Windows tabs of Inspect](docs/images/inspect.png)

System, CPU, GPU, Memory, Storage, Network, Processes, Windows and All Data show what the PC is really doing. Point at a term to see what it means.

- **Lists** sort by any column. Group by App adds up all processes of an app.
- **Right-click a process** to open its folder or search for its name online.
- **Windows** shows recent errors, which open in Event Viewer with a click, security, startup apps and services that stopped.
- **Small links** open the place in Windows where something can be changed. The right-click menu can hide them.

## What the Tabs in Look Show

![The Heat, Graphs and Sessions tabs](docs/images/tabs.png)

- **Heat** shows how close each part is to too hot. You can change the levels. Choose °C or °F here, on All Data or on Device, and every temperature in DataHUD changes at once.
- **Graphs** puts every chart on one screen.
- **Sessions** lists the FPS and temperatures of every saved game, so you can compare one with the next. Click one for its charts from start to end, what held it back and how it did against the last time. It saves only numbers, on your PC: no video or screenshots. **Manage Games** picks which games are saved, and deletes one game or all of them. **Heavy Apps**, next to Games, does the same for other apps that work your PC hard for a minute or more, such as a script, a build or a browser gone wild: how long, how much CPU, GPU and RAM, and how hot your PC got.

<img src="docs/images/heavy-apps.png" width="420" alt="Heavy Apps on the Sessions tab: Python, MSBuild, Google Chrome and FFmpeg, with length, CPU, GPU, RAM and heat (sample data)">


![The Device and All Data tabs](docs/images/details.png)

- **Device** lists your hardware, drivers and Windows version, without serial numbers.
- **All Data** lists every sensor. Search it, or filter by part and by kind of reading.
- **Reset Readings** starts peaks, charts and averages fresh, for example before a game.

Overview and Gaming are there too.

## Who Is Using the Internet

![The Apps tab, and the Network tab of Inspect](docs/images/network.png)

On Overview, **Apps Using It** opens the Apps tab, where Network Use lists what each app downloaded and uploaded in the last five minutes. The Network tab in Inspect adds the last hour. Windows does the counting and adds to it about once a minute, so a new download takes a moment to show.

## Game Ping

In a game, PING is the trip to the server you are playing on. The rest of the time it is your internet: the trip to 1.1.1.1, a server near you. DataHUD finds it for games that connect the usual way, such as Old School RuneScape, and for games that write it in their own log: Rocket League, Fortnite, Escape from Tarkov, Valheim, Arma Reforger, Path of Exile and Roblox. On Windows 11 it should also find the server of games made with Photon, such as PEAK, which nobody has tried in a real match yet. League of Legends writes down its own ping, so there you see the same number as in the game. Many shooters, such as Valorant and Marvel Rivals, hide theirs. The strip then says how your internet is doing in a word, such as **STABLE** or **SLOW**, and the game itself shows its ping. Slow and late are compared with what is usual on your PC, so a steady 100 ms is stable. If pings get lost or jump around, it says so: **PING LOSS** or **PING SPIKES** under the number, or **DROPS** or **SPIKES** as the word. Point at it to see both pings, which server it is, and whether the trouble starts at your router, your internet or the game.

**Why a game's ping can be missing or different:**

- **The game hides its server.** Most shooters use a kind of connection (UDP) whose address Windows keeps only for administrators, and DataHUD never asks for those rights.
- **The server sits behind a relay.** Some games on Steam send everything through Valve's relays, so players never see the real address.
- **The log is locked.** Marvel Rivals scrambles its log, for example.
- **The server doesn't answer pings.** Valorant's don't, for example. DataHUD then goes back to your internet.
- **The game counts more.** Its number can include its own waiting time, up to a frame or more, so it can be higher than DataHUD's. Tarkov's own number was often 10 to 30 ms higher when we compared.

## Windows of Their Own

![CPU, Graphs and Processes, each in its own window](docs/images/windows.png)

The button with the small arrow, next to the pencil, opens what you see in a window of its own. Open up to eight, for example on a second monitor.

- **Drag** a window anywhere. It lines up with the screen edges and the other windows.
- **Drag its bottom right corner** to make it smaller or bigger.
- **The pin** keeps it in front of other programs.
- **Always Open** windows stay until you close them, and come back in the same place the next time DataHUD starts.
- **Only in Games** windows open by themselves about ten seconds into a game and close when the game does. Put one where you want it, then click Done.

You choose between the two when you open a window, and can change it at the top of the window. **Extra Windows** in the right-click menu lists them all.

## One Monitor

With one monitor, the numbers stay on top of full-screen games, unless you hide them with the arrow. To turn that off, right-click them and choose Taskbar Settings, then **Show over Full-Screen Games**. A few games cover them anyway; borderless full screen in the game's settings helps.

## The Right-Click Menu

![The menu with Extra Windows, Where the Panel Opens, Taskbar Settings and Settings](docs/images/menu.png)

Right-click the numbers, or an empty spot of the panel.

## Make It Yours

![Editing cards, themes and the taskbar numbers](docs/images/editing.png)

Click the pencil to change these:

- **Cards:** move, hide or change them, and add any sensor.
- **Theme:** pick one of 40: 20 colors, 8 that move and a soft pastel for each birthstone. **Cute Faces**, off until you turn it on, adds small faces and gems. Until you do, DataHUD is dark or light like Windows.
- **Text Size:** Large and Extra Large make the panel and the taskbar numbers easier to read.
- **Warning Colors:** three more sets for people who see colors differently: Red-Green Friendly, Blue-Yellow Friendly and High Contrast. The dot also has its own shape for each warning. In Lite they are in the right-click menu.
- **Taskbar:** choose which numbers show, and where. They fit a taskbar at the bottom, top, left or right, or any spot on the screen, and you can drag them to another monitor. With several monitors, **Taskbar Settings** in the right-click menu has a tick for each one, and Hide Everywhere. When the taskbar gets full, the least important numbers step aside until there is room again. **Show App Icon on Taskbar**, in the right-click menu, puts DataHUD next to your other apps, like File Explorer, and there is a desktop shortcut too.
- **Where the panel opens:** in the right corner of the monitor you click on, the left one, or by the numbers. Click the pencil, then Taskbar, or right-click the numbers.
- **Fun:** a hamster that walks up the walls, falls off the ceiling and visits your taskbar numbers, a UFO, and worse. Entirely useless, and off until you turn it on under **Fun** in the right-click menu.

![The Light, Mint, Aurora and Sapphire themes](docs/images/themes.png)

The pictures show a real PC with made-up readings and games.

## Privacy

**DataHUD only reads. It never changes your Windows settings, your files or your other programs.** It writes only its own things: its program folder, its settings and game history in `Documents\DataHUD`, and its entries under Startup Apps and Installed Apps. It sets up, starts or restarts HWiNFO64 only when you click a button for it, or CLICK TO RESTART HWINFO64 on the taskbar.

Your readings and game history stay on your PC. The game history holds each game's name, when you played, FPS, temperatures and the busiest other app. Heavy Apps holds the app's name, when it ran, what it used and the temperatures. You can turn both off or delete them. To find a game's server, DataHUD reads the game's own log and keeps nothing from it but the server's address or the ping. DataHUD pings 1.1.1.1, your router and the server your game is connected to, to measure your connection, and asks 1.1.1.1 which city it answers from. It looks up the name of the game's server through your normal internet name service (DNS). It also asks GitHub and winget for new versions. Both can be turned off in the right-click menu.

DataHUD doesn't touch your games: it doesn't read their memory, add anything to them or press keys. HWiNFO64 supplies FPS and uses a driver of its own. An anti-cheat has the last word, so close both if you want no doubt.

## Build It

You need the .NET 10 SDK. It builds both versions; Lite itself runs on the .NET Framework that is part of Windows.

```powershell
tools\build.ps1
tools\check.ps1
```

[How it works](docs/architecture.md) covers the data flow, connections, updates and known gaps.

Made with [Claude Code](https://claude.com/claude-code).
