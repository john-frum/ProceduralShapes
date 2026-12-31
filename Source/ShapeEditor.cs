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
            if (instance.tank != null && instance.tank.Main == t) return;                  // keep the selection
            instance.CloseCuts();
            instance.drag = null;
            instance.dragAxis = -1;
            instance.gimbalKind = Kind.Node;
            instance.openId = t.part.craftID;
            instance.SelectOnly(Shape.Id(0, 0));
            instance.Attach(t);
        }

        IShapeOwner owner;
        // What is being edited: a part or one of its cutting parts. Null once KSP has destroyed the part.
        IShapeOwner tank
        {
            get => owner != null && (UnityEngine.Object)owner != null && owner.Main != null ? owner : null;
            set => owner = value;
        }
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
        struct Handle
        {
            public Kind kind;
            public int end, node;
            public Vector3 world, normal;
            public Vector2 screen, root;       // root: where its line starts
            public bool far;                   // on the side facing away from the camera: drawn faint
        }
        readonly List<Handle> handles = new List<Handle>();
        Handle? hover;             // the one under the mouse
        bool turnLocked = true;    // the ends keep their direction, until the player unlocks them
        bool hidden;               // all nodes and handles switched off, to look at the shape

        Handle? drag;              // a dot being dragged
        int dragAxis = -1;         // or a gimbal arrow: 0 X, 1 Y, 2 Z
        Plane dragPlane;
        Vector3 dragFrom, axisOrigin, axisDirection;
        float axisFrom;
        Vector2 dragMouse;
        string dragShape;          // the shape when the drag started
        bool dragMoved, dragWasSelected, dragTilts;
        Kind gimbalKind = Kind.Node;   // what the gimbal moves: the point, the end centre or one curve handle
        float axisSign;

        bool grabbed;              // the mouse button went down on a dot or arrow and is still held
        int guard;                 // frames for which the game must not see that click

        bool changed;
        uint openId;               // craftID of the edited part; survives the game's undo, unlike the object
        int lostFrames;
        Part placed;               // a part whose symmetry counterparts need its shape
        History history = new History();
        readonly Dictionary<uint, History> histories = new Dictionary<uint, History>();
        static string clipboard;
        string message = "", summary = "";
        float messageUntil, summaryAt;

        bool Single => Shape.IsSingle(selection, linkEnds);
        bool Busy => drag != null || dragAxis >= 0 || ring >= 0 || cutArrow >= 0;

        void Awake()
        {
            instance = this;
            Settings.Load();
            CareerLimits.Refresh();
            GameEvents.onEditorPartEvent.Add(OnPartEvent);
            GameEvents.onPartActionUIShown.Add(OnActionWindow);
        }

        void OnDestroy()
        {
            GameEvents.onEditorPartEvent.Remove(OnPartEvent);
            GameEvents.onPartActionUIShown.Remove(OnActionWindow);
            InputLockManager.RemoveControlLock(Lock);
            if (blocker != null) Destroy(blocker);
            CloseCuts();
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
            if (!Settings.OpenOnRightClick || p == null || overPanel || adding) return;
            var module = p.FindModuleImplementing<ModuleShapedTank>();
            if (module != null && module.Shape != null) Open(module);
        }

        static Camera Cam => EditorLogic.fetch != null && EditorLogic.fetch.editorCamera != null
            ? EditorLogic.fetch.editorCamera : Camera.main;

        void Attach(IShapeOwner t)
        {
            tank = t;
            if (!histories.TryGetValue(openId, out history)) histories[openId] = history = new History();
            history.Sync(t.Main.State);
            Prune(t.Shape);            // KSP's undo may have brought back a shape with fewer points
            text.Clear();
            summaryAt = 0;
        }

        // A note at the bottom of the window. It goes away by itself.
        void Say(string note)
        {
            message = note;
            messageUntil = Time.realtimeSinceStartup + 8;
        }

        // Ctrl+Z replaces every part object, so find the new one with the same id.
        void Reattach()
        {
            ModuleShapedTank found = tanks.Find(t => t != null && t.part.craftID == openId && t.Shape != null);
            if (found != null) { Attach(found); lostFrames = 0; SelectCut(Math.Min(cutIndex, found.Cuts.Count - 1)); }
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
            if (!s.SameCounts) linkEnds = false;                       // no point has a partner then
            selection.RemoveWhere(id => id % Shape.MaxNodes >= s.CountAt(id / Shape.MaxNodes));
            if (selection.Count == 0) { if (node >= s.CountAt(end)) primary = Shape.Id(end, 0); }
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

        // Alt+click copies a part in KSP. While Alt is held, points and handles let the click through to it.
        bool Copying => !Busy && !grabbed && !adding && GameSettings.MODIFIER_KEY.GetKey(true);

        void Update()
        {
            if (placed != null) { ModuleShapedTank.SyncPlaced(placed); placed = null; }
            Vector2 mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            TrackPanel(mouse);
            // Saved once the slider is let go, not on every step of the drag.
            if (settingsChanged && !Input.GetMouseButton(0)) { settingsChanged = false; Settings.Save(); }
            HandleKeys();
            if (tank == null)
            {
                drag = null;
                dragAxis = ring = cutArrow = -1;
                dragTilts = false;
                adding = false;
                HideCuts();
                grabbed = false;
                guard = 0;
                InputLockManager.RemoveControlLock(Lock);
                if (openId != 0) Reattach();
                return;
            }
            Prune(tank.Shape);
            TrackCuts();
            if (message.Length > 0 && Time.realtimeSinceStartup > messageUntil) message = "";
            if (Time.realtimeSinceStartup >= summaryAt)
            {
                summary = tank.Summary();
                summaryAt = Time.realtimeSinceStartup + 0.5f;
            }
            if (Input.GetMouseButtonDown(0) && !overPanel) unfocus = true;

            CollectHandles();
            bool copying = Copying;
            hoverRing = Busy || overPanel || copying ? -1 : HoverRing(mouse);
            hover = Busy || overPanel || copying ? null : Pick(mouse);
            if (hover != null) hoverRing = -1;             // dots lie on top of the rings
            hoverCut = Busy || overPanel || copying || hover != null || hoverRing >= 0 ? NoCut : PickCut(mouse);
            if (!Busy && !copying && Input.GetMouseButtonDown(0) && !overPanel)
            {
                if (adding) PickPart();
                else if (hoverCut != NoCut || hoverRing >= 0)
                {
                    grabbed = true;
                    if (hoverRing >= 0) PressRing(mouse); else PressCut(mouse);
                }
                else if (HandlesShown)
                {
                    grabbed = hover != null || HoverAxis(mouse) >= 0;
                    if (!PressGimbal(mouse)) Press(mouse);
                }
            }
            // KSP picks parts up when the button is let go, so the click stays ours until just after that.
            if (grabbed)
            {
                guard = 3;
                grabbed = Input.GetMouseButton(0);
            }
            else if (guard > 0) guard--;
            if (guard > 0) Mouse.Left.ClearMouseState();
            if (ring >= 0)
            {
                if (Input.GetMouseButton(0)) DragRing(mouse);
                else ring = -1;
            }
            else if (cutArrow >= 0)
            {
                if (Input.GetMouseButton(0)) DragCut();
                else cutArrow = -1;
            }
            else if (dragAxis >= 0)
            {
                if (Input.GetMouseButton(0)) DragGimbal(mouse);
                else { dragAxis = -1; dragTilts = false; }
            }
            else if (drag != null)
            {
                if (Input.GetMouseButton(0)) Drag(drag.Value, mouse);
                else Release(drag.Value);
            }
            // Also lock while hovering, so the click does not pick the part up.
            if (Busy || overPanel || guard > 0 || adding || hover != null || hoverRing >= 0 || hoverCut != NoCut || HoverAxis(mouse) >= 0)
                InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK, Lock);
            else InputLockManager.RemoveControlLock(Lock);
            if (changed) { changed = false; tank.ShapeChanged(); }
            // One undo step per finished change (a whole drag or slider movement).
            if (!Busy && !Input.GetMouseButton(0) && history.Record(tank.Main.State))
                EditorLogic.fetch.SetBackup();
        }

        // ---- keeping clicks on the panel away from what is behind it ----

        bool overPanel, pressedInPanel;
        GameObject blocker;            // an invisible UI rectangle under the panel: stops KSP's own menus and buttons
        RectTransform blockerRect, cutBlockerRect;

        void TrackPanel(Vector2 mouse)
        {
            bool inside = tank != null && (OnScreen(window).Contains(mouse) || cutsOpen && OnScreen(cutWindow).Contains(mouse)), held = false;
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

        // The panels are drawn scaled, so their own measures are not those of the screen.
        static Rect OnScreen(Rect r) => new Rect(r.x * Settings.Scale, r.y * Settings.Scale, r.width * Settings.Scale, r.height * Settings.Scale);
        static float PanelsWide => Screen.width / Settings.Scale;
        static float PanelsHigh => Screen.height / Settings.Scale;

        void PlaceBlocker()
        {
            if (blocker == null)
            {
                if (tank == null) return;
                blocker = new GameObject("PPS_blocker", typeof(Canvas), typeof(UnityEngine.UI.GraphicRaycaster));
                var canvas = blocker.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 30000;
                blockerRect = BlockerArea();
                cutBlockerRect = BlockerArea();
            }
            blocker.SetActive(tank != null);
            Cover(blockerRect, OnScreen(window));
            Cover(cutBlockerRect, cutsOpen ? OnScreen(cutWindow) : new Rect(0, 0, 0, 0));
        }

        RectTransform BlockerArea()
        {
            var area = new GameObject("area", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            area.transform.SetParent(blocker.transform, false);
            area.GetComponent<UnityEngine.UI.Image>().color = Color.clear;
            var rect = area.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            return rect;
        }

        static void Cover(RectTransform area, Rect rect)
        {
            area.anchoredPosition = new Vector2(rect.x, -rect.y);
            area.sizeDelta = new Vector2(rect.width, rect.height);
        }

        // Career games: keep the shape within the size that can be built so far.
        Shape Limited(Shape before, Shape s)
        {
            if (s.Length > tank.LengthLimit && s.Length > before.Length)
            {
                s.Length = Math.Max(before.Length, tank.LengthLimit);
                if (CareerLimits.Length < tank.MaxLength) Say(CareerLimits.Message("Length", CareerLimits.Length));
            }
            if (tank.WidthLimit == double.MaxValue) return s;
            Shape fitted = s.FitWidth(before, tank.WidthLimit);
            if (fitted != s) { Say(CareerLimits.Message("Width", CareerLimits.Diameter)); text.Clear(); }
            return fitted;
        }

        Shape Saved()
        {
            Shape s;
            return Shape.TryParse(tank.SavedShape, out s) ? s : tank.Shape;
        }

        void Use(Shape s)
        {
            s = Limited(Saved(), s);
            string result = s.Serialize();
            if (result == tank.Shape.Serialize()) return;
            tank.Shape = s;
            tank.SavedShape = result;
            changed = true;
        }

        void Commit() { tank.Shape = Limited(Saved(), tank.Shape); tank.SavedShape = tank.Shape.Serialize(); changed = true; }

        // Undo and redo: the part with all its cutting parts.
        void LoadState(string state)
        {
            ModuleShapedTank main = tank.Main;
            int index = cutIndex;
            tank = main;
            main.State = state;
            Load(main.SavedShape);
            SelectCut(Math.Min(index, main.Cuts.Count - 1));
            changed = false;
            main.ShapeChanged();
        }

        void Load(string data)
        {
            Shape s;
            if (!Shape.TryParse(data, out s)) return;
            s.Length = Math.Max(tank.MinLength, Math.Min(tank.MaxLength, s.Length));
            tank.Shape = s = Limited(Saved(), s);
            tank.SavedShape = s.Serialize();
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

        static Vector3 PartAxis(int axis) => axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;

        // A point's arrows follow its end face. Those of the centre, and of the length, follow the part.
        M3 ArrowFrame(int axis) => gimbalKind == Kind.Center || gimbalKind == Kind.Node && axis == 1 && !PullTilts
            ? M3.Identity : tank.Shape.Frame(end);
        V3 ArrowAxis(int axis)
        {
            M3 frame = ArrowFrame(axis);
            return axis == 0 ? frame.x : axis == 1 ? frame.y : frame.z;
        }
        Vector3 AxisWorld(int axis) => EndDirection(end, ArrowAxis(axis));

        // Does pulling the selected points along the part tilt the end? If not, that changes the length.
        bool PullTilts => !turnLocked && tank.Shape.CanPull(end, selection);
        static double Component(V3 v, int axis) => axis == 0 ? v.x : axis == 1 ? v.y : v.z;

        Vector3 EndDirection(int e, V3 v) => tank.ModelRoot.TransformDirection(ModuleShapedTank.U(v));

        // The centre's handle stands out from the end face, so it can be picked with all points on it.
        Vector3 CenterTip(int e)
        {
            Vector3 root = tank.ToWorld(tank.Shape.Center(e));
            return root + EndDirection(e, tank.Shape.Up(e)) * ((e == 1 ? 1 : -1) * ArmLength(root) * 0.6f);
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
            V3 away = s.DirAt(end, node) + s.Up(end) * (end == 1 ? 1 : -1);
            return point + tank.ModelRoot.TransformDirection(ModuleShapedTank.U(away)) * (ArmLength(point) * 0.25f);
        }

        // Which way an arrow points: away from the handles.
        float AxisSign(int axis)
        {
            Shape s = tank.Shape;
            V3 along3 = ArrowAxis(axis);
            if (gimbalKind == Kind.Center) return axis == 1 && end == 0 ? -1 : 1;
            V3 point = s.NodePos(end, node);
            double along;
            if (gimbalKind == Kind.Node)
            {
                if (axis == 1) return end == 1 ? 1 : -1;       // the side handle points into the part
                along = V3.Dot(point - s.Center(end), along3);
                if (Math.Abs(along) < 0.05) along = V3.Dot(s.DirAt(end, node), along3);
                if (Math.Abs(along) < 0.05)
                    along = -V3.Dot(s.RingTip(end, node, false) + s.RingTip(end, node, true) - point - point, along3);
            }
            else
            {
                V3 tip = gimbalKind == Kind.Flare ? s.FlareTip(end, node) : s.RingTip(end, node, gimbalKind == Kind.Out);
                along = V3.Dot(tip - point, along3);
                if (Math.Abs(along) < 0.02) along = V3.Dot(s.DirAt(end, node), along3);
            }
            return along < -1e-6 ? -1 : 1;
        }

        // Arrows that would do nothing for the selected handle are left out.
        bool HasAxis(int axis)
        {
            if (selection.Count == 0 && gimbalKind != Kind.Center) return false;
            if (gimbalKind == Kind.In || gimbalKind == Kind.Out) return axis != 1;
            if (gimbalKind == Kind.Flare) return axis == 1 || Math.Abs(Component(tank.Shape.Dir(end, node), axis)) > 0.1;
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
            if (!Settings.Gimbal || !HandlesShown || Copying) return -1;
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
        bool AxisParameter(Vector2 mouse, out float along)
        {
            Ray ray = Cam.ScreenPointToRay(new Vector3(mouse.x, Screen.height - mouse.y, 0));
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
            if (!AxisParameter(mouse, out axisFrom)) return false;
            dragTilts = axis == 1 && gimbalKind == Kind.Node && PullTilts;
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
            if (!AxisParameter(mouse, out along) || !Shape.TryParse(dragShape, out s)) return;
            double move = (along - axisFrom) * axisSign;       // along the arrow's own axis
            bool lengthwise = dragAxis == 1 && (gimbalKind == Kind.Node || gimbalKind == Kind.Center);
            if (dragTilts) PullEnd(s, move);
            else if (lengthwise)
                // Ends stay centred on the part, so twice the movement keeps the dragged end under the mouse.
                s.Length = Snap(Math.Max(tank.MinLength, Math.Min(tank.MaxLength, s.Length + 2 * move * (end == 1 ? 1 : -1))));
            else
            {
                MoveGrabbed(s, gimbalKind, end, ArrowAxis(dragAxis) * move);
            }
            Use(s);
        }

        void PullEnd(Shape s, double rise)
        {
            s.Pull(end, node, selection, rise, Snapping ? 5 : 0);
            text.Clear();
        }

        // Ctrl while dragging: round values.
        static bool Snapping => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        static double Snap(double v) => Snapping ? Math.Round(Math.Round(v / 0.05) * 0.05, 6) : v;

        // What both the dots and the gimbal do with a movement.
        void MoveGrabbed(Shape s, Kind kind, int e, V3 delta)
        {
            if (kind == Kind.Center)
            {
                s.OffX[e] = Snap(s.OffX[e] + delta.x);
                s.OffZ[e] = Snap(s.OffZ[e] + delta.z);
                return;
            }
            Grip grip = GripFor(kind);
            // Side handles always edit one end; linking would copy the tilt the wrong way round.
            List<Target> targets = s.Targets(selection, primary, symmetry, linkEnds && grip != Grip.Side);
            s.Move(grip, targets, delta, symmetry);
            if (Snapping) s.Snap(grip, targets);
        }

        // ---- dragging dots ----

        bool HandlesShown => !hidden && Settings.Opacity > 0 && !adding && (!cutsOpen || cutIndex < 0 || cutTool == CutTool.Shape);

        // Which nodes and handles are on screen. To keep the view calm, only the point being edited
        // shows its curve handles, unless asked for all, and a drag shows only what it moves. The side
        // handles of all selected points are always there.
        void CollectHandles()
        {
            handles.Clear();
            if (!HandlesShown) return;         // nothing to click by accident either
            if (ring >= 0) return;             // only the end's outline is of interest then
            Shape s = tank.Shape;
            HashSet<int> moving = Busy ? new HashSet<int>(Ids(Targets(linkEnds))) : null;
            Kind grabbed = drag != null ? drag.Value.kind : gimbalKind;
            for (int e = 0; e < 2; e++)
            {
                if (!Busy || Settings.ShowAll || grabbed == Kind.Center && e == end)
                {
                    Vector3 tip = CenterTip(e);
                    if (Cam.WorldToScreenPoint(tip).z > 0)
                        handles.Add(new Handle { kind = Kind.Center, end = e, world = tip, screen = ToScreen(tip),
                            root = ToScreen(tank.ToWorld(s.Center(e))), normal = EndDirection(e, s.Up(e)) });
                }
                for (int n = 0; n < s.CountAt(e); n++)
                {
                    int id = Shape.Id(e, n);
                    if (Busy && !Settings.ShowAll && (grabbed == Kind.Center || !moving.Contains(id))) continue;
                    AddHandle(Kind.Node, e, n);
                    if (Settings.ShowAll || id == primary && selection.Contains(id)) AddPointHandles(e, n);
                    else if (selection.Contains(id)) AddHandle(Kind.Flare, e, n);
                }
            }
        }

        void AddPointHandles(int e, int n)
        {
            AddHandle(Kind.In, e, n);
            AddHandle(Kind.Out, e, n);
            AddHandle(Kind.Flare, e, n);
        }

        void AddHandle(Kind kind, int e, int n)
        {
            Shape s = tank.Shape;
            Camera cam = Cam;
            Transform model = tank.ModelRoot;
            Vector3 point = tank.ToWorld(s.NodePos(e, n));
            Vector3 world = kind == Kind.Node ? point : tank.ToWorld(kind == Kind.Flare ? s.FlareTip(e, n) : s.RingTip(e, n, kind == Kind.Out));
            V3 plane = kind == Kind.Flare ? s.TangentAt(e, n) : s.Up(e);
            Vector3 normal = model.TransformDirection(ModuleShapedTank.U(plane)).normalized;
            bool selected = selection.Contains(Shape.Id(e, n)), always = kind == Kind.Flare && selected;
            // Handles whose working plane is seen edge-on are hard to drag, so they are hidden from
            // this angle, unless asked for all. The one being dragged stays, and so does the side handle
            // of a selected point: it can still be pulled along the part.
            if (kind != Kind.Node && !always && !Settings.ShowAll && !Busy && Mathf.Abs(Vector3.Dot(normal, cam.transform.forward)) < 0.2f) return;
            // On a long part seen from close by, its tip is off the screen: then it is shown where its line leaves.
            if (always && !InView(world) && InView(point))
            {
                float seen = 0, lost = 1;
                for (int i = 0; i < 12; i++)
                {
                    float half = (seen + lost) / 2;
                    if (InView(point + (world - point) * half)) seen = half; else lost = half;
                }
                world = point + (world - point) * seen;
            }
            if (cam.WorldToScreenPoint(world).z <= 0) return;
            Vector2 root = ToScreen(point), screen = kind == Kind.Node ? root : ToScreen(world);
            if (kind != Kind.Node && Vector2.Distance(root, screen) < 18)
            {
                // Very short, or far away: draw it clear of its point, so it can always be grabbed.
                V3 along = kind == Kind.Flare ? s.Up(e) * (e == 0 ? 1 : -1) : s.TangentAt(e, n) * (kind == Kind.Out ? 1 : -1);
                Vector2 ahead = ToScreen(point + model.TransformDirection(ModuleShapedTank.U(along)) * (ArmLength(point) * 0.3f));
                Vector2 way = Vector2.Distance(root, screen) > 2 ? screen : ahead;
                // Seen exactly from the end, a side handle is behind its point: then draw it outwards.
                if (always && Vector2.Distance(root, way) < 2)
                    way = ToScreen(point + EndDirection(e, s.DirAt(e, n)) * (ArmLength(point) * 0.3f));
                float length = Vector2.Distance(root, way);
                if (length > 0.5f) screen = new Vector2(root.x + (way.x - root.x) * 18 / length, root.y + (way.y - root.y) * 18 / length);
            }
            // Can the camera see the wall or the end face at this point?
            Vector3 view = (point - cam.transform.position).normalized;
            bool far = Vector3.Dot(EndDirection(e, s.DirAt(e, n)), view) > 0.1f
                    && Vector3.Dot(EndDirection(e, s.Up(e)) * (e == 1 ? 1 : -1), view) > 0;
            handles.Add(new Handle { kind = kind, end = e, node = n, world = world, normal = normal, screen = screen, root = root, far = far && !selected });
        }

        // In front of the camera and not at the very edge of the screen.
        static bool InView(Vector3 world)
        {
            Vector3 p = Cam.WorldToScreenPoint(world);
            const float margin = 12;
            return p.z > 0 && p.x > margin && p.y > margin && p.x < Screen.width - margin && p.y < Screen.height - margin;
        }

        // The centre handle is a bar; its outer part counts in full, its foot only if nothing else is there.
        static float HandleDistance(Handle h, Vector2 mouse)
        {
            if (h.kind != Kind.Center) return Vector2.Distance(mouse, h.screen);
            return Math.Min(SegmentDistance(mouse, Between(h.root, h.screen, 0.4f), h.screen), Vector2.Distance(mouse, h.root) + 3);
        }

        // The node or handle a click here would grab.
        Handle? Pick(Vector2 mouse)
        {
            // Where dots overlap (a pointed tip), prefer selected points, then ones in front.
            float best = float.MaxValue;
            Handle? hit = null;
            foreach (Handle h in handles)
            {
                float d = HandleDistance(h, mouse);
                if (d >= 12) continue;
                if (h.kind != Kind.Center && selection.Contains(Shape.Id(h.end, h.node))) d -= 2;
                if (h.kind == Kind.Node) d -= 1;           // points win over handles lying on them
                if (h.far) d += 4;
                if (d < best) { best = d; hit = h; }
            }
            return hit;
        }

        void Press(Vector2 mouse)
        {
            Handle? hit = Pick(mouse);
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
            dragMoved = dragTilts = false;
        }

        // Is the mouse pulling a point along the part, rather than across the end face?
        // Told from the first few pixels, against how those directions look on screen.
        bool PulledAlong(Handle h, Vector2 way)
        {
            Shape s = tank.Shape;
            Vector2 root = ToScreen(h.world);
            V3[] ways = { s.Up(h.end), s.DirAt(h.end, h.node), s.TangentAt(h.end, h.node) };
            var lines = new Vector2[3];
            float longest = 0;
            for (int i = 0; i < 3; i++)
            {
                Vector2 to = ToScreen(h.world + EndDirection(h.end, ways[i]) * (ArmLength(h.world) * 0.3f));
                lines[i] = new Vector2(to.x - root.x, to.y - root.y);
                longest = Math.Max(longest, Vector2.Distance(to, root));
            }
            int found = -1;
            float best = 0;
            for (int i = 0; i < 3; i++)
            {
                float length = Mathf.Sqrt(lines[i].x * lines[i].x + lines[i].y * lines[i].y);
                if (length < 1 || length < longest * 0.3f) continue;       // points at the camera
                float match = Mathf.Abs(lines[i].x * way.x + lines[i].y * way.y) / length;
                if (match > best) { best = match; found = i; }
            }
            return found == 0;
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
            if (!dragMoved && h.kind == Kind.Node && PullTilts)
            {
                axisOrigin = h.world;
                axisDirection = EndDirection(h.end, tank.Shape.Up(h.end));
                dragTilts = PulledAlong(h, new Vector2(mouse.x - dragMouse.x, mouse.y - dragMouse.y)) && AxisParameter(dragMouse, out axisFrom);
            }
            dragMoved = true;
            Shape s;
            if (!Shape.TryParse(dragShape, out s)) return;
            if (dragTilts)
            {
                float along;
                if (!AxisParameter(mouse, out along)) return;
                PullEnd(s, along - axisFrom);
                Use(s);
                return;
            }
            Vector3 local;
            if (!Project(out local)) return;
            Vector3 d = local - dragFrom;
            V3 delta = new V3(d.x, d.y, d.z);
            MoveGrabbed(s, h.kind, h.end, delta);
            Use(s);
        }

        void Release(Handle h)
        {
            drag = null;
            dragTilts = false;
            // A plain click (no drag) on one of several selected points selects just that one.
            if (!dragMoved && h.kind == Kind.Node && dragWasSelected) SelectOnly(Shape.Id(h.end, h.node));
        }

        // ---- drawing ----

        void OnGUI()
        {
            TrackFocus();
            if (tank == null) return;
            if (Event.current.type == EventType.Repaint)
            {
                if (HandlesShown) DrawOverlay();
                DrawCuts();
                DrawRings();
            }
            DrawPanel();
        }

        static readonly Color PointColor = new Color(0.93f, 0.93f, 0.93f), SelectedColor = new Color(0.3f, 1, 0.3f),
            PartnerColor = new Color(1, 0.9f, 0.2f), CurveColor = new Color(0.35f, 0.8f, 1), SideColor = new Color(1, 0.6f, 0.2f),
            CenterColor = new Color(0.95f, 0.45f, 0.9f);

        static Color ColorOf(Kind kind) => kind == Kind.Center ? CenterColor : kind == Kind.Flare ? SideColor
            : kind == Kind.Node ? PointColor : CurveColor;

        void DrawOverlay()
        {
            Shape s = tank.Shape;
            // The outline the dots belong to: the edited end, or both if they are linked.
            for (int e = 0; e < 2; e++)
                if (e == end || linkEnds) Outline(s, e);

            // Mirror planes, drawn across the selected end.
            double reach = 0.3;
            for (int n = 0; n < s.CountAt(end); n++) reach = Math.Max(reach, 1.4 * Math.Abs(s.Nodes[end, n][Param.Radius]));
            if (symmetry.MirrorsX)
                Line(ToScreen(tank.ToWorld(s.Center(end) + s.Frame(end).z * -reach)), ToScreen(tank.ToWorld(s.Center(end) + s.Frame(end).z * reach)), Color.cyan, 1.5f, 0.5f);
            if (symmetry.MirrorsZ)
                Line(ToScreen(tank.ToWorld(s.Center(end) + s.Frame(end).x * -reach)), ToScreen(tank.ToWorld(s.Center(end) + s.Frame(end).x * reach)), Color.cyan, 1.5f, 0.5f);

            // A look at the handles a point would get when clicked.
            if (hover != null && hover.Value.kind == Kind.Node)
            {
                int before = handles.Count;
                bool shown = handles.Exists(h => (h.kind == Kind.In || h.kind == Kind.Out) && h.end == hover.Value.end && h.node == hover.Value.node);
                if (!shown) AddPointHandles(hover.Value.end, hover.Value.node);
                for (int i = before; i < handles.Count; i++)
                {
                    Line(handles[i].root, handles[i].screen, ColorOf(handles[i].kind), 1.5f, HandleOpacity * 0.4f);
                    Dot(handles[i].kind, handles[i].screen, 6, ColorOf(handles[i].kind), 0.4f);
                }
                handles.RemoveRange(before, handles.Count - before);
            }

            // Yellow: not selected, but changed along with the selection by symmetry or linked ends.
            List<int> targets = Ids(Targets(linkEnds));
            // Lines first, so that no line crosses a dot.
            foreach (Handle h in handles)
            {
                if (h.kind == Kind.Node) continue;
                bool idle = h.kind == Kind.Center && h.end != end;
                Line(h.root, h.screen, ColorOf(h.kind), h.kind == Kind.Center && !idle ? 4 : 2, HandleOpacity * (h.far || idle ? 0.5f : 1));
            }
            foreach (Handle h in handles)
            {
                int id = Shape.Id(h.end, h.node);
                Color c = ColorOf(h.kind);
                float size = 9, strength = h.far ? 0.45f : 1;
                if (h.kind == Kind.Node)
                {
                    if (selection.Contains(id)) { c = SelectedColor; size = id == primary ? 14 : 11; strength = 1; }
                    else if (targets.Contains(id)) c = PartnerColor;
                    else if (h.end != end) { size = 7; strength *= 0.7f; }
                }
                else if (h.kind == Kind.Center) { size = h.end == end ? 12 : 8; strength = h.end == end ? 1 : 0.5f; }
                // White ring: what is under the mouse, being dragged, or moved by the gimbal.
                bool active = Same(hover, h) || Same(drag, h) || Settings.Gimbal && h.kind == gimbalKind && h.kind != Kind.Node
                    && h.end == end && (h.kind == Kind.Center || h.node == node);
                if (active) { Dot(h.kind, h.screen, size + 7, Color.white, 1); strength = 1; }
                Dot(h.kind, h.screen, size, c, strength);
            }
            if (Settings.Gimbal) DrawGimbal(s);
            DrawLabel(s);
        }

        static bool Same(Handle? a, Handle b) =>
            a != null && a.Value.kind == b.kind && a.Value.end == b.end && (b.kind == Kind.Center || a.Value.node == b.node);

        void Outline(Shape s, int e)
        {
            int steps = Math.Max(3, 48 / s.Curves);
            V3[] ring = s.Ring(e, steps);
            Camera cam = Cam;
            for (int i = 0; i < ring.Length; i++)
            {
                if (i % (steps + 1) == steps) continue;      // the next segment starts where this one ends
                Vector3 a = tank.ToWorld(ring[i]), b = tank.ToWorld(ring[i + 1]);
                if (cam.WorldToScreenPoint(a).z > 0 && cam.WorldToScreenPoint(b).z > 0)
                    Line(ToScreen(a), ToScreen(b), Color.white, 1.5f, HandleOpacity * 0.6f);
            }
        }

        void DrawGimbal(Shape s)
        {
            if (gimbalKind == Kind.Node && selection.Count > 0)
                Line(ToScreen(tank.ToWorld(s.NodePos(end, node))), ToScreen(GimbalOrigin()), Color.white, 1);
            for (int axis = 0; axis < 3; axis++)
            {
                Vector2 a, b;
                if (dragAxis >= 0 && axis != dragAxis || !Arrow(axis, out a, out b)) continue;
                Color c = axis == dragAxis ? Color.yellow : axis == 0 ? Color.red : axis == 1 ? Color.green : new Color(0.2f, 0.4f, 1);
                ArrowLine(a, b, c);
            }
        }

        static void ArrowLine(Vector2 a, Vector2 b, Color c)
        {
            Line(a, b, c, 4);
            float length = Vector2.Distance(a, b);
            if (length < 10) return;                       // pointing at the camera
            float x = (b.x - a.x) / length, y = (b.y - a.y) / length;
            Line(b, new Vector2(b.x - 14 * x - 7 * y, b.y - 14 * y + 7 * x), c, 4);
            Line(b, new Vector2(b.x - 14 * x + 7 * y, b.y - 14 * y - 7 * x), c, 4);
        }

        // Beside the mouse: what is under it, or the values being dragged.
        void DrawLabel(Shape s)
        {
            string label = "";
            if (ring >= 0)
                label = (ring == 1 ? "Twist " + Degrees(s.Twist[end])
                    : TiltText(s)) + (Snapping ? "" : "\nCtrl: steps of 5\u00B0");
            else if (Busy)
            {
                Kind kind = drag != null ? drag.Value.kind : gimbalKind;
                Node n = s.Nodes[end, node];
                if (dragTilts) label = TiltText(s);
                else if (dragAxis == 1 && (kind == Kind.Node || kind == Kind.Center)) label = "Length " + Number(s.Length) + " m";
                else if (kind == Kind.Center) label = "Offset X " + Number(s.OffX[end]) + "  Z " + Number(s.OffZ[end]) + " m";
                else if (kind == Kind.Node) label = "Radius " + Number(n[Param.Radius]) + "  Sideways " + Number(n[Param.Slide]) + " m";
                else if (kind == Kind.Flare) label = "Tilt " + Degrees(n[Param.Flare]) + "  Length " + Number(n[Param.FlareLength]);
                else
                {
                    double length = n[kind == Kind.In ? Param.InLength : Param.OutLength];
                    label = "Length " + Number(length) + (length >= Shape.MaxHandle ? " (longest)" : "")
                        + "  Angle " + Degrees(n[kind == Kind.In ? Param.InAngle : Param.OutAngle]);
                }
                if (!Snapping) label += "\nCtrl: round values";
            }
            else if (hover != null)
            {
                Handle h = hover.Value;
                string where = h.end == 1 ? "top end" : "bottom end";
                label = h.kind == Kind.Node ? "Point " + (h.node + 1) + ", " + where + (turnLocked ? "" : "\nPull it along the part to tilt the end")
                    : h.kind == Kind.Center ? "Shift the whole " + where + (turnLocked ? "\nUnlock rotation to turn it" + Settings.Hint("lockRotation") : "\nClick for the rings that turn it")
                    : h.kind == Kind.Flare ? "Side curve of point " + (h.node + 1)
                    : "Outline curve of point " + (h.node + 1);
            }
            else if (hoverRing >= 0) label = hoverRing == 1 ? "Twist this end" : "Tilt this end";
            MouseLabel(label);
        }

        string TiltText(Shape s) => "Tilt X " + Degrees(s.TiltX[end]) + "  Z " + Degrees(s.TiltZ[end]);

        void MouseLabel(string label)
        {
            if (label.Length == 0 || tipStyle == null) return;
            Vector2 at = Event.current.mousePosition, size = tipStyle.CalcSize(new GUIContent(label));
            GUI.Label(new Rect(Mathf.Min(at.x + 18, Screen.width - size.x - 12), Mathf.Max(0, at.y - size.y - 14), size.x + 8, size.y + 4), label, tipStyle);
        }

        static string Number(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        static string Degrees(double v) => v.ToString("0", CultureInfo.InvariantCulture) + "\u00B0";

        static float HandleOpacity => Settings.Opacity / 100;

        // Each kind has its own shape as well as its own colour: round points and curve handles,
        // diamonds for the side curves, a square for the end centre.
        static Texture2D disc, diamond, square;

        static Texture2D DotTexture(Kind kind)
        {
            if (disc == null)
            {
                disc = Draw((x, y) => Mathf.Sqrt(x * x + y * y));
                diamond = Draw((x, y) => Mathf.Abs(x) + Mathf.Abs(y));
                square = Draw((x, y) => Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) * 1.15f);
            }
            return kind == Kind.Flare ? diamond : kind == Kind.Center ? square : disc;
        }

        // White inside, a dark rim that stands out against bright parts, soft edges.
        static Texture2D Draw(Func<float, float, float> distance)
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.ARGB32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = distance((x + 0.5f) * 2 / size - 1, (y + 0.5f) * 2 / size - 1);
                    float white = Mathf.Clamp01((0.78f - d) * 10), alpha = Mathf.Clamp01((1 - d) * 8);
                    pixels[y * size + x] = new Color(white, white, white, alpha);
                }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        static void Dot(Kind kind, Vector2 p, float size, Color c, float strength)
        {
            size *= kind == Kind.Flare ? 1.45f : 1.2f;     // room for the rim
            c.a = HandleOpacity * strength;
            GUI.color = c;
            GUI.DrawTexture(new Rect(p.x - size / 2, p.y - size / 2, size, size), DotTexture(kind));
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
