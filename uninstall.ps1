# Restores a game directory to pristine state: un-patches exe(s) from .bak and removes mod files.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Modding\uninstall.ps1
#   powershell ... -GameDir "D:\...\Force of Nature" -KeepModData   # keep Mods\config, logs, string dumps
param(
    [string]$GameDir = (Split-Path $PSScriptRoot -Parent),
    [switch]$KeepModData
)
$ErrorActionPreference = 'Stop'

Push-Location $GameDir
try {
    if (Test-Path .\FoNPatcher.exe) {
        foreach ($exe in @('ForceOfNatureDX11.exe', 'ForceOfNature.exe')) {
            if (Test-Path "$exe.bak") {
                Write-Host "--- restoring $exe ---"
                & .\FoNPatcher.exe --restore --target $exe
            }
        }
    }
    else {
        Write-Host 'FoNPatcher.exe not found; restoring from .bak manually'
        foreach ($exe in @('ForceOfNatureDX11.exe', 'ForceOfNature.exe')) {
            if (Test-Path "$exe.bak") { Copy-Item "$exe.bak" $exe -Force; Write-Host "restored $exe" }
        }
    }

    foreach ($f in @('FoNModLoader.dll', '0Harmony.dll', 'Mono.Cecil.dll', 'FoNPatcher.exe')) {
        if (Test-Path $f) { Remove-Item $f -Force; Write-Host "removed $f" }
    }
    foreach ($f in @('Mods\SprintMod.dll', 'Mods\MinimapMod.dll')) {
        if (Test-Path $f) { Remove-Item $f -Force; Write-Host "removed $f" }
    }
    if (-not $KeepModData) {
        if (Test-Path Mods) { Remove-Item Mods -Recurse -Force; Write-Host 'removed Mods\ (configs, logs, string dumps)' }
    }
    else {
        Write-Host 'keeping Mods\config, logs and string dumps'
    }
}
finally { Pop-Location }

Write-Host 'Uninstalled. Game directory is pristine (exe restored from .bak).'
