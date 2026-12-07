# Installation

Requirements: Windows 10 or 11, 64-bit.

Download from the [Releases](https://github.com/DubeyAgAstyA-2007/ScreenOff/releases) page:

| File | What it does |
|---|---|
| `ScreenOff-<version>.msi` | Setup wizard. Installs to Program Files, optional desktop and Start menu shortcuts, starts with Windows. |
| `ScreenOff-<version>-portable.zip` | Unzip anywhere and run `ScreenOff.exe`. |

## The Windows warning

ScreenOff is made by an independent first-time developer. It is not signed with a paid code-signing
certificate, so Windows does not recognise the publisher yet.

- **Browser:** "isn't commonly downloaded". Choose **...** > **Keep** > **Keep anyway**.
- **When you open it:** "Windows protected your PC". Choose **More info** > **Run anyway**.

The warning means "unknown publisher", not "virus found". You can read the source and
[build it yourself](Building-from-Source).

## Uninstall

- Installer: Start menu > **Uninstall ScreenOff**, or Settings > Apps > Installed apps.
- Portable: exit ScreenOff from the tray and delete the folder.

The display driver stays installed until you remove it: see [Display driver](Display-Driver).
