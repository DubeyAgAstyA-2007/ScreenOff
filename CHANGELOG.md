# Changelog

## 1.0.0 - 2026-12-07 (updated 2026-12-08)

First release.

- Turns a Windows laptop screen fully off by switching to a SudoVDA virtual monitor and setting backlight brightness to 0.
- Guard timer keeps the panel off if Windows, `Win+P`, lid events, or sleep/resume re-enable it; shutdown and `/boot` startup always return to the laptop screen.
- Multi-monitor map to choose which screens turn off and custom resolution, refresh rate, and DPI scale for the streamed display.
- Keyboard shortcut (**Ctrl+Alt+B**), 2–4 button controller combos (controllers connected directly to the PC, via XInput and Windows game controllers) with a live recording visualizer, and a Steam library toggle tile.
- Automation page to turn the screen off when a listed app opens (with optional warning), when Steam Remote Play starts/stops, or with timers.
- Built-in SudoVDA 1.10.9.289 installer/reset/uninstall, System/Night/Day/OLED themes, and WiX setup wizard + portable zip.

### Updated 2026-12-08

- **Quick off** switch (Settings > Behavior, on by default): screen goes black at once, then turns off; switching off and on is also faster.
- **Warning time** (Settings > Behavior): adjustable from 1 to 60 seconds when the shortcut, a listed app, or a timer turns the screen off.
- **Timers** (Automation): turn the screen off after a set time (once with **Start**, or **Repeat**) and turn the screen on after a set time, using hours, minutes, and seconds pickers (keyboard, arrows, mouse wheel, or press and hold). **Repeat** has a 30-second minimum and stops when you turn the screen on yourself; timer switches turn off again after a restart while keeping your times. **Details** drop-downs explain them.
- **Appearance** (Settings): options to hide all **Details** drop-downs and hide yellow warning notes (errors still show). All appearance settings apply immediately.
- **Window placement**: opens centered the first time, then remembers position, size, maximized state, and whether the side menu is folded.
- **Add to Steam library** and **ScreenOff Toggle**: step-by-step screenshots inside the app and a first-launch guide after each new install; pressing Play on **ScreenOff Toggle** switches the screen and returns the tile to Play so pressing it again switches back. Clarified that the controller shortcut works only when connected directly to the PC (not through Steam Link).
