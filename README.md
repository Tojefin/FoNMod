*Русская версия: [README.ru.md](README.ru.md).*

# FoNMod — mod loader & mods for [Force of Nature](https://store.steampowered.com/app/568570/Force_of_Nature/)

This project contains a mod loader for the .NET game (C# / .NET 3.5, .NET Reactor obfuscation),
an exe patcher, two ready-made mods (**Sprint**, **Minimap**) and built-in QoL core fixes.
Target game build: **ForceOfNatureDX11.exe** (DX11). The DX9 build loads the loader but mods stay
inactive (hook tokens are mapped for DX11 only).

Out of the box:
- **Sprint**: hold Shift to run ×2.2 (configurable), optional stamina drain with hysteresis;
  FOV boost while sprinting (`fovHook`, on by default).
- **Minimap**: circular minimap in the top-right corner showing the game's **own world map**
  (terrain colors + fog-of-war), no background, click-through, rotates with the hero's facing,
  F7 toggles it.
- **Core QoL fixes** (CorePatches, always applied): the window no longer self-minimizes on focus
  loss; rendering keeps running while the window is foreground (fixes the "empty/transparent window"
  after a background Steam launch); the OS cursor is properly hidden in-world and visible in menus.

---

## 0. Quick install (players — no compiling)

1. Download the latest release zip (`FoNMod-vX.Y.Z.zip`) from the repository's Releases page.
2. Unpack it INTO the game directory (`...\steamapps\common\Force of Nature`) so that
   `Install.bat` ends up next to `ForceOfNatureDX11.exe`.
3. Double-click **Install.bat** (patches the exe; the pristine original is kept as `.bak`).
4. Launch through **Steam** and pick **Force of Nature (DirectX 11)**.

Adding mods: drop `.dll` files into `Mods\` — they load automatically.
Writing mods: see `ModSDK\` inside the release zip.

## 1. Installing from source (developers)

Requirements: Windows 10/11, the game installed via Steam, .NET Framework 3.5 enabled
(the game runs on it), PowerShell.

```powershell
# from anywhere; pass the game path if the project is not inside the game folder:
powershell -NoProfile -ExecutionPolicy Bypass -File "<game dir>\Modding\install.ps1"
# optional: -GameDir "D:\Games\Force of Nature" -AlsoDX9
```

What `install.ps1` does:
1. Copies into the game directory: `FoNModLoader.dll`, `0Harmony.dll`, `Mono.Cecil.dll`,
   `FoNPatcher.exe`, `Mods\SprintMod.dll`, `Mods\MinimapMod.dll`.
2. Runs `FoNPatcher.exe`: creates a pristine backup `ForceOfNatureDX11.exe.bak` and injects a
   fail-safe proxy call at the start of `Main`: `FoNModBootstrapProxy.Run()` =
   `try { Assembly.Load("FoNModLoader")…Init() } catch {}` — the game boots even without the loader.
   Patching is idempotent (always re-applied from the `.bak`).

Launch the game **through Steam only** (Play → pick **Force of Nature (DirectX 11)** in the version
dialog). Launching the exe directly does not work: the game's own Steam Encrypted App Ticket check
("Unable to verify Steam user ID") rejects it — this is game behavior, not mod behavior.

After the first in-game load, `Mods\config\Sprint.ini` and `Mods\config\Minimap.ini` appear.

### Uninstall
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "<game dir>\Modding\uninstall.ps1"   # -KeepModData keeps configs/logs/string dumps
```
Alternatively, Steam's "verify integrity of game files" restores the original exe; then just run
`install.ps1` again.

### Diagnostics
- `Mods\loader.log` — loader/mod/DIAG log.
- `Mods\config\diag.txt` — create this file to enable per-second DIAG logging (window/cursor/render state).
- `Mods\strings_ForceOfNatureDX11.json` — dump of the game's decrypted strings (created automatically).
- `Mods\map_debug.png` — dump of the composited map (orientation check).
- `Modding\diag_screen.ps1` — screenshot + top-level window list (while the game runs).

---

## 2. Configuration

`Mods\config\Sprint.ini`
| key | default | meaning |
|---|---|---|
| key | LeftShift | sprint key (a `SlimDX.DirectInput.Key` name) |
| factor | 2.2 | speed multiplier |
| drainStamina | true | consume stamina while sprinting |
| drainPerSecond | 5 | stamina per second of sprint |
| minStamina | 3 | stamina required to engage sprint |
| fovBoostDeg | 5 | extra FOV (degrees) while sprinting |
| fovHook | true | enable the projection transpiler (token 0x06002498) |

`Mods\config\Minimap.ini`
| key | default | meaning |
|---|---|---|
| size | 220 | overlay size, px |
| viewMapPx | 28 | source half-window in map pixels (zoom: smaller = closer) |
| toggleKey | F7 | show/hide |
| rotateWithPlayer | true | rotate the map with the hero's facing |
| showNorth | true | "N" indicator (only when rotateWithPlayer=false) |
| ring | false | opaque border ring |
| margin | 16 | offset from the game window edge |
| refreshHz / mapRefreshHz | 20 / 2 | hero snapshot rate / map bitmap rebuild rate |
| mapOrient | rot180 | orientation of the raw arrays: rot180 / none / flipX / flipY |
| debugDumpMap | true | write Mods\map_debug.png on the first map build of the session |

---

## 3. Building from source

Nothing to install: the build uses `csc.exe` from .NET Framework 4.x (present on the system) and the
v2.0.50727 runtime / GAC assemblies as net35 references. All external dependencies are in `tools\`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\build.ps1     # -> Modding\dist\
powershell -NoProfile -ExecutionPolicy Bypass -File Modding\install.ps1   # dist -> game dir + patch
```

Project layout:
```
Modding/
├── README.md / README.ru.md   # this document / Russian translation
├── build.ps1                  # src -> dist (loader, mods, patcher); never writes into the game dir
├── install.ps1 / uninstall.ps1# dist -> game dir + exe patch / restore from .bak
├── make_readable.ps1          # string decryption -> decompiled\DX11_readable
├── make_named.ps1             # de4dot-clean + anchor-renamed decompilation -> clean\, decompiled\DX11_named
├── diag_screen.ps1            # screenshot + window list (UI diagnostics)
├── src\
│   ├── Loader\                # FoNModLoader: Bootstrapper, Logger, StringDump, GameAccess, GameTokens, ModApi, CorePatches
│   ├── Patcher\               # FoNPatcher (Mono.Cecil)
│   └── Mods\                  # SprintMod.cs, MinimapMod.cs
├── tools\                     # dnSpyEx, de4dot, nupkg (Cecil/Harmony), ref\SlimDX.dll
├── decompiled\                # DX11 (raw), DX11_readable (strings inlined), DX11_named, DX9_clean
├── clean\                     # de4dot-cleaned/named exes + typemap/membermap TSVs
└── dist\                      # built installable package
```

Deep internal documentation (agents & developers): `../.agents/docs/`
(`00-overview`, `10-game-internals`, `20-hookmap-dx11` — **the token map**, `30-modloader-architecture`,
`40-status-next-steps`).

---

## 4. Modding a clean game (full pipeline)

Starting from a pristine install (nothing reversed yet):

1. **Entry-point patch.** `src\Patcher\Patcher.cs` (Mono.Cecil): adds a type `FoNModBootstrapProxy`
   with a static `Run()` (try/catch around
   `Assembly.Load("FoNModLoader").GetType("FoNModLoader.Bootstrapper").GetMethod("Init").Invoke(null,null)`)
   and inserts `call Run` as the first instruction of `Main`. Keeps a `.bak`, idempotent, `--restore`.
2. **Loader.** `Bootstrapper.Init()` (called by the proxy at the start of Main): logging to
   `Mods\loader.log`; `AssemblyResolve` unification (mods loaded via LoadFrom from `Mods\` must see the
   SAME FoNModLoader/0Harmony instances); `GameAccess` (token-based reflection); `CorePatches`
   (QoL transpilers of the frame method); background `StringDump`; then loads `Mods\*.dll`
   (types implementing `IMod`, parameterless ctor, `Load(ModApi)`).
3. **String decryption.** Game strings are encrypted by .NET Reactor (the decryptor is
   call-stack-sensitive). `StringDump` runs INSIDE the process: waits 3 s (the game initializes the
   decryptor itself in Main), scans every method's IL for `ldc.i4 <key>; call <decryptor>` and invokes
   the decryptor per key → `Mods\strings_<assembly>.json`. Then `make_readable.ps1` inlines the
   literals into the decompilation → `decompiled\DX11_readable` — all reverse engineering greps this
   tree (search for "Stamina", "MoveSpeed", …).
4. **Finding hook points.** Ready DX11 token map: `.agents/docs/20-hookmap-dx11.md`
   (hero/stamina/speed/input/world/map/camera/HUD/window). Methods are resolved at runtime via
   `assembly.ManifestModule.ResolveMethod(token)` — names are obfuscated, tokens are stable per build
   (pinned by exe sha256, logged at startup). For new code: grep the readable tree →
   `// Token: 0x06xxxxxx` comments.
5. **Patching.** Harmony 2.2.2 (lib/net35, standalone): prefix/postfix/transpiler on game methods.
   Gotchas: parameter names are obfuscated → use `__result`, `__instance`, `object[] __args` in patch
   methods; there is no `HarmonyMethod(Type,string,BindingFlags)` ctor — use
   `new HarmonyMethod(AccessTools.Method(typeof(X), "Name"))`; abstract methods cannot be patched
   (patch concrete overrides); `SlimDX.DirectInput.KeyboardState` is a class, not a struct.
6. **Your own mod.** A class implementing `IMod` (see `src\Mods\SprintMod.cs` as the reference):
   in `Load(ModApi api)` read config (`api.Config`), resolve methods (`api.Game.GetMethod(token)`),
   install Harmony patches; game access via `api.Game` (hero/position/stamina/input/map/window).
   Compile target: net35, runs in the x86 game process, C# 5 (csc 4.0: no async/await, no string
   interpolation), references: mscorlib/System/System.Core/WinForms/Drawing v2 + SlimDX +
   FoNModLoader + 0Harmony. Drop the dll into `Mods\` — it is picked up automatically.
7. **Rendering your own UI.** Two routes: (a) overlay window (like MinimapMod: TransparencyKey
   color-key, WS_EX_TOPMOST|TRANSPARENT|TOOLWINDOW|NOACTIVATE, ShowWithoutActivation, strictly opaque
   colors only, shown only while in-game and foreground); (b) in-game via the HUD pass 0x060017CA +
   Forms.fx quad helpers 0x06001E3D/0x06001E3E (works in exclusive fullscreen too; template —
   the map widget 0x02000744/0x06003490).
8. **Install/test.** `build.ps1` → `install.ps1` → launch through Steam (DX11) → `Mods\loader.log`.

### Hard-won gotchas
- Direct exe launch = DRM error; Steam only. `steam://rungameid/568570` starts DX9; DX11 is picked in
  the client dialog (the choice is remembered).
- The game itself minimized its window on focus loss and gated rendering on `form.Focused` — both are
  bypassed by CorePatches (transpiler of frame method 0x06002708); kill-switch: create the file
  `Mods\config\no_corepatch.txt`.
- GDI+ Bitmap is not thread-safe: never Save()/Draw the same Bitmap from two threads; dump PNGs
  BEFORE publishing the bitmap to other threads.
- The Win32 cursor visibility count aggregates per process: stray Cursor.Show() calls from overlay
  threads keep the cursor visible; fixed by per-thread count normalization + swapping in an invisible
  cursor handle (CorePatches).
- While the game runs it holds the dlls → rebuild fails (CS2012): close the game first.
- The cleaned/named assemblies in `clean\` are READING COPIES ONLY: their metadata tokens differ from
  the shipped exe; mods/patcher must use tokens of the original ForceOfNatureDX11.exe.

---

## 5. What is NOT distributed and why

- **Decompiled game code / decrypted strings** (`decompiled/`, `Mods\strings_*.json`): copyrighted game
  content. Regenerate locally from your own copy of the game: the loader dumps strings on first launch,
  then `make_readable.ps1` / `make_named.ps1` rebuild the trees.
- **Cleaned/renamed game binaries** (`clean/`): modified copyrighted executables — never published.
- **Third-party tool binaries** (`tools/`: dnSpyEx, de4dot) and **SlimDX**: fetched by `fetch-tools.ps1`
  or copied from your installed game; see `THIRD-PARTY.md`.

Licenses, attribution and the anti-DRM statement: `THIRD-PARTY.md`.
