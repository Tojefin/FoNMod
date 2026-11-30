FoNMod — mod loader + mods for Force of Nature (Steam AppID 568570)
===================================================================

INSTALL (no compiling needed)
1. Unpack this folder INTO your game directory:
     ...\Steam\steamapps\common\Force of Nature
   (so that Install.bat ends up next to ForceOfNatureDX11.exe)
2. Double-click Install.bat   (patches the exe; original is saved as .bak)
3. Launch the game THROUGH STEAM and pick "Force of Nature (DirectX 11)".
   NOTE: launching the exe directly does NOT work - that is the game's own
   Steam ticket check, not a mod limitation.

WHAT YOU GET
- Sprint:  hold LeftShift to run x2.2 (stamina drain, smooth FOV boost).
- Minimap: F7 toggles a circular overlay in the top-right corner showing the
           game's own explored world map (terrain + fog of war), no background.
- QoL:     window no longer self-minimizes on focus loss; rendering keeps
           running after background launches; cursor hides correctly in-world.

CONFIG
- Mods\config\Sprint.ini   key / factor / drainStamina / drainPerSecond /
                           minStamina / fovBoostDeg / fovHook
- Mods\config\Minimap.ini  size / viewMapPx (zoom) / toggleKey / rotateWithPlayer /
                           showNorth / ring / margin / mapOrient / ...
- Created automatically on first in-game load. Edit with the game closed.

ADDING MORE MODS
- Drop any mod *.dll into Mods\ - the loader picks it up automatically.
- To WRITE a mod: see ModSDK\HOWTO-AUTHOR-MODS.md and ModSDK\ExampleMod.cs.

UNINSTALL
- Run Uninstall.bat (restores the original exe from .bak), or
- Steam > Verify integrity of game files, then delete leftover mod files.

LOGS / DIAGNOSTICS
- Mods\loader.log - loader & mod log (create Mods\config\diag.txt for verbose DIAG).
- Mods\map_debug.png - one-time dump of the composited map (orientation check).

UNOFFICIAL PROJECT. Not affiliated with the game developer. Does not bypass any
DRM/Steam protection. Use at your own risk; back up your saves.
