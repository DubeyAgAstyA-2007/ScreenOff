# Self-check for the shortcut rules and the driver file handling. Installs nothing.
# Run after build.ps1; the driver checks need dist\SudoVDA-1.10.9.289.zip.
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot\ScreenOff.exe"))
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
function Invoke-App($type, $name, [object[]]$a) { $asm.GetType($type).GetMethod($name, $flags).Invoke($null, $a) }
function Assert($cond, $what) { if (-not $cond) { throw "FAIL: $what" }; "PASS: $what" }
function Throws($block) { try { & $block; $false } catch { $true } }

Assert ((Invoke-App Hotkey Text @(3, 66)) -eq 'Ctrl+Alt+B') 'default shortcut text'
Assert ((Invoke-App Hotkey Text @(6, 49)) -eq 'Ctrl+Shift+1') 'digit shortcut text'
Assert (Invoke-App Hotkey Valid @(3, 66)) 'Ctrl+Alt+B accepted'
Assert (Invoke-App Hotkey Valid @(0, 120)) 'F9 alone accepted'
Assert (-not (Invoke-App Hotkey Valid @(0, 66))) 'plain letter refused'
Assert (-not (Invoke-App Hotkey Valid @(4, 66))) 'Shift+letter refused'
Assert (-not (Invoke-App Hotkey Valid @(3, 17))) 'modifier-only refused'

Assert (Invoke-App Hotkey SameKeys @('Alt+Ctrl+B', 3, 66)) 'shortcut file key matches in any order'
Assert (-not (Invoke-App Hotkey SameKeys @('Ctrl+Shift+B', 3, 66))) 'different modifiers do not match'
Assert ((Invoke-App Hotkey Conflict @(2, 67)) -match 'Copy') 'Ctrl+C reported as Copy'
$links = "$([IO.Path]::GetTempPath())ScreenOff-links-$([guid]::NewGuid())"
New-Item -ItemType Directory "$links\sub" | Out-Null
$lnk = (New-Object -ComObject WScript.Shell).CreateShortcut("$links\sub\Example.lnk")
$lnk.TargetPath = "$env:WINDIR\notepad.exe"; $lnk.Hotkey = 'Ctrl+Alt+K'; $lnk.Save()
Assert ((Invoke-App Hotkey FindLink @($links, 3, 75)) -like '*Example.lnk') 'finds a shortcut file using the keys'
Assert (-not (Invoke-App Hotkey FindLink @($links, 3, 74))) 'unused keys find nothing'
Remove-Item -LiteralPath $links -Recurse -Force

$zip = "$PSScriptRoot\dist\SudoVDA-1.10.9.289.zip"
Invoke-App Driver CheckPinned @(, [IO.File]::ReadAllBytes($zip))
'PASS: release zip matches the pinned hash'
Assert (Throws { Invoke-App Driver CheckPinned @(, [byte[]](1, 2, 3)) }) 'wrong download refused'
$out = "$([IO.Path]::GetTempPath())ScreenOff-test-$([guid]::NewGuid())"
Invoke-App Driver Stage @($zip, $out)
Assert ((Get-ChildItem $out).Count -eq 5) 'zip stages the 5 driver files'
Assert ((Invoke-App Driver Certificate @($zip)).Subject -eq 'CN=sudovda@su.mk') 'certificate read from zip'
Assert (Throws { Invoke-App Driver Stage @("$PSScriptRoot\build.ps1", "$out\x") }) 'folder without driver files refused'
Remove-Item -LiteralPath $out -Recurse -Force

$a = @($null, $null)
$installed = $asm.GetType('Driver').GetMethod('Installed', $flags).Invoke($null, $a)
"INFO: installed=$installed version=$($a[0]) inf=$($a[1])"
