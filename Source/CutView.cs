using System.Collections.Generic;
using UnityEngine;

namespace ProceduralShapes
{
    // Shows one cutting part and its copies while the cut panel is open, and lets the shape editor edit
    // it. It only exists in the editor and is no KSP part: no colliders, not in the craft.
    public class CutView : MonoBehaviour, IShapeOwner
    {
        public CutPart Cut;
        ModuleShapedTank main;
        string shown = "";
        Mesh mesh;
        Material material;

        public static CutView Create(ModuleShapedTank main, CutPart cut, Transform parent)
        {
            var go = new GameObject("PPS_cut");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<CutView>();
            view.main = main;
            view.Cut = cut;
            return view;
        }

        public ModuleShapedTank Main => main;
        public Shape Shape { get => Cut.Shape; set => Cut.Shape = value; }
        string saved;
        public string SavedShape { get => saved ?? (saved = Cut.Shape.Serialize()); set => saved = value; }
        public Transform ModelRoot => transform;
        public Vector3 ToWorld(V3 v) => transform.TransformPoint(ModuleShapedTank.U(v));
        public double MinLength => 0.02;
        public double MaxLength => 100;
        public double LengthLimit => 100;
        public double WidthLimit => double.MaxValue;               // technology limits what is built, not what is cut
        public void ShapeChanged() => main.CutsChanged();
        public void ResetShape()
        {
            Cut.Shape = new Shape(0.5, Cut.Shape.Length);
            saved = null;
            ShapeChanged();
        }
        public ModuleShapedTank Neighbour(int end, out int otherEnd) { otherEnd = 0; return null; }
        public System.Func<V3, V3> MapFrom(ModuleShapedTank other) => v => v;
        public string Summary()
        {
            int times = Cut.Placements().Count;
            return "Cutting part: takes " + (times == 1 ? "a hole" : times + " holes") + " out of the part, for looks only";
        }

        // Rebuilt when something about it changed.
        public void Refresh(bool selected)
        {
            transform.localPosition = ModuleShapedTank.U(Cut.Position);
            transform.localRotation = Rotation(Cut.Turn);
            Color color = !Cut.On ? new Color(0.7f, 0.7f, 0.7f, 0.12f) : selected ? new Color(1, 0.55f, 0.15f, 0.4f) : new Color(1, 0.75f, 0.35f, 0.2f);
            string now = Cut.Serialize();
            if (now != shown)
            {
                shown = now;
                saved = null;
                Build();
            }
            if (material == null) return;
            material.color = color;
            if (material.HasProperty("_TintColor")) material.SetColor("_TintColor", color);
            if (material.HasProperty("_Opacity")) material.SetFloat("_Opacity", color.a);
        }

        static Quaternion Rotation(M3 m) => Quaternion.LookRotation(ModuleShapedTank.U(m.z), ModuleShapedTank.U(m.y));

        void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                child.gameObject.SetActive(false);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }
            List<Placement> places = Cut.Placements();
            MeshData data = Cut.Mesh(places.Count);
            var v = data.Vertices.ConvertAll(ModuleShapedTank.U).ToArray();
            var fresh = new Mesh { name = "PPS_cut", vertices = v };
            fresh.normals = data.Normals.ConvertAll(ModuleShapedTank.U).ToArray();
            fresh.uv = new Vector2[v.Length];
            fresh.triangles = data.Triangles.ToArray();
            fresh.RecalculateBounds();
            if (mesh != null) Destroy(mesh);
            mesh = fresh;
            if (material == null) material = NewMaterial();
            if (material == null) return;                  // the outlines still show where it is

            // Placements are in the main part's coordinates, the children in this object's.
            M3 turn = Cut.Turn;
            foreach (Placement p in places)
            {
                var go = new GameObject("copy");
                go.layer = main.part.gameObject.layer;
                go.transform.SetParent(transform, false);
                M3 m = new M3(turn.Inverse(p.Turn.x), turn.Inverse(p.Turn.y), turn.Inverse(p.Turn.z));
                if (m.Mirrors)
                {
                    m = m * new M3(new V3(-1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
                    go.transform.localScale = new Vector3(-1, 1, 1);
                }
                go.transform.localRotation = Rotation(m);
                go.transform.localPosition = ModuleShapedTank.U(turn.Inverse(p.Move - Cut.Position));
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
        }

        static Material NewMaterial()
        {
            foreach (string name in new[] { "KSP/Alpha/Unlit Transparent", "KSP/Alpha/Translucent", "KSP/Particles/Alpha Blended", "Legacy Shaders/Transparent/Diffuse" })
            {
                Shader shader = Shader.Find(name);
                if (shader != null) return new Material(shader) { mainTexture = Texture2D.whiteTexture };
            }
            return null;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
