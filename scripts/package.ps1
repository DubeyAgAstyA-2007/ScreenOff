# Builds the release files into dist\: ScreenOff-<version>.msi and ScreenOff-<version>-portable.zip.
# Needs WiX 3.14 for the .msi: pass -Wix <its bin folder>, or set the WIX environment variable.
param([string]$Wix = $(if ($env:WIX) { Join-Path $env:WIX 'bin' }), [string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\make-art.ps1
if ($LASTEXITCODE -ne 0) { throw 'make-art failed' }
New-Item -ItemType Directory -Force dist | Out-Null
Compress-Archive -Force -DestinationPath "dist\ScreenOff-$Version-portable.zip" -Path ScreenOff.exe, README.md, LICENSE, THIRD-PARTY.md
if (-not $Wix -or -not (Test-Path "$Wix\candle.exe")) { throw 'WiX not found: pass -Wix <bin folder>' }
Push-Location installer
try {
    & "$Wix\candle.exe" -nologo -arch x64 "-dVersion=$Version" -ext WixUIExtension -ext WixUtilExtension -out ..\dist\obj\ScreenOff.wixobj ScreenOff.wxs
    if ($LASTEXITCODE -ne 0) { throw 'candle failed' }
    # ICE91/ICE64: reaching into the per-user Startup folder is intended (cleanup on uninstall).
    & "$Wix\light.exe" -nologo -ext WixUIExtension -ext WixUtilExtension -sice:ICE91 -sice:ICE64 -spdb -out "..\dist\ScreenOff-$Version.msi" ..\dist\obj\ScreenOff.wixobj
    if ($LASTEXITCODE -ne 0) { throw 'light failed' }
} finally { Pop-Location }
Get-ChildItem dist -File | Select-Object Name, Length
