# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
<#
.SYNOPSIS
    Builds the Windows release download in dist\ and checks that the version is the same everywhere.
.DESCRIPTION
    dist\hw-widget-windows.zip   the Windows widget source, its build script, the double-click install and
                                 uninstall files (the installer compiles it with the in-box C# compiler) and the
                                 hourly release check (windows\widget-release-update.ps1)
    dist\SHA256SUMS.txt          checksum of the zip
    dist\release-notes.md        this version's section of CHANGELOG.md

    The version comes from AppInfo.Version in windows\src\Install.cs. It must match the newest numbered CHANGELOG.md
    heading and, when -Version is given (the release workflow passes the tag without its "v"), that value too.
    -OutDir writes somewhere else than dist\ (the scripts test uses a scratch folder).
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\package.ps1
#>
param([string]$Version, [string]$OutDir)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$dist = $(if ($OutDir) { $OutDir } else { Join-Path $root 'dist' })

$src = [IO.File]::ReadAllText((Join-Path $root 'windows\src\Install.cs'))
$m = [regex]::Match($src, 'public const string Version = "([0-9]+\.[0-9]+\.[0-9]+)"')
if (-not $m.Success) { throw 'No AppInfo.Version found in windows\src\Install.cs' }
$ver = $m.Groups[1].Value
$changelog = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'))
# The newest numbered heading ("## 1.10.0 (2026-12-12)"); "## Unreleased" above it is skipped.
$h = [regex]::Match($changelog, '(?m)^## \[?([0-9]+\.[0-9]+\.[0-9]+)\]?')
if (-not $h.Success -or $h.Groups[1].Value -ne $ver) { throw "CHANGELOG.md's newest entry ($($h.Groups[1].Value)) is not the widget version ($ver)" }
if ($Version -and $Version -ne $ver) { throw "Tag version $Version does not match the widget version $ver" }

# This version's notes: from its heading to the next "## " heading.
$start = $h.Index + $h.Length
$next = [regex]::Match($changelog.Substring($start), '(?m)^## ')
$notes = $(if ($next.Success) { $changelog.Substring($start, $next.Index) } else { $changelog.Substring($start) })
$notes = ($notes -replace '^[^\n]*\n', '').Trim()

$files = @('Install HW Widget (Windows).cmd', 'Uninstall HW Widget (Windows).cmd', 'LICENSE', 'CHANGELOG.md',
           'windows\build.cmd', 'windows\build.ps1', 'windows\app.manifest', 'windows\widget-release-update.ps1')
$files += @(Get-ChildItem -LiteralPath (Join-Path $root 'windows\src') -Filter *.cs | Sort-Object Name | ForEach-Object { "windows\src\$($_.Name)" })
foreach ($f in $files) { if (-not (Test-Path -LiteralPath (Join-Path $root $f))) { throw "Missing $f" } }

function ConvertTo-ZipReadme([string]$Text, [string]$Version) {
    $repo = 'Solarity-AI/system-stats-widget'
    $isLocal = { param($u) $u -and $u -notmatch '^(?:[a-z][a-z0-9+.-]*:|#|/)' }
    $Text = [regex]::Replace($Text, '(src|href)="([^"]+)"', { param($m) if (& $isLocal $m.Groups[2].Value) { '{0}="https://raw.githubusercontent.com/{1}/v{2}/{3}"' -f $m.Groups[1].Value, $repo, $Version, $m.Groups[2].Value } else { $m.Value } })
    $Text = [regex]::Replace($Text, '\]\(([^)\s]+)\)', { param($m)
        $u = $m.Groups[1].Value
        if (-not (& $isLocal $u)) { return $m.Value }
        $base = $(if ($u -match '\.(png|jpe?g|gif|svg|webp)$') { "https://raw.githubusercontent.com/$repo/v$Version/" } else { "https://github.com/$repo/blob/v$Version/" })
        return '](' + $base + $u + ')' })
    return $Text
}

if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
[void](New-Item -ItemType Directory -Path $dist)
$zipName = 'hw-widget-windows.zip'
# Entries use forward slashes and sit at the zip's root, so "Extract All" gives a folder with the install file on top.
$zip = [IO.Compression.ZipFile]::Open((Join-Path $dist $zipName), 'Create')
try {
    foreach ($f in $files) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $root $f), ($f -replace '\\', '/'), 'Optimal')
    }
    # The zip has no docs\, linux\ or macos\ folder: point the README's relative links and images at this release on GitHub.
    $entry = $zip.CreateEntry('README.md', 'Optimal')
    $w = New-Object IO.StreamWriter($entry.Open(), (New-Object Text.UTF8Encoding($false)))
    try { $w.Write((ConvertTo-ZipReadme ([IO.File]::ReadAllText((Join-Path $root 'README.md'))) $ver)) } finally { $w.Dispose() }
} finally { $zip.Dispose() }

$sums = Get-ChildItem -LiteralPath $dist -Filter *.zip | Sort-Object Name | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), (New-Object Text.UTF8Encoding($false)))
$verify = "Verify the download in PowerShell: ``Get-FileHash .\$zipName`` and compare with ``SHA256SUMS.txt``."
[IO.File]::WriteAllText((Join-Path $dist 'release-notes.md'), ($notes + "`n`n" + $verify + "`n"), (New-Object Text.UTF8Encoding($false)))

"Packaged version $ver into ${dist}:"
Get-ChildItem -LiteralPath $dist | ForEach-Object { '  {0,-32} {1,8:N0} bytes' -f $_.Name, $_.Length }
