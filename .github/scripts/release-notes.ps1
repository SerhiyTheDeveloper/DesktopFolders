<#
.SYNOPSIS
  Writes the description of a GitHub release: the version's section from CHANGELOG.md plus
  the standard parts (downloads, getting started, SmartScreen note, SHA-256 of the zips).
  Also writes SHA256SUMS.txt next to the zips.

  Fails when the tag doesn't match the version in the project files or when CHANGELOG.md
  has no section for it, so a release is never published with the wrong number or no notes.

.EXAMPLE
  .\.github\scripts\release-notes.ps1 -Tag v0.4.0 -ZipDir dist -Output dist\notes.md
#>
param(
    [Parameter(Mandatory)] [string]$Tag,      # e.g. v0.4.0
    [Parameter(Mandatory)] [string]$ZipDir,   # folder with the two release zips
    [Parameter(Mandatory)] [string]$Output    # where to write the release description
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$version = $Tag.TrimStart('v')
$utf8 = New-Object System.Text.UTF8Encoding $false

# ---- The tag must match the version of both parts ------------------------------------------------
foreach ($project in 'DesktopFolders\DesktopFolders.csproj', 'DesktopFolders.Launcher\DesktopFolders.Launcher.csproj') {
    $xml = [xml](Get-Content (Join-Path $root $project) -Raw)
    $projectVersion = ($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ }) | Select-Object -First 1
    if ($projectVersion -ne $version) {
        throw "Tag $Tag doesn't match <Version>$projectVersion</Version> in $project. Bump the version first."
    }
}

# ---- What's new: the version's section of CHANGELOG.md -------------------------------------------
$changelog = Get-Content (Join-Path $root 'CHANGELOG.md') -Encoding UTF8
$start = -1
for ($i = 0; $i -lt $changelog.Count; $i++) {
    if ($changelog[$i] -match "^## $([regex]::Escape($Tag))(\s|$)") { $start = $i; break }
}
if ($start -lt 0) {
    throw "CHANGELOG.md has no '## $Tag' section. Describe the changes there first."
}
$section = @()
for ($i = $start + 1; $i -lt $changelog.Count -and $changelog[$i] -notmatch '^## '; $i++) {
    $section += $changelog[$i]
}
$whatsNew = ($section -join "`n").Trim()
if (-not $whatsNew) {
    throw "The '## $Tag' section of CHANGELOG.md is empty."
}

# ---- Downloads and checksums ----------------------------------------------------------------------
$small = Get-Item (Join-Path $ZipDir "DesktopFolders-$Tag-win-x64.zip")
$big = Get-Item (Join-Path $ZipDir "DesktopFolders-$Tag-win-x64-self-contained.zip")

function Format-Size($file) {
    $mb = $file.Length / 1MB
    if ($mb -lt 10) { $mb.ToString('0.0', [cultureinfo]::InvariantCulture) + ' MB' }
    else { [math]::Round($mb).ToString([cultureinfo]::InvariantCulture) + ' MB' }
}

$sums = foreach ($zip in $small, $big) {
    "$((Get-FileHash $zip.FullName -Algorithm SHA256).Hash)  $($zip.Name)"
}
[IO.File]::WriteAllText((Join-Path $ZipDir 'SHA256SUMS.txt'), ($sums -join "`n") + "`n", $utf8)

# Written as a char code so the script reads the same in Windows PowerShell 5.1 and PowerShell 7.
$arrow = [char]0x2192

$notes = @"
## What's new

$whatsNew

## Downloads

| File | Size | Requirements |
|---|---|---|
| ``$($small.Name)`` | $(Format-Size $small) | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (for the main app; the launcher needs nothing) |
| ``$($big.Name)`` | $(Format-Size $big) | none, runs out of the box |

Windows 10/11 x64. The interface is in English by default; Ukrainian is in the Language menu.

**Getting started**: extract the ``DesktopFolders`` folder to a permanent place, for example ``%LOCALAPPDATA%\Programs\DesktopFolders``, and run ``DesktopFolders.exe``.

**Upgrading**: exit the app (tray icon $arrow Exit), copy the new files over the old ones and start ``DesktopFolders.exe`` again. Your folders and settings are kept.

**Windows SmartScreen**: the app is not code-signed, so on the first start Windows may show "Windows protected your PC". Click **More info** $arrow **Run anyway**.

## SHA-256

``````
$($sums -join "`n")
``````
"@

[IO.File]::WriteAllText($Output, $notes, $utf8)
Write-Host "Release notes for $Tag written to $Output"
