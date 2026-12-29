using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ProceduralShapes
{
    // Draws the point/handle overlay and move gimbal, handles dragging, and hosts the slider window.
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public partial class ShapeEditor : MonoBehaviour
    {
        static ShapeEditor instance;
        static readonly List<ModuleShapedTank> tanks = new List<ModuleShapedTank>();
        public static void Register(ModuleShapedTank t) { if (!tanks.Contains(t)) tanks.Add(t); }
        public static void Unregister(ModuleShapedTank t) => tanks.Remove(t);

        public static void Open(ModuleShapedTank t)
        {
            if (instance == null) return;
            if (instance.tank == t) return;                  // keep the selection
            instance.drag = null;
            instance.dragAxis = -1;
            instance.gimbalKind = Kind.Node;
            instance.openId = t.part.craftID;
            instance.SelectOnly(Shape.Id(0, 0));
            instance.Attach(t);
        }

        ModuleShapedTank tank;
        readonly SymmetrySetting symmetry = new SymmetrySetting();
        bool linkEnds = true;
        readonly HashSet<int> selection = new HashSet<int> { 0 };
        int primary;                                   // the point whose values the window shows
        int end => primary / Shape.MaxNodes;
        int node => primary % Shape.MaxNodes;
        Rect window = new Rect(300, 50, 440, 100);
        readonly Dictionary<string, string> text = new Dictionary<string, string>();
        const string Lock = "ProceduralShapesEditor";

        enum Kind { Node, Center, In, Out, Flare }
        struct Handle { public Kind kind; public int end, node; public Vector3 world; public Vector2 screen, root; public Vector3 normal; }
        readonly List<Handle> handles = new List<Handle>();

        Handle? drag;              // a dot being dragged
        int dragAxis = -1;         // or a gimbal arrow: 0 X, 1 Y, 2 Z
        Plane dragPlane;
        Vector3 dragFrom, axisOrigin, axisDirection;
        float axisFrom;
        Vector2 dragMouse;
        string dragShape;          // the shape when the drag started
        bool dragMoved, dragWasSelected;
        Kind gimbalKind = Kind.Node;   // what the gimbal moves: the point, the end centre or one curve handle
        float axisSign;

        bool changed;
        uint openId;               // craftID of the edited part; survives the game's undo, unlike the object
        int lostFrames;
        Part placed;               // a part whose symmetry counterparts need its shape
        History history = new History();
        readonly Dictionary<uint, History> histories = new Dictionary<uint, History>();
        static string clipboard;
        string message = "";

        bool Single => Shape.IsSingle(selection, linkEnds);
        bool Busy => drag != null || dragAxis >= 0;

        void Awake()
        {
            instance = this;
            Settings.Load();
            GameEvents.onEditorPartEvent.Add(OnPartEvent);
            GameEvents.onPartActionUIShown.Add(OnActionWindow);
        }

        void OnDestroy()
        {
            GameEvents.onEditorPartEvent.Remove(OnPartEvent);
            GameEvents.onPartActionUIShown.Remove(OnActionWindow);
            InputLockManager.RemoveControlLock(Lock);
            if (blocker != null) Destroy(blocker);
            tanks.Clear();
            instance = null;
        }

        // Handled on the next frame, once KSP has finished placing the counterparts.
        void OnPartEvent(ConstructionEventType type, Part p)
        {
            if (type == ConstructionEventType.PartAttached || type == ConstructionEventType.PartRotated
                || type == ConstructionEventType.PartOffset) placed = p;
        }

        // Right-clicking one of our parts opens the editor along with KSP's part menu.
        void OnActionWindow(UIPartActionWindow menu, Part p)
        {
            if (!Settings.OpenOnRightClick || p == null || overPanel) return;
            var module = p.FindModuleImplementing<ModuleShapedTank>();
            if (module != null && module.Shape != null) Open(module);
        }

        static Camera Cam => EditorLogic.fetch != null && EditorLogic.fetch.editorCamera != null
            ? EditorLogic.fetch.editorCamera : Camera.main;

        void Attach(ModuleShapedTank t)
        {
            tank = t;
            if (!histories.TryGetValue(openId, out history)) histories[openId] = history = new History();
            history.Sync(t.Shape.Serialize());
            text.Clear();
        }

        // Ctrl+Z replaces every part object, so find the new one with the same id.
        void Reattach()
        {
            ModuleShapedTank found = tanks.Find(t => t != null && t.part.craftID == openId && t.Shape != null);
            if (found != null) { Attach(found); lostFrames = 0; }
            else if (++lostFrames > 120) { openId = 0; lostFrames = 0; }      // the part was deleted
        }

        void SelectOnly(int id)
        {
            selection.Clear();
            selection.Add(id);
            primary = id;
            text.Clear();
        }

        // After a change to the points: select this one, unless nothing was selected.
        void Reselect(int id)
        {
            if (selection.Count > 0) SelectOnly(id);
            else { primary = id; text.Clear(); }
        }

        // Clicking away. The window keeps showing the primary point's end, but nothing is edited.
        void Deselect()
        {
            selection.Clear();
            gimbalKind = Kind.Node;
            text.Clear();
        }

        // Shift/Ctrl+click: add or remove a point.
        void Toggle(int id)
        {
            if (!selection.Contains(id)) { selection.Add(id); primary = id; }
            else if (selection.Count > 1)
            {
                selection.Remove(id);
                if (primary == id) foreach (int other in selection) { primary = other; break; }
            }
            text.Clear();
        }

        // Drops points that no longer exist (the count went down, or an undo).
        void Prune(Shape s)
        {
            selection.RemoveWhere(id => id % Shape.MaxNodes >= s.Count);
            if (selection.Count == 0) { if (node >= s.Count) primary = Shape.Id(end, 0); }
            else if (!selection.Contains(primary)) foreach (int id in selection) { primary = id; break; }
        }

        List<Target> Targets(bool link) => selection.Count == 0
            ? new List<Target>() : tank.Shape.Targets(selection, primary, symmetry, link);

        static List<int> Ids(List<Target> targets)
        {
            var ids = new List<int>();
            foreach (Target t in targets) ids.Add(t.Id);
            return ids;
        }

        static bool Modifier => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)
                             || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

        void Update()
        {
            if (placed != null) { ModuleShapedTank.SyncTree(placed); placed = null; }
            Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            TrackPanel(mouse);
            // Saved once the slider is let go, not on every step of the drag.
            if (opacityChanged && !Input.GetMouseButton(0)) { opacityChanged = false; Settings.Save(); }
            HandleKeys();
            if (tank == null)
            {
                drag = null;
                dragAxis = -1;
                InputLockManager.RemoveControlLock(Lock);
                if (openId != 0) Reattach();
                return;
            }
            Prune(tank.Shape);
            if (Input.GetMouseButtonDown(0) && !overPanel) unfocus = true;

            CollectHandles();
            if (!Busy && Input.GetMouseButtonDown(0) && !overPanel && !PressGimbal(mouse)) Press(mouse);
            if (dragAxis >= 0)
            {
                if (Input.GetMouseButton(0)) DragGimbal(mouse);
                else dragAxis = -1;
            }
            else if (drag != null)
            {
                if (Input.GetMouseButton(0)) Drag(drag.Value, mouse);
                else Release(drag.Value);
            }
            // Also lock while hovering, so the click does not pick the part up.
            if (Busy || overPanel || HoverAxis(mouse) >= 0
                || handles.Exists(h => HandleDistance(h, mouse) < 12))
                InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK, Lock);
            else InputLockManager.RemoveControlLock(Lock);
            if (changed) { changed = false; tank.ShapeChanged(); }
            // One undo step per finished change (a whole drag or slider movement).
            if (!Busy && !Input.GetMouseButton(0) && history.Record(tank.Shape.Serialize()))
                EditorLogic.fetch.SetBackup();
        }

        // ---- keeping clicks on the panel away from what is behind it ----

        bool overPanel, pressedInPanel;
        GameObject blocker;            // an invisible UI rectangle under the panel: stops KSP's own menus and buttons
        RectTransform blockerRect;

        void TrackPanel(Vector2 mouse)
        {
            bool inside = tank != null && window.Contains(mouse), held = false;
            for (int button = 0; button < 3; button++)
            {
                if (Input.GetMouseButtonDown(button)) pressedInPanel = inside;
                held |= Input.GetMouseButton(button) || Input.GetMouseButtonUp(button);
            }
            // A drag belongs to where it started, even when it crosses the panel's edge.
            overPanel = tank != null && (held ? pressedInPanel : inside);
            if (overPanel)
            {
                // KSP's record of clicks on parts.
                Mouse.Left.ClearMouseState();
                Mouse.Middle.ClearMouseState();
                Mouse.Right.ClearMouseState();
            }
            PlaceBlocker();
        }

        void PlaceBlocker()
        {
            if (blocker == null)
            {
                if (tank == null) return;
                blocker = new GameObject("PPS_blocker", typeof(Canvas), typeof(UnityEngine.UI.GraphicRaycaster));
                var canvas = blocker.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 30000;
                var area = new GameObject("area", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                area.transform.SetParent(blocker.transform, false);
                area.GetComponent<UnityEngine.UI.Image>().color = Color.clear;
                blockerRect = area.GetComponent<RectTransform>();
                blockerRect.anchorMin = blockerRect.anchorMax = blockerRect.pivot = new Vector2(0, 1);
            }
            blocker.SetActive(tank != null);
            blockerRect.anchoredPosition = new Vector2(window.x, -window.y);
            blockerRect.sizeDelta = new Vector2(window.width, window.height);
        }

        void Use(Shape s)
        {
            string result = s.Serialize();
            if (result == tank.Shape.Serialize()) return;
            tank.Shape = s;
            tank.shapeData = result;
            changed = true;
        }

        void Commit() { tank.shapeData = tank.Shape.Serialize(); changed = true; }

        void Load(string data)
        {
            Shape s;
            if (!Shape.TryParse(data, out s)) return;
            s.Length = Math.Max(tank.minLength, Math.Min(tank.maxLength, s.Length));
            tank.Shape = s;
            tank.shapeData = s.Serialize();
            Prune(s);
            text.Clear();
            changed = true;
        }

        // ---- the move gimbal ----

        static Vector2 ToScreen(Vector3 world)
        {
            Vector3 p = Cam.WorldToScreenPoint(world);
            return new Vector2(p.x, Screen.height - p.y);
        }

        static float ArmLength(Vector3 world) => Vector3.Distance(Cam.transform.position, world) * 0.13f;

        Vector3 LocalAxis(int axis) => axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
        Vector3 AxisWorld(int axis) => tank.ModelRoot.TransformDirection(LocalAxis(axis));
        static double Component(V3 v, int axis) => axis == 0 ? v.x : axis == 1 ? v.y : v.z;

        // The centre's handle stands out from the end face, so it can be picked with all points on it.
        Vector3 CenterTip(int e)
        {
            Vector3 root = tank.ToWorld(tank.Shape.Center(e));
            return root + tank.ModelRoot.TransformDirection(Vector3.up) * ((e == 1 ? 1 : -1) * ArmLength(root) * 0.6f);
        }

        // Where the gimbal sits, in world space.
        Vector3 GimbalOrigin()
        {
            Shape s = tank.Shape;
            if (gimbalKind == Kind.Center) return CenterTip(end);
            if (gimbalKind == Kind.In || gimbalKind == Kind.Out) return tank.ToWorld(s.RingTip(end, node, gimbalKind == Kind.Out));
            if (gimbalKind == Kind.Flare) return tank.ToWorld(s.FlareTip(end, node));
            // For a point, stand a little off it (outwards), clear of its handles.
            Vector3 point = tank.ToWorld(s.NodePos(end, node));
            V3 away = s.Dir(node) + new V3(0, end == 1 ? 1 : -1, 0);
            return point + tank.ModelRoot.TransformDirection(ModuleShapedTank.U(away)) * (ArmLength(point) * 0.25f);
        }

        // Which way an arrow points: away from the handles.
        float AxisSign(int axis)
        {
            Shape s = tank.Shape;
            if (gimbalKind == Kind.Center) return axis == 1 && end == 0 ? -1 : 1;
            V3 point = s.NodePos(end, node);
            double along;
            if (gimbalKind == Kind.Node)
            {
                if (axis == 1) return end == 1 ? 1 : -1;       // the side handle points into the part
                along = Component(point - s.Center(end), axis);
                if (Math.Abs(along) < 0.05) along = Component(s.Dir(node), axis);
                if (Math.Abs(along) < 0.05)
                    along = -Component(s.RingTip(end, node, false) + s.RingTip(end, node, true) - point - point, axis);
            }
            else
            {
                V3 tip = gimbalKind == Kind.Flare ? s.FlareTip(end, node) : s.RingTip(end, node, gimbalKind == Kind.Out);
                along = Component(tip - point, axis);
                if (Math.Abs(along) < 0.02) along = Component(s.Dir(node), axis);
            }
            return along < -1e-6 ? -1 : 1;
        }

        // Arrows that would do nothing for the selected handle are left out.
        bool HasAxis(int axis)
        {
            if (selection.Count == 0 && gimbalKind != Kind.Center) return false;
            if (gimbalKind == Kind.In || gimbalKind == Kind.Out) return axis != 1;
            if (gimbalKind == Kind.Flare) return axis == 1 || Math.Abs(Component(tank.Shape.Dir(node), axis)) > 0.1;
            return true;
        }

        // Screen start and end of an arrow, the same size on screen at any zoom.
        bool Arrow(int axis, out Vector2 from, out Vector2 to)
        {
            Camera cam = Cam;
            Vector3 origin = GimbalOrigin();
            from = ToScreen(origin);
            to = ToScreen(origin + AxisWorld(axis) * (AxisSign(axis) * ArmLength(origin)));
            return HasAxis(axis) && cam.WorldToScreenPoint(origin).z > 0 && Vector2.Distance(from, to) > 20;
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            float dx = b.x - a.x, dy = b.y - a.y, square = dx * dx + dy * dy;
            float t = square < 1e-3f ? 0 : Mathf.Clamp(((p.x - a.x) * dx + (p.y - a.y) * dy) / square, 0, 1);
            return Vector2.Distance(p, new Vector2(a.x + dx * t, a.y + dy * t));
        }

        static Vector2 Between(Vector2 a, Vector2 b, float t) => new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);

        int HoverAxis(Vector2 mouse)
        {
            if (!Settings.Gimbal) return -1;
            int found = -1;
            float best = 8;
            for (int axis = 0; axis < 3; axis++)
            {
                Vector2 a, b;
                if (!Arrow(axis, out a, out b)) continue;
                // The inner part is left free so the dot under the gimbal can still be clicked.
                float d = SegmentDistance(mouse, Between(a, b, 0.2f), b);
                if (d < best) { best = d; found = axis; }
            }
            return found;
        }

        // Distance along the arrow's line closest to the mouse ray.
        bool AxisParameter(out float along)
        {
            Ray ray = Cam.ScreenPointToRay(Input.mousePosition);
            Vector3 w = axisOrigin - ray.origin;
            float b = Vector3.Dot(axisDirection, ray.direction);
            float d = Vector3.Dot(axisDirection, w), e = Vector3.Dot(ray.direction, w);
            float denominator = 1 - b * b;
            along = denominator < 0.01f ? 0 : (b * e - d) / denominator;
            return denominator >= 0.01f;
        }

        bool PressGimbal(Vector2 mouse)
        {
            int axis = HoverAxis(mouse);
            if (axis < 0) return false;
            axisSign = AxisSign(axis);
            axisOrigin = GimbalOrigin();
            axisDirection = AxisWorld(axis) * axisSign;
            if (!AxisParameter(out axisFrom)) return false;
            dragAxis = axis;
            dragShape = tank.Shape.Serialize();
            return true;
        }

        static Grip GripFor(Kind kind) =>
            kind == Kind.In ? Grip.InHandle : kind == Kind.Out ? Grip.OutHandle : kind == Kind.Flare ? Grip.Side : Grip.Node;

        void DragGimbal(Vector2 mouse)
        {
            float along;
            Shape s;
            if (!AxisParameter(out along) || !Shape.TryParse(dragShape, out s)) return;
            double move = (along - axisFrom) * axisSign;       // along the part's own axis
            bool lengthwise = dragAxis == 1 && (gimbalKind == Kind.Node || gimbalKind == Kind.Center);
            if (lengthwise)
                // Ends stay centred on the part, so twice the movement keeps the dragged end under the mouse.
                s.Length = Math.Max(tank.minLength, Math.Min(tank.maxLength, s.Length + 2 * move * (end == 1 ? 1 : -1)));
            else
            {
                V3 delta = dragAxis == 0 ? new V3(move, 0, 0) : dragAxis == 1 ? new V3(0, move, 0) : new V3(0, 0, move);
                if (gimbalKind == Kind.Center) { s.OffX[end] += delta.x; s.OffZ[end] += delta.z; }
                else
                {
                    Grip grip = GripFor(gimbalKind);
                    s.Move(grip, s.Targets(selection, primary, symmetry, linkEnds && grip != Grip.Side), delta, symmetry);
                }
            }
            Use(s);
        }

        // ---- dragging dots ----

        void CollectHandles()
        {
            handles.Clear();
            if (Settings.Opacity <= 0) return;         // fully see-through: nothing to click by accident either
            Shape s = tank.Shape;
            Camera cam = Cam;
            Transform model = tank.ModelRoot;
            Action<Kind, int, int, V3, Vector3> add = (k, e, n, p, localNormal) =>
            {
                Vector3 w = tank.ToWorld(p), normal = model.TransformDirection(localNormal).normalized;
                // Curve handles whose working plane is seen edge-on are hard to drag, so they are
                // hidden from this angle, unless asked for all.
                if (k != Kind.Node && !Settings.ShowAll && Mathf.Abs(Vector3.Dot(normal, cam.transform.forward)) < 0.2f) return;
                Vector3 sp = cam.WorldToScreenPoint(w);
                if (sp.z > 0) handles.Add(new Handle { kind = k, end = e, node = n, world = w, screen = new Vector2(sp.x, Screen.height - sp.y), normal = normal });
            };
            for (int e = 0; e < 2; e++)
            {
                Vector3 tip = CenterTip(e);
                if (cam.WorldToScreenPoint(tip).z > 0)
                    handles.Add(new Handle { kind = Kind.Center, end = e, world = tip, screen = ToScreen(tip),
                        root = ToScreen(tank.ToWorld(s.Center(e))), normal = model.TransformDirection(Vector3.up) });
                for (int n = 0; n < s.Count; n++)
                {
                    add(Kind.Node, e, n, s.NodePos(e, n), Vector3.up);
                    // With many points, only selected ones show their curve handles, unless asked for all.
                    if (s.Count > 4 && !Settings.ShowAll && !selection.Contains(Shape.Id(e, n))) continue;
                    add(Kind.In, e, n, s.RingTip(e, n, false), Vector3.up);
                    add(Kind.Out, e, n, s.RingTip(e, n, true), Vector3.up);
                    add(Kind.Flare, e, n, s.FlareTip(e, n), ModuleShapedTank.U(s.Tangent(n)));
                }
            }
        }

        // The centre handle is a bar; its outer part counts in full, its foot only if nothing else is there.
        static float HandleDistance(Handle h, Vector2 mouse)
        {
            if (h.kind != Kind.Center) return Vector2.Distance(mouse, h.screen);
            return Math.Min(SegmentDistance(mouse, Between(h.root, h.screen, 0.4f), h.screen), Vector2.Distance(mouse, h.root) + 3);
        }

        void Press(Vector2 mouse)
        {
            // Where dots overlap (a pointed tip), prefer selected points.
            float best = float.MaxValue;
            Handle? hit = null;
            foreach (Handle h in handles)
            {
                float d = HandleDistance(h, mouse);
                if (d >= 12) continue;
                if (h.kind != Kind.Center && selection.Contains(Shape.Id(h.end, h.node))) d -= 2;
                if (h.kind == Kind.Node) d -= 1;           // points win over handles lying on them
                if (d < best) { best = d; hit = h; }
            }
            if (hit == null) { if (!Modifier) Deselect(); return; }
            Handle handle = hit.Value;
            int id = Shape.Id(handle.end, handle.node);
            dragWasSelected = selection.Contains(id);
            gimbalKind = handle.kind;
            if (handle.kind == Kind.Center)
            {
                primary = Shape.Id(handle.end, node);      // the gimbal follows the clicked end
                if (selection.Count > 0 && !selection.Contains(primary)) SelectOnly(primary);
            }
            else
            {
                if (handle.kind == Kind.Node && Modifier) { Toggle(id); return; }
                if (!dragWasSelected) SelectOnly(id);
                else { primary = id; text.Clear(); }
            }

            // Use the handle's own plane, or the screen plane if that is edge-on.
            Camera cam = Cam;
            Vector3 normal = Mathf.Abs(Vector3.Dot(handle.normal, cam.transform.forward)) < 0.2f ? cam.transform.forward : handle.normal;
            dragPlane = new Plane(normal, handle.world);
            if (!Project(out dragFrom)) return;
            drag = handle;
            dragMouse = mouse;
            dragShape = tank.Shape.Serialize();
            dragMoved = false;
        }

        bool Project(out Vector3 local)
        {
            Ray ray = Cam.ScreenPointToRay(Input.mousePosition);
            float enter;
            bool hit = dragPlane.Raycast(ray, out enter);
            local = tank.ModelRoot.InverseTransformPoint(ray.GetPoint(enter));
            return hit;
        }

        // Every frame rebuilds from the shape at the start of the drag, so nothing accumulates.
        void Drag(Handle h, Vector2 mouse)
        {
            if (!dragMoved && Vector2.Distance(mouse, dragMouse) < 4) return;
            dragMoved = true;
            Vector3 local;
            if (!Project(out local)) return;
            Shape s;
            if (!Shape.TryParse(dragShape, out s)) return;
            Vector3 d = local - dragFrom;
            V3 delta = new V3(d.x, d.y, d.z);
            if (h.kind == Kind.Center) { s.OffX[h.end] += delta.x; s.OffZ[h.end] += delta.z; }
            else
            {
                Grip grip = h.kind == Kind.Node ? Grip.Node : h.kind == Kind.In ? Grip.InHandle
                          : h.kind == Kind.Out ? Grip.OutHandle : Grip.Side;
                // Side handles always edit one end; linking would copy the tilt the wrong way round.
                s.Move(grip, s.Targets(selection, primary, symmetry, linkEnds && grip != Grip.Side), delta, symmetry);
            }
            Use(s);
        }

        void Release(Handle h)
        {
            drag = null;
            // A plain click (no drag) on one of several selected points selects just that one.
            if (!dragMoved && h.kind == Kind.Node && dragWasSelected) SelectOnly(Shape.Id(h.end, h.node));
        }

        // ---- drawing ----

        void OnGUI()
        {
            TrackFocus();
            if (tank == null) return;
            if (Event.current.type == EventType.Repaint) DrawOverlay();
            DrawPanel();
        }

        void DrawOverlay()
        {
            Shape s = tank.Shape;
            // Mirror planes, drawn across the selected end.
            double reach = 0.3;
            for (int n = 0; n < s.Count; n++) reach = Math.Max(reach, 1.4 * Math.Abs(s.Nodes[end, n][Param.Radius]));
            if (symmetry.MirrorsX)
                Line(ToScreen(tank.ToWorld(s.Center(end) + new V3(0, 0, -reach))), ToScreen(tank.ToWorld(s.Center(end) + new V3(0, 0, reach))), Color.cyan, 2);
            if (symmetry.MirrorsZ)
                Line(ToScreen(tank.ToWorld(s.Center(end) + new V3(-reach, 0, 0))), ToScreen(tank.ToWorld(s.Center(end) + new V3(reach, 0, 0))), Color.cyan, 2);

            // Yellow: not selected, but changed along with the selection by symmetry or linked ends.
            List<int> targets = Ids(Targets(linkEnds));
            foreach (Handle h in handles)
            {
                int id = Shape.Id(h.end, h.node);
                bool selected = selection.Contains(id) && h.kind != Kind.Center;
                Color c = selected ? Color.green : targets.Contains(id) && h.kind == Kind.Node ? Color.yellow : Color.red;
                if (h.kind == Kind.In || h.kind == Kind.Out || h.kind == Kind.Flare)
                {
                    Line(ToScreen(tank.ToWorld(s.NodePos(h.end, h.node))), h.screen, selected ? Color.green : new Color(0.5f, 0, 0), 2, HandleOpacity);
                    Dot(h.screen, 7, c);
                }
                else if (h.kind == Kind.Center)
                {
                    Color bar = gimbalKind == Kind.Center && h.end == end ? Color.yellow : Color.red;
                    Line(h.root, h.screen, bar, 7, HandleOpacity);
                    Dot(h.screen, 13, bar);
                }
                else Dot(h.screen, id == primary && selected ? 13 : 10, c);
                // The handle picked for the gimbal is ringed in white.
                if (h.kind == gimbalKind && id == primary && h.kind != Kind.Node && h.kind != Kind.Center)
                {
                    Dot(h.screen, 11, Color.white);
                    Dot(h.screen, 7, Color.green);
                }
            }

            if (!Settings.Gimbal) return;
            if (gimbalKind == Kind.Node && selection.Count > 0)
                Line(ToScreen(tank.ToWorld(s.NodePos(end, node))), ToScreen(GimbalOrigin()), Color.white, 1);
            for (int axis = 0; axis < 3; axis++)
            {
                Vector2 a, b;
                if (!Arrow(axis, out a, out b)) continue;
                Color c = axis == dragAxis ? Color.yellow : axis == 0 ? Color.red : axis == 1 ? Color.green : new Color(0.2f, 0.4f, 1);
                Line(a, b, c, 4);
                // Arrow head.
                float length = Vector2.Distance(a, b), x = (b.x - a.x) / length, y = (b.y - a.y) / length;
                Line(b, new Vector2(b.x - 14 * x - 7 * y, b.y - 14 * y + 7 * x), c, 4);
                Line(b, new Vector2(b.x - 14 * x + 7 * y, b.y - 14 * y - 7 * x), c, 4);
            }
        }

        static float HandleOpacity => Settings.Opacity / 100;

        static void Dot(Vector2 p, float size, Color c)
        {
            c.a = HandleOpacity;
            GUI.color = c;
            GUI.DrawTexture(new Rect(p.x - size / 2, p.y - size / 2, size, size), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Line(Vector2 a, Vector2 b, Color c, float width, float opacity = 0.8f)
        {
            Matrix4x4 m = GUI.matrix;
            c.a = opacity;
            GUI.color = c;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width / 2, Vector2.Distance(a, b), width), Texture2D.whiteTexture);
            GUI.matrix = m;
            GUI.color = Color.white;
        }
    }
}
