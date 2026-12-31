using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ProceduralShapes
{
    public class ModuleShapedTank : PartModule, IShapeOwner, IPartCostModifier, IPartMassModifier
    {
        [KSPField(isPersistant = true)] public string shapeData = "";
        [KSPField(isPersistant = true)] public string cutData = "";      // the cutting parts
        [KSPField(isPersistant = true, guiName = "Paint"), UI_ChooseOption(scene = UI_Scene.Editor)]
        public string paint = "";                                        // see Paint; empty is plain
        [KSPField] public float defaultDiameter = 1.25f;
        [KSPField] public float defaultLength = 2f;
        [KSPField] public float minLength = 0.1f;
        [KSPField] public float maxLength = 50f;
        [KSPField] public bool isDecoupler = false;
        [KSPField] public float baseEjectionForce = 250f;     // kN at 1.25 m
        [KSPField] public float dryMassPerM2 = 0.008f;        // t/m^2, only without RealFuels
        [KSPField] public float costPerM3 = 100f;             // only without RealFuels
        // For parts that never hold fuel. Mass by volume instead of by area, and a hole weighs something too.
        [KSPField] public float dryMassPerM3 = 0f;            // t/m^3 of material, 0 for mass by area
        [KSPField] public float holeMassPerM3 = 0f;           // t/m^3 of the hole of a hollow part
        [KSPField] public bool toolByShape = false;           // see ToolingSize; false is by the widest measure
        [KSPField(guiActiveEditor = false, guiName = "Tooled as")] public string tooledAs = "";
        [KSPField(guiActiveEditor = true, guiName = "Volume", guiUnits = " m3", guiFormat = "F3")]
        public float volume;

        public Shape Shape { get; set; }
        MeshData data;
        Solid body;                       // data, prepared for cutting. Made when needed
        // What is seen is the plain mesh, or the cut one if there are cutting parts. Everything physical
        // (drag, colliders, volume, mass) uses the plain one.
        Mesh plainSides, plainEnds, cutSides, cutEnds, aero;
        List<CutPart> cuts = new List<CutPart>();
        string cutsRead = "";
        bool cutPending;                  // the cut mesh is behind; see Recut
        float nextCut;
        string lastToolingType;

        // Parent of the generated mesh. Created if KSP did not provide one.
        public Transform ModelRoot
        {
            get
            {
                Transform model = part.transform.Find("model");
                if (model != null) return model;
                var go = new GameObject("model");
                go.transform.SetParent(part.transform, false);
                go.layer = part.gameObject.layer;
                return go.transform;
            }
        }

        ModuleShapedFuel fuel;
        ModuleShapedFuel Fuel => fuel != null ? fuel : fuel = part.FindModuleImplementing<ModuleShapedFuel>();
        bool UsesRealFuels => part.Modules.Contains("ModuleFuelTanks");

        public override void OnLoad(ConfigNode node)
        {
            base.OnLoad(node);
            // Prefab compile: build a default mesh for the icon and drag cube.
            if (HighLogic.LoadedScene == GameScenes.LOADING) Rebuild(false);
        }

        public ModuleShapedTank Main => this;
        public string SavedShape { get => shapeData; set => shapeData = value; }
        public double MinLength => minLength;
        public double MaxLength => maxLength;
        public double WidthLimit => CareerLimits.Diameter;

        // The cutting parts. After changing them, call CutsChanged.
        public List<CutPart> Cuts
        {
            get
            {
                if (cutsRead != cutData) { cuts = CutPart.ParseAll(cutData); cutsRead = cutData; CutsVersion++; }
                return cuts;
            }
        }

        public int CutsVersion { get; private set; }        // goes up with every change

        // Shape and cutting parts in one string, for undo.
        public string State
        {
            get => string.IsNullOrEmpty(cutData) ? shapeData : shapeData + "\n" + cutData;
            set
            {
                string[] both = value.Split('\n');
                shapeData = both[0];
                cutData = both.Length > 1 ? both[1] : "";
                Shape s;
                if (Shape.TryParse(shapeData, out s)) Shape = s;
            }
        }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            Rebuild(false);
            StartPaint();
            if (HighLogic.LoadedSceneIsEditor) ShapeEditor.Register(this);
            ApplyDecoupler();
        }

        public override void OnStartFinished(StartState state)
        {
            base.OnStartFinished(state);
            // In flight the saved resources and drag cube must stay as they are.
            if (HighLogic.LoadedSceneIsEditor) { SendVolume(); UpdateDrag(); }
            UpdateTooling();
            RepairPaint();
        }

        // ---- colours without Textures Unlimited ----

        void StartPaint()
        {
            bool ours = !part.Modules.Contains("KSPTextureSwitch");
            Fields["paint"].guiActiveEditor = ours;
            if (!ours) return;
            ApplyPaint();
            var options = Fields["paint"].uiControlEditor as UI_ChooseOption;
            if (!HighLogic.LoadedSceneIsEditor || options == null) return;
            options.options = Paint.All.ConvertAll(p => p.Name).ToArray();
            options.display = Paint.All.ConvertAll(p => p.Title).ToArray();
            options.onFieldChanged = OnPaintChanged;
        }

        void ApplyPaint() => Paint.Find(paint).Apply(ModelRoot.Find("PPS_root"));

        void OnPaintChanged(BaseField field, object before)
        {
            ApplyPaint();
            foreach (Part p in part.symmetryCounterparts)
            {
                var other = p == null ? null : p.FindModuleImplementing<ModuleShapedTank>();
                if (other == null) continue;
                other.paint = paint;
                other.ApplyPaint();
            }
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
        }

        // Craft saved with the retired "Shaped" texture set get the part's default set instead,
        // keeping their colours. Textures Unlimited is reached by reflection (optional dependency).
        void RepairPaint()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var prefab = new List<PartModule>();
            foreach (PartModule pm in part.partInfo.partPrefab.Modules)
                if (pm.moduleName == "KSPTextureSwitch") prefab.Add(pm);
            int index = -1;
            foreach (PartModule pm in part.Modules)
            {
                if (pm.moduleName != "KSPTextureSwitch") continue;
                if (++index >= prefab.Count) break;
                var saved = pm.Fields["currentTextureSet"].GetValue(pm) as string;
                var standard = prefab[index].Fields["currentTextureSet"].GetValue(prefab[index]) as string;
                if (saved != "ShapedTanksPaint" || standard == saved || string.IsNullOrEmpty(standard)) continue;
                try
                {
                    pm.Fields["currentTextureSet"].SetValue(standard, pm);
                    pm.GetType().GetField("textureSets", any).SetValue(pm, null);
                    pm.GetType().GetMethod("initialize", any).Invoke(pm, null);
                }
                catch (System.Exception e) { Debug.LogException(e); }
            }
        }

        // Longest this part may get, with the technology researched so far.
        public double LengthLimit => System.Math.Max(minLength, System.Math.Min(maxLength, CareerLimits.Length));

        // One line for the editor window: size, mass and price as they are now.
        public string Summary()
        {
            if (data == null) return "";
            float prefab = part.partInfo.partPrefab.mass, dry = prefab + part.GetModuleMass(prefab), full = dry + part.GetResourceMass();
            float cost = part.partInfo.cost + part.GetModuleCosts(part.partInfo.cost);
            return data.Volume.ToString("0.00") + " m\u00B3   " + dry.ToString("0.000") + " t"
                + (full > dry + 0.0005f ? " empty, " + full.ToString("0.00") + " t full" : "")
                + "   " + cost.ToString("0") + " funds";
        }

        [KSPEvent(guiActiveEditor = true, guiName = "Edit shape")]
        public void EditShape() => ShapeEditor.Open(this);

        void OnDestroy()
        {
            ShapeEditor.Unregister(this);
            foreach (Mesh m in new[] { plainSides, plainEnds, cutSides, cutEnds, aero }) if (m != null) Destroy(m);
        }

        void Update()
        {
            // RealFuels has no callback for a tank type change, so watch for it.
            if (HighLogic.LoadedSceneIsEditor && ToolingTypeFromTank() != lastToolingType) UpdateTooling();
            if (cutPending && Time.realtimeSinceStartup >= nextCut) Recut();
        }

        // Called by the editor after any change.
        public void ShapeChanged()
        {
            // Found first: this part may move when its bottom end does, before its counterparts have.
            List<Link> links = Links();
            Apply(true);
            foreach (Link link in links) link.CopyShape(true);
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
        }

        // Called by the editor after any change to the cutting parts. Only the look changes, so the
        // game and other mods are not told until the change is finished.
        public void CutsChanged()
        {
            cutsRead = cutData = CutPart.SerializeAll(cuts);
            CutsVersion++;
            Recut();
            foreach (Link link in Links())
            {
                link.CopyCuts();
                link.To.Recut();
            }
        }

        // ---- KSP symmetry ----

        // How a symmetry counterpart gets its shape: from which part, and mirrored or not.
        class Link
        {
            public ModuleShapedTank From, To;
            public bool Mirrored;
            public M3 Map;                // directions in From to those in To

            public void CopyShape(bool moveParts)
            {
                To.Shape = Mirrored ? From.Shape.Transformed(Map.Apply) : From.Shape.Copy();
                CopyCuts();
                To.Apply(moveParts);
            }

            public void CopyCuts()
            {
                if (!Mirrored || From.cutData.Length == 0) { To.cutData = From.cutData; return; }
                var list = new List<CutPart>();
                foreach (CutPart c in From.Cuts) list.AddRange(c.Transformed(Map.Apply));
                To.cutData = CutPart.SerializeAll(list);
            }
        }

        // The way from this part to each of its counterparts. In a group of parts placed with symmetry, a pair
        // inside the group has counterparts in the other group too. Only two parts that really sit
        // opposite each other are linked, and the shape goes on from there to the others.
        List<Link> Links()
        {
            var links = new List<Link>();
            var known = new List<ModuleShapedTank> { this };
            var rest = new List<ModuleShapedTank>();
            foreach (Part p in part.symmetryCounterparts)
            {
                var other = p == null ? null : p.FindModuleImplementing<ModuleShapedTank>();
                if (other != null && other != this && !rest.Contains(other)) rest.Add(other);
            }
            while (rest.Count > 0)
            {
                Link best = null;
                float nearest = float.MaxValue;
                foreach (ModuleShapedTank from in known)
                    foreach (ModuleShapedTank to in rest)
                    {
                        float off;
                        Link link = Connect(from, to, out off);
                        if (off < nearest - 1e-3f) { nearest = off; best = link; }
                    }
                links.Add(best);
                known.Add(best.To);
                rest.Remove(best.To);
            }
            return links;
        }

        // off: how far the second part is from where the symmetry would put the first one.
        static Link Connect(ModuleShapedTank from, ModuleShapedTank to, out float off)
        {
            var link = new Link { From = from, To = to };
            // The symmetry was applied to these two, or to parts they are attached to.
            Part a = from.part, b = to.part;
            while (a.parent != null && b.parent != null && a.parent != b.parent && a.parent.symmetryCounterparts.Contains(b.parent))
            {
                a = a.parent;
                b = b.parent;
            }
            link.Mirrored = a.symMethod == SymmetryMethod.Mirror || b.symMethod == SymmetryMethod.Mirror;
            Vector3 start = from.part.transform.position, end = to.part.transform.position;
            if (!link.Mirrored)
            {
                off = (a.transform.InverseTransformPoint(start) - b.transform.InverseTransformPoint(end)).magnitude;
                return link;
            }
            // Mirrored parts sit on opposite sides of the plane, so their offset is its normal.
            Vector3 middle = (a.transform.position + b.transform.position) * 0.5f, normal = b.transform.position - a.transform.position;
            normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.right;
            off = (middle + Vector3.Reflect(start - middle, normal) - end).magnitude;
            System.Func<Vector3, V3> map = v =>
            {
                Vector3 local = to.ModelRoot.InverseTransformDirection(Vector3.Reflect(from.ModelRoot.TransformDirection(v), normal));
                return new V3(Whole(local.x), Whole(local.y), Whole(local.z));
            };
            link.Map = new M3(map(Vector3.right), map(Vector3.up), map(Vector3.forward));
            return link;
        }

        // Parts are nearly always turned by quarter turns to each other. Keeps rounding errors out of the shape.
        static double Whole(float v) => System.Math.Abs(v - System.Math.Round(v)) < 1e-3 ? System.Math.Round(v) : v;

        // After KSP placed a part, with everything attached to it: its counterparts are fresh copies and
        // still have to be mirrored. KSP has put them in place already, so they are not moved along.
        public static void SyncPlaced(Part top)
        {
            var parts = new List<Part> { top };
            for (int i = 0; i < parts.Count; i++) foreach (Part child in parts[i].children) if (child != null) parts.Add(child);
            var done = new HashSet<ModuleShapedTank>();
            var copies = new List<KeyValuePair<Part, Part>>();
            foreach (Part p in parts)
            {
                var module = p.FindModuleImplementing<ModuleShapedTank>();
                if (module == null || module.Shape == null || !done.Add(module)) continue;
                foreach (Link link in module.Links())
                {
                    if (!done.Add(link.To)) continue;
                    link.CopyShape(false);
                    copies.Add(new KeyValuePair<Part, Part>(link.From.part, link.To.part));
                }
            }
            // Where a joint is closed on the original, close it on the copy as well.
            foreach (var pair in copies)
            {
                Vector3 original, gap;
                if (!Gap(pair.Key, out original) || !Gap(pair.Value, out gap)) continue;
                if (original.magnitude > 0.001f || gap.magnitude < 0.005f) continue;
                pair.Value.transform.position += gap;
                pair.Value.attPos0 = pair.Value.transform.localPosition;
            }
        }

        // From a part's node to the node of the parent it is stacked on.
        static bool Gap(Part p, out Vector3 gap)
        {
            gap = Vector3.zero;
            if (p.parent == null) return false;
            AttachNode mine = p.FindAttachNodeByPart(p.parent), theirs = p.parent.FindAttachNodeByPart(p);
            if (mine == null || theirs == null || mine == p.srfAttachNode || theirs == p.parent.srfAttachNode) return false;
            gap = p.parent.transform.TransformPoint(theirs.position) - p.transform.TransformPoint(mine.position);
            return true;
        }

        // The procedural part stacked on one of our ends, and which of its ends faces us.
        public ModuleShapedTank Neighbour(int end, out int otherEnd)
        {
            otherEnd = 0;
            AttachNode node = part.FindAttachNode(end == 1 ? "top" : "bottom");
            Part other = node == null ? null : node.attachedPart;
            if (other == null) return null;
            var module = other.FindModuleImplementing<ModuleShapedTank>();
            AttachNode back = other.FindAttachNodeByPart(part);
            if (module == null || module.Shape == null || back == null) return null;
            if (back.id != "top" && back.id != "bottom") return null;
            otherEnd = back.id == "top" ? 1 : 0;
            return module;
        }

        // Converts another part's shape coordinates into ours.
        public System.Func<V3, V3> MapFrom(ModuleShapedTank other) => v =>
        {
            Vector3 local = ModelRoot.InverseTransformPoint(other.ModelRoot.TransformPoint(U(v)));
            return new V3(local.x, local.y, local.z);
        };

        public void ResetShape()
        {
            Shape = new Shape(defaultDiameter, defaultLength);
            if (Shape.Length > LengthLimit) Shape.Length = LengthLimit;
            ShapeChanged();
        }

        void Apply(bool moveParts)
        {
            shapeData = Shape.Serialize();
            Rebuild(moveParts);
            SendVolume();
            ApplyDecoupler();
            UpdateTooling();
            UpdateDrag();
        }

        void Rebuild(bool moveParts)
        {
            Shape parsed;
            Shape = Shape.TryParse(shapeData, out parsed) ? parsed : new Shape(defaultDiameter, defaultLength);
            data = MeshData.Build(Shape);
            body = null;
            volume = (float)data.Volume;

            Transform model = ModelRoot;
            // The surface object is kept between rebuilds so that its material
            // (and therefore the recolouring) survives; only the mesh is replaced.
            Transform root = model.Find("PPS_root");
            if (root == null) root = NewChild("PPS_root", model).transform;

            // The config's placeholder stock model is removed, not just hidden: FAR voxelizes every
            // object under the model, visible or not. Borrow its shader first, in case we need it.
            Shader shader = FindShader(model);
            for (int i = model.childCount - 1; i >= 0; i--)
            {
                Transform child = model.GetChild(i);
                if (child != root) Discard(child);
            }

            var v = new Vector3[data.Vertices.Count];
            var normals = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = U(data.Vertices[i]);
                normals[i] = U(data.Normals[i]);
                uv[i] = new Vector2((float)data.U[i], (float)data.V[i]);
            }
            // Same names as Procedural Parts, so that its texture sets fit.
            var triangles = data.Triangles.ToArray();
            int split = data.SideIndexCount;
            var sides = new int[split];
            var ends = new int[triangles.Length - split];
            System.Array.Copy(triangles, sides, split);
            System.Array.Copy(triangles, split, ends, 0, ends.Length);
            Replace(ref plainSides, NewMesh("sides", v, normals, uv, sides));
            Replace(ref plainEnds, NewMesh("ends", v, normals, uv, ends));
            Surface(root, shader, "sides");
            Surface(root, shader, "ends");
            // Ferram Aerospace Research is pointed at this copy (see FAR.cfg), so that holes stay cosmetic there too.
            if (part.Modules.Contains("GeometryPartModule"))
            {
                Transform t = root.Find("PPS_aero");
                if (t == null)
                {
                    t = NewChild("PPS_aero", root).transform;
                    t.gameObject.AddComponent<MeshFilter>();
                }
                Replace(ref aero, NewMesh("aero", v, normals, uv, triangles));
                t.GetComponent<MeshFilter>().sharedMesh = aero;
            }
            Recut();

            BuildColliders(root);
            UpdateNodes(moveParts);
        }

        // Shows the part with its holes, or plain if it has none. Many holes take a while, and this is
        // called on every step of a drag, so then the look follows a little later (see Update).
        void Recut()
        {
            cutPending = false;
            bool any = Cuts.Exists(c => c.On);
            if (any && HighLogic.LoadedSceneIsEditor && cutSides != null && Time.realtimeSinceStartup < nextCut) { cutPending = true; return; }
            MeshCut cut = null;
            if (any)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try { cut = CutPart.Cut(data, ref body, Cuts); }
                catch (System.Exception e) { Debug.LogException(e); }     // the plain part is better than none
                float took = (float)watch.Elapsed.TotalSeconds;
                nextCut = Time.realtimeSinceStartup + (took > 0.02f ? took * 3 : 0);
            }
            if (cut == null)
            {
                Show(plainSides, plainEnds);
                Replace(ref cutSides, null);
                Replace(ref cutEnds, null);
                return;
            }
            var v = cut.Vertices.ConvertAll(U).ToArray();
            var normals = cut.Normals.ConvertAll(U).ToArray();
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) uv[i] = new Vector2((float)cut.U[i], (float)cut.V[i]);
            Mesh sides = NewMesh("sides", v, normals, uv, cut.Sides.ToArray()), ends = NewMesh("ends", v, normals, uv, cut.Ends.ToArray());
            Show(sides, ends);
            Replace(ref cutSides, sides);
            Replace(ref cutEnds, ends);
        }

        void Show(Mesh sides, Mesh ends)
        {
            Transform root = ModelRoot.Find("PPS_root");
            root.Find("sides").GetComponent<MeshFilter>().sharedMesh = sides;
            root.Find("ends").GetComponent<MeshFilter>().sharedMesh = ends;
        }

        static void Replace(ref Mesh slot, Mesh mesh)
        {
            if (slot != null) Destroy(slot);
            slot = mesh;
        }

        static Mesh NewMesh(string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, int[] triangles)
        {
            var mesh = new Mesh { name = name };
            if (vertices.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        void Surface(Transform root, Shader shader, string name)
        {
            if (root.Find(name) != null) return;
            Transform surface = NewChild(name, root).transform;
            surface.gameObject.AddComponent<MeshFilter>();
            var renderer = surface.gameObject.AddComponent<MeshRenderer>();
            if (shader != null)
                renderer.material = new Material(shader) { color = Paint.Plain };
            else
                Debug.LogWarning("[ProceduralShapes] No shader found for " + part.name);
        }

        // Destroy only happens at the end of the frame, so also take the object out of the part now.
        void Discard(Transform child)
        {
            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            Destroy(child.gameObject);
        }

        // Shader.Find can return null early in loading, so try fallbacks.
        static Shader FindShader(Transform model)
        {
            foreach (string name in new[] { "KSP/Diffuse", "KSP/Specular", "Standard" })
            {
                Shader shader = Shader.Find(name);
                if (shader != null) return shader;
            }
            // Last resort: borrow the placeholder model's shader.
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial != null) return r.sharedMaterial.shader;
            return null;
        }

        // PhysX needs convex hulls, so use a few slices. Concave dents are filled in.
        void BuildColliders(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (!child.name.StartsWith("PPS_collider")) continue;
                Discard(child);
            }

            if (Shape.Hollow) { BuildWallColliders(root); return; }

            const int slices = 6;
            int seg = System.Math.Max(1, 16 / Shape.Curves), ringSize = Shape.Curves * (seg + 1);
            for (int i = 0; i < slices; i++)
            {
                var verts = new List<Vector3>();
                foreach (V3 p in Shape.Ring((double)i / slices, seg)) verts.Add(U(p));
                foreach (V3 p in Shape.Ring((double)(i + 1) / slices, seg)) verts.Add(U(p));
                var box = new Bounds(verts[0], Vector3.zero);
                foreach (Vector3 p in verts) box.Encapsulate(p);
                if (box.size.x < 0.01f || box.size.z < 0.01f) continue;      // too thin for a hull
                var tris = new List<int>();
                for (int s = 0; s < ringSize; s++)
                {
                    int n = (s + 1) % ringSize;
                    tris.AddRange(new[] { s, s + ringSize, n, n, s + ringSize, n + ringSize });
                }
                var go = NewChild("PPS_collider" + i, root);
                var col = go.AddComponent<MeshCollider>();
                col.sharedMesh = new Mesh { vertices = verts.ToArray(), triangles = tris.ToArray() };
                col.convex = true;
            }
        }

        // A hollow part must stay open for physics too: one convex block per wall section.
        void BuildWallColliders(Transform root)
        {
            const int slices = 4;
            int seg = System.Math.Max(1, 8 / Shape.Curves);
            var faces = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4,
                                2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            var outer = new V3[slices + 1][];
            var inner = new V3[slices + 1][];
            for (int i = 0; i <= slices; i++)
            {
                outer[i] = Shape.Ring((double)i / slices, seg);
                inner[i] = Shape.InnerRing(outer[i], (double)i / slices);
            }
            for (int i = 0; i < slices; i++)
                for (int q = 0; q < Shape.Curves; q++)
                    for (int s = 0; s < seg; s++)
                    {
                        int a = q * (seg + 1) + s, b = a + 1;
                        var verts = new[] { U(outer[i][a]), U(outer[i][b]), U(inner[i][a]), U(inner[i][b]),
                                            U(outer[i + 1][a]), U(outer[i + 1][b]), U(inner[i + 1][a]), U(inner[i + 1][b]) };
                        var box = new Bounds(verts[0], Vector3.zero);
                        foreach (Vector3 p in verts) box.Encapsulate(p);
                        if (box.size.x < 0.01f && box.size.z < 0.01f) continue;
                        var col = NewChild("PPS_collider", root).AddComponent<MeshCollider>();
                        col.sharedMesh = new Mesh { vertices = verts, triangles = faces };
                        col.convex = true;
                    }
        }

        GameObject NewChild(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            return go;
        }

        public static Vector3 U(V3 v) => new Vector3((float)v.x, (float)v.y, (float)v.z);

        // Mesh space is the "model" transform; convert to part space for nodes and gizmos.
        public Vector3 ToPart(V3 v)
        {
            return part.transform.InverseTransformPoint(ModelRoot.TransformPoint(U(v)));
        }
        public Vector3 ToWorld(V3 v) => ModelRoot.TransformPoint(U(v));

        void UpdateNodes(bool moveParts)
        {
            MoveNode("top", Shape.Center(1), Shape.Up(1), moveParts);
            MoveNode("bottom", Shape.Center(0), Shape.Up(0) * -1, moveParts);
            if (part.srfAttachNode == null) return;
            part.srfAttachNode.position = ToPart(Shape.Rotated ? Shape.Ring(0.5, 1)[0] : (Shape.NodePos(0, 0) + Shape.NodePos(1, 0)) * 0.5);
        }

        // Moves an attach node to its end, facing out of it. A part attached there comes along: it
        // moves with the end and swings with its tilt. Its own turn around the stack stays as it is.
        void MoveNode(string id, V3 centre, V3 outward, bool moveParts)
        {
            AttachNode node = part.FindAttachNode(id);
            if (node == null) return;
            Vector3 position = ToPart(centre), delta = position - node.position;
            Vector3 facing = part.transform.InverseTransformDirection(ModelRoot.TransformDirection(U(outward))).normalized, before = node.orientation;
            node.position = node.originalPosition = position;
            node.orientation = node.originalOrientation = facing;
            Part other = node.attachedPart;
            if (!moveParts || other == null || !HighLogic.LoadedSceneIsEditor) return;
            Vector3 world = part.transform.TransformVector(delta);
            Vector3 from = part.transform.TransformDirection(before), to = part.transform.TransformDirection(facing);
            bool swings = (facing - before).sqrMagnitude > 1e-9f;
            if (other == part.parent)
            {
                // We are the child: move ourselves so the joint stays closed.
                part.transform.position -= world;
                if (swings) Swing(part, part.transform.TransformPoint(position), Quaternion.FromToRotation(to, from));
                part.attPos0 = part.transform.localPosition;
                if (swings) part.attRotation0 = part.transform.localRotation;
            }
            else if (other.parent == part)
            {
                other.transform.position += world;
                if (swings) Swing(other, part.transform.TransformPoint(position), Quaternion.FromToRotation(from, to));
                other.attPos0 = other.transform.localPosition;
                if (swings) other.attRotation0 = other.transform.localRotation;
            }
        }

        static void Swing(Part p, Vector3 pivot, Quaternion turn)
        {
            p.transform.position = pivot + turn * (p.transform.position - pivot);
            p.transform.rotation = turn * p.transform.rotation;
        }

        void SendVolume()
        {
            var e = new BaseEventDetails(BaseEventDetails.Sender.USER);
            e.Set<string>("volName", "Tankage");
            e.Set<double>("newTotalVolume", data.Volume);
            part.SendEvent("OnPartVolumeChanged", e, 0);
            if (Fuel != null) Fuel.SetVolume(data.Volume);
        }

        void UpdateDrag()
        {
            // The holes are only for show, so the drag is that of the part without them.
            if (cutSides != null) Show(plainSides, plainEnds);
            DragCube cube = DragCubeSystem.Instance.RenderProceduralDragCube(part);
            if (cutSides != null) Show(cutSides, cutEnds);
            part.DragCubes.ClearCubes();
            part.DragCubes.Cubes.Add(cube);
            part.DragCubes.ResetCubeWeights();
            part.DragCubes.ForceUpdate(true, true, false);
            part.SendMessage("GeometryPartModuleRebuildMeshData", SendMessageOptions.DontRequireReceiver); // FAR
        }

        string ToolingTypeFromTank()
        {
            if (!UsesRealFuels) return null;
            return part.Modules["ModuleFuelTanks"].Fields["type"]?.GetValue(part.Modules["ModuleFuelTanks"]) as string;
        }

        // RP-1 tooling: fill in ModuleToolingDiamLen without referencing RP0.dll.
        void UpdateTooling()
        {
            lastToolingType = ToolingTypeFromTank();
            if (!part.Modules.Contains("ModuleToolingDiamLen")) return;
            PartModule tool = part.Modules["ModuleToolingDiamLen"];
            double diameter = toolByShape ? ToolingSize.Diameter(Shape) : data.MaxWidth;
            tool.Fields["partDiameter"].SetValue((float)System.Math.Max(0.1, System.Math.Round(diameter, 3)), tool);
            if (toolByShape)
            {
                tooledAs = diameter.ToString("0.00") + " m round (widest " + data.MaxWidth.ToString("0.00") + " m)";
                Fields["tooledAs"].guiActiveEditor = true;
            }
            tool.Fields["partLength"].SetValue((float)System.Math.Round(Shape.Length, 3), tool);
            if (lastToolingType == null) return;
            tool.Fields["toolingType"].SetValue(lastToolingType, tool);
            tool.GetType().GetMethod("TryApplyToolingDefinition", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(tool, null);
        }

        void ApplyDecoupler()
        {
            if (!isDecoupler) return;
            var d = part.FindModuleImplementing<ModuleDecouple>();
            if (d != null) d.ejectionForce = baseEjectionForce * (float)(data.MaxWidth * data.MaxWidth / (1.25 * 1.25));
        }

        MeshData holeOf;                  // what holeVolume belongs to
        double holeVolume;
        double HoleVolume()
        {
            if (holeOf == data) return holeVolume;
            holeOf = data;
            Shape solid = Shape.Copy();
            solid.Hollow = false;
            return holeVolume = Shape.Hollow ? System.Math.Max(0, MeshData.Build(solid).Volume - data.Volume) : 0;
        }

        // Decoupler mass follows the diameter curve RealismOverhaul uses for procedural decouplers.
        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            if (Shape == null || UsesRealFuels) return 0;
            if (Fuel != null) return Fuel.DryMass(data.Volume, data.Area) - defaultMass;
            if (dryMassPerM3 > 0) return (float)(data.Volume * dryMassPerM3 + HoleVolume() * holeMassPerM3) - defaultMass;
            if (!isDecoupler) return (float)data.Area * dryMassPerM2 - defaultMass;
            float d = (float)data.MaxWidth;
            return 4 * (((0.0002f * d + 0.0075f) * d + 0.005f) * d) - defaultMass;
        }
        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit) =>
            Shape == null || UsesRealFuels ? 0 : Fuel != null ? Fuel.Cost(data.Volume) : (float)data.Volume * costPerM3;
        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.FIXED;
        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.FIXED;
    }
}
