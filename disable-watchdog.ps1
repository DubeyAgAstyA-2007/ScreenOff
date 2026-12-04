# Stops the SudoVDA driver from removing the virtual monitor when ScreenOff stops pinging it
# (for example if ScreenOff crashes). Without this, a crash turns the laptop screen back on after 3 s.
# Needs admin. Takes effect after a reboot. Undo: run with -Undo (watchdog back to 3 seconds).
param([switch]$Undo)

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $arg = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Undo) { $arg += " -Undo" }
    Start-Process powershell -Verb RunAs -ArgumentList $arg
    exit
}

$key = "HKLM:\SOFTWARE\SudoMaker\SudoVDA"
New-Item -Path $key -Force | Out-Null
$value = if ($Undo) { 3 } else { 0 }
Set-ItemProperty -Path $key -Name watchdog -Type DWord -Value $value
Write-Host "SudoVDA watchdog set to $value. Reboot for it to take effect."
Read-Host "Press Enter to close"
