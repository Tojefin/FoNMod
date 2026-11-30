// FoNModLoader — mod loader core for Force of Nature (.NET 3.5, x86).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace FoNModLoader
{
    public static class Logger
    {
        static string logPath;
        static readonly object gate = new object();

        public static void Init(string path) { logPath = path; }

        public static void Log(string msg)
        {
            try
            {
                lock (gate)
                {
                    using (StreamWriter w = new StreamWriter(logPath, true, new UTF8Encoding(false)))
                        w.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" +
                                    Process.GetCurrentProcess().Id + "] " + msg);
                }
            }
            catch { }
        }
    }

    public static class Bootstrapper
    {
        public const string Version = "1.0.0";
        public static string BaseDir;
        public static string ModsDir;
        public static Assembly GameAssembly;
        public static string GameExeSha256;
        public static GameAccess Game;

        static readonly List<IMod> loadedMods = new List<IMod>();

        // Assemblies that must never be re-loaded from the Mods folder (identity unification).
        static readonly string[] frameworkAsms = new string[]
        {
            "FoNModLoader", "0Harmony", "Mono.Cecil", "SlimDX",
        };

        // Called from the injected proxy inside the game exe, at the very start of Main().
        // Must never throw — the game has to boot even if the loader is broken.
        public static void Init()
        {
            try
            {
                BaseDir = AppDomain.CurrentDomain.BaseDirectory;
                ModsDir = Path.Combine(BaseDir, "Mods");
                Directory.CreateDirectory(ModsDir);
                Directory.CreateDirectory(Path.Combine(ModsDir, "config"));
                Logger.Init(Path.Combine(ModsDir, "loader.log"));

                GameAssembly = Assembly.GetEntryAssembly();
                string gameName = GameAssembly != null ? GameAssembly.GetName().Name : "unknown";
                string exePath = GameAssembly != null ? GameAssembly.Location : null;
                GameExeSha256 = (exePath != null && File.Exists(exePath)) ? Sha256File(exePath) : "n/a";

                Logger.Log("=== FoNModLoader v" + Version + " | game: " + gameName +
                           " | exe sha256: " + GameExeSha256 + " ===");

                // Unify assembly identity so mods loaded from Mods\ share the loader's types.
                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

                Game = new GameAccess(GameAssembly);

                // Built-in QoL: stop the game from minimizing its window on focus loss.
                CorePatches.Apply(Game);

                // String dump is a reverse-engineering aid; harmless if already up to date.
                Thread t = new Thread(new ThreadStart(StringDump.Run));
                t.IsBackground = true;
                t.Name = "FoNModLoader-StringDump";
                t.Start();

                LoadMods();
            }
            catch (Exception ex)
            {
                Logger.Log("Bootstrapper.Init FAILED: " + ex);
            }
        }

        static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                string name = new AssemblyName(args.Name).Name;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == name) return a;
                // fall back to a file next to the game exe
                foreach (string ext in new string[] { ".dll", ".exe" })
                {
                    string p = Path.Combine(BaseDir ?? AppDomain.CurrentDomain.BaseDirectory, name + ext);
                    if (File.Exists(p)) return Assembly.LoadFrom(p);
                }
            }
            catch { }
            return null;
        }

        static void LoadMods()
        {
            string[] dlls;
            try { dlls = Directory.GetFiles(ModsDir, "*.dll"); }
            catch (Exception ex) { Logger.Log("LoadMods: cannot enumerate Mods dir: " + ex.Message); return; }

            foreach (string dll in dlls)
            {
                string fn = Path.GetFileNameWithoutExtension(dll);
                bool skip = false;
                foreach (string f in frameworkAsms)
                    if (string.Equals(fn, f, StringComparison.OrdinalIgnoreCase)) { skip = true; break; }
                if (skip) continue;

                try { LoadOneMod(dll); }
                catch (Exception ex) { Logger.Log("Mod '" + fn + "' failed to load: " + ex); }
            }
            Logger.Log("Loaded " + loadedMods.Count + " mod(s).");
        }

        static void LoadOneMod(string dll)
        {
            Assembly asm = Assembly.LoadFrom(dll);
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; }

            foreach (Type t in types)
            {
                if (t == null || t.IsAbstract || t.IsInterface) continue;
                if (!typeof(IMod).IsAssignableFrom(t)) continue;
                ConstructorInfo ctor = t.GetConstructor(Type.EmptyTypes);
                if (ctor == null) { Logger.Log("Mod type " + t.Name + " has no parameterless ctor; skipped"); continue; }

                IMod mod = (IMod)ctor.Invoke(null);
                ModApi api = new ModApi();
                api.Game = Game;
                api.ModsDirectory = ModsDir;
                api.Config = new ModConfig(mod.Name, ModsDir);
                mod.Load(api);
                loadedMods.Add(mod);
                Logger.Log("Mod loaded: " + mod.Name + " v" + mod.Version);
            }
        }

        public static void Shutdown()
        {
            foreach (IMod m in loadedMods)
            {
                try { m.Unload(); } catch { }
            }
            loadedMods.Clear();
        }

        public static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
