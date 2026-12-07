# Changelog

## 1.0.0 - 2026-12-07

First release.

- Turns a Windows laptop screen fully off by switching to a SudoVDA virtual monitor and setting backlight brightness to 0.
- Guard timer keeps the panel off if Windows, `Win+P`, lid events, or sleep/resume re-enable it; shutdown and `/boot` startup always return to the laptop screen.
- Multi-monitor map to choose which screens turn off and custom resolution, refresh rate, and DPI scale for the streamed display.
- Keyboard shortcut (**Ctrl+Alt+B**), 2–4 button controller combos (XInput and Windows game controllers) with a live recording visualizer, and a Steam library toggle tile.
- Automation page to turn the screen off when a listed app opens (with optional 10-second warning) or when Steam Remote Play starts/stops.
- Built-in SudoVDA 1.10.9.289 installer/reset/uninstall, System/Night/Day/OLED themes, and WiX setup wizard + portable zip.
