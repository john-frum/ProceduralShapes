using System.Collections.Generic;
using UnityEngine;

namespace ProceduralShapes
{
    // One choice of colours, read from a PROCEDURALSHAPES_PAINT node in Paint.cfg.
    // Only for games without Textures Unlimited, which has its own menu.
    public class Paint
    {
        public string Name = "", Title = "Plain Gray", Sides, Ends;

        static List<Paint> all;
        public static void Forget() => all = null;

        // The first is the plain look, which every part starts with.
        public static List<Paint> All
        {
            get
            {
                if (all != null) return all;
                all = new List<Paint> { new Paint() };
                foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("PROCEDURALSHAPES_PAINT"))
                {
                    var p = new Paint { Name = n.GetValue("name"), Sides = n.GetValue("sides"), Ends = n.GetValue("ends") };
                    if (string.IsNullOrEmpty(p.Name)) continue;
                    p.Title = n.GetValue("title") ?? p.Name;
                    all.Add(p);
                }
                return all;
            }
        }

        public static Paint Find(string name) => All.Find(p => p.Name == name) ?? All[0];

        public void Apply(Transform root)
        {
            Apply(root.Find("sides"), Sides);
            Apply(root.Find("ends"), Ends);
        }

        static void Apply(Transform surface, string path)
        {
            var renderer = surface == null ? null : surface.GetComponent<MeshRenderer>();
            if (renderer == null || renderer.sharedMaterial == null) return;
            Texture2D texture = string.IsNullOrEmpty(path) ? null : GameDatabase.Instance.GetTexture(path, false);
            Material material = renderer.material;             // this part's own copy
            material.mainTexture = texture;
            material.color = texture == null ? Plain : Color.white;
        }

        public static readonly Color Plain = new Color(0.75f, 0.75f, 0.75f);
    }
}
