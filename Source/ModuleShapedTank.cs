using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ProceduralShapes
{
    public class ModuleShapedTank : PartModule, IPartCostModifier, IPartMassModifier
    {
        [KSPField(isPersistant = true)] public string shapeData = "";
        [KSPField] public float defaultDiameter = 1.25f;
        [KSPField] public float defaultLength = 2f;
        [KSPField] public float minLength = 0.1f;
        [KSPField] public float maxLength = 50f;
        [KSPField] public bool isDecoupler = false;
        [KSPField] public float baseEjectionForce = 250f;     // kN at 1.25 m
        [KSPField] public float dryMassPerM2 = 0.008f;        // t/m^2, only without RealFuels
        [KSPField] public float costPerM3 = 100f;             // only without RealFuels
        [KSPField(guiActiveEditor = true, guiName = "Volume", guiUnits = " m3", guiFormat = "F3")]
        public float volume;

        public Shape Shape { get; set; }
        MeshData data;
        readonly List<Mesh> ownedMeshes = new List<Mesh>();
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

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            Rebuild(false);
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

        void OnDestroy() => ShapeEditor.Unregister(this);

        void Update()
        {
            // RealFuels has no callback for a tank type change, so watch for it.
            if (HighLogic.LoadedSceneIsEditor && ToolingTypeFromTank() != lastToolingType) UpdateTooling();
        }

        // Called by the editor after any change.
        public void ShapeChanged()
        {
            Apply();
            SyncSymmetry();
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
        }

        // Gives the KSP symmetry counterparts this part's shape, mirrored where KSP mirrors the part.
        public void SyncSymmetry()
        {
            if (Shape == null) return;
            foreach (Part p in part.symmetryCounterparts)
            {
                var other = p.FindModuleImplementing<ModuleShapedTank>();
                if (other == null) continue;
                Shape copy = Shape.Copy();
                if (part.symMethod == SymmetryMethod.Mirror)
                {
                    // Mirrored parts sit on opposite sides of the plane, so their offset is its normal.
                    Vector3 normal = p.transform.position - part.transform.position;
                    normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.right;
                    copy = Shape.Transformed(v =>
                    {
                        Vector3 world = Vector3.Reflect(ModelRoot.TransformDirection(U(v)), normal);
                        Vector3 local = other.ModelRoot.InverseTransformDirection(world);
                        return new V3(local.x, local.y, local.z);
                    });
                }
                other.Shape = copy;
                other.Apply();
            }
        }

        public static void SyncTree(Part top)
        {
            var module = top.FindModuleImplementing<ModuleShapedTank>();
            if (module != null && top.symmetryCounterparts.Count > 0) module.SyncSymmetry();
            foreach (Part child in top.children) SyncTree(child);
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

        void Apply()
        {
            shapeData = Shape.Serialize();
            Rebuild(true);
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
            foreach (Mesh old in ownedMeshes) Destroy(old);
            ownedMeshes.Clear();
            // Same names as Procedural Parts, so that its texture sets fit.
            var triangles = data.Triangles.ToArray();
            int split = data.SideIndexCount;
            var sides = new int[split];
            var ends = new int[triangles.Length - split];
            System.Array.Copy(triangles, sides, split);
            System.Array.Copy(triangles, split, ends, 0, ends.Length);
            SetSurface(root, shader, "sides", v, normals, uv, sides);
            SetSurface(root, shader, "ends", v, normals, uv, ends);

            BuildColliders(root);
            UpdateNodes(moveParts);
        }

        void SetSurface(Transform root, Shader shader, string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, int[] triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            Transform surface = root.Find(name);
            if (surface == null)
            {
                surface = NewChild(name, root).transform;
                surface.gameObject.AddComponent<MeshFilter>();
                var renderer = surface.gameObject.AddComponent<MeshRenderer>();
                if (shader != null)
                    renderer.material = new Material(shader) { color = new Color(0.75f, 0.75f, 0.75f) };
                else
                    Debug.LogWarning("[ProceduralShapes] No shader found for " + part.name);
            }
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
            ownedMeshes.Add(mesh);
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
            int seg = System.Math.Max(1, 16 / Shape.Count), ringSize = Shape.Count * (seg + 1);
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
            int seg = System.Math.Max(1, 8 / Shape.Count);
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
                for (int q = 0; q < Shape.Count; q++)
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
            MoveNode("top", ToPart(Shape.Center(1)), moveParts);
            MoveNode("bottom", ToPart(Shape.Center(0)), moveParts);
            if (part.srfAttachNode != null) part.srfAttachNode.position = ToPart((Shape.NodePos(0, 0) + Shape.NodePos(1, 0)) * 0.5);
        }

        void MoveNode(string id, Vector3 position, bool moveParts)
        {
            AttachNode node = part.FindAttachNode(id);
            if (node == null) return;
            Vector3 delta = position - node.position;
            node.position = node.originalPosition = position;
            Part other = node.attachedPart;
            if (!moveParts || other == null || !HighLogic.LoadedSceneIsEditor) return;
            Vector3 world = part.transform.TransformVector(delta);
            if (other == part.parent)
            {
                // We are the child: move ourselves so the joint stays closed.
                part.transform.position -= world;
                part.attPos0 = part.transform.localPosition;
            }
            else if (other.parent == part)
            {
                other.transform.position += world;
                other.attPos0 = other.transform.localPosition;
            }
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
            DragCube cube = DragCubeSystem.Instance.RenderProceduralDragCube(part);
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
            tool.Fields["partDiameter"].SetValue((float)System.Math.Max(0.1, System.Math.Round(data.MaxWidth, 3)), tool);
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

        // Decoupler mass follows the diameter curve RealismOverhaul uses for procedural decouplers.
        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            if (Shape == null || UsesRealFuels) return 0;
            if (Fuel != null) return Fuel.DryMass(data.Volume, data.Area) - defaultMass;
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
