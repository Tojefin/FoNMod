// GameTokens — metadata token map for the Force of Nature DX11 build (v1.1.21).
// Tokens are stable for a given exe; the loader verifies the exe SHA256 and disables
// game access if it does not match a known profile.
//
// To retarget a new game build: re-run the string dump + RE and update these constants
// (or add a new profile keyed by assembly name / exe hash).
namespace FoNModLoader
{
    public static class GameTokens
    {
        // ---- Global / static accessors (GameProcess static class) ----
        public const int InGame_Bool          = 0x06001EB2; // static bool  (world loaded / in-game)
        public const int GetHero              = 0x06001EE5; // static -> Hero/Level object

        // ---- Hero (Level / local player process) ----
        public const int Hero_GetBody         = 0x060005D4; // -> motion component (position/facing/stamina)
        public const int Hero_GetAggregator   = 0x060005D6; // -> aggregated stats (MoveSpeed total)
        public const int Hero_GetSession      = 0x06000602; // -> engine session (world/map managers)

        // ---- Body / motion component ----
        public const int Body_GetPositionV3   = 0x060028BB; // -> game Vector3 struct (world pos)
        public const int Body_GetFacing       = 0x060028C1; // -> float (radians)
        public const int Body_GetStamina      = 0x060028C9; // -> Vitals (stamina)

        // ---- game Vector3 struct converters ----
        public const int Vec3_ToSlimDX        = 0x0600286C; // -> SlimDX.Vector3

        // ---- Aggregated stats ----
        public const int Stats_MoveSpeedTotal = 0x06003184; // -> float  (SPRINT hook target)

        // ---- Vitals (health / stamina) ----
        public const int Vitals_Current       = 0x0600311C; // -> float
        public const int Vitals_Max           = 0x0600311A; // -> float
        public const int Vitals_Change        = 0x0600312B; // (float delta, float duration, enum mode)

        // ---- Session managers ----
        public const int Session_GetMapMgr    = 0x06001ECC; // -> world/map spatial manager
        public const int Session_GetWorldInfo = 0x06001EA8; // -> WorldInfo (bounds / units-per-map-pixel)

        // ---- Map manager spatial query ----
        public const int Map_QueryNearby      = 0x06002989; // (game Vector3 center, float radius) -> WorldObject[]

        // ---- WorldObject ----
        public const int WorldObj_GetPosition = 0x06002DB2; // -> game Vector3
        public const int WorldObj_GetDesc     = 0x06002DA8; // -> type descriptor
        public const int WorldObj_GetState    = 0x06002DB4; // -> enum (0 = alive/active)

        // ---- WorldObject type descriptor (map display) ----
        public const int Desc_GetMapColor     = 0x0600294C; // -> nullable byte4 (RGBA)
        public const int Desc_GetMapSize      = 0x0600294E; // -> int

        // ---- Input chain ----
        public const int EntryPointClass      = 0x0200020C; // static class holding the engine
        public const int Engine_StaticField    = 0x04000785; // static field -> engine instance
        public const int Engine_GetUiContext  = 0x060026FD; // -> UI context
        public const int UiContext_GetInput   = 0x06000F5D; // -> input wrapper
        public const int Input_GetKeyState    = 0x060019C7; // -> SlimDX.DirectInput.KeyboardState

        // ---- Frame / loop ----
        public const int Engine_FrameMethod   = 0x06002708; // per-frame update+render dispatch
        public const int Process_Dispatch     = 0x060030CD; // abstract process Dispatch(bool) — DO NOT PATCH (abstract!)
        public const int Process_DispatchMenu = 0x06002642; // MenuProcess override Dispatch(bool)
        public const int Process_DispatchGame = 0x06001EFA; // GameProcess override Dispatch(bool)
        public const int Cursor_StateGetter   = 0x0600254B; // static bool: game's intended cursor visibility
        public const int GameClock_Seconds    = 0x06001EF2; // static float (pausable in-game clock)

        // ---- HUD rendering (for in-game minimap, v2) ----
        public const int Hud_DrawPass         = 0x060017CA; // per-frame 2D HUD draw (after 3D, before Present)

        // ---- Renderer (3D projection) ----
        public const int Renderer_ProjectionMethod = 0x06002498; // private Matrix #=qig2JDqs0MAxCoLLRv1rzag==(): view*PerspectiveFovLH(0.7853982f, aspect, 0.5, 20) — SPRINT FOV hook

        // ---- Game window ----
        public const int WindowHelperClass    = 0x02000025; // static class holding the game Form
        public const int Window_FormField     = 0x04000072; // static Form field

        // ---- World map (fog-of-war mask + terrain colors), all CPU-side ----
        public const int Session_GetFog       = 0x06001ED8; // -> fog object (0x020000AB)
        public const int Fog_MaskBytes        = 0x0400026F; // private byte[] explored mask (0..255 = alpha)
        public const int Fog_MaskW            = 0x04000270; // int maskW
        public const int Fog_MaskH            = 0x04000271; // int maskH
        public const int Fog_GetChunks        = 0x060007CF; // -> List<map chunk> (0x02000044)
        public const int Chunk_SectorXY       = 0x06000520; // -> game Vector2 (sectorX, sectorY)
        public const int Chunk_TileW          = 0x040000D7; // int tile width (map px)
        public const int Chunk_TileH          = 0x040000D8; // int tile height
        public const int Chunk_BaseColors     = 0x040000D9; // Color[] terrain
        public const int Chunk_ObjColors      = 0x040000DA; // Color[] objects overlay (A = coverage)
        public const int Color_R              = 0x04001146; // struct 0x020004A5, Pack=1: R,G,B,A
        public const int Color_G              = 0x04001147;
        public const int Color_B              = 0x04001148;
        public const int Color_A              = 0x04001149;
        public const int Vec2_X               = 0x04000E32; // struct 0x02000400
        public const int Vec2_Y               = 0x04000E33;
        public const int World_UnitsPerMaskPxX = 0x040003FF; // world units per mask pixel X
        public const int World_UnitsPerMaskPxY = 0x04000400; // world units per mask pixel Y
    }
}
