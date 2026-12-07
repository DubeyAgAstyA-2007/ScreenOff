# Display driver

ScreenOff needs the [SudoVDA](https://github.com/SudoMaker/SudoVDA) virtual display driver by
[SudoMaker](https://github.com/SudoMaker). Without it the screen can only be covered in black.

Settings > **Virtual display driver**:

| Button | What it does |
|---|---|
| Install | Downloads SudoVDA 1.10.9.289, the tested version, and refuses the file if its SHA-256 differs. |
| Browse... | Installs a driver you have: `SudoVDA.inf` or a `.zip` with `SudoVDA.dll`, `sudovda.cat`, `sudovda.cer` and `nefconc.exe`. |
| Reset | Reinstalls the driver when it breaks. |
| Uninstall | Removes the driver and its certificate. Other apps that use it stop working too. |

Installing adds the driver's certificate (`sudovda@su.mk`) to Windows' trusted certificates. Windows asks for
administrator rights first.

## Crash protection

Settings > Behavior > **Keep screen off if it crashes** (applies after a restart) keeps the virtual monitor even if
ScreenOff crashes. Without it, a crash turns the laptop screen back on after 3 seconds.
`scripts/disable-watchdog.ps1` in the repository does the same (`-Undo` reverts it).
