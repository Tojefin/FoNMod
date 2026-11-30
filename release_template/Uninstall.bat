@echo off
setlocal
cd /d "%~dp0"
title FoNMod uninstaller

if exist "FoNPatcher.exe" (
    echo [FoNMod] Restoring original ForceOfNatureDX11.exe...
    FoNPatcher.exe --restore --target ForceOfNatureDX11.exe
    if exist "ForceOfNature.exe.bak" FoNPatcher.exe --restore --target ForceOfNature.exe
) else (
    echo [FoNMod] FoNPatcher.exe not found; restoring from .bak manually...
    if exist "ForceOfNatureDX11.exe.bak" copy /y "ForceOfNatureDX11.exe.bak" "ForceOfNatureDX11.exe" >nul
    if exist "ForceOfNature.exe.bak"     copy /y "ForceOfNature.exe.bak"     "ForceOfNature.exe" >nul
)

echo [FoNMod] Removing mod files...
for %%f in (FoNModLoader.dll 0Harmony.dll Mono.Cecil.dll FoNPatcher.exe) do if exist "%%f" del /q "%%f"
for %%f in (Mods\SprintMod.dll Mods\MinimapMod.dll) do if exist "%%f" del /q "%%f"

echo.
echo [FoNMod] Uninstalled. Original exe restored from .bak.
echo [FoNMod] Your configs/logs/string dumps in Mods\ were kept; delete the Mods\ folder manually if unwanted.
echo.
pause
