# Builds DataHUD and DataHUD Lite and packs the zips people download. Usage: tools\build.ps1 [-Version 1.0.1] [-Out folder]
param([string]$Version, [string]$Out = "$PSScriptRoot\..\dist")
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path
$more = @(); if ($Version) { $more += "-p:Version=$Version" }
dotnet publish "$root\src\DataHUD.csproj" -c Release -r win-x64 --self-contained -o "$Out\program" -v quiet -nologo @more
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
$pack = "$Out\DataHUD Setup"; New-Item -ItemType Directory -Force $pack | Out-Null
Copy-Item "$Out\program\DataHUD.exe" "$pack\DataHUD Setup.exe" -Force
Copy-Item "$root\package\read-me.txt" "$pack\Read Me.txt" -Force
dotnet build "$root\lite\DataHUD-Lite.csproj" -c Release -o "$Out\lite" -v quiet -nologo @more
if ($LASTEXITCODE -ne 0) { throw 'The build of Lite failed.' }
$small = "$Out\DataHUD Lite Setup"; New-Item -ItemType Directory -Force $small | Out-Null
Copy-Item "$Out\lite\DataHUD Lite.exe" "$small\DataHUD Lite.exe" -Force
Copy-Item "$root\package\read-me-lite.txt" "$small\Read Me.txt" -Force
foreach ($one in @($pack, "$Out\DataHUD-Setup.zip"), @($small, "$Out\DataHUD-Lite.zip")) {
    Compress-Archive -Path $one[0] -DestinationPath $one[1] -Force
    "$($one[1])  $([math]::Round((Get-Item $one[1]).Length / 1MB, 1)) MB  sha256 $((Get-FileHash $one[1]).Hash.ToLower())"
}
