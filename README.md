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

*Only want the numbers, with no panel, widgets or game history? There is a smaller, separate version: [DataHUD Lite](#two-versions).*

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
- **Rather not use HWiNFO64?** Setup also offers **Try Without It**, with DataHUD's own sensors. They are new: see [Where the Numbers Come From](#where-the-numbers-come-from).
- **Updates:** DataHUD offers new versions itself and installs one only when you choose Update. From 1.0.6 on it also refuses an update that isn't signed with its maker's private key.
- **Needs** 64-bit Windows 10 or 11. Lite needs Windows 10 from version 1903 on. Both have been used on Windows 11 with an AMD processor and an NVIDIA card. Lite also read the AMD graphics built into that processor. Other hardware has only been simulated.

## Where the Numbers Come From

Windows doesn't share CPU temperature and FPS with ordinary programs. DataHUD takes them from [HWiNFO64](https://www.hwinfo.com/), a separate program that many people trust.

### Help Test DataHUD's Own Sensors

We are testing **DataHUD Sensors**, a small part that reads them without HWiNFO64. If it holds up on enough different PCs, a later version won't need HWiNFO64. Your help counts most if you have an Intel processor.

1. Keep HWiNFO64 running and open the panel. Choose **Start Test**, or right-click the numbers, then Settings, App, and **Test** next to Sensors.
2. Choose Yes when Windows asks for permission. Use your PC as usual for ten minutes, and play a game if you can: FPS is only judged there.
3. You see how close the two are. **Copy Result** copies it, so you can send it to the person who gave you DataHUD or [post it here](https://github.com/TimsChips/DataHUD/issues/new/choose).

**Nothing is sent by itself,** unless you said yes to [sharing](#sharing-results). The result says for each part whether it matches, differs, is too close to call or couldn't be judged. FPS is only judged in a real game. It holds how closely the numbers matched, how many there were, the game's name if FPS was judged, your processor, graphics card, and the versions of Windows and DataHUD. DataHUD goes on using HWiNFO64 afterwards, unless you choose **Work without HWiNFO64**.

### Results So Far

**On the first PC, an AMD Ryzen, CPU temperature was within 1 °C of HWiNFO64 95.8% of the time, and within half a degree 85.4% of the time.** The installed sensors ran next to HWiNFO64 for six hours on December 27, 2026, through games and heavy work. The temperature went blank three times, for one second each.

| Reading | Agree at the same moment | Agree by luck* | Compared |
|---|---|---|---|
| **CPU temperature**, within 0.5 °C | **85.4%** | 14% | 10,687 times |
| **CPU temperature**, within 1 °C | **95.8%** | 25% | 10,687 times |
| **CPU power**, within 5% | **93.0%** | 31% | 10,687 times |
| **FPS**, within 2% | **97.8%** | not measured | 2,097 times |

\* The same test with readings taken ten minutes apart. It shows how often numbers match without meaning anything.

Over the six hours, the average temperature differed by about 0.01 °C and the average power by less than 0.1%.

**Three Intel PCs have taken the ten-minute test, and all match.**

- **Core i7-13700KF: temperature and power matched.** Over 300 comparisons, every average of 30 seconds was within 4 °C and within 15%, and the overall averages were 0.6 °C and 0.2% apart. FPS was not compared, because HWiNFO64 was watching another program. An earlier version of the test, which compared single readings, had said no: only 38% of temperatures were within 2 °C.
- **Core i7-10700K: temperature, power and FPS matched.** Over 301 comparisons, every average of 30 seconds was within 4 °C, and power was within 10% in 98% of them. The overall averages were 0.0 °C and 0.2% apart. FPS jumped a lot, so it was scored with wider limits: every average of 30 seconds was within 10%, and the overall averages were 0.3% apart. That is a good sign, not an exact match. An earlier version of the test had said no for power and FPS.
- **Core i7-12700H, a laptop: temperature, power and FPS matched.** Average FPS was 0.4% apart.

One laptop with AMD graphics matched less well: FPS was 9.7% apart in one test. It most likely measured a card game on a web page instead of a real game, which isn't proven, so AMD graphics still need a good test.

Some processors jump so fast that two programs never catch the same moment, so the test compares averages of 30 seconds there. Since 1.2.3 it also does so when single readings differ but the average fits, with closer limits.

**Most of the difference on the first PC seems to be timing.** The sensors tested here read once a second and HWiNFO64 every two seconds, and under heavy, changing load the temperature moves in between. In a separate eight-hour test that read the same sensor four times a second, 98.6% of temperatures were within 0.5 °C and 97.0% of power readings within 2%.

**The limits of this test:** the PC has a Ryzen 7 9800X3D, a GeForce RTX 5080 and Windows 11, and only four other PCs have sent a result so far (see above). Both programs read the same sensor in the processor, so this shows that DataHUD reads it the way HWiNFO64 does, not how exact the sensor is. The two games, Rocket League and Overwatch, ran at a steady 144 FPS most of the time, which is easy to match. Slowest 1% is about the last second only: how fast its slowest frames were. **It can read lower or higher than HWiNFO64's.** It read about 3 FPS lower in these capped games. In Rocket League without a cap, at 294 FPS on average, it read much lower: 185 against 233, and 193 with the way it is counted now. Both use the same frames, but HWiNFO64 often counts less than a full second of them there, and so leaves out slow ones. That explains about half of the readings; the rest is open. In 30 minutes of Nightreign at 60 FPS it was the other way round: 12% higher on average, and we don't know why. So DataHUD never compares the two with each other. If a number looks wrong on your PC, [tell us](https://github.com/TimsChips/DataHUD/issues/new/choose).

| DataHUD Sensors on | CPU temperature and power | FPS |
|---|---|---|
| **AMD Ryzen, 2017 and newer** | Yes, tried on one | Yes |
| **Intel Core** | Being tested: all three PCs so far matched | Two PCs matched, one of them with wide limits |
| **Older processors, Snapdragon** | Only with HWiNFO64 | Not tried |

Graphics cards: everything for NVIDIA except the hot spot of the RTX 50 series. AMD and Intel cards show temperature, load, speed and memory, but no power or fan speed.

**HWiNFO64 reads far more** than DataHUD Sensors, such as case fans, voltages and the motherboard.

**What is inside:** a small Windows service of DataHUD, Intel's [PresentMon](https://github.com/GameTechDev/PresentMon) for FPS, and [PawnIO](https://pawnio.eu), a signed driver that lets programs read the processor. The service only reads, takes no commands and doesn't use the internet. To remove it, untick Work without HWiNFO64, choose Remove after a test, or uninstall DataHUD, which offers it. PawnIO stays, because other programs may use it; remove it in Windows Settings under Installed Apps.

## The Dot and the Glow

The dot changes color when something is worth a look. Prefer a clean taskbar? Click the small arrow to hide the numbers behind a soft glow, which changes color too. Rest the mouse on the glow to peek at them.

| | Numbers showing | Numbers hidden |
|---|---|---|
| **All good** | <img src="docs/images/strip-good.png" width="320" alt="Numbers with a green dot"> | <img src="docs/images/strip-good-hidden.png" width="320" alt="A soft white glow instead of the numbers"> |
| **Worth a look** | <img src="docs/images/strip-warn.png" width="320" alt="Numbers with a yellow diamond, CPU at 87 degrees"> | <img src="docs/images/strip-warn-hidden.png" width="320" alt="A soft yellow glow"> |
| **Overheating** | <img src="docs/images/strip-hot.png" width="320" alt="Numbers with a red flame, CPU at 98 degrees"> | <img src="docs/images/strip-hot-hidden.png" width="320" alt="A soft red glow"> |

## Two Versions

**DataHUD** is the one most people want: the numbers, the full panel and everything on this page.

**DataHUD Lite** is only the numbers on the taskbar, and one card with the last five minutes when you click them. It is for PCs where every bit of memory counts. Nothing else on this page is in it.

![DataHUD Lite: its card right after installing, with HWiNFO64, and with an overheating CPU, and its numbers on the taskbar](docs/images/lite.png)

| | DataHUD | DataHUD Lite |
|---|---|---|
| **Download** | 61 MB | **0.1 MB** |
| **Memory in use*** | about 80 MB | **about 20 MB** |
| **CPU and GPU load, RAM, GPU temperature, ping** | Yes | Yes |
| **CPU temperature and FPS** | With HWiNFO64, which Setup offers | With HWiNFO64, only if you want them |
| **Warning colors, hidden glow, light and dark** | Yes | Yes |
| **Themes** | 40 | Light, Dark or Windows Theme |
| **Any taskbar: bottom, top, side, small, self-hiding, several monitors** | Yes | Yes |
| **Updates itself after a click, signed** | Yes | Yes |
| **Game history, heavy apps, game ping, every sensor, apps, Inspect, themes, alerts, widgets, extra windows** | Yes | No |

\* Measured side by side on one Windows 11 PC, with the panel closed, counted the way Task Manager does. That is roughly 75% less for Lite. In a six-hour test the full version stayed at about 80 MB. With the panel open and in constant use it took more, about 160 MB in the first hour and 195 MB in the sixth, and was still growing, about half as fast as 1.3.2. We don't know why yet. Lite's number is from its first minutes; it was not measured for six hours. It varies from PC to PC. HWiNFO64 is separate and used about 26 MB there. DataHUD Sensors, if you choose it instead, used about 60 to 130 MB.

To get Lite, download [DataHUD-Lite.zip](https://github.com/TimsChips/DataHUD/releases/latest/download/DataHUD-Lite.zip), extract it, open **DataHUD Lite** and choose Install.

**Switching:** right-click the numbers and choose Settings, App, **Switch to Lite**, or in Lite **Switch to the Full DataHUD**. The first time it downloads the other one, which takes the place of the one you have. Your settings and game history stay, so you can switch back any time. Installing the other one by hand does the same. The program you leave is kept (about 150 MB for the full one), so switching back takes seconds and works without internet. Uninstalling removes both.

## Three Ways to Look

![Glance, Look and Inspect side by side](docs/images/views.png)

- **Glance** shows six numbers in everyday words.
- **Look** has everything on one page to scroll: Now, Game, Heat, Apps, Internet, Past Games and This PC.
- **Inspect** is a wider page with the same sections, for people who want every detail.

Click a name at the top to go there, or press 1 to 7. A click on a number on the taskbar opens its section. **Tiles** turns cards on and off. Prefer tabs? Click **Tabs** at the bottom of the panel, and **Scroll** to go back.

Set the charts to the last 1, 5, 15 or 60 minutes with one click.

## Inspect

![Inspect: the CPU in detail, all processes, and what Windows reports](docs/images/inspect.png)

It shows what the PC is really doing, down to each CPU thread, drive and connection. All Processes and All Data have pages of their own. Point at a term to see what it means.

- **All Data** lists every reading DataHUD can get. Search it, or filter by part and by kind of reading. Memory and Drives under Now lead here.
- **Lists** sort by any column. Group by App adds up all processes of an app.
- **Right-click a process** to open its folder or search for its name online.
- **Windows** shows recent errors, which open in Event Viewer with a click, security, startup apps and services that stopped.
- **Small links** open the place in Windows where something can be changed.

## What the Sections in Look Show

![The Game, Heat and Past Games sections](docs/images/tabs.png)

- **Heat** shows how close each part is to too hot. You can change the levels. Choose °C or °F under This PC, on All Data in Inspect or in Settings, and every temperature in DataHUD changes at once.
- **Tiles** adds more charts to Heat and Game.
- **Past Games** lists the FPS and temperatures of every saved game, so you can compare one with the next. Click one for its charts from start to end, what held it back, how often it stuttered and what else was going on then, and how it did against the last time. It saves only numbers, on your PC: no video or screenshots. **Manage Games** picks which games are saved, and deletes one game or all of them. **Heavy Apps**, next to Games, does the same for other apps that work your PC hard for a minute or more, such as a script, a build or a browser gone wild: how long, how much CPU, GPU and RAM, and how hot your PC got.

<img src="docs/images/heavy-apps.png" width="420" alt="Heavy Apps under Past Games: Python, MSBuild, Google Chrome and FFmpeg, with length, CPU, GPU, RAM and heat (sample data)">


![This PC, and All Data in Inspect](docs/images/details.png)

- **This PC** lists your hardware, drivers and Windows version, without serial numbers.
- **Reset Readings** starts peaks, charts and averages fresh, for example before a game.

## Who Is Using the Internet

![Apps with their internet use, and Internet in Inspect](docs/images/network.png)

The Internet column under Apps shows what each app downloaded and uploaded in the last five minutes. Inspect adds the last hour. Windows does the counting and adds to it about once a minute, so a new download takes a moment to show.

## Game Ping

In a game, PING is the trip to the server you are playing on. The rest of the time it is your internet: the trip to 1.1.1.1, a server near you. DataHUD finds it in Old School RuneScape, and in games that write their server in their own log: Rocket League, Fortnite, Escape from Tarkov, Valheim, Arma Reforger, Path of Exile and Roblox. On Windows 11 it also finds the server of games made with Photon, such as PEAK. League of Legends, Enshrouded and Slay the Spire 2 write down their own ping, so there you see the same number as in the game. If your own PC is the server, as when you host in Abyssus, Conan Exiles, Enshrouded or Slay the Spire 2, it says **HOST** and how your internet is doing, because the others connect through it. Many shooters, such as Valorant and Marvel Rivals, hide theirs. The strip then says how your internet is doing in a word, such as **Stable** or **Slow**, and the game itself shows its ping. Slow and late are compared with what is usual on your PC, so a steady 100 ms is stable. If pings get lost or jump around, it says so: **PING LOSS** or **PING SPIKES** under the number, or **Drops** or **Spikes** as the word. Point at it to see both pings, and whether the trouble starts at your router, your internet or the game. It also says whose server it is if that is clearly a company, such as Amazon's cloud. Any other address stays hidden, because it may be a player's home.

World of Warcraft, Final Fantasy XIV, Guild Wars 2, Star Wars: The Old Republic and Terraria should work too, but nobody has tried them yet. In any other game DataHUD doesn't guess: you get the word.

**Why a game's ping can be missing or different:**

- **Another player hosts.** Many co-op games connect you through a service such as Steam, which keeps the other players' addresses hidden. That also keeps private roughly where they live.
- **The game hides its server.** Most shooters use a kind of connection (UDP) whose address Windows keeps only for administrators, and DataHUD never asks for those rights.
- **The server sits behind a relay.** Some games on Steam send everything through Valve's relays, so players never see the real address.
- **The log is locked.** Marvel Rivals scrambles its log, for example.
- **The server doesn't answer pings.** Valorant's don't, for example. DataHUD then goes back to your internet. For Photon games such as PEAK it measures at the last router before the server, if that is just as far away.
- **The game counts more.** Its number can include its own waiting time, up to a frame or more, so it can be higher than DataHUD's. Tarkov's own number was often 10 to 30 ms higher when we compared.

## Widgets

![Widgets: dials for the temperatures, and boards with FPS, ping, load and video memory](docs/images/widgets.png)

A widget is a small gauge with one or a few readings, such as CPU temperature, FPS or how much CPU one app uses. Put it anywhere on your screen, up to eight at a time.

Right-click the numbers, choose **Extra Windows**, and then:

- **Basics:** CPU and GPU temperature, and FPS in a game or RAM on the desktop.
- **Performance:** FPS, ping, video memory, load and temperatures.
- **Add Widget:** one of your own.

A new one opens in free space, in the upper left of the screen if there is room. **Drag** a widget to move it, and drag an edge to resize it. **Right-click** it for **Widget Options**, such as shape and readings, or to close it. Its **X** shows while the mouse is on it. A game can have a set of its own: change a widget while you play, and it is saved for that game. **Use Desktop Widgets** in the same menu goes back.

They stay in front of games in Borderless or a window. In true Fullscreen a game most likely hides them.

## Windows of Their Own

![Heat, Game and all processes, each in its own window](docs/images/windows.png)

The button with the small arrow, next to the pencil, opens what you see in a window of its own. Open up to eight, for example on a second monitor.

- **Drag** a window anywhere. It lines up with the screen edges and the other windows.
- **Drag its bottom right corner** to make it smaller or bigger.
- **The pin** keeps it in front of other programs.
- **Always Open** windows stay until you close them, and come back in the same place the next time DataHUD starts.
- **Only in Games** windows open by themselves about ten seconds into a game and close when the game does. Put one where you want it, then click Done.

You choose between the two when you open a window, and can change it at the top of the window. **Extra Windows** in the right-click menu lists them all.

## One Monitor

With one monitor, the numbers stay on top of full-screen games, unless you hide them with the arrow. To change that, right-click them and choose Settings, then **Games**: turn them on or off, pick a corner for them, and a dark, faint or no background, or **Custom** with a color wheel for the text and what is behind it. Each choice shows a preview for a few seconds, and in a game you can drag them anywhere, into every corner too. They rest a little away from the edge; push further and they go right onto it. When you press the Windows key and the taskbar comes up over them, they move just clear of it, and go back when Start closes. The numbers on your taskbar stay as they are. **Dark on Taskbar**, also there, gives them a dark background on the taskbar while a game is open. A game in true Fullscreen can hide them; Borderless in the game's display settings helps.

![Games in Settings: where the numbers go over a game, and what is behind them](docs/images/games.png)

## The Right-Click Menu

![The right-click menu](docs/images/menu.png)

Right-click the numbers, or an empty spot of the panel. The menu holds what you do often: open the panel or **Settings**, use **Extra Windows**, save the game you're playing or leave it out, hide the numbers, and exit. Everything you can change is in Settings: click **Settings** at the top of the panel, or right-click the numbers.

## Make It Yours

![Editing the cards, Tiles, and Look in Settings](docs/images/editing.png)

The pencil at the top of the panel edits its cards: move, hide or change them, and add any sensor.

Everything else is in **Settings**, in six sections: Numbers, Games, Look, Heat, Fun and App. Type what you are looking for in the search box, such as celsius or ping. **Tour**, under App, shows the basics in three short steps on your own taskbar. Some of what you can change:

- **Theme:** pick one of 40: 20 colors, 8 that move and a soft pastel for each birthstone. **Cute Faces**, off until you turn it on, adds small faces and gems. Until you pick a theme, DataHUD is dark or light like Windows.
- **Text Size:** Large and Extra Large make the panel and the taskbar numbers easier to read.
- **Warning Palette:** three more sets for people who see colors differently: Red-Green Friendly, Blue-Yellow Friendly and High Contrast. The dot also has its own shape for each warning. In Lite they are in the right-click menu.
- **Numbers:** choose which numbers show, and where. They fit a taskbar at the bottom, top, left or right, or any spot on the screen, and you can drag them to another monitor. With several monitors, **Monitors** has a tick for each one. When the taskbar gets full, the least important numbers step aside until there is room again. **Icons**, under App, puts DataHUD next to your other apps, like File Explorer, and there is a desktop shortcut too.
- **Style:** Stacked, Grouped, One Line or Compact, with tight, normal or roomy spacing. Pointing at a choice shows it on your taskbar.
- **Where the panel opens:** in the right corner of the monitor you click on, the left one, or by the numbers.
- **Fun:** a hamster that walks up the walls, falls off the ceiling and visits your taskbar numbers, a UFO, and worse. Entirely useless, and off until you turn it on.

![The Light, Mint, Aurora and Sapphire themes](docs/images/themes.png)

The pictures show a real PC with made-up readings and games.

## Privacy

**DataHUD reads your PC and changes very little on it.** On its own, it writes only its own things: its program folder, its settings and game history in `Documents\DataHUD`, and its entries under Startup Apps and Installed Apps, so it starts with Windows unless you turn that off. It leaves your files and your other programs alone. It installs DataHUD Sensors, and installs, sets up or restarts HWiNFO64, only when you click a button for it.

Your readings and game history stay on your PC. The one exception is [Share Results](#sharing-results), a small report that is only sent if you say yes to it. The game history holds each game's name, when you played, FPS, temperatures, the busiest other app and which apps were busy during stutters, with a small copy of the game's icon. To compare a session with earlier ones, it also holds the models of your processor and graphics card, the size of the game's window, how busy the graphics card was, its PCIe speed, and the versions of the graphics driver, Windows and DataHUD. No serial numbers. If you say yes to sharing results (below), what waits to be sent is kept here too, and deleted when you turn it off. DataHUD also keeps how long the motherboard took at the last few starts, to say what is usual for this PC. Heavy Apps holds the app's name, when it ran, what it used and the temperatures. You can turn both off or delete them. To find a game's server, DataHUD reads the game's own log and keeps nothing from it but the server's address or the ping. DataHUD pings 1.1.1.1, your router and the server your game is connected to, to measure your connection, and asks 1.1.1.1 which city it answers from. If the server of a Photon game doesn't answer pings, DataHUD opens a few short connections to it to see how far away it is, sends nothing over them, and then pings the last router before it. It looks up the name of the game's server through your normal internet name service (DNS). It also asks GitHub and winget for new versions. To turn that off, untick **Automatic Updates Check** in Settings, under App.

DataHUD doesn't touch your games: it doesn't read their memory, add anything to them or press keys. HWiNFO64 supplies FPS and uses a driver of its own. DataHUD Sensors, if you try it, counts frames the way Windows itself reports them (Intel's PresentMon) and reads the processor through a driver, PawnIO. An anti-cheat has the last word: FACEIT blocked an older PawnIO, and the version used here was not tried with it. If you want no doubt, close them while you play.

### Sharing Results

**Off unless you say yes to one small question.** It comes the first time the panel is open after an install or an update. A no is final. If you close the panel without answering, nothing is shared, and it asks once more on another day, then never again. Until you say yes, nothing is sent and no results are saved for it, only whether and when you were asked.

**Said no in 1.3.0?** That version also saved a no when the panel was only closed. So the question comes one more time after an update. Whatever happens then is final, and nothing is shared until you say yes.

**Said yes in 1.3.0?** Reports now hold a little more, so DataHUD tells you once. Until you press OK, it goes on sending exactly the shorter report, and closing the message keeps it that way.

If you say yes, DataHUD sends a small report at most once a day, at a random time. It never goes out while a game is in front or something fills a screen, nor in the five minutes after that. A game that is only open in the background doesn't hold it back.

- **Games on [DataHUD's own list](src/Titles.cs):** the name, minutes played, how the ping was found, what the taskbar said, how high the ping was, lost pings and how often the server changed. Average FPS, whether DataHUD's own sensors or HWiNFO64 measured it, the size of the game's window, a steady FPS value (probably a cap) and GPU load. The slowest 1% only if DataHUD's own sensors measured it, because HWiNFO64 counts it a little differently. Any other game is only "other game", with its ping and minutes.
- **The result of the sensor test,** if you take it.
- **Where temperature and FPS came from:** DataHUD's own sensors, HWiNFO64 or both.
- **Your PC:** the models of processor and graphics card, cable or Wi-Fi, the versions of Windows, DataHUD and DataHUD Sensors, and the date.

**What it never holds:** your name, the PC's name, your files, an account, an address, a server's name, or anything that links two reports. Numbers are rounded. A rare processor and graphics card together can still stand out.

**What's Sent?** shows the next report word for word, or an example before you say yes. **Share Results** in Settings, App, turns it off at once and deletes what wasn't sent yet.

**Where it goes:** to a small inbox at Cloudflare, run by the maker of DataHUD. As with any website, Cloudflare sees your IP address on the way. The inbox doesn't read, save or log it, and doesn't store when a report arrived. Reports are deleted after 12 months; copies in the database's history last up to 7 more days. Because nothing links a report to you, a single one can't be found and deleted for you. If anything is published, it is totals over several reports.

## Build It

You need the .NET 10 SDK. It builds both versions; Lite itself runs on the .NET Framework that is part of Windows.

```powershell
tools\build.ps1
tools\check.ps1
tools\pack-sensors.ps1 -Parts <folder with PresentMon and PawnIO>
```

[How it works](docs/architecture.md) covers the data flow, connections, updates and known gaps.

Made with [Claude Code](https://claude.com/claude-code).
