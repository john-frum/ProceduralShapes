using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ProceduralShapes
{
    // Editor preferences and shortcuts. Kept in PluginData, which builds never overwrite.
    public static class Settings
    {
        public static bool Compact, ShowAll, Gimbal, OpenOnRightClick = true, CareerLimits = true;
        public static readonly HashSet<string> Folded = new HashSet<string>();     // closed sections of the panel
        public static float Opacity = 50;                // of the nodes and handles, in percent

        public static float MatchDistance = 0.25f;       // how far "match by closest position" moves a point, in metres
        public const float MaxMatchDistance = 50;

        public static float Scale = 0.85f;               // of the panels
        public const float MinScale = 0.6f, MaxScale = 1.5f;

        static readonly string[,] Defaults =
        {
            { "open", "P" },              // open for the part under the mouse, or close
            { "tab", "Y" },
            { "gimbal", "G" },
            { "showAll", "N" },
            { "hideHandles", "H" },
            { "symmetry", "M" },
            { "linkEnds", "O" },
            { "switchEnd", "I" },
            { "previousPoint", "LeftBracket" },
            { "nextPoint", "RightBracket" },
            { "selectAll", "Backslash" },
            { "fewerPoints", "Minus" },
            { "morePoints", "Equals" },
            { "copyX", "Comma" },
            { "copyZ", "Period" },
            { "copyRadial", "Slash" },
            { "matchSize", "Semicolon" },
            { "matchCurvature", "Quote" },
            { "cutPanel", "J" },
            { "lockRotation", "U" },
        };

        static readonly Dictionary<string, KeyCode> keys = new Dictionary<string, KeyCode>();
        static bool loaded;

        public static string ModFolder => KSPUtil.ApplicationRootPath + "GameData/ProceduralShapes";
        static string Folder => ModFolder + "/PluginData";
        static string FilePath => Folder + "/settings.cfg";

        public static KeyCode Key(string action)
        {
            KeyCode k;
            return keys.TryGetValue(action, out k) ? k : KeyCode.None;
        }

        // For tooltips: " [G]".
        public static string Hint(string action)
        {
            KeyCode k = Key(action);
            if (k == KeyCode.None) return "";
            string name = k.ToString();
            string[,] symbols = { { "LeftBracket", "[" }, { "RightBracket", "]" }, { "Backslash", "\\" }, { "Minus", "-" },
                                  { "Equals", "=" }, { "Comma", "," }, { "Period", "." }, { "Slash", "/" }, { "Semicolon", ";" }, { "Quote", "'" } };
            for (int i = 0; i < symbols.GetLength(0); i++)
                if (symbols[i, 0] == name) name = symbols[i, 1];
            return " [" + name + "]";
        }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            for (int i = 0; i < Defaults.GetLength(0); i++) keys[Defaults[i, 0]] = Parse(Defaults[i, 1], KeyCode.None);
            try
            {
                ConfigNode root = File.Exists(FilePath) ? ConfigNode.Load(FilePath) : null;
                ConfigNode n = root == null ? null : root.GetNode("SETTINGS");
                // The whole panel does not fit on a small screen.
                if ((n == null || n.GetValue("folded") == null) && UnityEngine.Screen.height < 1200) Folded.Add("values");
                if (n == null) { Save(); return; }
                Compact = n.GetValue("compact") == "True";
                ShowAll = n.GetValue("showAll") == "True";
                Gimbal = n.GetValue("gimbal") == "True";
                OpenOnRightClick = n.GetValue("openOnRightClick") != "False";
                CareerLimits = n.GetValue("careerLimits") != "False";
                Folded.UnionWith((n.GetValue("folded") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
                float opacity;
                if (float.TryParse(n.GetValue("opacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out opacity)
                    && opacity >= 0 && opacity <= 100) Opacity = opacity;
                float scale;
                if (float.TryParse(n.GetValue("uiScale"), NumberStyles.Float, CultureInfo.InvariantCulture, out scale)
                    && scale >= MinScale && scale <= MaxScale) Scale = scale;
                float distance;
                if (float.TryParse(n.GetValue("matchDistance"), NumberStyles.Float, CultureInfo.InvariantCulture, out distance)
                    && distance >= 0 && distance <= MaxMatchDistance) MatchDistance = distance;
                ConfigNode k = n.GetNode("KEYS");
                if (k == null) return;
                for (int i = 0; i < Defaults.GetLength(0); i++)
                {
                    string value = k.GetValue(Defaults[i, 0]);
                    if (value != null) keys[Defaults[i, 0]] = Parse(value, keys[Defaults[i, 0]]);
                }
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        static KeyCode Parse(string name, KeyCode fallback)
        {
            try { return (KeyCode)Enum.Parse(typeof(KeyCode), name.Trim(), true); }
            catch (ArgumentException) { return fallback; }
        }

        public static void Save()
        {
            try
            {
                var root = new ConfigNode();
                ConfigNode n = root.AddNode("SETTINGS");
                n.AddValue("compact", Compact.ToString());
                n.AddValue("showAll", ShowAll.ToString());
                n.AddValue("gimbal", Gimbal.ToString());
                n.AddValue("openOnRightClick", OpenOnRightClick.ToString());
                n.AddValue("careerLimits", CareerLimits.ToString());
                n.AddValue("folded", string.Join(",", new List<string>(Folded).ToArray()));
                n.AddValue("opacity", Opacity.ToString(CultureInfo.InvariantCulture));
                n.AddValue("uiScale", Scale.ToString("0.##", CultureInfo.InvariantCulture));
                n.AddValue("matchDistance", MatchDistance.ToString("0.###", CultureInfo.InvariantCulture));
                ConfigNode k = n.AddNode("KEYS");
                for (int i = 0; i < Defaults.GetLength(0); i++) k.AddValue(Defaults[i, 0], Key(Defaults[i, 0]).ToString());
                Directory.CreateDirectory(Folder);
                root.Save(FilePath);
            }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
