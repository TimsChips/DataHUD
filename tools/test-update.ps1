# Installs an older build into a throwaway folder and lets it update itself to a newer one. Usage: test-update.ps1 -Old zip -New zip -Version 1.1.0 -Sig signature (without one, a build from 1.0.6 on has to refuse)
param([string]$Old, [string]$New, [string]$Version, [string]$Sig, [string]$Work = "$env:TEMP\datahud-updatetest-work")
$ErrorActionPreference = 'Stop'; $key = 'Software\DataHUDUpdateTest'
if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }; New-Item -ItemType Directory "$Work\data", "$Work\feed" | Out-Null
Expand-Archive $Old "$Work\old"; $asset = Split-Path $New -Leaf; Copy-Item $New "$Work\feed\$asset"; if ($Sig) { Copy-Item $Sig "$Work\feed\$asset.sig" }
$setup = (Get-ChildItem "$Work\old" -Recurse -Filter "*Setup.exe").FullName; $root = "$Work\installed"; $exe = "$root\DataHUD\DataHUD.exe"
function Settings { [IO.File]::WriteAllText("$Work\data\settings.json", '{"Strip":false,"Ping":false,"CheckUpdates":false,"StripText":"#FF8AD8"}') }
function Feed($sha) { [IO.File]::WriteAllText("$Work\feed\latest.json", (@{ tag_name = "v$Version"; assets = @(@{ name = $asset; browser_download_url = "$Work\feed\$asset"; size = (Get-Item $New).Length; digest = "sha256:$sha" }; if ($Sig) { @{ name = "$asset.sig"; browser_download_url = "$Work\feed\$asset.sig" } }) } | ConvertTo-Json -Depth 4)) }
function Mine { @(Get-Process DataHUD, 'DataHUD Setup' -ea 0 | Where-Object { $_.Path -like "$Work\*" -or $_.Path -like "$env:TEMP\DataHUD Update\*" }) }
$run = "--data `"$Work\data`" --feed `"$Work\feed\latest.json`" --test-root `"$root`" --test-key $key"
Start-Process $setup "--setup --quiet --test-root `"$root`" --test-key $key" -Wait
$was = (Get-Item $exe).VersionInfo.ProductVersion; "installed: $was"
Settings; Feed ('0' * 64); $p = Start-Process $exe "$run --update-now" -PassThru
for ($i = 0; $i -lt 40 -and -not (Test-Path "$Work\data\update.txt"); $i++) { Start-Sleep -Milliseconds 500 }
"wrong fingerprint: $(Get-Content "$Work\data\update.txt" -ea 0); still $((Get-Item $exe).VersionInfo.ProductVersion), still running $(-not $p.HasExited)"
Stop-Process -Id $p.Id -Force; Start-Sleep 1
Feed (Get-FileHash $New).Hash.ToLower(); $p = Start-Process $exe "$run --update-now" -PassThru; $t = Get-Date
for ($i = 0; $i -lt 90; $i++) { Start-Sleep -Milliseconds 500; if ($p.HasExited -and (Mine | Where-Object { $_.Path -eq $exe -and $_.Id -ne $p.Id })) { break } }
"updated: $((Get-Item $exe).VersionInfo.ProductVersion) after $([int]((Get-Date) - $t).TotalSeconds)s; old copy closed $($p.HasExited); new copy running $(@(Mine | Where-Object { $_.Path -eq $exe }).Count -eq 1)"
Start-Sleep 5; "settings kept: $((Get-Content "$Work\data\settings.json" -Raw) -match 'FF8AD8'); apps list says $((Get-ItemProperty "HKCU:\$key\Uninstall\DataHUD").DisplayVersion); download removed: $(-not (Test-Path "$env:TEMP\DataHUD Update"))"
Mine | ForEach-Object { Stop-Process -Id $_.Id -Force }; Remove-Item "HKCU:\$key" -Recurse; Start-Sleep 1; Remove-Item $Work -Recurse -Force
