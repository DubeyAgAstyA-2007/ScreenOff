# Self-check for the shortcut rules and the driver file handling. Installs nothing.
# Run after scripts\build.ps1; the driver checks need drivers\SudoVDA-1.10.9.289.zip.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root\ScreenOff.exe"))
$flags = [Reflection.BindingFlags]'Public,NonPublic,Static'
function Invoke-App($type, $name, [object[]]$a) { ($asm.GetType($type).GetMethods($flags) | Where-Object { $_.Name -eq $name -and $_.GetParameters().Count -eq $a.Count } | Select-Object -First 1).Invoke($null, $a) }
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

Assert ((Invoke-App Pad Text @([long]0x30)) -eq 'View + Menu') 'default controller combo text'
Assert (Invoke-App Pad Valid @([long]0x300)) 'LB+RB accepted'
Assert (-not (Invoke-App Pad Valid @([long]0x1000))) 'single button refused'
Assert (-not (Invoke-App Pad Valid @([long]1 -shl 60))) 'unknown bits refused'
Assert ((Invoke-App Pad Text @([long]0x800 -bor ([long]1 -shl 22))) -eq 'RT + Button 7') 'trigger and other-controller button named'
Assert (Invoke-App Pad Valid @(([long]1 -shl 16) -bor ([long]1 -shl 17))) 'two generic buttons accepted'
Assert (Invoke-App Pad Valid @([long]0x100 -bor 0x200 -bor 0x1000)) '3-button combo accepted'
Assert (Invoke-App Pad Valid @([long]0x100 -bor 0x200 -bor 0x1000 -bor 0x2000)) '4-button combo accepted'
Assert ((Invoke-App Pad Text @([long]0x100 -bor 0x200 -bor 0x1000)) -eq 'LB + RB + A') '3-button combo named'
Assert ((Invoke-App Pad Pov @(4500)) -eq (([long]1 -shl 48) -bor ([long]1 -shl 51))) 'D-pad diagonal holds up and right'
Assert ((Invoke-App Pad Pov @(0xFFFF)) -eq 0) 'centred D-pad holds nothing'
Assert ((Invoke-App Pad Clean @([long]0x1000 -bor ([long]1 -shl 16))) -eq 0x1000) 'XInput names win over the same pad seen as generic'
Assert ((Invoke-App Pad Stick @(0, 30000, 52)) -eq ([long]1 -shl 52)) 'stick pushed up'
Assert ((Invoke-App Pad Stick @(30000, -30000, 56)) -eq (([long]1 -shl 57) -bor ([long]1 -shl 59))) 'right stick diagonal holds down and right'
Assert ((Invoke-App Pad Stick @(15000, -15000, 52)) -eq 0) 'small stick drift ignored'
Assert ((Invoke-App Pad Text @([long]0x100 -bor ([long]1 -shl 52))) -eq 'LB + Left stick up') 'stick combo named'
Assert ((Invoke-App Pad Clean @([long]0x100 -bor ([long]1 -shl 52) -bor ([long]1 -shl 16))) -eq ([long]0x100 -bor ([long]1 -shl 52))) 'Clean keeps stick pushes'

# Steam log lines taken from a real console_log.txt.
Invoke-App SteamLog Reset @() | Out-Null
$t = '[2026-08-19 18:37:03] Session state '
Assert ((Invoke-App SteamLog Feed @("${t}Negotiating -> StreamStarting`r`n${t}StreamStarting -> Stream")) -eq 0) 'half-written line waits'
Assert ((Invoke-App SteamLog Feed @("ing`r`n")) -eq 1) 'stream start detected'
Assert ((Invoke-App SteamLog Feed @("[x] Got control packet k_EStreamControlVideoDecoderInfo`n")) -eq 0) 'other lines ignored'
Assert ((Invoke-App SteamLog Feed @("${t}Streaming -> StreamStopping`n${t}StreamStopping -> Idle`n")) -eq -1) 'stream stop detected once'
Assert ((Invoke-App SteamLog Feed @("${t}Authenticating -> NetworkTest`n${t}NetworkTest -> StreamStopping`n${t}StreamStopping -> Idle`n")) -eq 0) 'failed connect is not a stop'
Invoke-App SteamLog Feed @("${t}StreamStarting -> Streaming`n") | Out-Null
Assert ((Invoke-App SteamLog Feed @("[2026-08-19 19:00:00] Client version: 1796257707`n")) -eq -1) 'Steam restart ends the stream'
Invoke-App SteamLog Reset @() | Out-Null

# Theme: OLED only darkens Night mode; Day darkens the accent.
$st = $asm.GetType('Settings'); $th = $asm.GetType('Theme')
function Set-Look($mode, $oled) { $st.GetField('ThemeMode').SetValue($null, $mode); $st.GetField('Oled').SetValue($null, $oled); Invoke-App Theme Apply @() }
$black = [Drawing.Color]::Black.ToArgb()
Set-Look 1 $true | Out-Null
Assert ($th.GetField('Back').GetValue($null).ToArgb() -eq $black) 'Night + OLED is pure black'
Assert (-not (Set-Look 1 $true)) 'same theme again does not rebuild'
Set-Look 2 $true | Out-Null
Assert ($th.GetField('Back').GetValue($null).ToArgb() -ne $black) 'Day ignores OLED'
Assert ($th.GetProperty('Accent').GetValue($null).R -lt 0xFF) 'Day darkens the accent'
Set-Look 1 $false | Out-Null
Assert ($th.GetField('Back').GetValue($null).ToArgb() -ne $black) 'Night without OLED is not black'

# Scale steps count from the recommended one. Example: recommended 150% (min -2), largest allowed 3 steps up.
Assert ((Invoke-App VirtualDisplay ScaleStep @(100, -2, 3)) -eq -2) '100% is 2 steps below 150%'
Assert ((Invoke-App VirtualDisplay ScaleStep @(150, -2, 3)) -eq 0) 'recommended scale is step 0'
Assert ((Invoke-App VirtualDisplay ScaleStep @(0, -2, 3)) -eq 0) 'Windows default is step 0'
Assert ((Invoke-App VirtualDisplay ScaleStep @(300, -2, 3)) -eq [int]::MinValue) 'too large for the resolution refused'
Assert ((Invoke-App VirtualDisplay ScaleStep @(110, -2, 3)) -eq [int]::MinValue) 'non-Windows step refused'

# Steam shortcuts.vdf: binary KeyValues (0x00 object, 0x01 string, 0x02 int32, 0x08 end).
$b = New-Object Collections.Generic.List[byte]
function Add-Key($type, $key) { $b.Add($type); $b.AddRange([Text.Encoding]::UTF8.GetBytes($key)); $b.Add(0) }
function Add-Entry($index, $id, $exe) {
    Add-Key 0 $index
    Add-Key 2 'appid'; $b.AddRange([BitConverter]::GetBytes([uint32]$id))
    Add-Key 1 'AppName'; $b.AddRange([Text.Encoding]::UTF8.GetBytes('x')); $b.Add(0)
    Add-Key 1 'Exe'; $b.AddRange([Text.Encoding]::UTF8.GetBytes($exe)); $b.Add(0)
    Add-Key 0 'tags'; $b.Add(8); $b.Add(8)
}
Add-Key 0 'shortcuts'; Add-Entry '0' 2147483649 '"C:\Games\a.exe"'; Add-Entry '1' 3237998081 '"D:\Tools\ScreenOff Toggle.exe"'; $b.Add(8); $b.Add(8)
$vdf = $b.ToArray()
Assert ((Invoke-App SteamArt FindAppId @($vdf, 'screenoff toggle.exe')) -eq 3237998081) 'Steam entry found by exe name'
Assert ((Invoke-App SteamArt FindAppId @($vdf, 'ScreenOff.exe')) -eq 0) 'missing Steam entry gives 0'
$m = $asm.GetType('SteamArt').GetMethods() | Where-Object { $_.Name -eq 'FindAppId' -and $_.GetParameters().Count -eq 3 }
$saved = @($vdf, 'ScreenOff Toggle.exe', $null); $m.Invoke($null, $saved) | Out-Null
Assert ($saved[2] -eq '"D:\Tools\ScreenOff Toggle.exe"') 'Steam entry gives its saved path' 
Assert ((Invoke-App SteamArt FindAppId @([byte[]](0, 115, 0, 0, 49), 'x.exe')) -eq 0) 'broken shortcuts file gives 0'
$art = Invoke-App SteamArt Draw @(0, [Drawing.Color]::Gold)
Assert ($art.Width -eq 600 -and $art.Height -eq 900) 'Steam cover is 600x900'
$art.Dispose()

# Apps that turn the screen off: '|'-separated paths, empty parts ignored.
$apps = Invoke-App Settings Apps @('C:\Games\a.exe||D:\b.exe')
Assert ($apps.Count -eq 2 -and $apps[1] -eq 'D:\b.exe') 'app list splits on |'
Assert ((Invoke-App Settings Apps @('')).Count -eq 0) 'empty app list'

# Multi-screen: the virtual screen sits at 0,0; kept screens keep their places relative to each other, to its right.
$pts = Invoke-App Monitors Arrange @([Drawing.Size]::new(2560, 1440), [Drawing.Rectangle[]]@([Drawing.Rectangle]::new(-1920, 0, 1920, 1080)))
Assert ($pts[0] -eq [Drawing.Point]::new(2560, 0)) 'kept screen moves right of the virtual one'
$pts = Invoke-App Monitors Arrange @([Drawing.Size]::new(1920, 1080), [Drawing.Rectangle[]]@([Drawing.Rectangle]::new(0, 0, 1920, 1080), [Drawing.Rectangle]::new(1920, -200, 1280, 1024)))
Assert ($pts[0] -eq [Drawing.Point]::new(1920, 200) -and $pts[1] -eq [Drawing.Point]::new(3840, 0)) 'two kept screens keep their layout'
Assert ((Invoke-App Monitors Arrange @([Drawing.Size]::new(1920, 1080), [Drawing.Rectangle[]]@())).Length -eq 0) 'no kept screens, no positions'
function New-Mon($id, $builtIn) { $m = $asm.CreateInstance('MonitorInfo'); $m.Id = $id; $m.BuiltIn = $builtIn; $m }
$lap = New-Mon 'lap' $true; $ext = New-Mon 'ext' $false; $ext2 = New-Mon 'ext2' $false
$list = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($asm.GetType('MonitorInfo')))
$list.Add($lap); $list.Add($ext)
Assert (Invoke-App Screens TurnsOff @($lap, $list)) 'laptop screen turns off by default'
Assert (-not (Invoke-App Screens TurnsOff @($ext, $list))) 'external screen stays on by default'
$list.Clear(); $list.Add($ext); $list.Add($ext2)
Assert ((Invoke-App Screens TurnsOff @($ext, $list)) -and (Invoke-App Screens TurnsOff @($ext2, $list))) 'desktop: every screen turns off by default'
$st.GetField('MonOff').GetValue($null)['ext2'] = $false
Assert (-not (Invoke-App Screens TurnsOff @($ext2, $list))) 'saved choice wins over the default'
$st.GetField('MonOff').GetValue($null).Clear()

$zip = "$root\drivers\SudoVDA-1.10.9.289.zip"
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
