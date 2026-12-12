# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Windows checks with 1 exit code: builds HWWidget.exe the installer's way, runs its --selftest,
# windows\tests\widget-release-update-test.ps1 (the hourly release check) and windows\tests\scripts-test.ps1.
# Each suite's number of checks must match README's "Develop and test" table, so a new check can't leave it stale.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File windows\tests\run.ps1
# -SkipScripts stops after the self-test: the fast loop for a change in windows\src (sh tools/verify.sh windows-core).
param([string]$Report = (Join-Path ([IO.Path]::GetTempPath()) "hwwidget-selftest-$PID.txt"), [switch]$SkipScripts)
$win = Split-Path $PSScriptRoot
$exe = Join-Path $win 'bin\HWWidget.exe'
$readme = Get-Content -LiteralPath (Join-Path (Split-Path $win) 'README.md') -Raw
# The count in the README row whose Command cell ends with $Command, e.g. "| `windows\tests\scripts-test.ps1` | 73 build, ...".
function Test-ReadmeCount([string]$Command, [int]$Count) {
    $m = [regex]::Match($readme, [regex]::Escape($Command) + '` \| (\d+) ')
    if (-not $m.Success) { Write-Host "FAIL README count: no row for $Command in README's Develop and test table"; return $false }
    if ([int]$m.Groups[1].Value -ne $Count) {
        Write-Host "FAIL README count: $Command ran $Count checks, README's Develop and test table says $($m.Groups[1].Value): update it"
        return $false
    }
    return $true
}
# Runs a test script, echoing its output, and returns its number of PASS lines (-1 when it fails).
function Invoke-Suite([string]$Script, [string[]]$Arguments) {
    $script:passes = 0
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $Script) @Arguments | ForEach-Object {
        Write-Host $_
        if ("$_" -like 'PASS *') { $script:passes++ }
    }
    if ($LASTEXITCODE -ne 0) { Write-Host "FAIL $Script"; return -1 }
    return $script:passes
}
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $win 'build.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL build'; exit 1 }
Start-Process -FilePath $exe -ArgumentList '--selftest', "`"$Report`"" -Wait
if (-not (Test-Path -LiteralPath $Report)) { Write-Host "FAIL self-test wrote no report to $Report"; exit 1 }
Get-Content -LiteralPath $Report
$last = [regex]::Match((Get-Content -LiteralPath $Report -Tail 1), '^(\d+) passed, 0 failed')
if (-not $last.Success) { Write-Host 'FAIL self-test'; exit 1 }
if (-not (Test-ReadmeCount '--selftest out.txt' ([int]$last.Groups[1].Value))) { exit 1 }
if ($SkipScripts) { Write-Host 'PASS windows-core (scripts-test.ps1 skipped)'; exit 0 }
$n = Invoke-Suite 'widget-release-update-test.ps1' @('-Script', (Join-Path $win 'widget-release-update.ps1'))
if ($n -lt 0) { exit 1 }
$ok = Test-ReadmeCount 'windows\tests\widget-release-update-test.ps1' $n
$n = Invoke-Suite 'scripts-test.ps1' @()
if ($n -lt 0) { exit 1 }
if (-not (Test-ReadmeCount 'windows\tests\scripts-test.ps1' $n)) { $ok = $false }
if (-not $ok) { exit 1 }
Write-Host 'PASS windows'
exit 0
