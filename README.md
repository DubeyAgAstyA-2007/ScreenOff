# ScreenOff

Turns your laptop screen **fully off** while Steam Remote Play keeps streaming. Windows switches to a virtual
monitor, so the game keeps running and the laptop panel is dark: no black cover, no pointer.

## Use
- **Ctrl+Alt+B once:** screen off.
- **Ctrl+Alt+B twice quickly:** screen on. A single stray press does nothing.
- The shortcut can be changed in **Settings**.

Closing the window keeps ScreenOff in the tray.

## Install
Download from the **Releases** page:
- `ScreenOff-1.0.0.msi`: installs to Program Files with Start menu and desktop shortcuts.
- `ScreenOff-1.0.0-portable.zip`: unzip anywhere and run `ScreenOff.exe`.

Needs Windows 10 or 11, 64-bit. The files are not code-signed, so SmartScreen may warn you.

## The display driver
ScreenOff needs the SudoVDA virtual display driver. If you have [Apollo](https://github.com/ClassicOldSong/Apollo),
you already have it. Without the driver the screen is only covered in black.

- **Download and install** fetches exactly version **1.10.9.289** (the one ScreenOff was tested with) from this
  repository's `driver-1.10.9.289` release, and refuses the file if its SHA-256 differs.
  This only works once the repository is public.
- **Browse** installs a driver you have locally. Pick `SudoVDA.inf` (or a `.zip`) that comes with `SudoVDA.dll`,
  `sudovda.cat`, `sudovda.cer` and `nefconc.exe`. Apollo has them in `drivers\sudovda`. Other versions ship
  inside Apollo releases and are untested.
- **Delete** (Settings) removes the driver and its certificate. Apollo's virtual display stops working too.

Installing adds the driver's own certificate (`sudovda@su.mk`) to Windows' trusted certificates, so your PC
will trust software signed with it. Windows asks for administrator rights first.

## What keeps the screen off
- The panel is switched off completely and the backlight is set to 0.
- Every second, if something turns the panel back on (Win+P, lid, sleep, driver reset), it is switched off again.
- Restarting ScreenOff while the screen is off keeps it off.
- **Crash protection** (Settings; restart the PC to apply): the virtual monitor stays even if ScreenOff crashes.
  Without it, a crash turns the screen back on after 3 seconds.
- Shutdown, restart, sign-out and sign-in always end up on the laptop screen.

## Getting the screen back by hand
Press the shortcut twice. If ScreenOff isn't running: Win+P, then "PC screen only", or restart the PC.

## Build from source
No installs needed to build the app (it uses the C# compiler that ships with Windows):

    .\build.ps1
    .\test.ps1        # self-check; the driver checks need dist\SudoVDA-1.10.9.289.zip
    .\package.ps1 -Wix <WiX 3.14 bin folder>

`disable-watchdog.ps1` is the script form of the Crash protection switch (`-Undo` reverts it).

## Licence
MIT. Third-party parts: see [THIRD-PARTY.md](THIRD-PARTY.md).
