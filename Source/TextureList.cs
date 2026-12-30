using System.Collections.Generic;

namespace ProceduralShapes
{
    public static class TextureList
    {
        // Called by ModuleManager after patching, before parts are built: offer on our parts
        // every texture set that Procedural Parts tanks offer, including ones added by other mods.
        public static void ModuleManagerPostLoad()
        {
            FuelType.Forget();
            Paint.Forget();
            var known = new HashSet<string>();
            foreach (var c in GameDatabase.Instance.GetConfigs("KSP_TEXTURE_SET")) known.Add(c.config.GetValue("name"));
            var names = new Dictionary<string, List<string>> { { "sides", new List<string>() }, { "ends", new List<string>() } };
            var current = new Dictionary<string, string>();

            var parts = GameDatabase.Instance.GetConfigs("PART");
            foreach (var p in parts)
            {
                if (!HasModule(p.config, "ProceduralPart")) continue;
                foreach (ConfigNode m in p.config.GetNodes("MODULE"))
                {
                    string target = m.GetValue("transformName");
                    if (m.GetValue("name") != "KSPTextureSwitch" || target == null || !names.ContainsKey(target)) continue;
                    foreach (string set in m.GetValues("textureSet"))
                        if (known.Contains(set) && !names[target].Contains(set)) names[target].Add(set);
                    if (!current.ContainsKey(target) && known.Contains(m.GetValue("currentTextureSet")))
                        current[target] = m.GetValue("currentTextureSet");
                }
            }

            foreach (var p in parts)
            {
                string partName = p.config.GetValue("name");
                if (partName == null || !partName.StartsWith("PPS")) continue;
                foreach (ConfigNode m in p.config.GetNodes("MODULE"))
                {
                    string target = m.GetValue("transformName");
                    if (m.GetValue("name") != "KSPTextureSwitch" || target == null || !names.ContainsKey(target)) continue;
                    // Our plain set stays only as a fallback for games without Procedural Parts.
                    if (names[target].Count == 0) continue;
                    m.RemoveValues("textureSet");
                    foreach (string set in names[target]) m.AddValue("textureSet", set);
                    m.SetValue("currentTextureSet", current.ContainsKey(target) ? current[target] : names[target][0], true);
                }
            }
        }

        static bool HasModule(ConfigNode part, string name)
        {
            foreach (ConfigNode m in part.GetNodes("MODULE"))
                if (m.GetValue("name") == name) return true;
            return false;
        }
    }
}
