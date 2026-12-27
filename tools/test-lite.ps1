# Installs an older DataHUD Lite into a throwaway folder, lets it update itself, and removes it. Usage: test-lite.ps1 -Old zip -New zip -Version 1.1.0 -Sig signature
param([string]$Old, [string]$New, [string]$Version, [string]$Sig, [string]$Work = "$env:TEMP\datahud-litetest-work")
$ErrorActionPreference = 'Stop'; $key = 'Software\DataHUDLiteTest'; $bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $what" }
if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }; New-Item -ItemType Directory "$Work\data", "$Work\feed" | Out-Null
Expand-Archive $Old "$Work\old"; Copy-Item $New "$Work\feed\DataHUD-Lite.zip"; $setup = (Get-ChildItem "$Work\old" -Recurse -Filter '*.exe').FullName; $root = "$Work\installed"; $exe = "$root\DataHUD Lite\DataHUD Lite.exe"
function Mine { @(Get-Process 'DataHUD Lite' -ea 0 | Where-Object { $_.Path -like "$Work\*" -or $_.Path -like "$env:TEMP\DataHUD Lite Update\*" }) }
function Feed($sha, $sig) { $a = @(@{ name = 'DataHUD-Lite.zip'; browser_download_url = "$Work\feed\DataHUD-Lite.zip"; digest = "sha256:$sha" }); if ($sig) { Copy-Item $sig "$Work\feed\DataHUD-Lite.zip.sig"; $a += @{ name = 'DataHUD-Lite.zip.sig'; browser_download_url = "$Work\feed\DataHUD-Lite.zip.sig" } }; [IO.File]::WriteAllText("$Work\feed\latest.json", (@{ tag_name = "v$Version"; assets = $a } | ConvertTo-Json -Depth 4)) }
$test = "--test-root `"$root`" --test-key $key --data `"$Work\data`""; $run = "$test --feed `"$Work\feed\latest.json`" --update-now"; $sha = (Get-FileHash $New).Hash.ToLower()
function Refuses($what, $words) { Remove-Item "$Work\data\update.txt" -ea 0; $p = Start-Process $exe $run -PassThru; for ($i = 0; $i -lt 40 -and -not (Test-Path "$Work\data\update.txt"); $i++) { Start-Sleep -Milliseconds 250 }; Start-Sleep -Milliseconds 300; $said = "$(Get-Content "$Work\data\update.txt" -ea 0)"; Check "$what ($said)" ($said -like "*$words*" -and -not $p.HasExited); Stop-Process -Id $p.Id -Force; $p.WaitForExit() }

Start-Process $setup "--setup --quiet $test" -Wait; $was = (Get-Item $exe).VersionInfo.ProductVersion
Check "installed $was" (Test-Path $exe); Check 'starts with Windows, in the apps list, in the Start menu' ((Get-ItemProperty "HKCU:\$key\Run").'DataHUD Lite' -eq "`"$exe`" --startup" -and (Get-ItemProperty "HKCU:\$key\Uninstall\DataHUD Lite").DisplayVersion -eq $was -and (Test-Path "$root\Start Menu\DataHUD Lite.lnk"))
[IO.File]::WriteAllText("$Work\data\settings.txt", "CheckUpdates=0`r`nFahrenheit=1`r`nHidden=1`r`n")
Feed $sha $null; Refuses 'unsigned is refused' "isn't signed"; Feed ('0' * 64) $Sig; Refuses 'a signature for another file is refused' "isn't signed"
$other = "$Work\other.sig"; [IO.File]::WriteAllText($other, [Convert]::ToBase64String((New-Object byte[] 64))); Feed $sha $other; Refuses 'a made-up signature is refused' "isn't signed"
Add-Content "$Work\feed\DataHUD-Lite.zip" 'x'; Feed $sha $Sig; Refuses 'a changed download is refused' 'damaged'; Copy-Item $New "$Work\feed\DataHUD-Lite.zip" -Force
Set-ItemProperty "HKCU:\$key\Run" 'DataHUD Lite' 'mine'; Feed $sha $Sig; $p = Start-Process $exe $run -PassThru; $t = Get-Date
for ($i = 0; $i -lt 80; $i++) { Start-Sleep -Milliseconds 250; if ($p.HasExited -and (Mine | Where-Object { $_.Path -eq $exe -and $_.Id -ne $p.Id })) { break } }
Check "updated itself in $([int]((Get-Date) - $t).TotalSeconds) s" ((Get-Item $exe).VersionInfo.ProductVersion -eq $Version -and $p.HasExited -and @(Mine).Count -eq 1)
Check 'settings and start choice kept' ((Get-Content "$Work\data\settings.txt" -Raw) -match 'Fahrenheit=1' -and (Get-ItemProperty "HKCU:\$key\Run").'DataHUD Lite' -eq 'mine' -and (Get-ItemProperty "HKCU:\$key\Uninstall\DataHUD Lite").DisplayVersion -eq $Version)
Remove-Item "$Work\data\update.txt" -ea 0; Start-Process $exe "--uninstall --quiet $test" -Wait; Start-Sleep 1; Check 'removed cleanly' (-not (Test-Path $exe) -and -not (Test-Path "$root\DataHUD Lite") -and -not (Test-Path "$Work\data") -and -not (Test-Path "HKCU:\$key\Uninstall\DataHUD Lite") -and -not (Get-ItemProperty "HKCU:\$key\Run").'DataHUD Lite' -and -not (Test-Path "$root\Start Menu\DataHUD Lite.lnk") -and @(Mine).Count -eq 0)
# Someone who never changed a setting has no data folder; the program still has to go.
Expand-Archive $New "$Work\new"; $fresh = (Get-ChildItem "$Work\new" -Recurse -Filter '*.exe').FullName; $none = $test -replace 'data"$', 'none"'
Start-Process $fresh "--setup --quiet $none" -Wait; $there = Test-Path $exe; Start-Process $exe "--uninstall --quiet $none" -Wait; Start-Sleep 1; Check 'removed without a data folder' ($there -and -not (Test-Path "$root\DataHUD Lite") -and -not (Test-Path "$Work\none"))
Mine | ForEach-Object { Stop-Process -Id $_.Id -Force }; Remove-Item "HKCU:\$key" -Recurse; Start-Sleep 1; Remove-Item $Work -Recurse -Force; Remove-Item "$env:TEMP\DataHUD Lite Update" -Recurse -Force -ea 0
"failures $bad"; exit $bad
