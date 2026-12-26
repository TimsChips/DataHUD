# Builds DataHUD and packs the zip people download. Usage: tools\build.ps1 [-Version 1.0.1] [-Out folder]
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
$zip = "$Out\DataHUD-Setup.zip"
Compress-Archive -Path $pack -DestinationPath $zip -Force
"$zip  $([math]::Round((Get-Item $zip).Length / 1MB)) MB  sha256 $((Get-FileHash $zip).Hash.ToLower())"
