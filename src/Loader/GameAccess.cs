// GameAccess — token-based reflection wrapper around the obfuscated game objects.
// All game access from mods goes through here so the obfuscated names/tokens live in one place.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SlimDX;
using SlimDX.DirectInput;

namespace FoNModLoader
{
    public sealed class GameAccess
    {
        readonly Assembly game;
        readonly Module mod;
        readonly Dictionary<int, MethodBase> methodCache = new Dictionary<int, MethodBase>();
        readonly Dictionary<int, FieldInfo> fieldCache = new Dictionary<int, FieldInfo>();

        object cachedHero;
        object cachedAggregator;
        object cachedBody;
        object cachedInput;      // input wrapper (0x02000374)
        object cachedMapMgr;     // world/map spatial manager
        bool resolvedInputChain;

        public bool Supported { get; private set; }
        public string BuildName { get; private set; }

        public GameAccess(Assembly gameAssembly)
        {
            game = gameAssembly;
            mod = game.ManifestModule;
            BuildName = game.GetName().Name;
            // Verify the build is one we have tokens for.
            Supported = (BuildName == "ForceOfNatureDX11");
            if (!Supported)
                Logger.Log("GameAccess: unsupported build '" + BuildName + "' — game hooks disabled (only DX11 tokens are mapped).");
        }

        MethodBase M(int token)
        {
            MethodBase m;
            if (methodCache.TryGetValue(token, out m)) return m;
            try { m = mod.ResolveMethod(token); }
            catch (Exception ex) { Logger.Log("ResolveMethod 0x" + token.ToString("X8") + " failed: " + ex.Message); m = null; }
            methodCache[token] = m;
            return m;
        }

        FieldInfo F(int token)
        {
            FieldInfo f;
            if (fieldCache.TryGetValue(token, out f)) return f;
            try { f = mod.ResolveField(token); }
            catch (Exception ex) { Logger.Log("ResolveField 0x" + token.ToString("X8") + " failed: " + ex.Message); f = null; }
            fieldCache[token] = f;
            return f;
        }

        object Invoke(object target, int token, params object[] args)
        {
            MethodBase m = M(token);
            if (m == null) return null;
            return m.Invoke(target, args);
        }

        public MethodBase GetMethod(int token) { return M(token); }

        // ---------- global state ----------

        public bool IsInGame
        {
            get
            {
                if (!Supported) return false;
                // NOTE: the game's own static "in-game" flag (token 0x06001EB2) is written only
                // once, in the GameProcess constructor, as (localClientProcess != null) — it
                // stays false in singleplayer sessions (verified empirically 2026-11-28).
                // Authoritative signal: the hero object exists only while a world is loaded.
                return Hero != null;
            }
        }

        // Returns the Hero/Level object, refreshing dependent caches when it changes.
        public object Hero
        {
            get
            {
                if (!Supported) return null;
                try
                {
                    MethodBase m = M(GameTokens.GetHero);
                    if (m == null) return null;
                    object h = m.Invoke(null, null);
                    if (!ReferenceEquals(h, cachedHero))
                    {
                        cachedHero = h;
                        cachedBody = null;
                        cachedAggregator = null;
                        cachedMapMgr = null;
                    }
                    return h;
                }
                catch { return null; }
            }
        }

        public object HeroBody
        {
            get
            {
                if (cachedBody == null)
                {
                    object h = Hero;
                    if (h == null) return null;
                    try { cachedBody = Invoke(h, GameTokens.Hero_GetBody); } catch { cachedBody = null; }
                }
                return cachedBody;
            }
        }

        public object HeroAggregator
        {
            get
            {
                object h = Hero; // refreshes caches if hero changed
                if (h == null) return null;
                if (cachedAggregator == null)
                {
                    try { cachedAggregator = Invoke(h, GameTokens.Hero_GetAggregator); } catch { cachedAggregator = null; }
                }
                return cachedAggregator;
            }
        }

        public bool IsHeroAggregator(object instance)
        {
            object agg = HeroAggregator;
            return agg != null && ReferenceEquals(agg, instance);
        }

        // ---------- hero transform ----------

        Vector3 ToSlim(object gameVec3Boxed)
        {
            if (gameVec3Boxed == null) return Vector3.Zero;
            object v = Invoke(gameVec3Boxed, GameTokens.Vec3_ToSlimDX);
            return v is Vector3 ? (Vector3)v : Vector3.Zero;
        }

        public Vector3 HeroPosition
        {
            get
            {
                object body = HeroBody;
                if (body == null) return Vector3.Zero;
                try { return ToSlim(Invoke(body, GameTokens.Body_GetPositionV3)); }
                catch { return Vector3.Zero; }
            }
        }

        public float HeroFacing
        {
            get
            {
                object body = HeroBody;
                if (body == null) return 0f;
                try { return (float)Invoke(body, GameTokens.Body_GetFacing); }
                catch { return 0f; }
            }
        }

        // ---------- stamina ----------

        object StaminaVitals
        {
            get
            {
                object body = HeroBody;
                if (body == null) return null;
                try { return Invoke(body, GameTokens.Body_GetStamina); } catch { return null; }
            }
        }

        public float Stamina
        {
            get
            {
                object v = StaminaVitals;
                if (v == null) return 0f;
                try { return (float)Invoke(v, GameTokens.Vitals_Current); } catch { return 0f; }
            }
        }

        public float StaminaMax
        {
            get
            {
                object v = StaminaVitals;
                if (v == null) return 0f;
                try { return (float)Invoke(v, GameTokens.Vitals_Max); } catch { return 0f; }
            }
        }

        // delta < 0 drains, duration = 0 applies immediately, mode = 0.
        public void ChangeStamina(float delta)
        {
            object v = StaminaVitals;
            if (v == null) return;
            MethodBase m = M(GameTokens.Vitals_Change);
            if (m == null) return;
            try
            {
                ParameterInfo[] ps = m.GetParameters();
                object mode = ps.Length >= 3 && ps[2].ParameterType.IsEnum
                    ? Enum.ToObject(ps[2].ParameterType, 0)
                    : 0;
                m.Invoke(v, new object[] { delta, 0f, mode });
            }
            catch (Exception ex) { Logger.Log("ChangeStamina failed: " + ex.Message); }
        }

        // ---------- input ----------

        object Input
        {
            get
            {
                if (cachedInput != null) return cachedInput;
                if (!resolvedInputChain)
                {
                    resolvedInputChain = true;
                    try
                    {
                        FieldInfo engineField = F(GameTokens.Engine_StaticField);
                        if (engineField == null) return null;
                        object engine = engineField.GetValue(null);
                        if (engine == null) return null;
                        object uiCtx = Invoke(engine, GameTokens.Engine_GetUiContext);
                        if (uiCtx == null) return null;
                        cachedInput = Invoke(uiCtx, GameTokens.UiContext_GetInput);
                    }
                    catch (Exception ex) { Logger.Log("Input chain resolve failed: " + ex.Message); }
                }
                return cachedInput;
            }
        }

        public bool IsKeyDown(Key key)
        {
            object input = Input;
            if (input == null) return false;
            try
            {
                object ks = Invoke(input, GameTokens.Input_GetKeyState);
                if (ks is KeyboardState) return ((KeyboardState)ks).IsPressed(key);
            }
            catch { }
            return false;
        }

        public KeyboardState GetKeyboardState()
        {
            object input = Input;
            if (input == null) return null;
            try
            {
                object ks = Invoke(input, GameTokens.Input_GetKeyState);
                if (ks is KeyboardState) return (KeyboardState)ks;
            }
            catch { }
            return null;
        }

        // ---------- world / minimap ----------

        object MapMgr
        {
            get
            {
                if (cachedMapMgr != null) return cachedMapMgr;
                object h = Hero;
                if (h == null) return null;
                try
                {
                    object session = Invoke(h, GameTokens.Hero_GetSession);
                    if (session == null) return null;
                    cachedMapMgr = Invoke(session, GameTokens.Session_GetMapMgr);
                }
                catch (Exception ex) { Logger.Log("MapMgr resolve failed: " + ex.Message); }
                return cachedMapMgr;
            }
        }

        // Returns nearby world objects within radius of the hero. Empty array if none/unavailable.
        public IList<object> QueryNearby(float radius)
        {
            List<object> result = new List<object>();
            object mgr = MapMgr;
            if (mgr == null) return result;
            object body = HeroBody;
            if (body == null) return result;
            try
            {
                object centerVec = Invoke(body, GameTokens.Body_GetPositionV3); // game Vector3 boxed
                MethodBase q = M(GameTokens.Map_QueryNearby);
                if (q == null || centerVec == null) return result;
                object arr = q.Invoke(mgr, new object[] { centerVec, radius });
                System.Collections.IEnumerable en = arr as System.Collections.IEnumerable;
                if (en != null)
                    foreach (object o in en)
                        if (o != null) result.Add(o);
            }
            catch (Exception ex) { Logger.Log("QueryNearby failed: " + ex.Message); }
            return result;
        }

        public Vector3 EntityPosition(object worldObj)
        {
            if (worldObj == null) return Vector3.Zero;
            try { return ToSlim(Invoke(worldObj, GameTokens.WorldObj_GetPosition)); }
            catch { return Vector3.Zero; }
        }

        object EntityDesc(object worldObj)
        {
            if (worldObj == null) return null;
            try { return Invoke(worldObj, GameTokens.WorldObj_GetDesc); } catch { return null; }
        }

        public int EntityMapSize(object worldObj)
        {
            object d = EntityDesc(worldObj);
            if (d == null) return 0;
            try { return (int)Invoke(d, GameTokens.Desc_GetMapSize); } catch { return 0; }
        }

        // Packed RGBA (0xAARRGGBB) or -1 if the object has no map color (should be skipped).
        public int EntityMapColor(object worldObj)
        {
            object d = EntityDesc(worldObj);
            if (d == null) return -1;
            try
            {
                MethodBase m = M(GameTokens.Desc_GetMapColor);
                if (m == null) return -1;
                // Reflection unboxes Nullable<T>: returns null (no value) or the boxed byte4 struct.
                object colorStruct = m.Invoke(d, null);
                if (colorStruct == null) return -1;
                return PackColor(colorStruct);
            }
            catch { return -1; }
        }

        int PackColor(object colorStruct)
        {
            if (colorStruct == null) return -1;
            // Read the four byte fields (order in the struct is R,G,B,A per decompiled byte4).
            FieldInfo[] fs = colorStruct.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            byte[] comp = new byte[4];
            int idx = 0;
            foreach (FieldInfo f in fs)
            {
                if (idx >= 4) break;
                if (f.FieldType == typeof(byte))
                {
                    object val = f.GetValue(colorStruct);
                    if (val != null) { comp[idx++] = (byte)val; }
                }
            }
            if (idx < 4) return -1;
            return (comp[3] << 24) | (comp[0] << 16) | (comp[1] << 8) | comp[2]; // ARGB
        }

        // ---------- world map bitmap (fog mask + terrain colors, pure CPU composite) ----------

        object cachedFog;

        object Fog
        {
            get
            {
                if (cachedFog != null) return cachedFog;
                object h = Hero;
                if (h == null) return null;
                try
                {
                    object session = Invoke(h, GameTokens.Hero_GetSession);
                    if (session == null) return null;
                    cachedFog = Invoke(session, GameTokens.Session_GetFog);
                }
                catch (Exception ex) { Logger.Log("Fog resolve failed: " + ex.Message); }
                return cachedFog;
            }
        }

        public bool GetMapMetrics(out int w, out int h, out float unitsX, out float unitsY)
        {
            w = 0; h = 0; unitsX = 1f; unitsY = 1f;
            object fog = Fog;
            if (fog == null) return false;
            try
            {
                FieldInfo fw = F(GameTokens.Fog_MaskW), fh = F(GameTokens.Fog_MaskH);
                if (fw == null || fh == null) return false;
                w = (int)fw.GetValue(fog);
                h = (int)fh.GetValue(fog);
                object hero = Hero;
                if (hero == null) return false;
                object session = Invoke(hero, GameTokens.Hero_GetSession);
                object wi = session != null ? Invoke(session, GameTokens.Session_GetWorldInfo) : null;
                if (wi == null) return false;
                unitsX = (float)F(GameTokens.World_UnitsPerMaskPxX).GetValue(wi);
                unitsY = (float)F(GameTokens.World_UnitsPerMaskPxY).GetValue(wi);
                return w > 0 && h > 0 && unitsX > 0f && unitsY > 0f;
            }
            catch { return false; }
        }

        // Explored world map as a GDI+ bitmap. Alpha = fog mask (0 = unexplored -> transparent).
        // Display orientation handled by flipX/flipY (game shows the raw arrays rotated 180).
        public Bitmap BuildMapBitmap(bool flipX, bool flipY)
        {
            int w, h; float ux, uy;
            if (!GetMapMetrics(out w, out h, out ux, out uy)) return null;
            object fog = Fog;
            if (fog == null) return null;
            byte[] mask = F(GameTokens.Fog_MaskBytes).GetValue(fog) as byte[];
            if (mask == null || mask.Length < w * h) return null;
            System.Collections.IEnumerable chunks = Invoke(fog, GameTokens.Fog_GetChunks) as System.Collections.IEnumerable;
            if (chunks == null) return null;

            byte[] bgra = new byte[w * h * 4];
            FieldInfo v2x = F(GameTokens.Vec2_X), v2y = F(GameTokens.Vec2_Y);
            FieldInfo fTw = F(GameTokens.Chunk_TileW), fTh = F(GameTokens.Chunk_TileH);
            FieldInfo fBase = F(GameTokens.Chunk_BaseColors), fObj = F(GameTokens.Chunk_ObjColors);
            if (v2x == null || v2y == null || fTw == null || fTh == null || fBase == null || fObj == null) return null;

            foreach (object chunk in chunks)
            {
                if (chunk == null) continue;
                try
                {
                    object sxy = Invoke(chunk, GameTokens.Chunk_SectorXY);
                    if (sxy == null) continue;
                    int sx = (int)(float)v2x.GetValue(sxy);
                    int sy = (int)(float)v2y.GetValue(sxy);
                    int tw = (int)fTw.GetValue(chunk);
                    int th = (int)fTh.GetValue(chunk);
                    if (tw <= 0 || th <= 0) continue;
                    byte[] baseB = PinCopy(fBase.GetValue(chunk) as Array, tw * th * 4);
                    byte[] objB = PinCopy(fObj.GetValue(chunk) as Array, tw * th * 4);
                    if (baseB == null || objB == null) continue;

                    for (int v = 0; v < th; v++)
                    {
                        int py = sy * th + v;
                        if (py < 0 || py >= h) continue;
                        int rowOff = v * tw * 4;
                        for (int u = 0; u < tw; u++)
                        {
                            int px = sx * tw + u;
                            if (px < 0 || px >= w) continue;
                            int i4 = rowOff + u * 4;
                            float t = objB[i4 + 3] / 255f;
                            byte r = (byte)(baseB[i4] + (objB[i4] - baseB[i4]) * t);
                            byte g = (byte)(baseB[i4 + 1] + (objB[i4 + 1] - baseB[i4 + 1]) * t);
                            byte b = (byte)(baseB[i4 + 2] + (objB[i4 + 2] - baseB[i4 + 2]) * t);
                            byte a = mask[px + py * w];
                            a = a > 127 ? (byte)255 : (byte)0; // hard fog edge: color-key transparency needs opaque-or-transparent
                            int dx = flipX ? (w - 1 - px) : px;
                            int dy = flipY ? (h - 1 - py) : py;
                            int o = (dy * w + dx) * 4;
                            bgra[o] = b; bgra[o + 1] = g; bgra[o + 2] = r; bgra[o + 3] = a;
                        }
                    }
                }
                catch { }
            }

            Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            System.Drawing.Imaging.BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            int rowBytes = w * 4;
            for (int y = 0; y < h; y++)
                Marshal.Copy(bgra, y * rowBytes, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), rowBytes);
            bmp.UnlockBits(bd);
            return bmp;
        }

        static byte[] PinCopy(Array structArr, int byteCount)
        {
            if (structArr == null) return null;
            GCHandle gc = GCHandle.Alloc(structArr, GCHandleType.Pinned);
            try
            {
                byte[] dst = new byte[byteCount];
                Marshal.Copy(gc.AddrOfPinnedObject(), dst, 0, byteCount);
                return dst;
            }
            catch { return null; }
            finally { gc.Free(); }
        }

        // ---------- window ----------

        public IntPtr GameWindowHandle
        {
            get
            {
                try
                {
                    FieldInfo f = F(GameTokens.Window_FormField);
                    if (f == null) return IntPtr.Zero;
                    Form form = f.GetValue(null) as Form;
                    return form != null ? form.Handle : IntPtr.Zero;
                }
                catch { return IntPtr.Zero; }
            }
        }

        public Form GameForm
        {
            get
            {
                try
                {
                    FieldInfo f = F(GameTokens.Window_FormField);
                    if (f == null) return null;
                    return f.GetValue(null) as Form;
                }
                catch { return null; }
            }
        }
    }
}
