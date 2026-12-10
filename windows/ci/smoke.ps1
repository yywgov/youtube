# CI start-up check + start-up timing for one exe: run 1 is a cold start (new data folder, first native-library
# extraction of this build), runs 2..N are warm starts with the same data folder. Each run's result goes to the
# public run page as a notice (job logs need a sign-in). Returns the exit code of run 1.
# With -Tour the last run also walks the desktop parts (settings window, right-click card menu, grid / watch layout,
# player keys, mouse back button, Ctrl + L) after its timing is taken; its findings go out as extra notices.
param(
  [Parameter(Mandatory = $true)][string]$Exe,
  [string]$Label = 'smoke',
  [int]$Runs = 3,
  [switch]$Tour
)
$ErrorActionPreference = 'Continue'
$size = (Get-Item $Exe).Length
$data = Join-Path $env:RUNNER_TEMP ("yiwei-" + $Label)
if (Test-Path $data) { Remove-Item $data -Recurse -Force }
$first = -1
for ($i = 1; $i -le $Runs; $i++) {
  $out = Join-Path $env:RUNNER_TEMP ("smoke-" + $Label + "-" + $i + ".json")
  if (Test-Path $out) { Remove-Item $out -Force }
  $tourRun = $Tour -and ($i -eq $Runs)
  $argv = @('--smoke', $out, '--data-dir', $data)
  if ($tourRun) { $argv += '--tour' }
  $p = Start-Process -FilePath $Exe -ArgumentList $argv -PassThru
  $limit = if ($tourRun) { 330000 } else { 180000 }
  if (-not $p.WaitForExit($limit)) { $p.Kill(); $code = 124 } else { $code = $p.ExitCode }
  if ($i -eq 1) { $first = $code }
  $kind = if ($i -eq 1) { 'cold' } else { 'warm' }
  if (Test-Path $out) {
    $j = Get-Content $out -Raw | ConvertFrom-Json
    if ($i -eq 1) { Get-Content $out }
    $t = ($j.timing | ConvertTo-Json -Compress -Depth 5) -replace '%', '%25'
    $d = ($j.detail -replace '%', '%25')
    if ($d.Length -gt 300) { $d = $d.Substring(0, 300) }
    Write-Host "::notice title=$Label run $i ($kind) exit $code size $size::timing $t | $d"
    if ($tourRun -and $j.tour) {
      # GitHub shows at most 10 notices per step: the tour goes out in 4 (3 runs + 4 = 7)
      $groups = [ordered]@{ 'native+grid' = @('settings', 'rightClick', 'grid', 'gridWide', 'search'); 'watch' = @('watch'); 'watchWide' = @('watchWide'); 'input' = @('keys', 'mouseBack', 'ctrlL') }
      foreach ($g in $groups.Keys) {
        $o = [ordered]@{}
        foreach ($n in $groups[$g]) { if ($j.tour.PSObject.Properties[$n]) { $o[$n] = $j.tour.$n } }
        $v = ($o | ConvertTo-Json -Compress -Depth 8) -replace '%', '%25' -replace "`r", '' -replace "`n", ' '
        if ($v.Length -gt 3800) { $v = $v.Substring(0, 3800) }
        Write-Host "::notice title=$Label tour $g::$v"
      }
    }
  } else {
    Write-Host "::notice title=$Label run $i ($kind) exit $code size $size::no smoke report written"
  }
  Start-Sleep -Seconds 2
}
if (Test-Path "$data\logs\diag.log") { Get-Content "$data\logs\diag.log" }
exit $first
