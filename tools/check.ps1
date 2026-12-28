# Runs every check, for DataHUD, DataHUD Lite and DataHUD Sensors, and ends with an error if one fails. Usage: tools\check.ps1
$ErrorActionPreference = 'Stop'; $all = 0
foreach ($project in 'tests', 'tests\lite') {
    $work = Join-Path ([IO.Path]::GetTempPath()) ('datahud-checks-' + [Guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $work | Out-Null
    try { $out = @(dotnet run --project "$PSScriptRoot\..\$project" -- $work); $code = $LASTEXITCODE } finally { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
    $bad = @($out | Where-Object { $_ -clike 'FAIL *' }); $good = @($out | Where-Object { $_ -like 'ok *' }).Count; $all += $good
    if ($code -ne 0 -or $bad -or $out[-1] -ne 'failures 0') { $out | Select-Object -Last 15; $bad; Write-Host "$good passed, $($bad.Count) failed, exit code $code"; exit 1 }
}
foreach ($project in 'reader', 'app') {
    $out = @(dotnet run --project "$PSScriptRoot\..\sensors\tests\$project"); $code = $LASTEXITCODE; $all += @($out | Where-Object { $_ -like 'ok *' }).Count
    if ($code -ne 0 -or $out -clike 'FAIL *') { $out | Select-Object -Last 20; Write-Host "the sensor checks ($project) failed, exit code $code"; exit 1 }
}
"$all checks passed"
