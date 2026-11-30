# Downloads the third-party DEV tools used by this project (not redistributed in git).
# Runtime deps (0Harmony.dll, Mono.Cecil.dll) are extracted from these nupkgs by build.ps1
# into dist/ (a build artifact, not committed). Players get everything via release zips.
#
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File Modding\fetch-tools.ps1
$ErrorActionPreference = 'Stop'
$tools = Join-Path $PSScriptRoot 'tools'
New-Item -ItemType Directory -Force -Path $tools | Out-Null

function Get-File([string]$url, [string]$dest) {
    if (Test-Path $dest) { Write-Host "skip (exists): $dest"; return }
    Write-Host "downloading $url"
    & curl.exe -sL -o $dest $url
    if (-not (Test-Path $dest) -or (Get-Item $dest).Length -eq 0) { throw "download failed: $url" }
}

# dnSpyEx (decompiler) — GPL-3.0, dev tool only
Get-File 'https://github.com/dnSpyEx/dnSpy/releases/download/v6.6.0/dnSpy-netframework.zip' "$tools\dnSpy-netframework.zip"
if (-not (Test-Path "$tools\dnSpy")) {
    Expand-Archive "$tools\dnSpy-netframework.zip" -DestinationPath "$tools\dnSpy" -Force
}

# NuGet packages (MIT): Mono.Cecil + Lib.Harmony (net35)
New-Item -ItemType Directory -Force -Path "$tools\nuget" | Out-Null
Get-File 'https://www.nuget.org/api/v2/package/Mono.Cecil/0.11.5'   "$tools\nuget\Mono.Cecil.0.11.5.nupkg"
Get-File 'https://api.nuget.org/v3-flatcontainer/lib.harmony/2.2.2/lib.harmony.2.2.2.nupkg' "$tools\nuget\Lib.Harmony.2.2.2.nupkg"
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (-not (Test-Path "$tools\nuget\cecil"))   { [System.IO.Compression.ZipFile]::ExtractToDirectory("$tools\nuget\Mono.Cecil.0.11.5.nupkg", "$tools\nuget\cecil") }
if (-not (Test-Path "$tools\nuget\harmony")) { [System.IO.Compression.ZipFile]::ExtractToDirectory("$tools\nuget\Lib.Harmony.2.2.2.nupkg", "$tools\nuget\harmony") }

# SlimDX reference assembly: copied from your installed game (MIT license, ships with the game)
$ref = Join-Path $tools 'ref'
New-Item -ItemType Directory -Force -Path $ref | Out-Null
$gameSlim = Join-Path (Split-Path $PSScriptRoot -Parent) 'SlimDX.dll'
if (-not (Test-Path "$ref\SlimDX.dll")) {
    if (Test-Path $gameSlim) { Copy-Item $gameSlim "$ref\SlimDX.dll"; Write-Host "SlimDX.dll copied from game dir" }
    else { Write-Host "WARNING: put SlimDX.dll (from the game directory) into $ref manually" }
}

# de4dot (GPL-3.0, optional, for the named-decompilation pipeline): fetch manually if needed
#   https://github.com/de4dot-cex/de4dot/releases  -> unpack into tools\de4dot
if (-not (Test-Path "$tools\de4dot")) {
    Write-Host "NOTE: de4dot not fetched automatically (optional). See https://github.com/de4dot-cex/de4dot/releases"
}

Write-Host 'fetch-tools done.'
