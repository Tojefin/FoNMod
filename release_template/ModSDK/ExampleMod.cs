// ExampleMod — minimal FoNMod mod skeleton.
// Compile (from a Developer Command Prompt or any shell with .NET Framework 4.x csc):
//
//   csc /nologo /target:library /out:ExampleMod.dll ^
//       /r:"<game>\FoNModLoader.dll" /r:"<game>\0Harmony.dll" /r:"<game>\SlimDX.dll" ^
//       /r:"C:\Windows\Microsoft.NET\Framework\v2.0.50727\mscorlib.dll" ^
//       /r:"C:\Windows\Microsoft.NET\Framework\v2.0.50727\System.dll" ^
//       /nostdlib+ ExampleMod.cs
//
// Then copy ExampleMod.dll into <game>\Mods\ and launch the game through Steam (DX11).
// Target: .NET 3.5 (CLR2), C# 5 syntax only (no async/await, no string interpolation).
using System;
using System.Reflection;
using FoNModLoader;
using HarmonyLib;

namespace MyMods
{
    public class ExampleMod : IMod
    {
        public string Name { get { return "Example"; } }
        public string Version { get { return "1.0.0"; } }

        ModApi api;
        Harmony harmony;
        bool loggedOnce;

        // Called once at game start (very early, inside Main). Never throw from here.
        public void Load(ModApi api)
        {
            this.api = api;
            api.Log("Example: load");

            // Config lives in Mods\config\Example.ini (created from these defaults).
            var defaults = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>();
            defaults.Add(new System.Collections.Generic.KeyValuePair<string, string>("greet", "hello"));
            api.Config.WriteDefaultsIfMissing(defaults);
            api.Log("Example: greet=" + api.Config.GetString("greet", "hello"));

            if (api.Game == null || !api.Game.Supported) { api.Log("Example: unsupported build"); return; }

            // Per-frame hook: postfix the engine frame method (runs on the game thread).
            MethodInfo frame = api.Game.GetMethod(GameTokens.Engine_FrameMethod) as MethodInfo;
            if (frame != null)
            {
                harmony = new Harmony("my.mod.example");
                harmony.Patch(frame, postfix: new HarmonyMethod(AccessTools.Method(typeof(ExampleMod), "FramePostfix")));
            }
        }

        public void Unload()
        {
            if (harmony != null) harmony.UnpatchAll("my.mod.example");
        }

        // Patch methods must be static. Runs on the GAME thread, once per frame.
        static void FramePostfix()
        {
            // static access to the instance:
            if (Instance == null || Instance.loggedOnce) return;
            Instance.loggedOnce = true;
            if (Instance.api.Game.IsInGame)
            {
                SlimDX.Vector3 p = Instance.api.Game.HeroPosition;
                Instance.api.Log("Example: hero at " + p.X + ", " + p.Y + ", " + p.Z);
            }
        }

        internal static ExampleMod Instance;
        public ExampleMod() { Instance = this; }
    }
}
