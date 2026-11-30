// SprintMod — hold a key (default LeftShift) to move faster, optionally draining stamina,
// with a small smoothed FOV increase while sprinting.
// Works by Harmony-patching the aggregated MoveSpeed getter used during hero movement
// and transpiling the renderer's projection-matrix builder to swap its hardcoded FOV.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using FoNModLoader;
using HarmonyLib;
using SlimDX.DirectInput;

namespace FoNMods
{
    public class SprintMod : IMod
    {
        public string Name { get { return "Sprint"; } }
        public string Version { get { return "1.1.0"; } }

        // Game's hardcoded projection FOV: pi/4 (45 deg), baked as ldc.r4 in Renderer.method_16.
        const float BaseFovRad = 0.7853982f;
        const float DegToRad = (float)(Math.PI / 180.0);
        const float FovSmoothTau = 0.15f; // seconds; exponential smoothing time constant

        // static state read by the Harmony patches (patches must be static)
        static GameAccess game;
        static Key sprintKey = Key.LeftShift;
        static float factor = 2.2f;
        static bool drainStamina = true;
        static float drainPerSecond = 0.3f;
        static float minStamina = 3f;
        static float fovBoostDeg = 5f;   // extra FOV (degrees) applied while sprinting
        static float currentFovDeg;      // smoothed value actually fed to the projection

        static bool sprintActive;
        static int lastTick;
        static Harmony harmony;
        static bool loggedActive;
        static int matchLogCount;
        static bool loggedFirstTick;
        static bool loggedInGame;
        static bool loggedShift;

        public void Load(ModApi api)
        {
            game = api.Game;

            var defaults = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>();
            defaults.Add(KV("key", "LeftShift"));
            defaults.Add(KV("factor", "2.2"));
            defaults.Add(KV("drainStamina", "true"));
            defaults.Add(KV("drainPerSecond", "0.3"));
            defaults.Add(KV("minStamina", "3"));
            defaults.Add(KV("fovBoostDeg", "5"));
            defaults.Add(KV("fovHook", "true"));
            api.Config.WriteDefaultsIfMissing(defaults);

            sprintKey = ParseKey(api.Config.GetString("key", "LeftShift"));
            factor = api.Config.GetFloat("factor", 2.2f);
            drainStamina = api.Config.GetBool("drainStamina", true);
            drainPerSecond = api.Config.GetFloat("drainPerSecond", 0.3f);
            minStamina = api.Config.GetFloat("minStamina", 3f);
            fovBoostDeg = api.Config.GetFloat("fovBoostDeg", 5f);
            bool fovHook = api.Config.GetBool("fovHook", true);

            if (game == null || !game.Supported)
            {
                api.Log("Sprint: game build not supported, mod inactive.");
                return;
            }

            MethodInfo moveSpeed = game.GetMethod(GameTokens.Stats_MoveSpeedTotal) as MethodInfo;
            MethodInfo frame = game.GetMethod(GameTokens.Engine_FrameMethod) as MethodInfo;
            if (moveSpeed == null || frame == null)
            {
                api.Log("Sprint: could not resolve target methods (moveSpeed=" + (moveSpeed != null) +
                        ", frame=" + (frame != null) + "). Mod inactive.");
                return;
            }

            harmony = new Harmony("fon.mod.sprint");
            harmony.Patch(frame,
                prefix: new HarmonyMethod(AccessTools.Method(typeof(SprintMod), "FramePrefix")));
            harmony.Patch(moveSpeed,
                postfix: new HarmonyMethod(AccessTools.Method(typeof(SprintMod), "MoveSpeedPostfix")));

            // FOV boost: transpile the renderer's projection builder to replace the
            // hardcoded 0.7853982f FOV constant with our dynamic value. Gated by config
            // (fovHook, default false) so rendering stability can be tested without it.
            MethodInfo projection = fovHook ? (game.GetMethod(GameTokens.Renderer_ProjectionMethod) as MethodInfo) : null;
            if (fovHook && projection != null)
            {
                harmony.Patch(projection,
                    transpiler: new HarmonyMethod(AccessTools.Method(typeof(SprintMod), "FovTranspiler")));
            }
            else if (fovHook)
            {
                api.Log("Sprint: projection method not resolved — FOV boost disabled.");
            }

            lastTick = Environment.TickCount;
            api.Log("Sprint: active. key=" + sprintKey + " factor=" + factor +
                    " drainStamina=" + drainStamina + " drainPerSecond=" + drainPerSecond +
                    " fovBoostDeg=" + fovBoostDeg + " fovHook=" + (projection != null));
        }

        public void Unload()
        {
            if (harmony != null) { harmony.UnpatchAll("fon.mod.sprint"); harmony = null; }
        }

        static System.Collections.Generic.KeyValuePair<string, string> KV(string k, string v)
        {
            return new System.Collections.Generic.KeyValuePair<string, string>(k, v);
        }

        static Key ParseKey(string s)
        {
            try { return (Key)Enum.Parse(typeof(Key), s, true); }
            catch { return Key.LeftShift; }
        }

        // Runs at the very start of each engine frame (before update/render dispatch).
        static void FramePrefix()
        {
            try
            {
                if (!loggedFirstTick)
                {
                    loggedFirstTick = true;
                    Logger.Log("Sprint: FramePrefix first tick (inputAvailable=" + (game.GetKeyboardState() != null) + ")");
                }
                int now = Environment.TickCount;
                float dt = (now - lastTick) / 1000f;
                lastTick = now;
                if (dt <= 0f || dt > 0.5f) dt = 0.016f;

                bool inGame = game.IsInGame;
                if (inGame && !loggedInGame)
                {
                    loggedInGame = true;
                    Logger.Log("Sprint: IsInGame=true");
                }
                bool keyDown = game.IsKeyDown(sprintKey);
                if (keyDown && !loggedShift)
                {
                    loggedShift = true;
                    Logger.Log("Sprint: " + sprintKey + " is down (inGame=" + inGame + ")");
                }

                bool want = inGame && keyDown;
                if (want && drainStamina)
                {
                    float st = game.Stamina;
                    if (st <= 0.5f) want = false;                            // stamina empty: no sprint
                    else if (!sprintActive && st < minStamina) want = false; // hysteresis: minStamina required to ENGAGE only
                }

                if (want && !sprintActive)
                    Logger.Log("Sprint: activated (stamina=" + game.Stamina.ToString("0.0") + "/" + game.StaminaMax.ToString("0.0") + ")");

                sprintActive = want;

                if (sprintActive && drainStamina)
                    game.ChangeStamina(-drainPerSecond * dt);

                // Smoothly approach the target FOV boost so the transition is not jarring.
                float targetFovDeg = sprintActive ? fovBoostDeg : 0f;
                float k = 1f - (float)Math.Exp(-dt / FovSmoothTau);
                currentFovDeg += (targetFovDeg - currentFovDeg) * k;
                if (Math.Abs(currentFovDeg - targetFovDeg) < 0.01f) currentFovDeg = targetFovDeg;
            }
            catch (Exception ex) { sprintActive = false; if (!loggedActive) { loggedActive = true; Logger.Log("Sprint: FramePrefix exception: " + ex.Message); } }
        }

        // Multiplies the hero's aggregated MoveSpeed so effective speed scales by `factor`.
        // Movement uses: speed *= (1 + MoveSpeed*0.01). We invert to hit an exact multiplier.
        static void MoveSpeedPostfix(ref float __result, object __instance)
        {
            if (!sprintActive) return;
            bool isHero = game.IsHeroAggregator(__instance);
            if (matchLogCount < 3)
            {
                matchLogCount++;
                Logger.Log("Sprint: MoveSpeed postfix fired, isHeroAggregator=" + isHero + ", base=" + __result.ToString("0.0"));
            }
            if (!isHero) return;
            float baseMult = 1f + __result * 0.01f;
            __result = (baseMult * factor - 1f) * 100f;
        }

        // Called by the patched renderer code in place of the hardcoded 0.7853982f constant.
        // Returns the base FOV plus the currently smoothed sprint boost, in radians.
        public static float SprintFovRadians()
        {
            return BaseFovRad + currentFovDeg * DegToRad;
        }

        // Replaces every `ldc.r4 0.7853982` (the projection FOV) in Renderer.method_16
        // with `call SprintFovRadians`. All other constants are left untouched.
        static IEnumerable<CodeInstruction> FovTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo fovMethod = AccessTools.Method(typeof(SprintMod), "SprintFovRadians");
            foreach (CodeInstruction instr in instructions)
            {
                if (instr.opcode == OpCodes.Ldc_R4 && instr.operand is float &&
                    Math.Abs((float)instr.operand - BaseFovRad) < 1e-6f)
                {
                    yield return new CodeInstruction(OpCodes.Call, fovMethod);
                }
                else
                {
                    yield return instr;
                }
            }
        }
    }
}
