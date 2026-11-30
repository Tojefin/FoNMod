// MinimapMod v1.3 — shows the game's OWN explored world map (terrain colors + fog-of-war mask)
// in a circular, background-free, click-through overlay centered on the hero.
// Map pixels are composited on the CPU (GameAccess.BuildMapBitmap, hard fog alpha).
// Overlay rendering uses the proven TransparencyKey (color-key) approach with STRICTLY OPAQUE
// drawing only (no semi-transparent pens/AA), which avoids color-key artifacts.
// A Harmony postfix on the engine frame method refreshes the snapshot on the GAME thread.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using FoNModLoader;
using HarmonyLib;
using SlimDX;
using SlimDX.DirectInput;

namespace FoNMods
{
    public class MinimapMod : IMod
    {
        public string Name { get { return "Minimap"; } }
        public string Version { get { return "1.3.0"; } }

        internal static GameAccess game;
        internal static readonly MapSnapshot snapshot = new MapSnapshot();

        // config
        internal static int size = 220;
        internal static float viewMapPx = 28f;      // source half-window in MAP PIXELS (zoom)
        internal static Keys toggleKey = Keys.F7;
        internal static bool rotateWithPlayer = true;
        internal static bool showNorth = true;
        internal static bool ring = false;
        internal static int margin = 16;
        internal static int refreshHz = 20;
        internal static float mapRefreshHz = 2f;
        internal static bool flipX = true;          // display orientation (rot180 default)
        internal static bool flipY = true;
        internal static bool debugDumpMap = true;

        internal static volatile bool visible = true;
        static bool toggleWasDown;
        static float lastHero;
        static float lastMap;
        static bool dumped;
        static Harmony harmony;
        static Thread uiThread;

        public void Load(ModApi api)
        {
            game = api.Game;

            var d = new List<KeyValuePair<string, string>>();
            d.Add(KV("size", "220"));
            d.Add(KV("viewMapPx", "28"));
            d.Add(KV("toggleKey", "F7"));
            d.Add(KV("rotateWithPlayer", "true"));
            d.Add(KV("showNorth", "true"));
            d.Add(KV("ring", "false"));
            d.Add(KV("margin", "16"));
            d.Add(KV("refreshHz", "20"));
            d.Add(KV("mapRefreshHz", "2"));
            d.Add(KV("mapOrient", "rot180"));   // rot180 | none | flipX | flipY
            d.Add(KV("debugDumpMap", "true"));
            api.Config.WriteDefaultsIfMissing(d);

            size = api.Config.GetInt("size", 220);
            viewMapPx = api.Config.GetFloat("viewMapPx", 28f);
            toggleKey = ParseKey(api.Config.GetString("toggleKey", "F7"));
            rotateWithPlayer = api.Config.GetBool("rotateWithPlayer", true);
            showNorth = api.Config.GetBool("showNorth", true);
            ring = api.Config.GetBool("ring", false);
            margin = api.Config.GetInt("margin", 16);
            refreshHz = api.Config.GetInt("refreshHz", 20);
            mapRefreshHz = api.Config.GetFloat("mapRefreshHz", 2f);
            debugDumpMap = api.Config.GetBool("debugDumpMap", true);
            string orient = api.Config.GetString("mapOrient", "rot180").Trim().ToLowerInvariant();
            flipX = (orient == "rot180" || orient == "flipx");
            flipY = (orient == "rot180" || orient == "flipy");

            if (game == null || !game.Supported)
            {
                api.Log("Minimap: game build not supported, mod inactive.");
                return;
            }

            MethodInfo frame = game.GetMethod(GameTokens.Engine_FrameMethod) as MethodInfo;
            if (frame == null) { api.Log("Minimap: frame method not resolved, mod inactive."); return; }

            harmony = new Harmony("fon.mod.minimap");
            harmony.Patch(frame, postfix: new HarmonyMethod(AccessTools.Method(typeof(MinimapMod), "FramePostfix")));

            uiThread = new Thread(new ThreadStart(RunOverlay));
            uiThread.SetApartmentState(ApartmentState.STA);
            uiThread.IsBackground = true;
            uiThread.Name = "FoNModLoader-Minimap";
            uiThread.Start();

            api.Log("Minimap: active v" + Version + ". size=" + size + " viewMapPx=" + viewMapPx +
                    " toggle=" + toggleKey + " orient=" + orient + " rotate=" + rotateWithPlayer);
        }

        public void Unload()
        {
            visible = false;
            if (harmony != null) { harmony.UnpatchAll("fon.mod.minimap"); harmony = null; }
        }

        static KeyValuePair<string, string> KV(string k, string v) { return new KeyValuePair<string, string>(k, v); }

        static Keys ParseKey(string s)
        {
            try { return (Keys)Enum.Parse(typeof(Keys), s, true); }
            catch { return Keys.F7; }
        }

        // Runs on the GAME thread after each engine frame.
        static void FramePostfix()
        {
            try
            {
                bool down = game.IsKeyDown(ToSlimKey(toggleKey));
                if (down && !toggleWasDown) visible = !visible;
                toggleWasDown = down;

                if (!visible) return;
                if (!game.IsInGame) { snapshot.Invalidate(); return; }

                float now = Environment.TickCount / 1000f;

                if (now - lastHero >= 1f / Math.Max(1, refreshHz))
                {
                    lastHero = now;
                    Vector3 hp = game.HeroPosition;
                    snapshot.SetHero(hp.X, hp.Y, game.HeroFacing);
                }

                if (now - lastMap >= 1f / Math.Max(0.1f, mapRefreshHz))
                {
                    lastMap = now;
                    int w, h; float ux, uy;
                    if (game.GetMapMetrics(out w, out h, out ux, out uy))
                    {
                        Bitmap bmp = game.BuildMapBitmap(flipX, flipY);
                        if (bmp != null)
                        {
                            // Dump BEFORE publishing: GDI+ Bitmap is not thread-safe.
                            if (debugDumpMap && !dumped)
                            {
                                dumped = true;
                                try { bmp.Save(Path.Combine(Bootstrapper.ModsDir, "map_debug.png"),
                                               System.Drawing.Imaging.ImageFormat.Png); }
                                catch { }
                            }
                            snapshot.SetMap(bmp, w, h, ux, uy, flipX, flipY);
                        }
                    }
                }
            }
            catch { }
        }

        static Key ToSlimKey(Keys k)
        {
            switch (k)
            {
                case Keys.F1: return Key.F1; case Keys.F2: return Key.F2; case Keys.F3: return Key.F3;
                case Keys.F4: return Key.F4; case Keys.F5: return Key.F5; case Keys.F6: return Key.F6;
                case Keys.F7: return Key.F7; case Keys.F8: return Key.F8; case Keys.F9: return Key.F9;
                case Keys.F10: return Key.F10; case Keys.F11: return Key.F11; case Keys.F12: return Key.F12;
                default: return Key.F7;
            }
        }

        static void RunOverlay()
        {
            try
            {
                Application.EnableVisualStyles();
                NormalizeCursorCount(); // offset any WinForms stray Cursor.Show() on this thread
                OverlayForm form = new OverlayForm();
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 33;
                t.Tick += delegate
                {
                    try
                    {
                        NormalizeCursorCount();
                        form.TickUpdate();
                    }
                    catch (Exception ex) { Logger.Log("Minimap: tick exception: " + ex.GetType().Name + ": " + ex.Message); }
                };
                t.Start();
                Application.ThreadException += delegate { };
                Application.Run();
            }
            catch (Exception ex) { Logger.Log("Minimap overlay thread crashed: " + ex); }
        }

        // Win32 cursor display count is aggregated per process; a stray +1 on this thread
        // cancels the game thread's Hide. Keep this thread's count at exactly 0.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int ShowCursor(bool bShow);

        static void NormalizeCursorCount()
        {
            try
            {
                int probe = ShowCursor(true);
                ShowCursor(false);
                int cur = probe - 1;
                for (int i = 0; i < 8; i++)
                {
                    if (cur == 0) break;
                    if (cur > 0) { cur = ShowCursor(false); }
                    else { cur = ShowCursor(true); }
                }
            }
            catch { }
        }

        internal class MapSnapshot
        {
            readonly object lk = new object();
            bool valid;
            float hx, hy, facing;
            Bitmap map;
            int mapW, mapH;
            float unitsX, unitsY;
            bool fx, fy;

            public void SetHero(float hx, float hy, float facing)
            {
                lock (lk) { this.hx = hx; this.hy = hy; this.facing = facing; this.valid = true; }
            }
            public void SetMap(Bitmap map, int w, int h, float ux, float uy, bool fx, bool fy)
            {
                lock (lk) { this.map = map; this.mapW = w; this.mapH = h; this.unitsX = ux; this.unitsY = uy; this.fx = fx; this.fy = fy; }
            }
            public void Invalidate() { lock (lk) { this.valid = false; } }
            public bool Get(out float hx, out float hy, out float facing, out Bitmap map,
                            out int mapW, out int mapH, out float unitsX, out float unitsY,
                            out bool fx, out bool fy)
            {
                lock (lk)
                {
                    hx = this.hx; hy = this.hy; facing = this.facing; map = this.map;
                    mapW = this.mapW; mapH = this.mapH; unitsX = this.unitsX; unitsY = this.unitsY;
                    fx = this.fx; fy = this.fy;
                    return this.valid;
                }
            }
        }

        internal class OverlayForm : Form
        {
            [StructLayout(LayoutKind.Sequential)]
            struct RECT { public int Left, Top, Right, Bottom; }
            [DllImport("user32.dll")]
            static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
            [DllImport("user32.dll")]
            static extern IntPtr GetForegroundWindow();

            static readonly Color Key = Color.FromArgb(255, 0, 255); // color-key magenta
            int lastKey = -1;

            public OverlayForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                Size = new Size(MinimapMod.size, MinimapMod.size);
                BackColor = Key;
                TransparencyKey = Key;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
                Visible = false;
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x8 /*TOPMOST*/ | 0x20 /*TRANSPARENT*/ | 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/;
                    return cp;
                }
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            bool GameWindowUsable(out int gx, out int gy, out int gw, out int gh)
            {
                gx = gy = gw = gh = 0;
                try
                {
                    IntPtr hwnd = MinimapMod.game.GameWindowHandle;
                    if (hwnd == IntPtr.Zero) return false;
                    RECT r;
                    if (!GetWindowRect(hwnd, out r)) return false;
                    gw = r.Right - r.Left; gh = r.Bottom - r.Top;
                    if (r.Left <= -30000 || r.Top <= -30000 || gw < 100 || gh < 100) return false; // minimized
                    if (GetForegroundWindow() != hwnd) return false; // only while the game has focus
                    gx = r.Left; gy = r.Top;
                    return true;
                }
                catch { return false; }
            }

            public void TickUpdate()
            {
                int gx, gy, gw, gh;
                bool usable = GameWindowUsable(out gx, out gy, out gw, out gh);
                bool inGame = MinimapMod.game.IsInGame;
                bool want = MinimapMod.visible && inGame && usable;

                int key = (MinimapMod.visible ? 1 : 0) | (inGame ? 2 : 0) | (usable ? 4 : 0);
                if (key != lastKey)
                {
                    lastKey = key;
                    Logger.Log("Minimap: state visible=" + MinimapMod.visible + " inGame=" + inGame + " usable=" + usable);
                }

                if (!want)
                {
                    if (Visible) Visible = false;
                    return;
                }

                int x = gx + gw - MinimapMod.margin - Width;
                int y = gy + MinimapMod.margin;
                if (Location.X != x || Location.Y != y) Location = new Point(x, y);

                if (!Visible)
                {
                    Visible = true;
                    Logger.Log("Minimap: overlay shown");
                }
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Key); // color-key => fully transparent outside drawn shapes

                float hx, hy, facing; Bitmap map; int mapW, mapH; float ux, uy; bool fx, fy;
                bool valid = MinimapMod.snapshot.Get(out hx, out hy, out facing, out map,
                                                     out mapW, out mapH, out ux, out uy, out fx, out fy);
                if (!valid || map == null) return;

                int S = MinimapMod.size;
                float c = S / 2f;
                float rad = c - 1;

                int px = (int)(hx / ux);
                int py = (int)(hy / uy);
                float cx = fx ? (mapW - 1 - px) : px;
                float cy = fy ? (mapH - 1 - py) : py;

                float halfW = Math.Max(2f, MinimapMod.viewMapPx);
                float halfH = Math.Max(2f, MinimapMod.viewMapPx * (uy / ux));
                RectangleF srcR = new RectangleF(cx - halfW, cy - halfH, halfW * 2, halfH * 2);
                RectangleF bounds = new RectangleF(0, 0, map.Width, map.Height);
                srcR.Intersect(bounds);
                if (srcR.Width <= 0 || srcR.Height <= 0) return;

                float dx0 = (srcR.Left - (cx - halfW)) / (halfW * 2);
                float dy0 = (srcR.Top - (cy - halfH)) / (halfH * 2);
                float dw = srcR.Width / (halfW * 2);
                float dh = srcR.Height / (halfH * 2);
                RectangleF destR = new RectangleF(c - rad + dx0 * rad * 2, c - rad + dy0 * rad * 2, dw * rad * 2, dh * rad * 2);

                // HARD-edged circle clip: anti-aliased edges produce color-key fringe artifacts.
                g.SmoothingMode = SmoothingMode.None;
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(c - rad, c - rad, rad * 2, rad * 2);
                    g.SetClip(gp, CombineMode.Replace);
                }

                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                if (MinimapMod.rotateWithPlayer)
                {
                    float sinF = (float)Math.Sin(facing), cosF = (float)Math.Cos(facing);
                    float ddx = fx ? -sinF : sinF;
                    float ddy = fy ? -cosF : cosF;
                    float phi = (float)Math.Atan2(ddy, ddx) * 180f / (float)Math.PI;
                    float a = -90f - phi;
                    g.TranslateTransform(c, c);
                    g.RotateTransform(a);
                    g.TranslateTransform(-c, -c);
                }

                g.DrawImage(map, destR, srcR, GraphicsUnit.Pixel);

                g.ResetTransform();

                // Decorations: STRICTLY opaque colors only (color-key safety).
                if (MinimapMod.ring)
                    using (Pen p = new Pen(Color.FromArgb(255, 40, 44, 52), 2f))
                        g.DrawEllipse(p, c - rad, c - rad, rad * 2, rad * 2);

                if (MinimapMod.showNorth && !MinimapMod.rotateWithPlayer)
                    using (Font f = new Font("Arial", 9f, FontStyle.Bold))
                    using (Brush b = new SolidBrush(Color.FromArgb(255, 230, 90, 90)))
                    {
                        SizeF szs = g.MeasureString("N", f);
                        g.DrawString("N", f, b, c - szs.Width / 2, c - rad + 2);
                    }

                using (Brush pb = new SolidBrush(Color.FromArgb(255, 255, 255, 255)))
                using (Pen pp = new Pen(Color.FromArgb(255, 20, 20, 20), 1f))
                {
                    PointF[] tri = new PointF[]
                    {
                        new PointF(c, c - 6), new PointF(c - 4.5f, c + 5), new PointF(c + 4.5f, c + 5)
                    };
                    g.FillPolygon(pb, tri);
                    g.DrawPolygon(pp, tri);
                }
            }
        }
    }
}
