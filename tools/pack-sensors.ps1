# Builds DataHUD Sensors, the background part that reads CPU temperature, power and FPS, and packs DataHUD-Sensors.zip. It installs nothing.
# Two programs of others go in unchanged. Put them in the folder given with -Parts:
#   PresentMon.exe     Intel PresentMon 2.6.1, https://github.com/GameTechDev/PresentMon/releases
#   PawnIO_setup.exe   PawnIO 2.2.0, https://github.com/namazso/PawnIO.Setup/releases
# Anything but exactly these files is refused. Usage: tools\pack-sensors.ps1 -Parts folder [-Out folder]
param([Parameter(Mandatory)][string]$Parts, [string]$Out = "$PSScriptRoot\..\dist")
$ErrorActionPreference = 'Stop'; $root = (Resolve-Path "$PSScriptRoot\..\sensors").Path
New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path; $pack = "$Out\DataHUD Sensors"
dotnet build "$root\service\service.csproj" -c Release -v quiet -nologo; if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
if (Test-Path $pack) { Remove-Item "$pack\*" -Recurse -Force } else { New-Item -ItemType Directory $pack | Out-Null }
$known = @{ 'PresentMon.exe' = '809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a'; 'PawnIO_setup.exe' = '1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032' }
foreach ($one in $known.Keys) { $from = (Get-ChildItem $Parts -Recurse -File -Filter $one | Select-Object -First 1).FullName; if (-not $from -or (Get-FileHash $from).Hash -ne $known[$one]) { throw "$one is missing or not the reviewed version" }; Copy-Item $from $pack }
Copy-Item "$root\service\bin\real\DataHUD Sensors.exe", "$root\service\bin\real\DataHUD Sensors.exe.config", "$root\licenses.txt" $pack
$zip = "$Out\DataHUD-Sensors.zip"; Compress-Archive -Path "$pack\*" -DestinationPath $zip -Force
"$zip  $([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB  sha256 $((Get-FileHash $zip).Hash.ToLower())"
