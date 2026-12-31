using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProceduralShapes
{
    // The window (full and compact tabs), its actions, and the keyboard shortcuts.
    public partial class ShapeEditor
    {
        const float FullWidth = 440, CompactWidth = 292;
        const string Control = "PPS_";          // prefix of our text boxes
        string tooltip = "", layout = "";
        bool unfocus, typing, ownFocus, cutFocus, settingsChanged;
        // What the window's set of controls depends on. Fixed at each Layout event, because
        // IMGUI requires the same controls in the click or repaint event that follows.
        bool viewCompact, viewSingle, viewHollow, viewNeighbour, viewMessage, viewSettings;
        bool settingsOpen;
        string viewFolded = "";
        int settling;
        Symmetry viewMode;
        int viewCount;
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        GUIStyle iconStyle, smallStyle, smallLabel, warningStyle, headerStyle, tipStyle;

        // ---- actions, shared by both tabs and the shortcuts ----

        void Undo() { if (history.CanUndo) LoadState(history.Undo()); }
        void Redo() { if (history.CanRedo) LoadState(history.Redo()); }
        void CopyShape() { clipboard = tank.Shape.Serialize(); Say("Shape copied"); }
        void PasteShape() { if (clipboard != null) Load(clipboard); }
        void ToggleGimbal() { Settings.Gimbal = !Settings.Gimbal; Settings.Save(); }
        void ToggleShowAll() { Settings.ShowAll = !Settings.ShowAll; hidden = false; Settings.Save(); }
        void ToggleHidden() { hidden = !hidden; }
        void ToggleRightClick() { Settings.OpenOnRightClick = !Settings.OpenOnRightClick; Settings.Save(); }
        void SwitchTab() { Settings.Compact = !Settings.Compact; Settings.Save(); tooltip = ""; }
        void CloseEditor() { CloseCuts(); tank = null; openId = 0; tooltip = ""; hidden = settingsOpen = false; }

        void SetEnd(int newEnd)
        {
            if (newEnd == end) return;
            var moved = new List<int>();
            // To the points in the same place, or the closest ones if that end has another number of points.
            Func<int, int> opposite = id => id / Shape.MaxNodes == newEnd ? id : Shape.Id(newEnd, tank.Shape.Across(1 - newEnd, id % Shape.MaxNodes));
            foreach (int sel in selection) moved.Add(opposite(sel));
            primary = opposite(primary);
            selection.Clear();
            selection.UnionWith(moved);
            gimbalKind = Kind.Node;
            text.Clear();
        }

        void StepPoint(int direction)
        {
            SelectOnly(Shape.Id(end, (node + direction + tank.Shape.CountAt(end)) % tank.Shape.CountAt(end)));
            gimbalKind = Kind.Node;
        }

        void ClickPoint(int n, bool add)
        {
            if (add) Toggle(Shape.Id(end, n));
            else SelectOnly(Shape.Id(end, n));
            gimbalKind = Kind.Node;
        }

        void SelectAll()
        {
            for (int n = 0; n < tank.Shape.CountAt(end); n++) selection.Add(Shape.Id(end, n));
            text.Clear();
        }

        void ToggleSelectAll()
        {
            for (int n = 0; n < tank.Shape.CountAt(end); n++)
                if (!selection.Contains(Shape.Id(end, n))) { SelectAll(); return; }
            SelectOnly(primary);
        }

        void ChangeCount(int change)
        {
            Shape s = tank.Shape;
            int count = s.CountAt(end) + change;
            if (count < Shape.MinNodes || count > Shape.MaxNodes) return;
            SetCount(s, count);
            Reselect(Shape.Id(end, node < count ? node : 0));
            Commit();
            if (!linkEnds) Say("Bottom end: " + s.CountAt(0) + " points, top end: " + s.CountAt(1));
        }

        // Both ends while they have the same cross-section, or else only the edited one.
        void SetCount(Shape s, int count)
        {
            if (linkEnds) s.SetNodeCount(count);
            else s.SetNodeCount(end, count);
        }

        void ToggleLink()
        {
            Shape s = tank.Shape;
            linkEnds = !linkEnds;
            if (!linkEnds || s.SameCounts) return;
            // The higher number, so that neither end loses detail.
            int count = Math.Max(s.CountAt(0), s.CountAt(1));
            s.SetNodeCount(count);
            text.Clear();
            Commit();
            Say("Both ends now have " + count + " points");
        }

        void SetHollow(bool hollow) { tank.Shape.Hollow = hollow; Commit(); }

        void SetHandleMode(HandleMode mode)
        {
            tank.Shape.SetMode(Ids(Targets(linkEnds)), mode, symmetry);
            text.Clear();
            Commit();
        }

        // A match button was clicked. With the right mouse button, the number of points is matched too.
        void MatchClicked(bool size, bool curvature, bool closest = false) => Match(size, curvature, Event.current.button == 1, closest);

        const string MatchPointsTip = "\nRight-click: also take over its number of points";

        // Fits this end to the neighbour, and the other end too while both have the same cross-section.
        // The number of points stays as it is, unless asked for. closest: each point goes to the nearest
        // place on the neighbour's edge, but only if that is within the distance set in the panel.
        void Match(bool size, bool curvature, bool points = false, bool closest = false)
        {
            int otherEnd;
            ModuleShapedTank other = tank.Neighbour(end, out otherEnd);
            if (other == null) { Say("No procedural shape part on this end"); return; }
            Shape s = tank.Shape.Copy();
            int theirs = other.Shape.CountAt(otherEnd);
            points &= s.CountAt(end) != theirs;
            if (points) SetCount(s, theirs);
            int count = s.CountAt(end);
            var matched = new List<int>();
            for (int n = 0; n < count; n++) matched.Add(n);
            if (closest)
            {
                double reach = Settings.MatchDistance;
                if (size) matched = s.MatchSizeNear(end, other.Shape, otherEnd, tank.MapFrom(other), reach);
                if (curvature) matched = s.MatchCurvatureNear(end, other.Shape, otherEnd, tank.MapFrom(other), reach);
                if (matched.Count == 0) { Say("No point is within " + Number(reach) + " m of the attached part's edge"); return; }
            }
            else
            {
                if (size) s.MatchSize(end, other.Shape, otherEnd, tank.MapFrom(other));
                if (curvature) s.MatchCurvature(end, other.Shape, otherEnd, tank.MapFrom(other));
            }
            if (linkEnds)
            {
                s.CopyToOtherEnd(end, matched, size, curvature);
                if (size && s.Hollow && other.Shape.Hollow) s.Wall[1 - end] = s.Wall[end];
            }
            tank.Shape = s;
            if (points) Reselect(Shape.Id(end, node < count ? node : 0));
            text.Clear();
            Commit();
            if (closest) Say("Matched " + matched.Count + " of " + count + " points" + (linkEnds ? ", on both ends" : "")
                + (matched.Count < count ? "; the others are further away than " + Number(Settings.MatchDistance) + " m" : ""));
            else if (points) Say("Matched, now with " + count + " points");
            else if (count < theirs) Say("Matched with " + count + " points; the other part has " + theirs);
        }

        // Joins the selected points on one line, or all points of this end if only one or none is selected.
        void Collapse(bool alongZ)
        {
            var all = new List<int>();
            for (int n = 0; n < tank.Shape.CountAt(end); n++) all.Add(Shape.Id(end, n));
            bool whole = Single || all.TrueForAll(selection.Contains);
            Shape s = tank.Shape.Copy();
            s.Collapse(whole ? all : Ids(Targets(linkEnds)), alongZ);
            if (Math.Abs(MeshData.Build(s).Volume) < 0.001 * Math.Abs(MeshData.Build(tank.Shape).Volume))
            {
                Say("That would leave the part without any volume.\nKeep the other end open, or flatten it the other way");
                return;
            }
            // As with a nose cone: both ends flat would leave nothing.
            if (whole) linkEnds = false;
            tank.Shape = s;
            text.Clear();
            Commit();
            Say(whole ? "Collapsed the whole " + (end == 0 ? "bottom" : "top") + " end" : "Collapsed the selected points");
        }

        void ApplyProfile(Profile profile)
        {
            for (int e = 0; e < 2; e++) if (linkEnds || e == end) tank.Shape.ApplyProfile(e, profile);
            text.Clear();
            Commit();
        }

        void CopyOpposite(MirrorPlane plane)
        {
            if (selection.Count == 0) { Say("Select a point first"); return; }
            int written = tank.Shape.MirrorToOpposite(selection, primary, plane, linkEnds);
            if (written == 0) { Say("The selected point is on the mirror line, so it has no opposite"); return; }
            text.Clear();
            Commit();
        }

        void RestoreSymmetry(MirrorPlane plane)
        {
            bool chosen = selection.Count > 0 && (plane == MirrorPlane.X
                ? Math.Abs(Math.Cos(tank.Shape.Angle(end, node))) : Math.Abs(Math.Sin(tank.Shape.Angle(end, node)))) > 1e-6;
            tank.Shape.RestoreSymmetry(plane, chosen ? node : -1, end);
            Say("Symmetric across " + plane + (chosen ? ", like the side of point " + (node + 1) : ", halfway between both sides"));
            text.Clear();
            Commit();
        }

        void CopyRadial()
        {
            if (selection.Count == 0) { Say("Select a point first"); return; }
            tank.Shape.CopyToAll(primary, linkEnds);
            text.Clear();
            Commit();
        }

        void ToggleTurnLock() { turnLocked = !turnLocked; Say(turnLocked ? "The ends keep their direction" : "Pull a point along the part to tilt the end,\nor click the pink square for the rings"); }

        void SquareSides()
        {
            tank.Shape.SquareSides(Single ? null : Ids(Targets(linkEnds)));
            text.Clear();
            Commit();
        }

        void Straighten()
        {
            tank.Shape.Straighten(Single ? null : Ids(Targets(linkEnds)));
            text.Clear();
            Commit();
        }

        void NoseCone() { tank.Shape.NoseCone(end); linkEnds = false; Prune(tank.Shape); text.Clear(); Commit(); }
        void ResetShape() { tank.ResetShape(); Prune(tank.Shape); text.Clear(); }

        // Point counts that divide the number of points, for radial symmetry.
        List<int> Orders()
        {
            var orders = new List<int>();
            for (int k = 2; k <= viewCount; k++)
                if (viewCount % k == 0) orders.Add(k);
            return orders;
        }

        // ---- the numbers ----

        class Field
        {
            public string Name, Icon;
            public double Value, Min, Max;
            public Action<double> Set;
        }

        static Field F(string name, string icon, double value, double min, double max, Action<double> set) =>
            new Field { Name = name, Icon = icon, Value = value, Min = min, Max = max, Set = set };

        Field PointField(string name, string icon, Param p, double min, double max) =>
            F(name, icon, tank.Shape.Nodes[end, node][p], min, max, v =>
            {
                bool link = linkEnds && p != Param.Flare && p != Param.FlareLength;
                tank.Shape.Set(Targets(link), p, v, symmetry);
                Commit();
            });

        List<Field> SizeFields()
        {
            Shape s = tank.Shape;
            var list = new List<Field>
            {
                F("Length", "length", s.Length, tank.MinLength, Math.Min(10, tank.LengthLimit), v =>
                {
                    s.Length = Math.Max(tank.MinLength, Math.Min(tank.MaxLength, v));
                    Commit();
                }),
                F("Diameter", "diameter", s.Nodes[end, node][Param.Radius] * 2, 0, Math.Min(10, tank.WidthLimit), SetDiameter)
            };
            if (viewHollow)
                list.Add(F("Wall thickness", "wall", s.Wall[end], 0.01, 1, v =>
                {
                    for (int e = 0; e < 2; e++) if (linkEnds || e == end) s.Wall[e] = Math.Max(0.01, v);
                    Commit();
                }));
            return list;
        }

        void SetDiameter(double v)
        {
            Shape s = tank.Shape;
            double radius = Math.Max(0, v / 2);
            if (Single)
                // Round sizing: every point of the end. 0 makes a point.
                for (int e = 0; e < 2; e++)
                {
                    if (e != end && !linkEnds) continue;
                    var all = new List<Target>();
                    for (int n = 0; n < s.CountAt(e); n++) all.Add(new Target { Id = Shape.Id(e, n) });
                    s.Set(all, Param.Radius, radius);
                    s.Set(all, Param.Slide, 0);
                }
            else s.Set(Targets(linkEnds), Param.Radius, radius);
            text.Clear();
            Commit();
        }

        List<Field> PointFields() => new List<Field>
        {
            PointField("Node radius", "radius", Param.Radius, 0, 5),
            PointField("Sideways", "slide", Param.Slide, -3, 3),
            PointField("In length", "in-length", Param.InLength, 0, Shape.MaxHandle),
            PointField("In angle", "in-angle", Param.InAngle, -Shape.MaxAngle, Shape.MaxAngle),
            PointField("Out length", "out-length", Param.OutLength, 0, Shape.MaxHandle),
            PointField("Out angle", "out-angle", Param.OutAngle, -Shape.MaxAngle, Shape.MaxAngle),
            PointField("Side tilt", "tilt", Param.Flare, -85, 85),
            PointField("Side handle", "side-handle", Param.FlareLength, 0, 1)
        };

        List<Field> OffsetFields() => new List<Field>
        {
            F("Offset X", "offset-x", tank.Shape.OffX[end], -3, 3, v => { tank.Shape.OffX[end] = v; Commit(); }),
            F("Offset Z", "offset-z", tank.Shape.OffZ[end], -3, 3, v => { tank.Shape.OffZ[end] = v; Commit(); })
        };

        List<Field> TurnFields() => new List<Field>
        {
            F("Tilt X", "tilt-x", tank.Shape.TiltX[end], -Shape.MaxTilt, Shape.MaxTilt, v => { tank.Shape.SetTilt(end, v, tank.Shape.TiltZ[end]); Commit(); }),
            F("Tilt Z", "tilt-z", tank.Shape.TiltZ[end], -Shape.MaxTilt, Shape.MaxTilt, v => { tank.Shape.SetTilt(end, tank.Shape.TiltX[end], v); Commit(); }),
            F("Twist", "twist", tank.Shape.Twist[end], -180, 180, v => { tank.Shape.Twist[end] = Math.Max(-Shape.MaxTwist, Math.Min(Shape.MaxTwist, v)); Commit(); })
        };

        Field DistanceField() => F("Threshold", "threshold", Settings.MatchDistance, 0, 2, v =>
        {
            Settings.MatchDistance = Mathf.Clamp((float)v, 0, Settings.MaxMatchDistance);
            settingsChanged = true;
        });

        // Back in the middle and level.
        void LevelEnd()
        {
            Shape s = tank.Shape;
            s.OffX[end] = s.OffZ[end] = s.TiltX[end] = s.TiltZ[end] = s.Twist[end] = 0;
            text.Clear();
            Commit();
        }

        string CutsLabel => cutsOpen ? "Close cut panel" : tank.Main.Cuts.Count == 0 ? "Cut panel" : "Cut panel (" + tank.Main.Cuts.Count + ")";
        const string CutsTip = "Cut holes into this part, using other parts";

        // Amount a [<] or [>] button adds, depending on the key held.
        static double Step()
        {
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr)) return 0.01;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) return 0.1;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return 1;
            return 0.5;
        }

        // An arrow beside a slider. Only right-clicks count: KSP uses Alt+left-click to copy parts.
        static bool StepButton(string arrow, string verb, float width)
        {
            Rect rect = GUILayoutUtility.GetRect(new GUIContent(arrow), GUI.skin.button, GUILayout.Width(width));
            string tip = "Right-click to " + verb + " by 0.5\nHold Shift for 1, Ctrl for 0.1, Alt for 0.01";
            GUI.Label(rect, new GUIContent(arrow, tip), GUI.skin.button);
            Event e = Event.current;
            if (!GUI.enabled || e.type != EventType.MouseDown || !rect.Contains(e.mousePosition)) return false;
            e.Use();                                   // a left click does nothing, not even drag the window
            return e.button == 1;
        }

        // Label or icon, buttons, slider and text box. Typed and stepped values may exceed the slider range.
        void Row(Field f, bool compact)
        {
            double value = f.Value, result = value;
            GUILayout.BeginHorizontal();
            if (compact) GUILayout.Label(Content(f.Icon, f.Name, f.Name), GUIStyle.none, GUILayout.Width(24), GUILayout.Height(24));
            else GUILayout.Label(f.Name, GUILayout.Width(100));
            int direction = 0;
            if (StepButton("<", "decrease", compact ? 22 : 24)) direction = -1;
            float min = (float)f.Min, max = (float)f.Max;
            float shown = Mathf.Clamp((float)value, min, max);
            float slid = GUILayout.HorizontalSlider(shown, min, max, GUILayout.Width(compact ? 105 : 160));
            if (StepButton(">", "increase", compact ? 22 : 24)) direction = 1;
            if (slid != shown) { result = Math.Round(slid, 3); text.Remove(f.Name); GUI.FocusControl(null); }
            if (direction != 0) { result = Math.Round(value + direction * Step(), 3); text.Remove(f.Name); GUI.FocusControl(null); }
            string buffer;
            if (!text.TryGetValue(f.Name, out buffer)) buffer = result.ToString("0.###", CultureInfo.InvariantCulture);
            bool enter = Event.current.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == Control + f.Name
                         && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            GUI.SetNextControlName(Control + f.Name);
            string typed = GUILayout.TextField(buffer, GUILayout.Width(compact ? 52 : 60));
            if (typed != buffer) text[f.Name] = typed;
            if (enter)
            {
                double parsed;
                if (double.TryParse(typed.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                    && !double.IsNaN(parsed) && !double.IsInfinity(parsed)) result = parsed;
                text.Remove(f.Name);
                GUIUtility.keyboardControl = 0;        // done typing: the shortcuts work again
                Event.current.Use();
            }
            GUILayout.EndHorizontal();
            if (result != value) f.Set(result);
        }

        // ---- shared pieces ----

        const string SettingsTip = "Size and layout of this panel, opacity of the handles";

        // Shown in place of the sections: what is set once and then left alone.
        void SettingsPanel()
        {
            if (GUILayout.Button("Back")) settingsOpen = false;

            GUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent("Panel:", "With names, or smaller with icons" + Settings.Hint("tab")), GUILayout.Width(70));
            int tab = GUILayout.Toolbar(Settings.Compact ? 1 : 0, new[] { "Full", "Compact" });
            if (tab != (Settings.Compact ? 1 : 0)) SwitchTab();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("UI scale:", GUILayout.Width(70));
            if (GUILayout.Button(new GUIContent("-", "Smaller panels"), GUILayout.Width(40))) SetScale(Settings.Scale - 0.05f);
            GUILayout.Label((Settings.Scale * 100).ToString("0") + "%", GUILayout.Width(45));
            if (GUILayout.Button(new GUIContent("+", "Larger panels"), GUILayout.Width(40))) SetScale(Settings.Scale + 0.05f);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(new GUIContent("Opacity:", "Of the points and handles"), GUILayout.Width(70));
            float opacity = Mathf.Round(GUILayout.HorizontalSlider(Settings.Opacity, 0, 100, GUILayout.Width(130)));
            GUILayout.Label(opacity.ToString("0") + "%", GUILayout.Width(45));
            GUILayout.EndHorizontal();
            if (opacity != Settings.Opacity) { Settings.Opacity = opacity; settingsChanged = true; }

            if (GUILayout.Toggle(Settings.OpenOnRightClick, "Open on right-click") != Settings.OpenOnRightClick) ToggleRightClick();
        }

        // The panels keep their place on the screen.
        void SetScale(float scale)
        {
            scale = Mathf.Clamp(Mathf.Round(scale * 20) / 20, Settings.MinScale, Settings.MaxScale);
            float change = Settings.Scale / scale;
            window.x *= change; window.y *= change;
            cutWindow.x *= change; cutWindow.y *= change;
            Settings.Scale = scale;
            Settings.Save();
        }

        // A heading that folds its section away. The choice is remembered: the list holds the sections that
        // are not as they start out.
        bool Section(string name, string title, bool startsOpen = true)
        {
            bool open = viewFolded.Contains("," + name + ",") != startsOpen;
            if (GUILayout.Button(new GUIContent((open ? "-  " : "+  ") + title, open ? "" : "Click to open"), headerStyle, GUILayout.Height(20)))
            {
                if (!Settings.Folded.Remove(name)) Settings.Folded.Add(name);
                Settings.Save();
            }
            return open;
        }

        string EndName => linkEnds ? "both ends" : end == 0 ? "bottom end" : "top end";

        string PointTitle => selection.Count == 0 ? "Point values: click a point"
            : selection.Count == 1 ? "Point " + (node + 1) + " values" : "Values of " + selection.Count + " points";

        // Greyed out while no point is selected.
        void PointRows(bool compact)
        {
            bool onMirror = symmetry.Mode == Symmetry.Mirror && tank.Shape.OnMirror(end, node, symmetry);
            foreach (Field f in PointFields())
            {
                // A point on the mirror line cannot leave it sideways.
                GUI.enabled = selection.Count > 0 && !(onMirror && f.Name == "Sideways");
                Row(f, compact);
            }
            GUI.enabled = true;
        }

        void PointGrid(float width)
        {
            for (int row = 0; row < viewCount; row += 8)
            {
                GUILayout.BeginHorizontal();
                for (int n = row; n < Math.Min(row + 8, viewCount); n++)
                {
                    bool was = selection.Contains(Shape.Id(end, n));
                    if (GUILayout.Toggle(was, (n + 1).ToString(), smallStyle, GUILayout.Width(width)) != was)
                        ClickPoint(n, Event.current.shift || Event.current.control);
                }
                GUILayout.EndHorizontal();
            }
        }

        // ---- full tab ----

        // Both tabs have the same sections in the same order, from the whole part down to one point.
        void FullPanel()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Undo")) Undo();
            if (GUILayout.Button("Redo")) Redo();
            if (GUILayout.Button(new GUIContent("Copy", "Copy the whole shape"))) CopyShape();
            if (GUILayout.Button(new GUIContent("Paste", "Paste the copied shape onto this part"))) PasteShape();
            if (GUILayout.Button(new GUIContent("Reset", "Back to a plain cylinder"))) ResetShape();
            if (GUILayout.Button("Close")) CloseEditor();
            GUILayout.EndHorizontal();
            if (tank == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label(summary);
            bool cuts = GUILayout.Button(new GUIContent(CutsLabel, CutsTip), GUILayout.Width(110));
            if (GUILayout.Button(new GUIContent("Settings", SettingsTip), GUILayout.Width(75))) settingsOpen = true;
            GUILayout.EndHorizontal();
            if (cuts) { ToggleCuts(); return; }

            if (Section("view", "View"))
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button((hidden ? "Show handles" : "Hide handles") + Settings.Hint("hideHandles"), GUILayout.Width(140))) ToggleHidden();
                if (GUILayout.Toggle(Settings.Gimbal, "Move gimbal" + Settings.Hint("gimbal")) != Settings.Gimbal) ToggleGimbal();
                if (GUILayout.Toggle(Settings.ShowAll, new GUIContent("All handles" + Settings.Hint("showAll"), "Show the handles of every point, from every angle")) != Settings.ShowAll) ToggleShowAll();
                GUILayout.EndHorizontal();
            }

            if (Section("size", "Size"))
            {
                bool hollow = GUILayout.Toggle(tank.Shape.Hollow, "Hollow");
                if (hollow != tank.Shape.Hollow) SetHollow(hollow);
                foreach (Field f in SizeFields()) Row(f, false);
            }

            if (Section("symmetry", "Symmetry"))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("While editing:", "Other points follow the one you move" + Settings.Hint("symmetry")), GUILayout.Width(100));
                symmetry.Mode = (Symmetry)GUILayout.Toolbar((int)symmetry.Mode, new[] { "Off", "Radial", "Mirror" });
                GUILayout.EndHorizontal();
                if (viewMode != Symmetry.Off)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("", GUILayout.Width(100));
                    if (viewMode == Symmetry.Mirror)
                        symmetry.Plane = (MirrorPlane)GUILayout.Toolbar((int)symmetry.Plane, new[] { "X", "Z", "X + Z" });
                    else if (!viewSingle) GUILayout.Label("The selected points move together");
                    else
                    {
                        var orders = Orders();
                        int index = Math.Max(0, orders.IndexOf(symmetry.Order));
                        symmetry.Order = orders[GUILayout.Toolbar(index, orders.ConvertAll(k => k + "x").ToArray())];
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("Restore:", GUILayout.Width(100));
                if (GUILayout.Button(new GUIContent("X symmetry", RestoreTip))) RestoreSymmetry(MirrorPlane.X);
                if (GUILayout.Button(new GUIContent("Z symmetry", RestoreTip))) RestoreSymmetry(MirrorPlane.Z);
                GUILayout.EndHorizontal();
            }

            if (Section("end", "End shape: " + EndName))
            {
                SetEnd(GUILayout.Toolbar(end, new[] { "Bottom end", "Top end" }));
                if (GUILayout.Toggle(linkEnds, "Same cross-section at both ends" + Settings.Hint("linkEnds")) != linkEnds) ToggleLink();
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Outline:", "Ready-made cross-sections. Width and number of points stay the same"), GUILayout.Width(100));
                if (GUILayout.Button("Round")) ApplyProfile(Profile.Round);
                if (GUILayout.Button("Oval")) ApplyProfile(Profile.Oval);
                if (GUILayout.Button("Box")) ApplyProfile(Profile.Box);
                if (GUILayout.Button("Flat side")) ApplyProfile(Profile.FlatSide);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Side walls:", GUILayout.Width(100));
                if (GUILayout.Button(new GUIContent("Straight", "Straight lines between the two ends"))) Straighten();
                if (GUILayout.Button(new GUIContent("Square", SquareTip))) SquareSides();
                if (GUILayout.Button(end == 0 ? "Nose at bottom" : "Nose at top")) NoseCone();
                GUILayout.EndHorizontal();
                if (viewNeighbour)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(new GUIContent("Match part:", "Fit this end to the part attached to it"), GUILayout.Width(100));
                    if (GUILayout.Button(new GUIContent("Size", "Same outline as the attached part" + MatchPointsTip))) MatchClicked(true, false);
                    if (GUILayout.Button(new GUIContent("Curvature", "Curves that go on from the attached part" + MatchPointsTip))) MatchClicked(false, true);
                    if (GUILayout.Button(new GUIContent("Both", "Same outline and curves as the attached part" + MatchPointsTip))) MatchClicked(true, true);
                    GUILayout.EndHorizontal();
                }
            }

            if (Section("turn", "Position and rotation: " + (end == 0 ? "bottom end" : "top end")))
            {
                foreach (Field f in OffsetFields()) Row(f, false);
                if (GUILayout.Button(new GUIContent((turnLocked ? "Unlock rotation" : "Lock rotation") + Settings.Hint("lockRotation"), LockTip))) ToggleTurnLock();
                GUI.enabled = !turnLocked;
                foreach (Field f in TurnFields()) Row(f, false);
                GUI.enabled = true;
                if (GUILayout.Button(new GUIContent(end == 0 ? "Straighten the bottom end up" : "Straighten the top end up", "Offset, tilt and twist of this end back to 0"))) LevelEnd();
            }

            if (Section("points", "Points: " + selection.Count + " selected"))
            {
                PointGrid(40);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(new GUIContent("All", "Select all points of this end"))) SelectAll();
                if (GUILayout.Button(new GUIContent("One", "Back to one point. Shift or Ctrl+click adds points"))) SelectOnly(primary);
                GUILayout.Label(new GUIContent((linkEnds ? "Per end: " : "This end: ") + tank.Shape.CountAt(end), CountTip), GUILayout.Width(80));
                if (GUILayout.Button(new GUIContent("-", "Fewer points\n" + CountTip), GUILayout.Width(40))) ChangeCount(-2);
                if (GUILayout.Button(new GUIContent("+", "More points\n" + CountTip), GUILayout.Width(40))) ChangeCount(2);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Copy point to:", GUILayout.Width(100));
                if (GUILayout.Button("X opposite")) CopyOpposite(MirrorPlane.X);
                if (GUILayout.Button("Z opposite")) CopyOpposite(MirrorPlane.Z);
                if (GUILayout.Button("All radially")) CopyRadial();
                GUILayout.EndHorizontal();
            }

            if (Section("values", PointTitle))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Handles:", "Mirrored: same length on both sides\nAligned: own lengths\nBroken: a sharp corner"), GUILayout.Width(100));
                var mode = tank.Shape.Nodes[end, node].mode;
                var newMode = (HandleMode)GUILayout.Toolbar((int)mode, new[] { "Mirrored", "Aligned", "Broken" });
                if (newMode != mode) SetHandleMode(newMode);
                GUILayout.EndHorizontal();
                PointRows(false);
            }

            if (Section("experimental", "Experimental", false))
            {
                GUI.enabled = viewNeighbour;
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Match closest:", ClosestTip), GUILayout.Width(100));
                if (GUILayout.Button(new GUIContent("Size", ClosestSizeTip + MatchPointsTip))) MatchClicked(true, false, true);
                if (GUILayout.Button(new GUIContent("Curvature", ClosestCurveTip + MatchPointsTip))) MatchClicked(false, true, true);
                if (GUILayout.Button(new GUIContent("Both", ClosestBothTip + MatchPointsTip))) MatchClicked(true, true, true);
                GUILayout.EndHorizontal();
                GUI.enabled = true;
                Row(DistanceField(), false);
                GUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Collapse points:", CollapseTip), GUILayout.Width(100));
                if (GUILayout.Button(new GUIContent("Vertically (Z)", "One straight line along the Z axis\n" + CollapseTip))) Collapse(true);
                if (GUILayout.Button(new GUIContent("Horizontally (X)", "One straight line along the X axis\n" + CollapseTip))) Collapse(false);
                GUILayout.EndHorizontal();
            }
        }

        const string ClosestTip = "Fit this end to the part attached to it. Only points closer\nto its edge than the threshold (in metres) change";
        const string ClosestSizeTip = "Match size by closest position:\nmoves each point to the nearest place on the attached part's edge,\nif it is within the threshold";
        const string ClosestCurveTip = "Match curvature by closest position:\ngives each point the curve of the nearest place on the attached part's edge,\nif it is within the threshold. The points stay where they are";
        const string ClosestBothTip = "Match size and curvature by closest position,\nfor the points within the threshold";
        const string CollapseTip = "For the selected points, or for the whole end\nif fewer than two are selected";

        const string CountTip = "On both ends while they have the same cross-section,\notherwise only on the edited end";
        const string LockTip = "Locked: the ends keep their direction.\nUnlocked: turn them with the rings, the sliders,\nor by pulling points along the part";
        const string SquareTip = "Side handles at a right angle to the end faces";
        const string RestoreTip = "Make the whole part the same on both sides again.\nThe side of the selected point is kept";

        // ---- compact tab ----

        // Read straight from the file, so icons also appear after a hot reload and stay sharp
        // at any texture quality setting.
        static Texture2D LoadIcon(string icon)
        {
            string path = Settings.ModFolder + "/Icons/" + icon + ".png";
            try
            {
                var texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                if (texture.LoadImage(File.ReadAllBytes(path))) return texture;
                Debug.LogWarning("[ProceduralShapes] Not a readable image: " + path);
            }
            catch (Exception e) { Debug.LogWarning("[ProceduralShapes] Icon not loaded: " + path + " (" + e.Message + ")"); }
            return null;
        }

        GUIContent Content(string icon, string fallback, string tip)
        {
            Texture2D texture;
            if (!icons.TryGetValue(icon, out texture)) icons[icon] = texture = LoadIcon(icon);
            if (texture != null) return new GUIContent(texture, tip);
            return new GUIContent(fallback.Substring(0, Math.Min(2, fallback.Length)), tip);
        }

        bool Icon(string icon, string tip) =>
            GUILayout.Button(Content(icon, icon, tip), iconStyle, GUILayout.Width(30), GUILayout.Height(28));

        // A toggle button: tinted while on. Returns true when clicked.
        bool Icon(string icon, string tip, bool on)
        {
            Color before = GUI.color;
            if (on) GUI.color = new Color(0.55f, 1, 0.55f);
            bool clicked = GUILayout.Toggle(on, Content(icon, icon, tip), iconStyle, GUILayout.Width(30), GUILayout.Height(28)) != on;
            GUI.color = before;
            return clicked;
        }

        void CompactPanel()
        {
            GUILayout.BeginHorizontal();
            if (Icon("undo", "Undo (Ctrl+Z)")) Undo();
            if (Icon("redo", "Redo (Ctrl+Y)")) Redo();
            GUILayout.Space(8);
            if (Icon("copy", "Copy the whole shape")) CopyShape();
            if (Icon("paste", "Paste the copied shape onto this part")) PasteShape();
            GUILayout.Space(8);
            if (Icon("reset", "Reset to a plain cylinder")) ResetShape();
            GUILayout.FlexibleSpace();
            bool cuts = Icon("cut", CutsTip + Settings.Hint("cutPanel"), cutsOpen);
            if (Icon("close", "Close" + Settings.Hint("open"))) CloseEditor();
            GUILayout.EndHorizontal();
            if (cuts) { ToggleCuts(); return; }
            if (tank == null) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label(summary, smallLabel);
            if (Icon("settings", SettingsTip)) settingsOpen = true;
            GUILayout.EndHorizontal();

            if (Section("view", "View"))
            {
                GUILayout.BeginHorizontal();
                if (Icon("hide", (hidden ? "Show" : "Hide") + " all nodes and handles" + Settings.Hint("hideHandles"), hidden)) ToggleHidden();
                if (Icon("gimbal", "Move gimbal" + Settings.Hint("gimbal"), Settings.Gimbal)) ToggleGimbal();
                if (Icon("showall", "Show the handles of every point, from every angle" + Settings.Hint("showAll"), Settings.ShowAll)) ToggleShowAll();
                GUILayout.EndHorizontal();
            }

            if (Section("size", "Size"))
            {
                foreach (Field f in SizeFields()) Row(f, true);
                GUILayout.BeginHorizontal();
                if (Icon("hollow", "Hollow", tank.Shape.Hollow)) SetHollow(!tank.Shape.Hollow);
                GUILayout.EndHorizontal();
            }

            if (Section("symmetry", "Symmetry"))
            {
                string key = Settings.Hint("symmetry");
                GUILayout.BeginHorizontal();
                if (Icon("sym-off", "Point symmetry off" + key, symmetry.Mode == Symmetry.Off)) symmetry.Mode = Symmetry.Off;
                if (Icon("sym-radial", "Radial symmetry" + key, symmetry.Mode == Symmetry.Radial)) symmetry.Mode = Symmetry.Radial;
                if (Icon("sym-mirror", "Mirror symmetry" + key, symmetry.Mode == Symmetry.Mirror)) symmetry.Mode = Symmetry.Mirror;
                if (viewMode == Symmetry.Mirror)
                {
                    GUILayout.FlexibleSpace();
                    if (Icon("mirror-x", "Mirror across X", symmetry.Plane == MirrorPlane.X)) symmetry.Plane = MirrorPlane.X;
                    if (Icon("mirror-z", "Mirror across Z", symmetry.Plane == MirrorPlane.Z)) symmetry.Plane = MirrorPlane.Z;
                    if (Icon("mirror-xz", "Mirror across X and Z", symmetry.Plane == MirrorPlane.Both)) symmetry.Plane = MirrorPlane.Both;
                }
                GUILayout.FlexibleSpace();
                if (Icon("restore-x", "Restore X symmetry\n" + RestoreTip)) RestoreSymmetry(MirrorPlane.X);
                if (Icon("restore-z", "Restore Z symmetry\n" + RestoreTip)) RestoreSymmetry(MirrorPlane.Z);
                GUILayout.EndHorizontal();
                if (viewMode == Symmetry.Radial && viewSingle)
                {
                    GUILayout.BeginHorizontal();
                    foreach (int order in Orders())
                        if (GUILayout.Toggle(symmetry.Order == order, new GUIContent(order + "x", order + " copies around the centre"),
                            smallStyle, GUILayout.Width(30), GUILayout.Height(28))) symmetry.Order = order;
                    GUILayout.EndHorizontal();
                }
            }

            if (Section("end", "End shape: " + EndName))
            {
                GUILayout.BeginHorizontal();
                if (Icon("end-bottom", "Edit bottom end" + Settings.Hint("switchEnd"), end == 0)) SetEnd(0);
                if (Icon("end-top", "Edit top end" + Settings.Hint("switchEnd"), end == 1)) SetEnd(1);
                if (Icon("link", "Same cross-section at both ends" + Settings.Hint("linkEnds"), linkEnds)) ToggleLink();
                GUILayout.FlexibleSpace();
                GUI.enabled = viewNeighbour;
                if (Icon("match-size", "Match the attached part's size" + Settings.Hint("matchSize") + MatchPointsTip)) MatchClicked(true, false);
                if (Icon("match-curve", "Match the attached part's curvature" + Settings.Hint("matchCurvature") + MatchPointsTip)) MatchClicked(false, true);
                if (Icon("match-both", "Match the attached part's size and curvature" + MatchPointsTip)) MatchClicked(true, true);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (Icon("outline-round", "Round outline")) ApplyProfile(Profile.Round);
                if (Icon("outline-oval", "Oval outline")) ApplyProfile(Profile.Oval);
                if (Icon("outline-box", "Box outline with rounded corners")) ApplyProfile(Profile.Box);
                if (Icon("outline-flat", "Round outline with one flat side")) ApplyProfile(Profile.FlatSide);
                GUILayout.FlexibleSpace();
                if (Icon("straight", "Straight sides")) Straighten();
                if (Icon("square", SquareTip)) SquareSides();
                if (Icon("nose", end == 0 ? "Nose cone on the bottom end" : "Nose cone on the top end")) NoseCone();
                GUILayout.EndHorizontal();
            }

            if (Section("turn", "Position and rotation: " + (end == 0 ? "bottom" : "top")))
            {
                foreach (Field f in OffsetFields()) Row(f, true);
                GUI.enabled = !turnLocked;
                foreach (Field f in TurnFields()) Row(f, true);
                GUI.enabled = true;
                GUILayout.BeginHorizontal();
                if (Icon(turnLocked ? "lock" : "unlock", (turnLocked ? "Rotation of the ends is locked" : "Rotation of the ends is unlocked") + Settings.Hint("lockRotation") + "\n" + LockTip, turnLocked)) ToggleTurnLock();
                if (Icon("level", "Offset, tilt and twist of this end back to 0")) LevelEnd();
                GUILayout.EndHorizontal();
            }

            if (Section("points", "Points: " + selection.Count + " selected"))
            {
                PointGrid(28);
                GUILayout.BeginHorizontal();
                if (Icon("select-all", "Select all points, or back to one" + Settings.Hint("selectAll"))) ToggleSelectAll();
                if (Icon("copy-x", "Copy to the opposite point across X" + Settings.Hint("copyX"))) CopyOpposite(MirrorPlane.X);
                if (Icon("copy-z", "Copy to the opposite point across Z" + Settings.Hint("copyZ"))) CopyOpposite(MirrorPlane.Z);
                if (Icon("copy-radial", "Copy to all points radially" + Settings.Hint("copyRadial"))) CopyRadial();
                GUILayout.FlexibleSpace();
                if (Icon("minus", "Fewer points" + Settings.Hint("fewerPoints") + "\n" + CountTip)) ChangeCount(-2);
                GUILayout.Label(new GUIContent(tank.Shape.CountAt(end).ToString(), "Points of this end. " + CountTip), GUILayout.Width(22));
                if (Icon("plus", "More points" + Settings.Hint("morePoints") + "\n" + CountTip)) ChangeCount(2);
                GUILayout.EndHorizontal();
            }

            if (Section("values", PointTitle))
            {
                GUILayout.BeginHorizontal();
                var mode = tank.Shape.Nodes[end, node].mode;
                if (Icon("mode-mirrored", "Handles mirrored", mode == HandleMode.Mirrored)) SetHandleMode(HandleMode.Mirrored);
                if (Icon("mode-aligned", "Handles aligned: same direction, own lengths", mode == HandleMode.Aligned)) SetHandleMode(HandleMode.Aligned);
                if (Icon("mode-broken", "Handles broken: sharp corner", mode == HandleMode.Free)) SetHandleMode(HandleMode.Free);
                GUILayout.EndHorizontal();
                PointRows(true);
            }

            if (Section("experimental", "Experimental", false))
            {
                Row(DistanceField(), true);
                GUILayout.BeginHorizontal();
                GUI.enabled = viewNeighbour;
                if (Icon("near-size", ClosestSizeTip + MatchPointsTip)) MatchClicked(true, false, true);
                if (Icon("near-curve", ClosestCurveTip + MatchPointsTip)) MatchClicked(false, true, true);
                if (Icon("near-both", ClosestBothTip + MatchPointsTip)) MatchClicked(true, true, true);
                GUI.enabled = true;
                GUILayout.FlexibleSpace();
                if (Icon("collapse-z", "Collapse points vertically: one straight line along the Z axis\n" + CollapseTip)) Collapse(true);
                if (Icon("collapse-x", "Collapse points horizontally: one straight line along the X axis\n" + CollapseTip)) Collapse(false);
                GUILayout.EndHorizontal();
            }
        }

        // ---- the window ----

        void DrawWindow(int id)
        {
            // Any click leaves the text box; clicking on a box takes the focus straight back.
            if (Event.current.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            if (viewSettings) SettingsPanel();
            else if (viewCompact) CompactPanel();
            else FullPanel();
            if (viewMessage && !viewCuts) GUILayout.Label(message);
            if (Event.current.type == EventType.Repaint)
            {
                tooltip = GUI.tooltip;
                ownFocus = GUI.GetNameOfFocusedControl().StartsWith(Control);
            }
            GUI.DragWindow();
        }

        void DrawPanel()
        {
            Matrix4x4 before = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Settings.Scale, Settings.Scale, 1));
            DrawPanels();
            GUI.matrix = before;
        }

        void DrawPanels()
        {
            if (smallStyle == null)
            {
                smallStyle = new GUIStyle(GUI.skin.button) { padding = new RectOffset(2, 2, 3, 3) };
                iconStyle = new GUIStyle(GUI.skin.button) { padding = new RectOffset(2, 2, 2, 2) };
                tipStyle = new GUIStyle(GUI.skin.box);
                headerStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, padding = new RectOffset(6, 2, 1, 1) };
                headerStyle.normal.textColor = headerStyle.hover.textColor = new Color(1, 0.75f, 0.35f);
                smallLabel = new GUIStyle(GUI.skin.label) { fontSize = 11 };
                warningStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
                warningStyle.normal.textColor = new Color(1, 0.75f, 0.35f);
            }
            if (Event.current.type == EventType.Layout)
            {
                int unused;
                viewCompact = Settings.Compact;
                viewSettings = settingsOpen;
                viewSingle = Single;
                viewHollow = tank.Shape.Hollow;
                viewNeighbour = tank.Neighbour(end, out unused) != null;
                viewMessage = message.Length > 0;
                viewFolded = "," + string.Join(",", new List<string>(Settings.Folded).ToArray()) + ",";
                viewMode = symmetry.Mode;
                viewCount = tank.Shape.CountAt(end);
                // A GUILayout window never shrinks by itself, so reset its size when the content changes.
                string now = string.Join(",", new[] { viewCompact.ToString(), viewSettings.ToString(), viewSingle.ToString(), viewHollow.ToString(),
                    viewNeighbour.ToString(), (viewMessage && !cutsOpen).ToString(), cutIndex.ToString(), viewMode.ToString(), viewCount.ToString(), viewFolded, message });
                if (now != layout)
                {
                    layout = now;
                    settling = 4;
                    window.width = viewCompact ? CompactWidth : FullWidth;
                    window.height = 10;
                }
            }
            string title = cutIndex >= 0 ? "Procedural shape: cut " + (cutIndex + 1) : "Procedural shape";
            window = GUILayout.Window(GetInstanceID(), window, DrawWindow, title, HighLogic.Skin.window);
            if (tank == null) return;
            DrawCutPanel();
            if (cutsOpen && cutTooltip.Length > 0) tooltip = cutTooltip;
            // Part of the title bar always stays within reach.
            window.x = Mathf.Clamp(window.x, 60 - window.width, PanelsWide - 60);
            window.y = Mathf.Clamp(window.y, 0, PanelsHigh - 40);
            // When a section opens near the bottom of the screen, move up to show it.
            if (settling > 0 && Event.current.type == EventType.Repaint)
            {
                settling--;
                if (window.y + window.height > PanelsHigh) window.y = Mathf.Max(0, PanelsHigh - window.height);
            }

            if (tooltip.Length == 0 || tank == null) return;
            Vector2 size = tipStyle.CalcSize(new GUIContent(tooltip));
            Vector2 at = new Vector2(Input.mousePosition.x / Settings.Scale, PanelsHigh - Input.mousePosition.y / Settings.Scale);
            var rect = new Rect(Mathf.Clamp(at.x + 16, 0, PanelsWide - size.x - 16), Mathf.Min(at.y + 20, PanelsHigh - size.y - 8), size.x + 16, size.y + 8);
            string shown = tooltip;
            GUI.Window(GetInstanceID() + 1, rect, id => GUI.Label(new Rect(0, 0, rect.width, rect.height), shown, tipStyle), "", GUIStyle.none);
            GUI.BringWindowToFront(GetInstanceID() + 1);
        }

        // ---- shortcuts ----

        // Is the player typing somewhere (craft name, search box, one of our number boxes)?
        bool Typing()
        {
            if (typing) return true;                   // an IMGUI text box, ours or another mod's
            EventSystem system = EventSystem.current;
            GameObject selected = system == null ? null : system.currentSelectedGameObject;
            return selected != null && (selected.GetComponent("TMP_InputField") != null || selected.GetComponent("InputField") != null);
        }

        // Called from OnGUI: only there can the state of IMGUI text boxes be read and changed.
        void TrackFocus()
        {
            if ((ownFocus || cutFocus) && (unfocus || tank == null)) { GUIUtility.keyboardControl = 0; ownFocus = cutFocus = false; }
            unfocus = false;
            typing = GUIUtility.keyboardControl != 0;
        }

        // Open the editor for the part under the mouse, or close it.
        void OpenOrClose()
        {
            Part hovered = overPanel ? null : Mouse.HoveredPart;
            ModuleShapedTank under = hovered == null ? null : hovered.FindModuleImplementing<ModuleShapedTank>();
            if (under != null && (tank == null || under != tank.Main) && under.Shape != null) Open(under);
            else if (tank != null) CloseEditor();
        }

        static bool Pressed(string action)
        {
            KeyCode key = Settings.Key(action);
            return key != KeyCode.None && Input.GetKeyDown(key);
        }

        static bool Held(KeyCode a, KeyCode b) => Input.GetKey(a) || Input.GetKey(b);

        void HandleKeys()
        {
            if (!Input.anyKeyDown) return;
            // Modified keys belong to KSP and other mods.
            if (Held(KeyCode.LeftControl, KeyCode.RightControl) || Held(KeyCode.LeftAlt, KeyCode.RightAlt)
                || Held(KeyCode.LeftCommand, KeyCode.RightCommand) || Input.GetKey(KeyCode.AltGr) || Typing()) return;

            if (Pressed("open")) OpenOrClose();
            else if (tank == null || Busy) return;
            else if (Pressed("cutPanel")) ToggleCuts();
            else if (adding) return;
            else if (Pressed("lockRotation")) ToggleTurnLock();
            else if (Pressed("tab")) SwitchTab();
            else if (Pressed("gimbal")) ToggleGimbal();
            else if (Pressed("showAll")) ToggleShowAll();
            else if (Pressed("hideHandles")) ToggleHidden();
            else if (Pressed("symmetry")) symmetry.Mode = (Symmetry)(((int)symmetry.Mode + 1) % 3);
            else if (Pressed("linkEnds")) ToggleLink();
            else if (Pressed("switchEnd")) SetEnd(1 - end);
            else if (Pressed("previousPoint")) StepPoint(-1);
            else if (Pressed("nextPoint")) StepPoint(1);
            else if (Pressed("selectAll")) ToggleSelectAll();
            else if (Pressed("fewerPoints")) ChangeCount(-2);
            else if (Pressed("morePoints")) ChangeCount(2);
            else if (Pressed("copyX")) CopyOpposite(MirrorPlane.X);
            else if (Pressed("copyZ")) CopyOpposite(MirrorPlane.Z);
            else if (Pressed("copyRadial")) CopyRadial();
            else if (Pressed("matchSize")) Match(true, false);
            else if (Pressed("matchCurvature")) Match(false, true);
        }
    }
}
