@echo off
setlocal
cd /d "%~dp0"
title FoNMod installer

if not exist "ForceOfNatureDX11.exe" (
    echo [FoNMod] ERROR: ForceOfNatureDX11.exe not found next to Install.bat.
    echo [FoNMod] Unpack this folder INTO your Force of Nature game directory:
    echo [FoNMod]   Steam library ...\steamapps\common\Force of Nature
    echo [FoNMod] and run Install.bat again.
    echo.
    pause
    exit /b 1
)

if not exist "Mods" mkdir Mods

echo [FoNMod] Patching ForceOfNatureDX11.exe (original is kept as ForceOfNatureDX11.exe.bak)...
FoNPatcher.exe
if errorlevel 1 (
    echo [FoNMod] ERROR: patching failed. See message above.
    pause
    exit /b 1
)

echo.
echo [FoNMod] Installed.
echo [FoNMod] 1) Launch the game THROUGH STEAM and pick "Force of Nature (DirectX 11)".
echo [FoNMod] 2) In game: hold LeftShift = sprint, F7 = minimap.
echo [FoNMod] 3) Drop extra mods (*.dll) into the Mods\ folder - they load automatically.
echo [FoNMod] Configs appear in Mods\config\ after the first in-game load.
echo [FoNMod] Uninstall: run Uninstall.bat (or Steam "verify integrity" afterwards).
echo.
pause
