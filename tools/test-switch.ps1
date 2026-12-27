# Checks that DataHUD Lite and the full DataHUD never run together, in a throwaway folder. Usage: test-switch.ps1 -Full zip -Lite zip -Part setup, both or menu. The parts can run at the same time. menu needs both zips signed, with the .sig next to them
param([string]$Full, [string]$Lite, [string]$Part, [string]$Version = "9.9.9", [string]$Work = "$env:TEMP\datahud-switchtest-$Part")
$ErrorActionPreference = 'Stop'; $key = "Software\DataHUDSwitchTest$Part"; $bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "$(if ($ok) { 'ok  ' } else { 'FAIL' }) $what" }
function Running($name) { @(Get-Process $name -ea 0 | Where-Object { $_.Path -like "$Work\*" }).Count }
function Starts($name) { $null -ne (Get-ItemProperty "HKCU:\$key\Run" -ea 0).$name }
function Lists($name) { Test-Path "HKCU:\$key\Uninstall\$name" }
function Close { Get-Process DataHUD, 'DataHUD Lite' -ea 0 | Where-Object { $_.Path -like "$Work\*" } | Stop-Process -Force; Start-Sleep 1 }
if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }; New-Item -ItemType Directory "$Work\df", "$Work\dl" | Out-Null; Remove-Item "HKCU:\$key" -Recurse -ea 0
Expand-Archive $Full "$Work\f"; Expand-Archive $Lite "$Work\l"; $fs = (Get-ChildItem "$Work\f" -Recurse -Filter '*Setup.exe').FullName; $ls = (Get-ChildItem "$Work\l" -Recurse -Filter '*.exe').FullName; $root = "$Work\in"
$t = "--test-root `"$root`" --test-key $key"; $fe = "$root\DataHUD\DataHUD.exe"; $le = "$root\DataHUD Lite\DataHUD Lite.exe"
[IO.File]::WriteAllText("$Work\df\settings.json", '{"CheckUpdates":false,"Ping":false}'); [IO.File]::WriteAllText("$Work\dl\settings.txt", "CheckUpdates=0`r`n"); [IO.File]::WriteAllText("$Work\df\sessions.jsonl", "kept`r`n")
function Go($exe, $more) { $p = Start-Process $exe "$more $t" -PassThru; if (-not $p.WaitForExit(30000)) { throw "$exe did not finish" } } # not -Wait, which also waits for the program it starts
function LiteSetup { Go $ls "--setup --quiet --data `"$Work\dl`"" }
function OpenLite($more) { $p = Start-Process $le "--data `"$Work\dl`" $more $t" -PassThru; Start-Sleep 5; $p }
function OpenFull { Start-Process $fe "--data `"$Work\df`""; Start-Sleep 7 }
function Wait($what) { for ($i = 0; $i -lt 60 -and -not (& $what); $i++) { Start-Sleep -Milliseconds 500 }; [bool](& $what) }
try {
    if ($Part -eq 'setup') {
        LiteSetup; $p = OpenLite; Check 'Lite is on this PC and runs' (-not $p.HasExited -and (Starts 'DataHUD Lite'))
        Go $fs '--setup --quiet'; Start-Sleep 1
        Check 'installing the full one removes Lite' ($p.HasExited -and -not (Starts 'DataHUD Lite') -and -not (Lists 'DataHUD Lite') -and -not (Test-Path "$root\DataHUD Lite") -and -not (Test-Path "$root\Start Menu\DataHUD Lite.lnk") -and (Starts 'DataHUD') -and (Test-Path $fe))
        Check 'and keeps its settings' (Test-Path "$Work\dl\settings.txt")
        OpenFull; LiteSetup; Start-Sleep 1
        Check 'installing Lite removes the full one' ((Running 'DataHUD') -eq 0 -and -not (Starts 'DataHUD') -and -not (Lists 'DataHUD') -and -not (Test-Path "$root\DataHUD") -and (Starts 'DataHUD Lite') -and (Test-Path $le))
        Check 'and keeps its settings and game history' ((Test-Path "$Work\df\settings.json") -and (Get-Content "$Work\df\sessions.jsonl") -eq 'kept')
    }
    if ($Part -eq 'both') { # as 1.1.0 and 1.1.1 left it
        LiteSetup; Copy-Item "$root\DataHUD Lite" "$Work\keep" -Recurse; Go $fs '--setup --quiet'; Copy-Item "$Work\keep" "$root\DataHUD Lite" -Recurse; Set-ItemProperty "HKCU:\$key\Run" 'DataHUD Lite' "`"$le`" --startup"
        $p = OpenLite '--startup'; Check 'at sign-in Lite stays off when the full one starts with Windows' $p.HasExited
        $p = OpenLite; Check 'Lite can still be opened while the full one is closed' (-not $p.HasExited)
        OpenFull; Check 'it closes when the full one opens' (Wait { $p.HasExited })
        $p = OpenLite; Check 'and does not open next to it' $p.HasExited
        Get-Process DataHUD | Where-Object { $_.Path -like "$Work\*" } | Stop-Process -Force; Start-Sleep 5; Check 'and does not come back when that one closes' ((Running 'DataHUD Lite') -eq 0)
        $p = OpenLite; Go $fs "--apply 1.1.1 --data `"$Work\df`""; Start-Sleep 5
        Check 'an update of the full one turns Lite off for good, without removing it' ($p.HasExited -and -not (Starts 'DataHUD Lite') -and (Test-Path $le) -and (Running 'DataHUD') -eq 1)
    }
    if ($Part -eq 'menu') { # what Switch in the menus does, there and back, with one data folder for both
        New-Item -ItemType Directory "$Work\feed" | Out-Null; $assets = foreach ($z in @($Full, 'DataHUD-Setup.zip'), @($Lite, 'DataHUD-Lite.zip')) { Copy-Item $z[0] "$Work\feed\$($z[1])"; Copy-Item "$($z[0]).sig" "$Work\feed\$($z[1]).sig"; @{ name = $z[1]; browser_download_url = "$Work\feed\$($z[1])"; digest = "sha256:$((Get-FileHash $z[0]).Hash.ToLower())" }; @{ name = "$($z[1]).sig"; browser_download_url = "$Work\feed\$($z[1]).sig" } }
        [IO.File]::WriteAllText("$Work\feed\latest.json", (@{ tag_name = "v$Version"; assets = @($assets) } | ConvertTo-Json -Depth 4)); [IO.File]::WriteAllText("$Work\df\settings.txt", "CheckUpdates=0`r`nFahrenheit=1`r`n")
        $go = "--data `"$Work\df`" --feed `"$Work\feed\latest.json`" --switch-now $t"; Go $fs '--setup --quiet'
        $sig = Get-Content "$Work\feed\DataHUD-Lite.zip.sig" -Raw; Copy-Item "$Work\feed\DataHUD-Setup.zip.sig" "$Work\feed\DataHUD-Lite.zip.sig" -Force; $p = Start-Process $fe $go -PassThru
        Check 'a wrong signature is refused and the full one stays' ((Wait { (Get-Content "$Work\df\update.txt" -ea 0) -match "isn't signed" }) -and -not $p.HasExited -and -not (Test-Path $le)); Close; [IO.File]::WriteAllText("$Work\feed\DataHUD-Lite.zip.sig", $sig)
        $at = Get-Date; $p = Start-Process $fe $go -PassThru; $ok = Wait { $p.HasExited -and (Running 'DataHUD Lite') -eq 1 }
        Check "full to Lite in $([int]((Get-Date) - $at).TotalSeconds) s" ($ok -and (Running 'DataHUD') -eq 0 -and -not (Test-Path $fe) -and (Starts 'DataHUD Lite') -and -not (Starts 'DataHUD')); Close
        $keptFull = "$root\DataHUD Lite\Other Version\DataHUD.exe"; Check 'the full one is kept for switching back' (Test-Path $keptFull)
        Remove-ItemProperty "HKCU:\$key\Run" 'DataHUD Lite'; Rename-Item "$Work\feed" 'gone'; Remove-Item "$Work\df\update.txt" -ea 0; $at = Get-Date; $p = Start-Process $le $go -PassThru; $ok = Wait { $p.HasExited -and (Running 'DataHUD') -eq 1 }
        Check "back to full without internet or a download in $([int]((Get-Date) - $at).TotalSeconds) s, still not starting with Windows" ($ok -and (Running 'DataHUD Lite') -eq 0 -and -not (Test-Path $le) -and -not (Starts 'DataHUD') -and -not (Starts 'DataHUD Lite'))
        Check 'nothing of Lite is left but the kept copy' ((Wait { -not (Test-Path "$root\DataHUD Lite") }) -and (Test-Path "$root\DataHUD\Other Version\DataHUD Lite.exe")); Close
        $at = Get-Date; $p = Start-Process $fe $go -PassThru; $ok = Wait { $p.HasExited -and (Running 'DataHUD Lite') -eq 1 }; Check "and to Lite again in $([int]((Get-Date) - $at).TotalSeconds) s" ($ok -and (Wait { -not (Test-Path "$root\DataHUD") })); Close
        Rename-Item "$Work\gone" 'feed'; Remove-Item "$root\DataHUD Lite\Other Version" -Recurse; $p = Start-Process $le $go -PassThru; Check 'Lite downloads the full one when there is no kept copy' (Wait { $p.HasExited -and (Running 'DataHUD') -eq 1 })
        Check 'settings and game history of both are kept' ((Get-Content "$Work\df\settings.txt" -Raw) -match 'Fahrenheit=1' -and (Get-Content "$Work\df\sessions.jsonl")[0] -match 'k')
        Check 'downloads are tidied up' (Wait { -not (Test-Path "$env:TEMP\DataHUD Update") -and -not (Test-Path "$env:TEMP\DataHUD Lite Update") })
        Close; Go $fe "--uninstall --quiet --data `"$Work\none`""; Check 'removing it takes the kept copy along' (Wait { -not (Test-Path "$root\DataHUD") })
    }
} finally { Close; Remove-Item "HKCU:\$key" -Recurse -ea 0; Remove-Item $Work -Recurse -Force -ea 0 }
"failures $bad"
