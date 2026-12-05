<#
Model-checks PollRace.tla with TLC for every variant x property and compares each
result to the expectation table below. Exit 0 = every result matches.

  powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/verify-poll-concurrency/run.ps1 [-MaxPolls 3]

Output per run: .verify-runs/formal/<variant>-<property>.out (TLC log incl. counterexample trace).
#>
param([int]$MaxPolls = 3)
$ErrorActionPreference = 'Stop'

$Here    = $PSScriptRoot
$Jar     = Join-Path $Here 'tools\tla2tools.jar'
$Repo    = (Resolve-Path (Join-Path $Here '..\..\..')).Path
$OutDir  = Join-Path $Repo '.verify-runs\formal'
$Work    = Join-Path $env:TEMP ("pollrace-" + [guid]::NewGuid().ToString('N'))
if (-not (Test-Path $Jar)) { Write-Host "FAIL: $Jar missing. Download tla2tools.jar v1.7.4 from https://github.com/tlaplus/tlaplus/releases (ask the user first)."; exit 1 }
New-Item -ItemType Directory -Force $OutDir, $Work | Out-Null
Copy-Item (Join-Path $Here 'PollRace.tla') $Work

# variant, property, expected. "current" = Program.cs today; the others must fail,
# which shows the check can catch each race.
$Runs = @(
    @('current',    'PausedTooltip',     'pass'),
    @('current',    'BarNeverRegresses', 'pass'),
    @('old',        'PausedTooltip',     'fail'),   # code before the fix
    @('old',        'BarNeverRegresses', 'fail'),   # code before the fix
    @('nocheck',    'PausedTooltip',     'fail'),   # current without the show re-check in ShowPollResult
    @('noseq',      'BarNeverRegresses', 'fail')    # current without the pollId check in ShowPollResult
)

$allMatch = $true
foreach ($r in $Runs) {
    $variant, $prop, $expected = $r
    $name = "$variant-$prop"
    $cfg = Join-Path $Work "$name.cfg"
    Set-Content -Encoding ascii $cfg "SPECIFICATION Spec`r`nCONSTANTS MaxPolls = $MaxPolls`r`n          Variant = `"$variant`"`r`nINVARIANT $prop`r`n"
    $out = Join-Path $OutDir "$name.out"
    Push-Location $Work
    try { $log = & java -XX:+UseParallelGC -cp $Jar tlc2.TLC -config $cfg -workers 1 -deadlock -metadir (Join-Path $Work "meta-$name") PollRace.tla 2>&1 | Out-String }
    finally { Pop-Location }
    Set-Content -Encoding utf8 $out $log
    $actual = if ($log -match "Invariant $prop is violated") { 'fail' } elseif ($log -match 'No error has been found') { 'pass' } else { 'error' }
    $states = if ($log -match '(\d+) distinct states found') { $Matches[1] } else { '?' }
    $ok = $actual -eq $expected
    if (-not $ok) { $allMatch = $false }
    "{0,-5} {1,-11} {2,-18} expected={3,-4} actual={4,-5} states={5}" -f $(if ($ok) { 'OK' } else { 'DIFF' }), $variant, $prop, $expected, $actual, $states
}
Remove-Item -Recurse -Force $Work
Write-Host "logs: $OutDir"
if ($allMatch) { exit 0 } else { Write-Host 'At least one result differs from the expectation table; see the skill for how to read it.'; exit 1 }
