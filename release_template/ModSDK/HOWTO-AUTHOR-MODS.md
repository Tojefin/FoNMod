# Writing mods for FoNMod (Force of Nature, DX11 build)

A mod is a **.NET 3.5 (CLR2), x86-process** class library with a public class implementing
`FoNModLoader.IMod`. Drop the compiled `.dll` into `<game>\Mods\` — the loader picks it up at
game start (Steam launch, DirectX 11). C# 5 syntax only (the compiler is `csc.exe` from
.NET Framework 4.x with `/nostdlib+` and v2 references — no async/await, no string interpolation).

## IMod contract

```csharp
public interface IMod
{
    string Name { get; }        // also the config file name: Mods\config\<Name>.ini
    string Version { get; }
    void Load(ModApi api);      // called once, very early (inside Main). NEVER throw.
    void Unload();              // best effort on shutdown
}
```

`ModApi` gives you:
- `api.Game` — `GameAccess`: reflection facade over the obfuscated game (see below).
- `api.Config` — INI reader (`GetString/GetFloat/GetInt/GetBool`, `WriteDefaultsIfMissing`).
- `api.Log(string)` — writes to `Mods\loader.log`.

## Patching game code (Harmony 2.2.2, net35)

Game names are obfuscated; **metadata tokens are the stable interface**. Resolve with
`api.Game.GetMethod(token)` / tokens from `GameTokens` (see `FoNModLoader` source
`src/Loader/GameTokens.cs` and the token map doc `20-hookmap-dx11.md` in the project repo).

```csharp
MethodInfo m = api.Game.GetMethod(GameTokens.Engine_FrameMethod) as MethodInfo; // per-frame
harmony.Patch(m, postfix: new HarmonyMethod(AccessTools.Method(typeof(MyMod), "FramePostfix")));
```

Rules/gotchas:
- Patch methods must be `static`; use `__result`, `__instance`, `object[] __args`
  (original parameter names are obfuscated — do not bind by name).
- There is NO `HarmonyMethod(Type, string, BindingFlags)` ctor — use `AccessTools.Method`.
- Abstract methods cannot be patched (patch concrete overrides; e.g. dispatch:
  MenuProcess `0x06002642`, GameProcess `0x06001EFA`, NOT abstract `0x060030CD`).
- `SlimDX.DirectInput.KeyboardState` is a **class**, not a struct.
- Patches run on the **game thread** inside the frame method — keep them fast and never throw
  (wrap in try/catch).

## GameAccess cheat-sheet (`api.Game`)

| Member | Meaning |
|---|---|
| `Supported` | true only for the mapped DX11 build |
| `IsInGame` | hero exists (world loaded) |
| `Hero`, `HeroBody`, `HeroAggregator` | live objects (cached, invalidated on hero change) |
| `HeroPosition` (SlimDX.Vector3), `HeroFacing` (rad) | hero transform |
| `Stamina`, `StaminaMax`, `ChangeStamina(delta)` | vitals |
| `IsKeyDown(SlimDX.DirectInput.Key)`, `GetKeyboardState()` | DirectInput poll |
| `QueryNearby(radius)` → WorldObject[] | spatial query around hero |
| `EntityPosition / EntityMapColor / EntityMapSize` | per-object map data |
| `BuildMapBitmap(flipX, flipY)` | full explored world map as `System.Drawing.Bitmap` (alpha = fog) |
| `GetMapMetrics(out w, out h, out unitsX, out unitsY)` | map pixel geometry |
| `GameWindowHandle`, `GameForm` | game window (for overlays) |
| `GetMethod(token)` | raw `MethodBase` for Harmony |

Key tokens (DX11): frame `0x06002708`; MoveSpeed getter `0x06003184`; hero static `0x06001EE5`;
body pos `0x060028BB`; facing `0x060028C1`; stamina change `0x0600312B`; nearby query `0x06002989`;
HUD draw pass `0x060017CA`; Forms.fx quad helpers `0x06001E3D/0x06001E3E/0x06001E3B`.

## Two ways to draw UI

1. **Overlay window** (like MinimapMod): separate STA thread, WinForms form with
   `WS_EX_TOPMOST|TRANSPARENT|TOOLWINDOW|NOACTIVATE` + `ShowWithoutActivation`, TransparencyKey
   color-key with **strictly opaque** drawing, show only while `IsInGame` and the game window is
   foreground. Snapshot game data on the game thread (frame postfix) and read it from the UI thread
   under a lock — never touch game objects from the UI thread.
2. **In-game HUD** (works in any fullscreen mode): Harmony-postfix the HUD pass `0x060017CA` and draw
   with the game's Forms.fx helpers (`0x06001E3D` quad, `0x06001E3E` map quad, `0x06001E3B` scissor).
   Template: the game's own map widget (`0x02000744`, draw `0x06003490`).

## Hard-won rules

- GDI+ `Bitmap` is not thread-safe: never Save/Draw the same instance from two threads; publish by
  reference swap, dump PNGs BEFORE publishing.
- Win32 cursor visibility count aggregates per process: keep helper threads' count at 0
  (see `MinimapMod.NormalizeCursorCount`) or the game cursor "leaks" into view.
- While the game runs it locks the dlls — close the game before rebuilding mods.
- The loader skips `FoNModLoader.dll`, `0Harmony.dll`, `Mono.Cecil.dll`, `SlimDX.dll` in `Mods\`.
- An `AssemblyResolve` hook unifies identities: mods automatically reference the SAME
  FoNModLoader/0Harmony/SlimDX instances as the loader.

Full internals & token map: project repo `Modding/README.md` and `.agents/docs/20-hookmap-dx11.md`.
