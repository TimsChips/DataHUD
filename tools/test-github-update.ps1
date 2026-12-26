# Installs an older-numbered build into a throwaway folder and lets it update itself from the real GitHub release.
# Usage: test-github-update.ps1 -Old zip
param([string]$Old, [string]$Work = "$env:TEMP\datahud-githubtest-work")
$ErrorActionPreference = 'Stop'; $key = 'Software\DataHUDGithubTest'
if (Test-Path $Work) { Remove-Item $Work -Recurse -Force }; New-Item -ItemType Directory "$Work\data" | Out-Null
Expand-Archive $Old "$Work\old"; $root = "$Work\installed"; $exe = "$root\DataHUD\DataHUD.exe"
function Mine { @(Get-Process DataHUD, 'DataHUD Setup' -ea 0 | Where-Object { $_.Path -like "$Work\*" -or $_.Path -like "$env:TEMP\DataHUD Update\*" }) }
Start-Process (Get-ChildItem "$Work\old" -Recurse -Filter "*Setup.exe").FullName "--setup --quiet --test-root `"$root`" --test-key $key" -Wait
"installed: $((Get-Item $exe).VersionInfo.ProductVersion)"
[IO.File]::WriteAllText("$Work\data\settings.json", '{"Strip":false,"Ping":false,"CheckUpdates":false,"StripText":"#FF8AD8"}')
$p = Start-Process $exe "--data `"$Work\data`" --feed github --test-root `"$root`" --test-key $key --update-now" -PassThru; $t = Get-Date
for ($i = 0; $i -lt 120; $i++) { Start-Sleep -Milliseconds 500; if ((Test-Path "$Work\data\update.txt") -or ($p.HasExited -and (Mine | Where-Object { $_.Path -eq $exe -and $_.Id -ne $p.Id }))) { break } }
"now: $((Get-Item $exe).VersionInfo.ProductVersion) after $([int]((Get-Date) - $t).TotalSeconds)s; old copy closed $($p.HasExited); new copy running $(@(Mine | Where-Object { $_.Path -eq $exe }).Count -eq 1); problem: $(Get-Content "$Work\data\update.txt" -ea 0)"
"program sha256: $((Get-FileHash $exe).Hash.ToLower())"
Start-Sleep 5; "settings kept: $((Get-Content "$Work\data\settings.json" -Raw) -match 'FF8AD8'); download removed: $(-not (Test-Path "$env:TEMP\DataHUD Update"))"
Mine | ForEach-Object { Stop-Process -Id $_.Id -Force }; Remove-Item "HKCU:\$key" -Recurse; Start-Sleep 1; Remove-Item $Work -Recurse -Force
