# Package manager manifests

| Manager | Manifest | Installs |
|---|---|---|
| winget | [`winget/manifests/d/DubeyAgAstyA-2007/ScreenOff/<version>/`](winget/manifests/d/DubeyAgAstyA-2007/ScreenOff) | `ScreenOff-<version>.msi` |
| Scoop | [`../../../bucket/screenoff.json`](../../../bucket/screenoff.json) | `ScreenOff-<version>-portable.zip` |

Both download from the GitHub release tagged `v<version>`. The SHA-256 hashes must match the exact files
attached to that release: every rebuild of the MSI or zip changes them.

## Releasing a new version

1. Build: `.\scripts\package.ps1 -Wix "<WiX 3.14 bin folder>" -Version <version>`.
2. Create the GitHub release `v<version>` and attach both files from `dist\`.
3. Hashes: `Get-FileHash dist\ScreenOff-<version>*`.
4. winget: copy the previous version folder, update `PackageVersion`, `InstallerUrl`, `InstallerSha256` and
   `ProductCode` (the MSI gets a new one on every build), then run `winget validate --manifest <folder>`.
   Submit the folder as a pull request to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs),
   or use `wingetcreate update DubeyAgAstyA-2007.ScreenOff --version <version> --urls <msi url> --submit`.
5. Scoop: update `version`, `url` and `hash` in `bucket/screenoff.json`.

Read the MSI's product code:

```powershell
$i = New-Object -ComObject WindowsInstaller.Installer
$db = $i.GetType().InvokeMember('OpenDatabase', 'InvokeMethod', $null, $i, @("$PWD\dist\ScreenOff-<version>.msi", 0))
$v = $db.GetType().InvokeMember('OpenView', 'InvokeMethod', $null, $db, @("SELECT Value FROM Property WHERE Property='ProductCode'"))
$v.GetType().InvokeMember('Execute', 'InvokeMethod', $null, $v, $null)
$r = $v.GetType().InvokeMember('Fetch', 'InvokeMethod', $null, $v, $null)
$r.GetType().InvokeMember('StringData', 'GetProperty', $null, $r, 1)
```
