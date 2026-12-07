# Contributing

Thanks for helping with ScreenOff.

## Before you start

- Questions go to [Discussions](https://github.com/DubeyAgAstyA-2007/ScreenOff/discussions).
- Bugs and feature requests go to [Issues](https://github.com/DubeyAgAstyA-2007/ScreenOff/issues/new/choose).
- For a larger change, open an issue first so we can agree on it.

## Build and test

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
```

The build uses the C# compiler included with Windows, which supports C# 5 only: no `$"..."`, `?.` or `nameof`.
Exit ScreenOff before building.

## Pull requests

- Keep each pull request to one change.
- Run `.\scripts\test.ps1`; add a check there for new logic.
- Say what you tested on real hardware: monitors, controller, Remote Play.
- Do not add dependencies without discussing it first.
