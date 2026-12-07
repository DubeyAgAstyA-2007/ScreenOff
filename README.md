<p align="center">
  <img src="./assets/icon.png" width="128" alt="ScreenOff icon: a laptop with a dark screen and a crescent moon">
</p>

<h1 align="center">ScreenOff</h1>

<p align="center">Turns a Windows laptop's screen fully off while Steam Remote Play keeps streaming the game.</p>

<p align="center">
  <a href="./LICENSE"><img src="https://img.shields.io/badge/License-PolyForm%20Noncommercial-orange?style=flat-square" alt="License: PolyForm Noncommercial"></a> <img src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-4B5563?style=flat-square" alt="Platform: Windows 10 and 11, 64-bit"> <img src="https://img.shields.io/badge/.NET%20Framework-4.x-3776AB?style=flat-square" alt="Runtime: .NET Framework 4.x"> <img src="https://img.shields.io/badge/Version-1.0.0-F59E0B?style=flat-square" alt="Version 1.0.0">
</p>

When you stream a game from a laptop to a TV, phone or another PC, the laptop panel stays lit for no reason.
Turning it off in Windows normally stops the stream too. ScreenOff moves Windows onto a virtual monitor first,
so the game keeps running and streaming while the laptop panel is switched off completely: no black overlay,
no pointer, no backlight.

## Highlights

| Highlight | How it works |
|---|---|
| Panel truly off, game still streaming | Windows switches to a SudoVDA virtual monitor with the panel's resolution and refresh rate; the backlight is set to 0 as well. |
| Stays off | Every second, if Win+P, the lid, sleep or a driver reset turns the panel back on, ScreenOff switches it off again. |
| Off and on from anywhere | Keyboard shortcut, a 2 to 4 button controller combo, a Steam library tile, or the tray icon. |
| Automatic triggers | Optionally turns off when Remote Play starts or a chosen game opens, and back on when Remote Play stops. |
| Timers | On the Automation page: turn the screen off after a set time (once, or every time it is on) and back on after a set time. |
| Safe by default | Shutdown, restart and sign-in always return to the laptop screen. An optional warning (1 to 60 seconds) lets you cancel. |
| No dependencies | One small executable built with the C# compiler that ships with Windows. |

## Architecture

```text
┌──────────────────────┐
│       Triggers       │
│  keyboard shortcut   │
│  controller combo    │      ┌─────────────────┐  create/remove  ┌──────────────────────┐
│  Steam library tile  │─────>│    ScreenOff    │────────────────>│  SudoVDA virtual     │
│  Remote Play start   │      │  (tray app)     │                 │  display driver      │
│  app or game opens   │      └─────────────────┘                 └──────────────────────┘
│  timer               │               │                                    │
└──────────────────────┘               │                                    │
                                       │ display topology,                  │ virtual monitor
                                       │ backlight 0                        v
                                       v                          ┌──────────────────────┐
                             ┌─────────────────┐                  │  Game runs here,     │
                             │  Laptop panel   │                  │  Steam streams it    │
                             │  switched off   │                  └──────────────────────┘
                             └─────────────────┘
```

| File | Role |
|---|---|
| [`src/ScreenOff.cs`](src/ScreenOff.cs) | Entry point, tray icon, turning the screen off and on, the guard timer, settings. |
| [`src/Monitors.cs`](src/Monitors.cs) | Lists monitors and changes which ones Windows shows. |
| [`src/Driver.cs`](src/Driver.cs) | Installs, checks and removes the SudoVDA driver (in an elevated copy of the app). |
| [`src/Triggers.cs`](src/Triggers.cs) | Steam Remote Play log watcher, app start watcher, controller input (XInput and other game controllers). |
| [`src/MainWindow.cs`](src/MainWindow.cs) | The Home, Automation and Settings window. |
| [`src/Controls.cs`](src/Controls.cs), [`src/Dialogs.cs`](src/Dialogs.cs), [`src/AppList.cs`](src/AppList.cs) | Custom-drawn controls and dialogs. |
| [`src/SteamArt.cs`](src/SteamArt.cs) | Steam library tile artwork and the Steam shortcut lookup. |

## Screenshots

<img src="docs/home.png" width="250" alt="ScreenOff Home page: screen status, shortcuts and the streamed screen resolution"> <img src="docs/automation.png" width="250" alt="ScreenOff Automation page: turn off when a game opens or Remote Play starts, and timers"> <img src="docs/settings.png" width="250" alt="ScreenOff Settings page: keyboard and controller shortcuts and behavior switches">

## Quick Install

Download one of these from the [Releases](https://github.com/DubeyAgAstyA-2007/ScreenOff/releases) page:

| File | What it does |
|---|---|
| `ScreenOff-1.0.0.msi` | Setup wizard. Installs to Program Files, with optional desktop and Start menu shortcuts, and starts with Windows. Includes an "Uninstall ScreenOff" Start menu entry. |
| `ScreenOff-1.0.0-portable.zip` | Unzip anywhere and run `ScreenOff.exe`. |

Or install the portable version with [Scoop](https://scoop.sh):

```powershell
scoop bucket add screenoff https://github.com/DubeyAgAstyA-2007/ScreenOff
scoop install screenoff/screenoff
```

Requirements: Windows 10 or 11, 64-bit.

### About the Windows warning

ScreenOff is my first app, made by an independent first-time developer. It is not signed with a paid
code-signing certificate and is not downloaded often yet, so Windows does not recognise it. You may see:

- **In the browser:** "ScreenOff-1.0.0.msi isn't commonly downloaded". Choose **...** > **Keep** > **Keep anyway**.
- **When you open it:** "Windows protected your PC" (Microsoft Defender SmartScreen). Choose **More info** >
  **Run anyway**.

This warning means "unknown publisher", not "virus found". The full source code is in this repository, and you
can build the app yourself (see [Build from source](#build-from-source)). Only run files you downloaded from
this repository's Releases page.

## Quick Start

1. Start ScreenOff. On first run, open **Settings > Virtual display driver** and choose **Install**.
   Windows asks for administrator rights.
2. Start a Steam Remote Play session.
3. Press **Ctrl+Alt+B** once: the laptop screen turns off and the game keeps streaming.
4. Press **Ctrl+Alt+B** twice quickly: the laptop screen comes back. A single stray press does nothing.

Closing the window asks whether to minimize to the tray or exit.

## Usage

### Shortcuts

| Input | Screen off | Screen on |
|---|---|---|
| Keyboard (default **Ctrl+Alt+B**, changeable) | Press once | Press twice quickly |
| Controller (default **View + Menu**, changeable) | Hold all but the last button, tap the last one once | Same, tap the last one twice |
| Steam library tile "ScreenOff Toggle" | Play (the tile goes back to Play right away) | Play again |

**The controller combo does not work with a controller used through Steam Link; connect the controller directly to
the PC.** The combo can use 2 to 4 buttons, including LT, RT, the D-pad and stick pushes. Xbox-style pads are read
through XInput; PlayStation, Switch and other controllers through
Windows' game controller API. Use 3 or 4 buttons if a game already uses your combo.

### Pages and settings

The **Home** page shows the screen state and sets the streamed screen's resolution, refresh rate and scale
while the laptop screen is off (and lets you pick which screens turn off when 2 or more screens are connected).
The window opens centered the first time, then remembers its position, size, maximized state and whether the side menu is folded.
**Settings** holds the rest:

| Section | Options |
|---|---|
| Keyboard, Controller | Record a new shortcut. |
| Behavior | Start with Windows; keep the screen off if ScreenOff crashes; keep running in the tray; warn before turning off, with the warning time (1 to 60 s); **Quick off** (on by default: screen goes black at once, then turns off). |
| Appearance | Theme (System, Night, Day), pure black background (OLED) for dark theme, accent color, hide all **Details** drop-downs, and hide yellow warning notes (errors still show). All appearance settings apply immediately. |
| Virtual display driver | Install, browse to a driver, uninstall or reset. |
| Add to Steam library | Helps you add ScreenOff and the off/on tile to Steam, with step-by-step screenshots inside the app and a first-launch guide after each new install. |

The **Automation** page turns the screen off when Remote Play starts or a listed app or game opens, and back on
when Remote Play stops. The Remote Play triggers read Steam's log and are experimental. Its **Timers** turn the screen off after a set
`hr:min:sec` (once with **Start**, or **Repeat** with a 30-second minimum that stops when you turn the screen on yourself) and back on after a set time. Timer switches reset to off after a restart while keeping your times, and **Details** drop-downs explain them.

### Getting the screen back by hand

Press the shortcut twice. If ScreenOff is not running, press Win+P and choose "PC screen only", or restart the PC.

## The display driver

ScreenOff needs the [SudoVDA](https://github.com/SudoMaker/SudoVDA) virtual display driver by
[SudoMaker](https://github.com/SudoMaker). Without it, the screen can only be covered in black.

- **Install** downloads exactly version 1.10.9.289, the version ScreenOff is tested with, from this repository's
  [`drivers`](drivers) folder, and refuses the file if its SHA-256 differs. **Reset** uses the same file.
- **Browse** installs a driver you already have: pick `SudoVDA.inf` or a `.zip` that also contains `SudoVDA.dll`,
  `sudovda.cat`, `sudovda.cer` and `nefconc.exe`. Other versions are untested.
- **Uninstall** removes the driver and its certificate. Other apps that use this driver stop working too.

Installing adds the driver's own certificate (`sudovda@su.mk`) to Windows' trusted certificates, so Windows will
trust software signed with it. Windows asks for administrator rights first.

**Crash protection** (Settings > Behavior, applies after a restart) keeps the virtual monitor even if ScreenOff
crashes. Without it, a crash turns the laptop screen back on after 3 seconds.
[`scripts/disable-watchdog.ps1`](scripts/disable-watchdog.ps1) does the same from PowerShell (`-Undo` reverts it).

## Build from source

Nothing to install: the build uses the C# compiler included with Windows (.NET Framework 4).

```powershell
.\scripts\build.ps1      # builds ScreenOff.exe
.\scripts\package.ps1 -Wix "<WiX 3.14 bin folder>" -Version 1.0.0   # dist\ScreenOff-1.0.0.msi and portable zip
```

```text
src/          C# source of the app
scripts/      Build, packaging, icon generator and crash protection scripts
installer/    WiX setup definition, artwork script, winget manifests and release steps
assets/       App icon and the Add to Steam step pictures
drivers/      SudoVDA 1.10.9.289 driver package
bucket/       Scoop manifest
docs/         Project web page and screenshots
```

## Help and feedback

| Need | Where |
|---|---|
| Guides and troubleshooting | [Wiki](https://github.com/DubeyAgAstyA-2007/ScreenOff/wiki) |
| A question about setup or use | [Discussions > Q&A](https://github.com/DubeyAgAstyA-2007/ScreenOff/discussions/categories/q-a) |
| An idea to talk through | [Discussions > Ideas](https://github.com/DubeyAgAstyA-2007/ScreenOff/discussions/categories/ideas) |
| A bug, controller or driver problem, or a feature request | [New issue](https://github.com/DubeyAgAstyA-2007/ScreenOff/issues/new/choose) (pick a form) |

See also [CONTRIBUTING.md](.github/CONTRIBUTING.md), [CHANGELOG.md](CHANGELOG.md) and [SECURITY.md](.github/SECURITY.md).

## License

ScreenOff is released under the [PolyForm Noncommercial License 1.0.0](LICENSE): free for personal and other non-commercial use (you may not sell it or use it to make money). The SudoVDA driver and nefcon are third-party
components with their own terms: see [THIRD-PARTY.md](THIRD-PARTY.md). ScreenOff is not affiliated with Valve
or SudoMaker.
