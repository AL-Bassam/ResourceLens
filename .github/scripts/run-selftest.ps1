# Runs ResourceLens --selftest on a CI runner and judges the report.
# Used by .github/workflows/build.yml. Not verified on a runner yet (see the workflow header).
#
# What is tolerated: only report lines that match a pattern in .github/selftest-runner-allow.txt (one regex per line, '#'
# starts a comment). The file is empty until a first run shows what a runner genuinely cannot do (no battery, no GPU,
# no sensors, a virtual disk). Anything else that fails, or a run that ends without "RESULT OK" and without a FAIL line
# (a crash, an exception), fails the job. SKIPPED lines are not failures; they are listed in the job summary.
param(
    [Parameter(Mandatory)] [string] $Exe,
    [Parameter(Mandatory)] [string] $OutDir
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $OutDir | Out-Null

# A fresh, empty data folder: --selftest must never touch a real one, and a runner has none.
$data = Join-Path $env:RUNNER_TEMP 'rl-selftest-data'
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $data | Out-Null
$env:RESOURCELENS_DATADIR = $data

$report = Join-Path $env:TEMP 'resourcelens-selftest.txt'
Remove-Item $report -Force -ErrorAction SilentlyContinue

# The app is a GUI-subsystem exe: Start-Process -Wait is what waits for it.
$p = Start-Process -FilePath $Exe -ArgumentList '--selftest' -PassThru -WindowStyle Hidden
if (-not $p.WaitForExit(900000)) { $p.Kill(); throw 'selftest did not finish in 15 minutes' }
$code = $p.ExitCode

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add('## ResourceLens --selftest on the runner')
$summary.Add('')
if (-not (Test-Path $report)) {
    $summary.Add("No report was written (exit code $code).")
    $summary | Out-File -Append -Encoding utf8 $env:GITHUB_STEP_SUMMARY
    throw "selftest wrote no report (exit code $code)"
}
Copy-Item $report (Join-Path $OutDir 'resourcelens-selftest.txt') -Force
Copy-Item (Join-Path $data 'errors.log') (Join-Path $OutDir 'selftest-errors.log') -Force -ErrorAction SilentlyContinue
$lines = Get-Content $report -Encoding utf8

$allowFile = Join-Path $PSScriptRoot '..\selftest-runner-allow.txt'
$allow = @()
if (Test-Path $allowFile) {
    $allow = Get-Content $allowFile -Encoding utf8 | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') }
}

$result = ($lines | Where-Object { $_ -match '^RESULT ' } | Select-Object -Last 1)
$fails = @($lines | Where-Object { $_ -match '^\s*FAIL ' -or $_ -match '^EXCEPTION ' })
$skips = @($lines | Where-Object { $_ -match 'SKIPPED' })
$groups = @($lines | Where-Object { $_ -match '^[^ ].*: (ok|FAIL)\b.*checks passed' })
$tolerated = @($fails | Where-Object { $line = $_; $allow | Where-Object { $line -match $_ } })
$blocking = @($fails | Where-Object { $line = $_; -not ($allow | Where-Object { $line -match $_ }) })

$summary.Add("Result line: ``$result`` (exit code $code)")
$summary.Add("Groups reported: $($groups.Count); failing lines: $($fails.Count); tolerated by the allow list: $($tolerated.Count)")
$summary.Add('')
if ($skips.Count) { $summary.Add('Skipped on this runner (not failures):'); $skips | ForEach-Object { $summary.Add("- $_") }; $summary.Add('') }
if ($tolerated.Count) { $summary.Add('Tolerated (matched .github/selftest-runner-allow.txt):'); $tolerated | ForEach-Object { $summary.Add("- $_") }; $summary.Add('') }
if ($blocking.Count) { $summary.Add('FAILING:'); $blocking | ForEach-Object { $summary.Add("- $_") } }
$summary | Out-File -Append -Encoding utf8 $env:GITHUB_STEP_SUMMARY
$summary | ForEach-Object { Write-Host $_ }

if ($blocking.Count) { throw "$($blocking.Count) selftest check(s) failed" }
if ($result -ne 'RESULT OK' -and -not $fails.Count) { throw "selftest did not end with RESULT OK (exit code $code, result '$result')" }
if ($result -ne 'RESULT OK') { Write-Host "RESULT was not OK, but every failing line is on the allow list." }
