Mods folder
===========
Any *.dll placed here is loaded automatically at game start (via Steam launch).
A mod is a .NET 3.5 assembly with a public class implementing FoNModLoader.IMod.

Shipped mods:
- SprintMod.dll   (LeftShift sprint, stamina drain, FOV boost)
- MinimapMod.dll  (circular world-map overlay, F7)

To write your own mod see ..\ModSDK\HOWTO-AUTHOR-MODS.md.
Configs of shipped mods: ..\Mods\config\*.ini (created after first in-game load).
Log: ..\Mods\loader.log

Do NOT put framework dlls here (FoNModLoader.dll, 0Harmony.dll, Mono.Cecil.dll,
SlimDX.dll belong in the game root and are skipped by the loader anyway).
