# Builds ScreenOff.exe with the C# compiler that ships with Windows (no installs needed).
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path "$PSScriptRoot\icon.ico")) { & "$PSScriptRoot\make-icon.ps1" }
& $csc /nologo /target:winexe /out:"$PSScriptRoot\ScreenOff.exe" /win32icon:"$PSScriptRoot\icon.ico" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll `
    /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll `
    "$PSScriptRoot\ScreenOff.cs" "$PSScriptRoot\MainWindow.cs" "$PSScriptRoot\Driver.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host "Built $PSScriptRoot\ScreenOff.exe"
