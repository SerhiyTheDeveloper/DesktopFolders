<#
.SYNOPSIS
  Builds DesktopFolders into one folder: the native launcher DesktopFolders.exe
  plus the main app DesktopFolders.App.exe.

.EXAMPLE
  .\publish.ps1
  .\publish.ps1 -Output "$env:LOCALAPPDATA\Programs\DesktopFolders"
  .\publish.ps1 -Output publish\sc -SelfContained
#>
param(
    # Where to put the result. Existing DesktopFolders files there are replaced.
    [string]$Output = "publish\DesktopFolders",
    # Bundle .NET into the app (one big DesktopFolders.App.exe, no .NET install needed).
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# The launcher is compiled to native code (NativeAOT); its linker step looks for the
# C++ build tools through vswhere.exe, which is not always on PATH outside Visual Studio.
$vsInstaller = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if ((Test-Path $vsInstaller) -and ($env:PATH -notlike "*$vsInstaller*")) {
    $env:PATH += ";$vsInstaller"
}

New-Item -ItemType Directory -Force $Output | Out-Null

# Files of versions before 0.3, when DesktopFolders.exe was the WPF app itself.
foreach ($old in 'DesktopFolders.dll', 'DesktopFolders.deps.json', 'DesktopFolders.runtimeconfig.json', 'DesktopFolders.pdb') {
    Remove-Item (Join-Path $Output $old) -ErrorAction SilentlyContinue
}

# The app goes first: publishing cleans up files an earlier publish of the same project left
# in the folder, and before 0.3 the app itself was DesktopFolders.exe, so publishing it after
# the launcher would delete the launcher.
if ($SelfContained) {
    dotnet publish DesktopFolders -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
        -o $Output -nologo
}
else {
    dotnet publish DesktopFolders -c Release -o $Output -p:DebugType=none -nologo
}
if ($LASTEXITCODE) { throw "Building the app failed." }

dotnet publish DesktopFolders.Launcher -c Release -o $Output -p:DebugType=none -nologo
if ($LASTEXITCODE) { throw "Building the launcher failed." }
if (-not (Test-Path (Join-Path $Output 'DesktopFolders.exe'))) { throw "DesktopFolders.exe is missing after the build." }

Copy-Item LICENSE $Output

Write-Host ""
Write-Host "Done: $((Resolve-Path $Output).Path)"
Get-ChildItem $Output -File | ForEach-Object { "  {0,-40} {1,8:N0} KB" -f $_.Name, ($_.Length / 1KB) }
