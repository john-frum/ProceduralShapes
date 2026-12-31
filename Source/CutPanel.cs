using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProceduralShapes
{
    // The cut panel: cutting parts that take cosmetic holes out of the edited part, the arrows and
    // rings that place them in the 3D view, and the rings that turn the ends of a shape.
    public partial class ShapeEditor
    {
        enum CutTool { Move, Turn, Shape }
        const int NoCut = -1, FreeMove = 3, OtherCut = 10;       // what PickCut returns; below FreeMove: an arrow
        const float CutWidth = 404;

        bool cutsOpen, adding;
        int cutIndex = -1;                 // the selected cutting part; -1 is the part itself
        CutTool cutTool = CutTool.Move;
        Rect cutWindow = new Rect(0, 0, CutWidth, 100);
        GameObject cutRoot;                // follows the part, but does not belong to it
        readonly List<CutView> cutViews = new List<CutView>();
        readonly List<Part> picked = new List<Part>();
        string cutTooltip = "", cutLayout = "";
        Vector2 cutScroll;
        bool viewCuts, viewAdding;
        int viewCutCount, viewCutIndex, viewPicked;

        int hoverCut = NoCut, cutArrow = -1;       // under the mouse, being dragged
        V3 cutFrom;                                // its position when the drag started

        int hoverRing = -1, ring = -1;             // 0 around X, 1 around the end's own axis (or Y), 2 around Z
        Vector3 ringCentre, ringX, ringY, ringZ;   // fixed during a drag, although the part may turn along
        V3 ringAxis;
        double ringLast, ringTotal;
        bool ringFlat;
        Vector2 ringTangent;
        M3 ringTurn;

        CutPart SelectedCut => tank != null && cutsOpen && cutIndex >= 0 && cutIndex < tank.Main.Cuts.Count ? tank.Main.Cuts[cutIndex] : null;

        // ---- opening, closing, selecting ----

        void ToggleCuts() { if (cutsOpen) CloseCuts(); else OpenCuts(); }

        void OpenCuts()
        {
            if (tank == null) return;
            cutsOpen = true;
            hidden = false;
            cutLayout = "";
            // Beside the main panel, on the side that has room.
            cutWindow.x = window.x + window.width + 8;
            if (cutWindow.x + CutWidth > PanelsWide) cutWindow.x = window.x - CutWidth - 8;
            cutWindow.x = Mathf.Clamp(cutWindow.x, 0, Mathf.Max(0, PanelsWide - CutWidth));
            cutWindow.y = window.y;
            SelectCut(tank.Main.Cuts.Count - 1);
        }

        // Cutting parts are only visible while the panel is open.
        void CloseCuts()
        {
            if (!cutsOpen) return;
            StopAdding();
            ModuleShapedTank main = tank == null ? null : tank.Main;
            bool editedCut = cutIndex >= 0;
            cutsOpen = false;
            cutIndex = cutArrow = hoverCut = ring = hoverRing = -1;
            cutTooltip = "";
            if (main != null && editedCut) { tank = main; SelectOnly(Shape.Id(0, 0)); Attach(main); }
            HideCuts();
        }

        void HideCuts()
        {
            cutViews.Clear();
            if (cutRoot != null) Destroy(cutRoot);
            cutRoot = null;
        }

        // The selected one is what the main panel edits.
        void SelectCut(int index)
        {
            if (!cutsOpen) { cutIndex = -1; return; }
            ModuleShapedTank main = tank.Main;
            ShowCuts(main);
            cutIndex = Math.Max(-1, Math.Min(index, cutViews.Count - 1));
            Attach(cutIndex < 0 ? (IShapeOwner)main : cutViews[cutIndex]);
            SelectOnly(Shape.Id(0, 0));
            gimbalKind = Kind.Node;
            foreach (CutView v in cutViews) v.Refresh(ReferenceEquals(v, owner));
        }

        void ShowCuts(ModuleShapedTank main)
        {
            HideCuts();
            cutRoot = new GameObject("PPS_cuts");
            FollowPart(main);
            foreach (CutPart c in main.Cuts) cutViews.Add(CutView.Create(main, c, cutRoot.transform));
        }

        void FollowPart(ModuleShapedTank main)
        {
            cutRoot.transform.position = main.ModelRoot.position;
            cutRoot.transform.rotation = main.ModelRoot.rotation;
        }

        // Every frame, before anything is picked or drawn.
        void TrackCuts()
        {
            if (!cutsOpen) return;
            if (adding && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) FinishAdding();
            ModuleShapedTank main = tank.Main;
            bool same = cutRoot != null && cutViews.Count == main.Cuts.Count;
            for (int i = 0; same && i < cutViews.Count; i++) same = cutViews[i].Cut == main.Cuts[i];
            if (!same) SelectCut(cutIndex);
            FollowPart(main);
            if (viewedCuts == main.CutsVersion) return;
            viewedCuts = main.CutsVersion;
            for (int i = 0; i < cutViews.Count; i++) cutViews[i].Refresh(i == cutIndex);
        }
        int viewedCuts = -1;

        void CutsEdited()
        {
            text.Clear();
            tank.Main.CutsChanged();
        }

        // ---- adding ----

        void StartAdding()
        {
            StopAdding();
            adding = true;
            unfocus = true;                      // Enter is ours now
            GUI.FocusControl(null);
        }

        void StopAdding()
        {
            foreach (Part p in picked) if (p != null) Mark(p, false);
            picked.Clear();
            adding = false;
        }

        static void Mark(Part p, bool on)
        {
            p.SetHighlightDefault();
            if (!on) return;
            p.SetHighlightType(Part.HighlightType.AlwaysOn);
            p.SetHighlightColor(new Color(1, 0.55f, 0.15f));
            p.SetHighlight(true, false);
        }

        static Part PartUnderMouse()
        {
            Part found = null;
            float nearest = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(Cam.ScreenPointToRay(Input.mousePosition), 2000))
            {
                if (hit.distance >= nearest || hit.collider == null) continue;
                var p = hit.collider.GetComponentInParent<Part>();
                if (p == null) continue;
                nearest = hit.distance;
                found = p;
            }
            return found;
        }

        void PickPart()
        {
            Part p = PartUnderMouse();
            if (p == null) return;
            string problem = WhyNot(p);
            if (problem != null) { Say(problem); return; }
            // KSP symmetry: the counterparts come along.
            var group = new List<Part> { p };
            foreach (Part other in p.symmetryCounterparts) if (other != null && WhyNot(other) == null) group.Add(other);
            bool on = !picked.Contains(p);
            foreach (Part one in group)
            {
                picked.Remove(one);
                if (on) picked.Add(one);
                Mark(one, on);
            }
        }

        // The reason a part cannot become a cutting part, or null.
        string WhyNot(Part p)
        {
            var module = p.FindModuleImplementing<ModuleShapedTank>();
            if (module == null || module.Shape == null || module.isDecoupler) return "Only procedural shape tanks can become cutting parts";
            if (module == tank.Main) return "This is the part being cut. Pick others, or press Enter for a new cutting part";
            if (tank.Main.part.symmetryCounterparts.Contains(p)) return "This is a copy of the part being cut";
            if (p.children.Count > 0) return "Other parts are attached to this one. Take them off first";
            if (p == EditorLogic.RootPart) return "The first part of a craft cannot become a cutting part";
            return null;
        }

        void FinishAdding()
        {
            ModuleShapedTank main = tank.Main;
            var parts = new List<Part>(picked);
            StopAdding();
            if (parts.Count == 0) { AddNew(main); return; }
            int added = 0;
            foreach (Part p in parts)
            {
                if (p == null || WhyNot(p) != null) continue;
                var module = p.FindModuleImplementing<ModuleShapedTank>();
                // On a symmetry copy of the part being cut the same hole appears by itself.
                bool elsewhere = p.parent != null && main.part.symmetryCounterparts.Contains(p.parent);
                if (!elsewhere) { main.Cuts.Add(FromPart(main, module)); added++; }
                TakeAway(p);
            }
            CutsEdited();
            SelectCut(main.Cuts.Count - 1);
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            Say(added == 1 ? "The part is now a cutting part" : added + " parts are now cutting parts");
        }

        static CutPart FromPart(ModuleShapedTank main, ModuleShapedTank other)
        {
            Func<Vector3, V3> local = v =>
            {
                Vector3 x = main.ModelRoot.InverseTransformDirection(other.ModelRoot.TransformDirection(v));
                return new V3(x.x, x.y, x.z);
            };
            Vector3 at = main.ModelRoot.InverseTransformPoint(other.ModelRoot.position);
            return new CutPart
            {
                Shape = other.Shape.Copy(),
                Position = new V3(Math.Round(at.x, 5), Math.Round(at.y, 5), Math.Round(at.z, 5)),
                Turn = new M3(local(Vector3.right), local(Vector3.up), local(Vector3.forward))
            };
        }

        // Removes a part that has no children from the craft. Loose parts are not in the craft to begin with.
        static void TakeAway(Part p)
        {
            foreach (Part other in p.symmetryCounterparts) if (other != null) other.symmetryCounterparts.Remove(p);
            Part parent = p.parent;
            if (parent != null)
            {
                foreach (AttachNode n in parent.attachNodes) if (n.attachedPart == p) n.attachedPart = null;
                if (parent.srfAttachNode != null && parent.srfAttachNode.attachedPart == p) parent.srfAttachNode.attachedPart = null;
                parent.removeChild(p);
            }
            if (EditorLogic.fetch.ship != null && EditorLogic.fetch.ship.parts.Contains(p)) EditorLogic.fetch.ship.Remove(p);
            GameEvents.onEditorPartEvent.Fire(ConstructionEventType.PartDeleted, p);
            p.gameObject.SetActive(false);
            Destroy(p.gameObject);
        }

        // Lies across the middle and sticks out on both sides, so there is something to see at once.
        void AddNew(ModuleShapedTank main)
        {
            double width = main.Shape.Width();
            var cut = new CutPart { Shape = new Shape(Math.Max(0.05, Math.Round(width * 0.4, 2)), 1), TurnZ = 90 };
            cut.Position = (main.Shape.Center(0) + main.Shape.Center(1)) * 0.5;
            while (main.Cuts.Exists(c => (c.Position - cut.Position).Length < 0.01)) cut.Position.y += Math.Round(width * 0.25, 2);
            cut.ReachThrough(Extent(main.Shape));
            main.Cuts.Add(cut);
            CutsEdited();
            SelectCut(main.Cuts.Count - 1);
            Say("New cutting part. Edit its shape in the main panel");
        }

        static List<V3> Extent(Shape s)
        {
            var points = new List<V3>();
            for (int i = 0; i <= 4; i++) points.AddRange(s.Ring(i / 4.0, 3));
            return points;
        }

        void DuplicateCut()
        {
            CutPart copy = SelectedCut.Copy();
            // Beside the original, along the part.
            copy.Position.y += Math.Round(Math.Max(0.1, copy.Shape.Width() * 1.2), 2);
            tank.Main.Cuts.Add(copy);
            CutsEdited();
            SelectCut(tank.Main.Cuts.Count - 1);
        }

        void DeleteCut(int index)
        {
            tank.Main.Cuts.RemoveAt(index);
            int next = index < cutIndex ? cutIndex - 1 : cutIndex;
            CutsEdited();
            SelectCut(next);
        }

        void SeparateCut()
        {
            ModuleShapedTank main = tank.Main;
            List<CutPart> parts = SelectedCut.Separate();
            main.Cuts.RemoveAt(cutIndex);
            main.Cuts.InsertRange(cutIndex, parts);
            CutsEdited();
            SelectCut(cutIndex);
            Say(parts.Count + " separate cutting parts");
        }

        // ---- placing in the 3D view ----

        bool PlacingCut(CutTool tool) => !adding && cutTool == tool && SelectedCut != null;

        // The arrow or dot of a cutting part under the mouse.
        int PickCut(Vector2 mouse)
        {
            if (!cutsOpen || adding) return NoCut;
            int found = NoCut;
            float best = 9;
            ModuleShapedTank main = tank.Main;
            if (PlacingCut(CutTool.Move))
            {
                Vector3 centre = main.ToWorld(SelectedCut.Position);
                for (int axis = 0; axis < 3; axis++)
                {
                    float d = SegmentDistance(mouse, Between(ToScreen(centre), CutArrowTip(centre, axis), 0.25f), CutArrowTip(centre, axis));
                    if (d < best) { best = d; found = axis; }
                }
            }
            for (int i = 0; i < main.Cuts.Count; i++)
            {
                if (i == cutIndex && cutTool != CutTool.Move) continue;
                Vector3 centre = main.ToWorld(main.Cuts[i].Position);
                if (Cam.WorldToScreenPoint(centre).z <= 0) continue;
                float d = Vector2.Distance(mouse, ToScreen(centre)) - 2;
                if (d < best) { best = d; found = i == cutIndex ? FreeMove : OtherCut + i; }
            }
            return found;
        }

        Vector2 CutArrowTip(Vector3 centre, int axis) =>
            ToScreen(centre + tank.Main.ModelRoot.TransformDirection(PartAxis(axis)) * ArmLength(centre));

        void PressCut(Vector2 mouse)
        {
            if (hoverCut >= OtherCut) { SelectCut(hoverCut - OtherCut); return; }
            ModuleShapedTank main = tank.Main;
            cutFrom = SelectedCut.Position;
            axisOrigin = main.ToWorld(cutFrom);
            if (hoverCut == FreeMove)
            {
                dragPlane = new Plane(Cam.transform.forward, axisOrigin);
                if (!OnCutPlane(out dragFrom)) return;
            }
            else
            {
                axisDirection = main.ModelRoot.TransformDirection(PartAxis(hoverCut));
                if (!AxisParameter(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y), out axisFrom)) return;
            }
            cutArrow = hoverCut;
        }

        bool OnCutPlane(out Vector3 local)
        {
            Ray ray = Cam.ScreenPointToRay(Input.mousePosition);
            float enter;
            bool hit = dragPlane.Raycast(ray, out enter);
            local = tank.Main.ModelRoot.InverseTransformPoint(ray.GetPoint(enter));
            return hit;
        }

        void DragCut()
        {
            CutPart cut = SelectedCut;
            if (cut == null) { cutArrow = -1; return; }
            V3 move;
            if (cutArrow == FreeMove)
            {
                Vector3 local;
                if (!OnCutPlane(out local)) return;
                move = new V3(local.x - dragFrom.x, local.y - dragFrom.y, local.z - dragFrom.z);
            }
            else
            {
                float along;
                if (!AxisParameter(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y), out along)) return;
                double d = along - axisFrom;
                move = new V3(cutArrow == 0 ? d : 0, cutArrow == 1 ? d : 0, cutArrow == 2 ? d : 0);
            }
            V3 to = cutFrom + move;
            // Only what moves is rounded.
            to = new V3(move.x == 0 ? to.x : Tidy(to.x), move.y == 0 ? to.y : Tidy(to.y), move.z == 0 ? to.z : Tidy(to.z));
            if ((to - cut.Position).Length < 1e-9) return;
            cut.Position = to;
            CutsEdited();
        }

        static double Tidy(double v) => Snapping ? Snap(v) : Math.Round(v, 4);

        // ---- rings: turning a cutting part, or an end of a shape ----

        // Rings show for the selected cutting part in Turn mode, and for the end whose centre handle was clicked.
        bool HasRings => PlacingCut(CutTool.Turn) || !turnLocked && HandlesShown && gimbalKind == Kind.Center && (!Busy || ring >= 0);

        void RingFrame(out Vector3 centre, out Transform basis)
        {
            if (PlacingCut(CutTool.Turn))
            {
                basis = tank.Main.ModelRoot;
                centre = tank.Main.ToWorld(SelectedCut.Position);
                return;
            }
            basis = tank.ModelRoot;
            centre = tank.ToWorld(tank.Shape.Center(end));
        }

        // An end's rings are turned with it: one lies in its face, the others stand on it.
        V3 AxisOfRing(int i)
        {
            M3 frame = PlacingCut(CutTool.Turn) ? M3.Identity : tank.Shape.Frame(end);
            return i == 0 ? frame.x : i == 1 ? frame.y : frame.z;
        }

        // Two directions across an axis, the second a quarter turn further.
        static void Across(V3 axis, out V3 u, out V3 v)
        {
            u = V3.Cross(axis, Math.Abs(axis.y) > 0.9 ? new V3(1, 0, 0) : new V3(0, 1, 0)).Normalized;
            v = V3.Cross(axis, u);
        }

        // The points of a ring on screen.
        Vector2[] RingLine(int i, Vector3 centre, Transform basis)
        {
            const int steps = 40;
            var line = new Vector2[steps + 1];
            V3 u, v;
            Across(AxisOfRing(i), out u, out v);
            float radius = ArmLength(centre) * (i == 1 ? 1.05f : 0.95f);
            for (int k = 0; k <= steps; k++)
            {
                double a = 2 * Math.PI * k / steps;
                line[k] = ToScreen(centre + basis.TransformDirection(ModuleShapedTank.U(u * Math.Cos(a) + v * Math.Sin(a))) * radius);
            }
            return line;
        }

        int HoverRing(Vector2 mouse)
        {
            if (!HasRings || HoverAxis(mouse) >= 0) return -1;
            Vector3 centre;
            Transform basis;
            RingFrame(out centre, out basis);
            if (Cam.WorldToScreenPoint(centre).z <= 0) return -1;
            int found = -1;
            float best = 7;
            for (int i = 0; i < 3; i++)
            {
                Vector2[] line = RingLine(i, centre, basis);
                for (int k = 0; k + 1 < line.Length; k++)
                {
                    float d = SegmentDistance(mouse, line[k], line[k + 1]);
                    if (d < best) { best = d; found = i; }
                }
            }
            return found;
        }

        void PressRing(Vector2 mouse)
        {
            Transform basis;
            RingFrame(out ringCentre, out basis);
            ringX = basis.TransformDirection(Vector3.right);
            ringY = basis.TransformDirection(Vector3.up);
            ringZ = basis.TransformDirection(Vector3.forward);
            ringAxis = AxisOfRing(hoverRing);
            // Seen from the side a ring is a line. Then it is pulled along that line instead of around.
            ringFlat = Mathf.Abs(Vector3.Dot(RingWorld(ringAxis), (ringCentre - Cam.transform.position).normalized)) < 0.2f;
            Vector2[] line = RingLine(hoverRing, ringCentre, basis);
            int near = 0;
            for (int k = 0; k + 1 < line.Length; k++)
                if (SegmentDistance(mouse, line[k], line[k + 1]) < SegmentDistance(mouse, line[near], line[near + 1])) near = k;
            float turn = 2 * (float)Math.PI / (line.Length - 1);
            ringTangent = new Vector2((line[near + 1].x - line[near].x) / turn, (line[near + 1].y - line[near].y) / turn);
            dragMouse = mouse;
            dragShape = tank.Shape.Serialize();
            if (SelectedCut != null) ringTurn = SelectedCut.Turn;
            ringTotal = 0;
            if (!RingAngle(mouse, out ringLast)) return;
            ring = hoverRing;
        }

        Vector3 RingWorld(V3 v) => ringX * (float)v.x + ringY * (float)v.y + ringZ * (float)v.z;

        bool RingAngle(Vector2 mouse, out double angle)
        {
            angle = 0;
            if (ringFlat)
            {
                float square = ringTangent.x * ringTangent.x + ringTangent.y * ringTangent.y;
                if (square < 1) return false;
                angle = ((mouse.x - dragMouse.x) * ringTangent.x + (mouse.y - dragMouse.y) * ringTangent.y) / square;
                return true;
            }
            Ray ray = Cam.ScreenPointToRay(Input.mousePosition);
            float enter;
            if (!new Plane(RingWorld(ringAxis), ringCentre).Raycast(ray, out enter)) return false;
            Vector3 d = ray.GetPoint(enter) - ringCentre;
            V3 u, v;
            Across(ringAxis, out u, out v);
            angle = Math.Atan2(Vector3.Dot(d, RingWorld(v)), Vector3.Dot(d, RingWorld(u)));
            return true;
        }

        void DragRing(Vector2 mouse)
        {
            double angle;
            if (!RingAngle(mouse, out angle)) return;
            double step = angle - ringLast;
            if (!ringFlat) step -= 2 * Math.PI * Math.Round(step / (2 * Math.PI));      // past the half turn
            ringLast = angle;
            ringTotal += step;
            if (PlacingCut(CutTool.Turn))
            {
                double degrees = ringTotal * 180 / Math.PI;
                if (Snapping) degrees = Math.Round(degrees / 5) * 5;
                M3 turned = M3.Around(ringAxis, degrees * Math.PI / 180) * ringTurn;
                SelectedCut.Turn = turned;
                CutsEdited();
                return;
            }
            Shape s;
            if (!Shape.TryParse(dragShape, out s)) return;
            Func<double, double> round = x => Snapping ? Math.Round(x / 5) * 5 : Math.Round(x, 1);
            if (ring == 1)
                s.Twist[end] = Math.Max(-Shape.MaxTwist, Math.Min(Shape.MaxTwist, round(s.Twist[end] - ringTotal * 180 / Math.PI)));
            else
            {
                double degrees = ringTotal * 180 / Math.PI;
                s.Turn(end, ringAxis, round(degrees) * Math.PI / 180);
            }
            text.Clear();
            Use(s);
        }

        // ---- drawing ----

        static readonly Color CutColor = new Color(1, 0.6f, 0.15f);
        static Color AxisColor(int axis) => axis == 0 ? Color.red : axis == 1 ? Color.green : new Color(0.3f, 0.5f, 1);

        void DrawRings()
        {
            if (!HasRings) return;
            Vector3 centre;
            Transform basis;
            RingFrame(out centre, out basis);
            if (Cam.WorldToScreenPoint(centre).z <= 0) return;
            for (int i = 0; i < 3; i++)
            {
                if (ring >= 0 && i != ring) continue;
                Vector2[] line = RingLine(i, centre, basis);
                bool active = i == ring || ring < 0 && i == hoverRing;
                for (int k = 0; k + 1 < line.Length; k++) Line(line[k], line[k + 1], active ? Color.yellow : AxisColor(i), active ? 4 : 2.5f);
            }
            if (!PlacingCut(CutTool.Turn)) return;          // DrawLabel tells about the ends
            if (ring >= 0) MouseLabel("Rotate X " + Degrees(SelectedCut.TurnX) + "  Y " + Degrees(SelectedCut.TurnY) + "  Z " + Degrees(SelectedCut.TurnZ)
                + (Snapping ? "" : "\nCtrl: steps of 5\u00B0"));
            else if (hoverRing >= 0) MouseLabel("Rotate around " + "XYZ"[hoverRing]);
        }

        void DrawCuts()
        {
            if (!cutsOpen) return;
            ModuleShapedTank main = tank.Main;
            foreach (Part p in picked)
                if (p != null) Dot(Kind.Flare, ToScreen(p.transform.position), 14, CutColor, 2);
            if (adding)
            {
                if (!overPanel) MouseLabel(picked.Count == 0 ? "Click the cutting parts, then press Enter\nEnter alone makes a new one" : picked.Count + " picked. Enter to finish");
                return;
            }
            // Outlines, because most of a cutting part is hidden inside the part.
            CutPart selected = SelectedCut;
            if (selected != null)
            {
                List<Placement> places = selected.Placements();
                for (int i = 0; i < places.Count && i < 24; i++) CutOutline(main, selected.Shape, places[i], i == 0 ? 0.9f : 0.4f);
            }
            for (int i = 0; i < main.Cuts.Count; i++)
            {
                Vector3 centre = main.ToWorld(main.Cuts[i].Position);
                if (Cam.WorldToScreenPoint(centre).z <= 0 || i == cutIndex && cutTool == CutTool.Shape) continue;
                Vector2 at = ToScreen(centre);
                if (i == cutIndex && cutTool == CutTool.Move)
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if (cutArrow >= 0 && cutArrow != axis) continue;
                        Vector2 tip = CutArrowTip(centre, axis);
                        ArrowLine(at, tip, cutArrow == axis || hoverCut == axis ? Color.yellow : AxisColor(axis));
                    }
                bool hovered = hoverCut == (i == cutIndex ? FreeMove : OtherCut + i) || i == cutIndex && cutArrow == FreeMove;
                if (hovered) Dot(Kind.Flare, at, 19, Color.white, 2);
                Dot(Kind.Flare, at, i == cutIndex ? 13 : 10, main.Cuts[i].On ? CutColor : Color.white, i == cutIndex ? 2 : 1.4f);
            }
            if (cutArrow >= 0)
                MouseLabel("X " + Number(selected.Position.x) + "  Y " + Number(selected.Position.y) + "  Z " + Number(selected.Position.z) + " m" + (Snapping ? "" : "\nCtrl: round values"));
            else if (hoverCut >= OtherCut) MouseLabel("Cut " + (hoverCut - OtherCut + 1) + ": click to select");
            else if (hoverCut == FreeMove) MouseLabel("Drag to move cut " + (cutIndex + 1));
        }

        void CutOutline(ModuleShapedTank main, Shape s, Placement place, float strength)
        {
            int per = Math.Max(2, 16 / s.Curves);
            V3[] low = s.Ring(0, per), high = s.Ring(1, per);
            Func<V3, Vector3> world = v => main.ToWorld(place.Apply(v));
            for (int k = 0; k < low.Length; k++)
            {
                if (k % (per + 1) == 0) WorldLine(world(low[k]), world(high[k]), strength * 0.6f);
                if (k % (per + 1) == per) continue;
                WorldLine(world(low[k]), world(low[k + 1]), strength);
                WorldLine(world(high[k]), world(high[k + 1]), strength);
            }
        }

        static void WorldLine(Vector3 a, Vector3 b, float strength)
        {
            if (Cam.WorldToScreenPoint(a).z > 0 && Cam.WorldToScreenPoint(b).z > 0) Line(ToScreen(a), ToScreen(b), CutColor, 1.5f, strength);
        }

        // ---- the panel ----

        void DrawCutPanel()
        {
            if (!cutsOpen) { viewCuts = false; return; }
            if (Event.current.type == EventType.Layout)
            {
                viewCuts = true;
                viewAdding = adding;
                viewCutCount = tank.Main.Cuts.Count;
                viewCutIndex = cutIndex;
                viewPicked = picked.Count;
                string now = string.Join(",", new[] { viewAdding.ToString(), viewCutCount.ToString(), viewCutIndex.ToString(), viewFolded, viewMessage.ToString(), message });
                if (now != cutLayout) { cutLayout = now; cutWindow.height = 10; }
            }
            if (!viewCuts) return;
            cutWindow.width = CutWidth;
            cutWindow = GUILayout.Window(GetInstanceID() + 2, cutWindow, CutWindow, "Cut panel", HighLogic.Skin.window);
            cutWindow.x = Mathf.Clamp(cutWindow.x, 60 - cutWindow.width, PanelsWide - 60);
            cutWindow.y = Mathf.Clamp(cutWindow.y, 0, PanelsHigh - 40);
        }

        void CutWindow(int id)
        {
            if (Event.current.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            CutControls();
            GUILayout.Label(CutWarning, warningStyle);
            if (Event.current.type == EventType.Repaint)
            {
                cutTooltip = GUI.tooltip;
                cutFocus = GUI.GetNameOfFocusedControl().StartsWith(Control);
            }
            GUI.DragWindow();
        }

        const string CutWarning = "Careful: cutting uses the CPU. Too many cutting parts or copies at once can freeze the game for a while, "
            + "and lower the frame rate while you edit.";

        void CutControls()
        {
            if (viewAdding)
            {
                GUILayout.Label("Click the parts that will cut, then press Enter.\nOr press Enter right away for a new cutting part.");
                GUILayout.BeginHorizontal();
                bool done = GUILayout.Button(viewPicked == 0 ? "New cutting part" : viewPicked == 1 ? "Use this part" : "Use these " + viewPicked + " parts");
                bool cancel = GUILayout.Button("Cancel", GUILayout.Width(90));
                GUILayout.EndHorizontal();
                if (viewMessage) GUILayout.Label(message);
                if (done && adding) FinishAdding();
                else if (cancel) StopAdding();
                return;
            }
            GUILayout.BeginHorizontal();
            bool start = GUILayout.Button(new GUIContent("Add cutting parts", "Pick parts of the craft, or make a new one"));
            bool close = GUILayout.Button("Close", GUILayout.Width(90));
            GUILayout.EndHorizontal();
            if (start) { StartAdding(); return; }
            if (close) { CloseCuts(); return; }

            if (viewCutCount == 0) GUILayout.Label("Cutting parts take holes out of this part. The holes are only for show: mass, fuel, drag and collisions stay the same.");
            else if (!CutList()) return;

            CutPart cut = SelectedCut;
            if (cut == null || viewCutIndex < 0) { if (viewMessage) GUILayout.Label(message); return; }
            if (!CutTools(cut)) return;
            if (viewMessage) GUILayout.Label(message);
        }

        // False if the list changed, so the rest of this event is skipped.
        bool CutList()
        {
            const int shown = 7;
            bool scrolls = viewCutCount + 1 > shown;
            if (scrolls) cutScroll = GUILayout.BeginScrollView(cutScroll, GUILayout.Height(shown * 25));
            int select = -2, delete = -1, toggle = -1;
            if (GUILayout.Toggle(viewCutIndex < 0, new GUIContent("The part itself", "Edit the part again in the main panel"), smallStyle) && viewCutIndex >= 0) select = -1;
            for (int i = 0; i < viewCutCount; i++)
            {
                CutPart c = i < tank.Main.Cuts.Count ? tank.Main.Cuts[i] : null;
                GUILayout.BeginHorizontal();
                string name = "Cut " + (i + 1) + (c != null && c.Repeats ? "  (with copies)" : "");
                if (GUILayout.Toggle(i == viewCutIndex, new GUIContent(name, "Edit this cutting part in the main panel"), smallStyle) && i != viewCutIndex) select = i;
                if (GUILayout.Toggle(c != null && c.On, new GUIContent("On", "Switch this cut off for a while"), GUILayout.Width(45)) != (c != null && c.On)) toggle = i;
                if (GUILayout.Button(new GUIContent("Delete", "Remove this cutting part"), smallStyle, GUILayout.Width(55))) delete = i;
                GUILayout.EndHorizontal();
            }
            if (scrolls) GUILayout.EndScrollView();
            if (delete >= 0) { DeleteCut(delete); return false; }
            if (toggle >= 0) { tank.Main.Cuts[toggle].On = !tank.Main.Cuts[toggle].On; CutsEdited(); }
            if (select > -2) { SelectCut(select); return false; }
            return true;
        }

        bool CutTools(CutPart cut)
        {
            bool changed = false;
            GUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent("In the 3D view:", "Move: arrows\nRotate: rings\nShape: the points and handles"), GUILayout.Width(100));
            cutTool = (CutTool)GUILayout.Toolbar((int)cutTool, new[] { "Move", "Rotate", "Shape" });
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool duplicate = GUILayout.Button(new GUIContent("Duplicate", "A second, independent cutting part like this one"));
            if (GUILayout.Button(new GUIContent("Cut through", "Make it long enough to go all the way through")))
            {
                cut.ReachThrough(Extent(tank.Main.Shape));
                changed = true;
            }
            if (GUILayout.Button(new GUIContent("Centre", "Move it to the middle of the part")))
            {
                cut.Position = (tank.Main.Shape.Center(0) + tank.Main.Shape.Center(1)) * 0.5;
                changed = true;
            }
            GUILayout.EndHorizontal();

            if (Section("cut-place", "Position and direction"))
            {
                Shape main = tank.Main.Shape;
                double far = Math.Ceiling(Math.Max(main.Length, 2 * Math.Abs(main.Nodes[0, 0][Param.Radius])));
                foreach (Field f in new[] {
                    CutField("Position X", cut.Position.x, -far, far, v => cut.Position.x = v),
                    CutField("Position Y", cut.Position.y, -far, far, v => cut.Position.y = v),
                    CutField("Position Z", cut.Position.z, -far, far, v => cut.Position.z = v),
                    CutField("Rotate X", cut.TurnX, -180, 180, v => cut.TurnX = v),
                    CutField("Rotate Y", cut.TurnY, -180, 180, v => cut.TurnY = v),
                    CutField("Rotate Z", cut.TurnZ, -180, 180, v => cut.TurnZ = v) }) Row(f, false);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Point it along:", GUILayout.Width(100));
                if (GUILayout.Button("X")) { cut.TurnX = cut.TurnY = 0; cut.TurnZ = 90; changed = true; }
                if (GUILayout.Button(new GUIContent("Y", "Along the part"))) { cut.TurnX = cut.TurnY = cut.TurnZ = 0; changed = true; }
                if (GUILayout.Button("Z")) { cut.TurnX = 90; cut.TurnY = cut.TurnZ = 0; changed = true; }
                GUILayout.EndHorizontal();
            }

            if (Section("cut-mirror", "Mirror across the part's middle"))
            {
                GUILayout.BeginHorizontal();
                bool x = GUILayout.Toggle(cut.MirrorX, new GUIContent("X", "The same cut on the other side of the part, left and right"));
                bool y = GUILayout.Toggle(cut.MirrorY, new GUIContent("Y", "The same cut at the other end of the part"));
                bool z = GUILayout.Toggle(cut.MirrorZ, new GUIContent("Z", "The same cut on the other side of the part, front and back"));
                GUILayout.EndHorizontal();
                if (x != cut.MirrorX || y != cut.MirrorY || z != cut.MirrorZ)
                {
                    cut.MirrorX = x;
                    cut.MirrorY = y;
                    cut.MirrorZ = z;
                    changed = true;
                }
            }

            if (Section("cut-row", "Copies in a row"))
            {
                Row(CutField("How many", cut.Row, 1, 12, v => cut.Row = Whole(v, cut.Row, CutPart.MaxRow)), false);
                foreach (Field f in new[] {
                    CutField("Step X", cut.Step.x, -2, 2, v => cut.Step.x = v),
                    CutField("Step Y", cut.Step.y, -2, 2, v => cut.Step.y = v),
                    CutField("Step Z", cut.Step.z, -2, 2, v => cut.Step.z = v) }) Row(f, false);
            }

            if (Section("cut-circle", "Copies in a circle"))
            {
                Row(CutField("How many times", cut.Circle, 1, 24, v => cut.Circle = Whole(v, cut.Circle, CutPart.MaxCircle)), false);
                Row(CutField("Degrees", cut.Spread, -360, 360, v => cut.Spread = Math.Max(-360, Math.Min(360, v))), false);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Around:", GUILayout.Width(100));
                int axis = GUILayout.Toolbar(cut.CircleAxis, new[] { "X", "Y (the part)", "Z" });
                GUILayout.EndHorizontal();
                if (axis != cut.CircleAxis) { cut.CircleAxis = axis; changed = true; }
            }
            GUI.enabled = cut.Repeats;
            bool separate = GUILayout.Button(new GUIContent("Make the copies separate", "Turns the mirrored and repeated copies into cutting parts of their own"));
            GUI.enabled = true;

            if (changed) CutsEdited();
            if (duplicate) { DuplicateCut(); return false; }
            if (separate) { SeparateCut(); return false; }
            return true;
        }

        Field CutField(string name, double value, double min, double max, Action<double> set) =>
            F(name, "", value, min, max, v => { set(v); CutsEdited(); });

        // Numbers of copies. A step of a half goes to the next whole one.
        static int Whole(double value, int before, int max) =>
            Math.Max(1, Math.Min(max, (int)(value > before ? Math.Ceiling(value) : Math.Floor(value))));
    }
}
