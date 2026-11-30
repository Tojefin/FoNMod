// ModApi — the surface exposed to mods.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FoNModLoader
{
    public interface IMod
    {
        string Name { get; }
        string Version { get; }
        void Load(ModApi api);
        void Unload();
    }

    public sealed class ModApi
    {
        public GameAccess Game { get; internal set; }
        public ModConfig Config { get; internal set; }
        public string ModsDirectory { get; internal set; }

        public void Log(string msg) { Logger.Log(msg); }
    }

    // Minimal INI config: [section] key=value. Backing file: Mods\config\<name>.ini
    public sealed class ModConfig
    {
        readonly string path;
        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public ModConfig(string name, string modsDir)
        {
            path = Path.Combine(Path.Combine(modsDir, "config"), name + ".ini");
            Load();
        }

        void Load()
        {
            try
            {
                if (!File.Exists(path)) return;
                string section = "";
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                    if (line[0] == '[' && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim(); continue; }
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    values[section.Length == 0 ? k : section + "." + k] = v;
                }
            }
            catch (Exception ex) { Logger.Log("ModConfig load failed (" + path + "): " + ex.Message); }
        }

        public string GetString(string key, string def)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : def;
        }

        public float GetFloat(string key, float def)
        {
            string v;
            if (values.TryGetValue(key, out v))
            {
                float f;
                if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) return f;
            }
            return def;
        }

        public int GetInt(string key, int def)
        {
            string v;
            if (values.TryGetValue(key, out v))
            {
                int i;
                if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return i;
            }
            return def;
        }

        public bool GetBool(string key, bool def)
        {
            string v;
            if (values.TryGetValue(key, out v))
            {
                v = v.Trim().ToLowerInvariant();
                if (v == "1" || v == "true" || v == "yes" || v == "on") return true;
                if (v == "0" || v == "false" || v == "no" || v == "off") return false;
            }
            return def;
        }

        // Writes a default config file if none exists yet (so users can discover options).
        public void WriteDefaultsIfMissing(IEnumerable<KeyValuePair<string, string>> defaults)
        {
            try
            {
                if (File.Exists(path)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in defaults)
                    sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Logger.Log("WriteDefaults failed: " + ex.Message); }
        }
    }
}
