# Installs the FoNMod package (Modding\dist) into a game directory and patches the exe(s).
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Modding\install.ps1
#   powershell ... -GameDir "D:\...\Force of Nature" -AlsoDX9
#
# Idempotent: re-running updates files; the patcher always re-patches from the pristine .bak.
param(
    [string]$GameDir = (Split-Path $PSScriptRoot -Parent),
    [switch]$AlsoDX9
)
$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'

if (-not (Test-Path (Join-Path $GameDir 'ForceOfNatureDX11.exe'))) {
    throw "GameDir does not look like a Force of Nature install: $GameDir"
}
if (-not (Test-Path (Join-Path $dist 'FoNModLoader.dll'))) {
    throw "dist not built. Run build.ps1 first."
}

Write-Host "Installing into: $GameDir"
New-Item -ItemType Directory -Force -Path (Join-Path $GameDir 'Mods') | Out-Null

Copy-Item "$dist\FoNModLoader.dll" $GameDir -Force
Copy-Item "$dist\0Harmony.dll"     $GameDir -Force
Copy-Item "$dist\Mono.Cecil.dll"   $GameDir -Force
Copy-Item "$dist\FoNPatcher.exe"   $GameDir -Force
Get-ChildItem "$dist\Mods" -Filter *.dll | ForEach-Object { Copy-Item $_.FullName (Join-Path $GameDir 'Mods') -Force }

Push-Location $GameDir
try {
    Write-Host '--- patching ForceOfNatureDX11.exe ---'
    & .\FoNPatcher.exe
    if ($LASTEXITCODE -ne 0) { throw "Patcher failed for DX11 ($LASTEXITCODE)" }
    if ($AlsoDX9) {
        Write-Host '--- patching ForceOfNature.exe (DX9; loader loads but mods stay inactive: DX9 tokens not mapped) ---'
        & .\FoNPatcher.exe --target ForceOfNature.exe
        if ($LASTEXITCODE -ne 0) { throw "Patcher failed for DX9 ($LASTEXITCODE)" }
    }
}
finally { Pop-Location }

Write-Host ''
Write-Host 'Installed. Launch the game THROUGH STEAM and pick "Force of Nature (DirectX 11)".'
Write-Host 'Logs:   <game>\Mods\loader.log'
Write-Host 'Config: <game>\Mods\config\*.ini (created on first run)'
Write-Host 'Remove: uninstall.ps1 (or Steam "verify integrity" restores the exe; then re-run install.ps1)'
