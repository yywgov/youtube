# CI start-up check + start-up timing for one exe: run 1 is a cold start (new data folder, first native-library
# extraction of this build), runs 2..N are warm starts with the same data folder. Each run's result goes to the
# public run page as a notice (job logs need a sign-in). Returns the exit code of run 1.
param(
  [Parameter(Mandatory = $true)][string]$Exe,
  [string]$Label = 'smoke',
  [int]$Runs = 3
)
$ErrorActionPreference = 'Continue'
$size = (Get-Item $Exe).Length
$data = Join-Path $env:RUNNER_TEMP ("yiwei-" + $Label)
if (Test-Path $data) { Remove-Item $data -Recurse -Force }
$first = -1
for ($i = 1; $i -le $Runs; $i++) {
  $out = Join-Path $env:RUNNER_TEMP ("smoke-" + $Label + "-" + $i + ".json")
  if (Test-Path $out) { Remove-Item $out -Force }
  $p = Start-Process -FilePath $Exe -ArgumentList @('--smoke', $out, '--data-dir', $data) -PassThru
  if (-not $p.WaitForExit(180000)) { $p.Kill(); $code = 124 } else { $code = $p.ExitCode }
  if ($i -eq 1) { $first = $code }
  $kind = if ($i -eq 1) { 'cold' } else { 'warm' }
  if (Test-Path $out) {
    $j = Get-Content $out -Raw | ConvertFrom-Json
    if ($i -eq 1) { Get-Content $out }
    $t = ($j.timing | ConvertTo-Json -Compress -Depth 5) -replace '%', '%25'
    $d = ($j.detail -replace '%', '%25')
    if ($d.Length -gt 300) { $d = $d.Substring(0, 300) }
    Write-Host "::notice title=$Label run $i ($kind) exit $code size $size::timing $t | $d"
  } else {
    Write-Host "::notice title=$Label run $i ($kind) exit $code size $size::no smoke report written"
  }
  Start-Sleep -Seconds 2
}
if (Test-Path "$data\logs\diag.log") { Get-Content "$data\logs\diag.log" }
exit $first
