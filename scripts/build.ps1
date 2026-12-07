# Builds ScreenOff.exe with the C# compiler that ships with Windows (no installs needed).
$root = Split-Path -Parent $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path "$root\assets\icon.ico")) { & "$PSScriptRoot\make-icon.ps1" }
& $csc /nologo /target:winexe /out:"$root\ScreenOff.exe" /win32icon:"$root\assets\icon.ico" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll `
    /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll `
    "$root\src\*.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host "Built $root\ScreenOff.exe"
