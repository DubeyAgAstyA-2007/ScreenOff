# Building from source

Nothing to install: the build uses the C# compiler included with Windows (.NET Framework 4).

```powershell
.\build.ps1      # builds ScreenOff.exe
.\test.ps1       # self-checks
.\package.ps1 -Wix "<WiX 3.14 bin folder>" -Version <version>   # dist\ MSI and portable zip
```

Exit ScreenOff before building: a running copy locks `ScreenOff.exe`.

| Folder | Contents |
|---|---|
| `src/` | C# source |
| `installer/` | WiX setup definition and artwork script |
| `scripts/` | Icon generator, crash protection script |
| `packaging/`, `bucket/` | winget and Scoop manifests, release steps |
