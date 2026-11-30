// StringDump — decrypts the game's .NET Reactor encrypted strings at runtime.
//
// The game's string decryptor (#=qKXj...=#.#=qDz2...(int) -> string) derives its key
// from a StackTrace inspection inside its cctor; it only produces correct strings when
// the first call comes from inside the game assembly. The game itself calls it very
// early in Main() (log path construction), so by the time our background thread runs
// (3 s after Init), all seeds are cached and calls from any context decrypt correctly.
//
// Method: scan IL of every method in the game assembly for the pattern
//   ldc.i4 <key> ; call <decryptorToken>
// then invoke the decryptor for each key and write Mods/strings_<AssemblyName>.json.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace FoNModLoader
{
    public static class StringDump
    {
        // Known decryptor coordinates per shipped obfuscated build (assembly name -> type/method).
        static readonly string[][] KnownDecryptors = new string[][]
        {
            new string[] { "ForceOfNatureDX11",
                "#=qKXjJehHtIxkzaHwbdi$HA9Tsmq8meuKHCBAOV7eRNyI=",
                "#=qDz2H7zS3DeTse80Jxxugwg==" },
            new string[] { "ForceOfNature",
                "#=q$df1PAhCAGSIVN9bfIrvPw7QvciCOgIqHpDDxO7nT9g=",
                "#=qVw8gsXBctx$gjK01y0M80g==" },
        };

        const int InitDelayMs = 3000;

        public static void Run()
        {
            try { RunCore(); }
            catch (Exception ex) { Logger.Log("StringDump FAILED: " + ex); }
        }

        static void RunCore()
        {
            Assembly game = Bootstrapper.GameAssembly;
            if (game == null) { Logger.Log("StringDump: no entry assembly"); return; }

            string outFile = Path.Combine(Bootstrapper.ModsDir, "strings_" + game.GetName().Name + ".json");
            if (File.Exists(outFile))
            {
                try
                {
                    string head = ReadHead(outFile, 400);
                    if (head.Contains("\"exe_sha256\": \"" + Bootstrapper.GameExeSha256 + "\""))
                    {
                        Logger.Log("StringDump: up-to-date for this exe, skipping");
                        return;
                    }
                }
                catch { }
            }

            MethodInfo decMethod = FindDecryptor(game);
            if (decMethod == null) { Logger.Log("StringDump: decryptor method not found"); return; }

            SortedDictionary<int, bool> keys = ScanKeys(game, decMethod.MetadataToken);
            Logger.Log("StringDump: found " + keys.Count + " string keys; waiting " +
                       InitDelayMs + " ms for the game to initialize its decryptor...");
            Thread.Sleep(InitDelayMs);

            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"exe\": \"").Append(JsonEscape(game.GetName().Name)).Append("\",\n");
            sb.Append("  \"exe_sha256\": \"").Append(Bootstrapper.GameExeSha256).Append("\",\n");
            sb.Append("  \"strings\": {\n");

            int ok = 0, rejected = 0, failed = 0;
            bool firstWritten = false;
            foreach (KeyValuePair<int, bool> kv in keys)
            {
                string s;
                try { s = (string)decMethod.Invoke(null, new object[] { kv.Key }); }
                catch { failed++; continue; }
                if (s == null || !LooksLikeText(s)) { rejected++; continue; }

                if (firstWritten) sb.Append(",\n");
                sb.Append("    \"").Append(kv.Key).Append("\": \"").Append(JsonEscape(s)).Append("\"");
                firstWritten = true;
                ok++;
            }
            sb.Append("\n  }\n}\n");

            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
            Logger.Log("StringDump: done. decrypted=" + ok + " rejected=" + rejected +
                       " failed=" + failed + " -> " + outFile);
        }

        static string ReadHead(string path, int maxChars)
        {
            using (StreamReader r = new StreamReader(path, Encoding.UTF8))
            {
                char[] buf = new char[maxChars];
                int n = r.Read(buf, 0, maxChars);
                return new string(buf, 0, Math.Max(0, n));
            }
        }

        static MethodInfo FindDecryptor(Assembly game)
        {
            string asmName = game.GetName().Name;

            // 1) exact known coordinates for this build
            foreach (string[] known in KnownDecryptors)
            {
                if (!string.Equals(known[0], asmName, StringComparison.OrdinalIgnoreCase)) continue;
                Type t = game.GetType(known[1], false);
                if (t == null) continue;
                MethodInfo m = t.GetMethod(known[2],
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(int) }, null);
                if (m != null && m.ReturnType == typeof(string)) return m;
            }

            // 2) any other known pair (in case the exe was renamed)
            foreach (string[] known in KnownDecryptors)
            {
                Type t = game.GetType(known[1], false);
                if (t == null) continue;
                MethodInfo m = t.GetMethod(known[2],
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(int) }, null);
                if (m != null && m.ReturnType == typeof(string)) return m;
            }

            // 3) heuristic fallback: internal static class with static string M(int)
            foreach (Type cand in SafeGetTypes(game))
            {
                if (cand == null || !cand.IsAbstract || !cand.IsSealed) continue;
                MethodInfo m = FindDecMethodIn(cand);
                if (m != null) return m;
            }
            return null;
        }

        static MethodInfo FindDecMethodIn(Type t)
        {
            MethodInfo[] methods;
            try { methods = t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
            catch { return null; }
            foreach (MethodInfo m in methods)
            {
                ParameterInfo[] ps = m.GetParameters();
                if (m.ReturnType == typeof(string) && ps.Length == 1 && ps[0].ParameterType == typeof(int))
                    return m;
            }
            return null;
        }

        static SortedDictionary<int, bool> ScanKeys(Assembly game, int decToken)
        {
            SortedDictionary<int, bool> keys = new SortedDictionary<int, bool>();
            foreach (Type t in SafeGetTypes(game))
            {
                if (t == null) continue;
                MethodBase[] members;
                try
                {
                    List<MethodBase> list = new List<MethodBase>(
                        t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public |
                                     BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                    list.AddRange(t.GetConstructors(BindingFlags.Static | BindingFlags.Instance |
                                                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
                    members = list.ToArray();
                }
                catch { continue; }

                foreach (MethodBase m in members)
                {
                    byte[] il;
                    try
                    {
                        MethodBody body = m.GetMethodBody();
                        if (body == null) continue;
                        il = body.GetILAsByteArray();
                    }
                    catch { continue; }
                    if (il == null) continue;

                    // ldc.i4 <int32> (0x20) ; call <token> (0x28)
                    for (int i = 0; i + 10 <= il.Length; i++)
                    {
                        if (il[i] == 0x20 && il[i + 5] == 0x28)
                        {
                            int token = BitConverter.ToInt32(il, i + 6);
                            if (token == decToken)
                                keys[BitConverter.ToInt32(il, i + 1)] = true;
                        }
                    }
                }
            }
            return keys;
        }

        static Type[] SafeGetTypes(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return ex.Types; }
        }

        static bool LooksLikeText(string s)
        {
            if (s.Length == 0) return false;
            int good = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\t' || c == '\n' || c == '\r' || (c >= ' ' && c != (char)0x7F)) good++;
            }
            return good * 10 >= s.Length * 9; // >=90% printable
        }

        static string JsonEscape(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
