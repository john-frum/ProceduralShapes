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
        const float FullWidth = 440, CompactWidth = 270;
        const string Control = "PPS_";          // prefix of our text boxes
        string tooltip = "", layout = "";
        bool unfocus, typing, ownFocus, opacityChanged;
        // What the window's set of controls depends on. Fixed at each Layout event, because
        // IMGUI requires the same controls in the click or repaint event that follows.
        bool viewCompact, viewSingle, viewHollow, viewNeighbour, viewMessage;
        Symmetry viewMode;
        int viewCount;
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        GUIStyle iconStyle, smallStyle, tipStyle;

        // ---- actions, shared by both tabs and the shortcuts ----

        void Undo() { if (history.CanUndo) Load(history.Undo()); }
        void Redo() { if (history.CanRedo) Load(history.Redo()); }
        void CopyShape() { clipboard = tank.Shape.Serialize(); message = "Shape copied"; }
        void PasteShape() { if (clipboard != null) Load(clipboard); }
        void ToggleGimbal() { Settings.Gimbal = !Settings.Gimbal; Settings.Save(); }
        void ToggleShowAll() { Settings.ShowAll = !Settings.ShowAll; Settings.Save(); }
        void ToggleRightClick() { Settings.OpenOnRightClick = !Settings.OpenOnRightClick; Settings.Save(); }
        void SwitchTab() { Settings.Compact = !Settings.Compact; Settings.Save(); tooltip = ""; }
        void CloseEditor() { tank = null; openId = 0; tooltip = ""; }

        void SetEnd(int newEnd)
        {
            if (newEnd == end) return;
            var moved = new List<int>();
            foreach (int sel in selection) moved.Add(Shape.Id(newEnd, sel % Shape.MaxNodes));
            primary = Shape.Id(newEnd, node);
            selection.Clear();
            selection.UnionWith(moved);
            gimbalKind = Kind.Node;
            text.Clear();
        }

        void StepPoint(int direction)
        {
            SelectOnly(Shape.Id(end, (node + direction + tank.Shape.Count) % tank.Shape.Count));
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
            for (int n = 0; n < tank.Shape.Count; n++) selection.Add(Shape.Id(end, n));
            text.Clear();
        }

        void ToggleSelectAll()
        {
            for (int n = 0; n < tank.Shape.Count; n++)
                if (!selection.Contains(Shape.Id(end, n))) { SelectAll(); return; }
            SelectOnly(primary);
        }

        void ChangeCount(int change)
        {
            Shape s = tank.Shape;
            int count = s.Count + change;
            if (count < Shape.MinNodes || count > Shape.MaxNodes) return;
            s.SetNodeCount(count);
            Reselect(Shape.Id(end, node < s.Count ? node : 0));
            Commit();
        }

        void SetHollow(bool hollow) { tank.Shape.Hollow = hollow; Commit(); }

        void SetHandleMode(HandleMode mode)
        {
            tank.Shape.SetMode(Ids(Targets(linkEnds)), mode);
            text.Clear();
            Commit();
        }

        void Match(bool curvature)
        {
            int otherEnd;
            ModuleShapedTank other = tank.Neighbour(end, out otherEnd);
            if (other == null) { message = "No procedural shape part on this end"; return; }
            Shape s = tank.Shape;
            if (curvature) s.MatchCurvature(end, other.Shape, otherEnd, tank.MapFrom(other));
            else
            {
                s.MatchSize(end, other.Shape, otherEnd, tank.MapFrom(other));
                Reselect(Shape.Id(end, node < s.Count ? node : 0));
            }
            // Otherwise the next edit would copy this end onto the other one.
            linkEnds = false;
            text.Clear();
            Commit();
        }

        void CopyOpposite(MirrorPlane plane)
        {
            if (selection.Count == 0) { message = "Select a point first"; return; }
            int written = tank.Shape.MirrorToOpposite(selection, primary, plane, linkEnds);
            message = written > 0 ? "" : "The selected point is on the mirror line, so it has no opposite";
            if (written == 0) return;
            text.Clear();
            Commit();
        }

        void CopyRadial()
        {
            if (selection.Count == 0) { message = "Select a point first"; return; }
            tank.Shape.CopyToAll(primary, linkEnds);
            text.Clear();
            Commit();
        }

        void Straighten()
        {
            tank.Shape.Straighten(Single ? null : Ids(Targets(linkEnds)));
            text.Clear();
            Commit();
        }

        void NoseCone() { tank.Shape.NoseCone(end); linkEnds = false; text.Clear(); Commit(); }
        void ResetShape() { tank.ResetShape(); text.Clear(); }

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
                F("Length", "length", s.Length, tank.minLength, Math.Min(10, tank.maxLength), v =>
                {
                    s.Length = Math.Max(tank.minLength, Math.Min(tank.maxLength, v));
                    Commit();
                }),
                F("Diameter", "diameter", s.Nodes[end, node][Param.Radius] * 2, 0, 10, SetDiameter)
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
                    for (int n = 0; n < s.Count; n++) all.Add(new Target { Id = Shape.Id(e, n) });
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
            PointField("In length", "in-length", Param.InLength, 0, 2),
            PointField("In angle", "in-angle", Param.InAngle, -75, 75),
            PointField("Out length", "out-length", Param.OutLength, 0, 2),
            PointField("Out angle", "out-angle", Param.OutAngle, -75, 75),
            PointField("Side tilt", "tilt", Param.Flare, -85, 85),
            PointField("Side handle", "side-handle", Param.FlareLength, 0, 1),
            F("Offset X", "offset-x", tank.Shape.OffX[end], -3, 3, v => { tank.Shape.OffX[end] = v; Commit(); }),
            F("Offset Z", "offset-z", tank.Shape.OffZ[end], -3, 3, v => { tank.Shape.OffZ[end] = v; Commit(); })
        };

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
            if (e.type != EventType.MouseDown || !rect.Contains(e.mousePosition)) return false;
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

        void OpacityRow(bool compact)
        {
            const string tip = "Opacity of the nodes and handles";
            GUILayout.BeginHorizontal();
            if (compact) GUILayout.Label(Content("opacity", "Opacity", tip), GUIStyle.none, GUILayout.Width(24), GUILayout.Height(24));
            else GUILayout.Label(new GUIContent("Handle opacity", tip), GUILayout.Width(128));
            float opacity = Mathf.Round(GUILayout.HorizontalSlider(Settings.Opacity, 0, 100, GUILayout.Width(compact ? 157 : 188)));
            GUILayout.Label(opacity.ToString("0") + "%", GUILayout.Width(45));
            GUILayout.EndHorizontal();
            if (opacity == Settings.Opacity) return;
            Settings.Opacity = opacity;
            opacityChanged = true;
        }

        // Greyed out while no point is selected, except the offsets, which belong to the end.
        void PointRows(bool compact)
        {
            foreach (Field f in PointFields())
            {
                GUI.enabled = selection.Count > 0 || f.Name.StartsWith("Offset");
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

        void FullPanel()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Undo")) Undo();
            if (GUILayout.Button("Redo")) Redo();
            if (GUILayout.Button("Copy shape")) CopyShape();
            if (GUILayout.Button("Paste shape")) PasteShape();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(Settings.Gimbal, "Move gimbal" + Settings.Hint("gimbal")) != Settings.Gimbal) ToggleGimbal();
            if (GUILayout.Toggle(Settings.ShowAll, "Show all nodes and handles" + Settings.Hint("showAll")) != Settings.ShowAll) ToggleShowAll();
            GUILayout.EndHorizontal();
            if (GUILayout.Toggle(Settings.OpenOnRightClick, "Open on right-click") != Settings.OpenOnRightClick) ToggleRightClick();
            OpacityRow(false);

            GUILayout.Label("Point symmetry" + Settings.Hint("symmetry"));
            symmetry.Mode = (Symmetry)GUILayout.Toolbar((int)symmetry.Mode, new[] { "Off", "Radial", "Mirror" });
            if (viewMode == Symmetry.Mirror)
                symmetry.Plane = (MirrorPlane)GUILayout.Toolbar((int)symmetry.Plane, new[] { "X", "Z", "X + Z" });
            else if (viewMode == Symmetry.Radial)
            {
                if (!viewSingle) GUILayout.Label("Selected points move together around the centre");
                else
                {
                    var orders = Orders();
                    int index = Math.Max(0, orders.IndexOf(symmetry.Order));
                    symmetry.Order = orders[GUILayout.Toolbar(index, orders.ConvertAll(k => k + "x").ToArray())];
                }
            }
            linkEnds = GUILayout.Toggle(linkEnds, "Same cross-section at both ends" + Settings.Hint("linkEnds"));

            foreach (Field f in SizeFields()) Row(f, false);
            bool hollow = GUILayout.Toggle(tank.Shape.Hollow, "Hollow");
            if (hollow != tank.Shape.Hollow) SetHollow(hollow);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Points per end: " + tank.Shape.Count);
            if (GUILayout.Button("-", GUILayout.Width(40))) ChangeCount(-2);
            if (GUILayout.Button("+", GUILayout.Width(40))) ChangeCount(2);
            GUILayout.EndHorizontal();

            int newEnd = GUILayout.Toolbar(end, new[] { "Bottom end", "Top end" });
            SetEnd(newEnd);
            if (viewNeighbour)
            {
                string name = end == 0 ? "bottom" : "top";
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Match " + name + " size")) Match(false);
                if (GUILayout.Button("Match " + name + " curvature")) Match(true);
                GUILayout.EndHorizontal();
            }

            GUILayout.Label(selection.Count + " selected (Shift or Ctrl+click for more)");
            PointGrid(40);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Select all")) SelectAll();
            if (GUILayout.Button("Select one")) SelectOnly(primary);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy to X opposite")) CopyOpposite(MirrorPlane.X);
            if (GUILayout.Button("Copy to Z opposite")) CopyOpposite(MirrorPlane.Z);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Copy to all radially")) CopyRadial();

            var mode = tank.Shape.Nodes[end, node].mode;
            var newMode = (HandleMode)GUILayout.Toolbar((int)mode, new[] { "Mirrored", "Aligned", "Broken" });
            if (newMode != mode) SetHandleMode(newMode);
            PointRows(false);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Straight sides")) Straighten();
            if (GUILayout.Button(end == 0 ? "Nose cone (bottom end)" : "Nose cone (top end)")) NoseCone();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset")) ResetShape();
            if (GUILayout.Button("Close")) CloseEditor();
            GUILayout.EndHorizontal();
        }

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
            if (Icon("copy", "Copy shape")) CopyShape();
            if (Icon("paste", "Paste shape")) PasteShape();
            if (Icon("gimbal", "Move gimbal" + Settings.Hint("gimbal"), Settings.Gimbal)) ToggleGimbal();
            if (Icon("showall", "Show all nodes and handles" + Settings.Hint("showAll"), Settings.ShowAll)) ToggleShowAll();
            if (Icon("rightclick", "Open this panel on right-click", Settings.OpenOnRightClick)) ToggleRightClick();
            if (Icon("close", "Close" + Settings.Hint("open"))) CloseEditor();
            GUILayout.EndHorizontal();
            if (tank == null) return;
            OpacityRow(true);

            string key = Settings.Hint("symmetry");
            GUILayout.BeginHorizontal();
            if (Icon("sym-off", "Point symmetry off" + key, symmetry.Mode == Symmetry.Off)) symmetry.Mode = Symmetry.Off;
            if (Icon("sym-radial", "Radial symmetry" + key, symmetry.Mode == Symmetry.Radial)) symmetry.Mode = Symmetry.Radial;
            if (Icon("sym-mirror", "Mirror symmetry" + key, symmetry.Mode == Symmetry.Mirror)) symmetry.Mode = Symmetry.Mirror;
            GUILayout.Space(8);
            if (viewMode == Symmetry.Mirror)
            {
                if (Icon("mirror-x", "Mirror across X", symmetry.Plane == MirrorPlane.X)) symmetry.Plane = MirrorPlane.X;
                if (Icon("mirror-z", "Mirror across Z", symmetry.Plane == MirrorPlane.Z)) symmetry.Plane = MirrorPlane.Z;
                if (Icon("mirror-xz", "Mirror across X and Z", symmetry.Plane == MirrorPlane.Both)) symmetry.Plane = MirrorPlane.Both;
            }
            else if (viewMode == Symmetry.Radial && viewSingle)
                foreach (int order in Orders())
                    if (GUILayout.Toggle(symmetry.Order == order, new GUIContent(order + "x", order + " copies around the centre"),
                        smallStyle, GUILayout.Width(30), GUILayout.Height(28))) symmetry.Order = order;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (Icon("end-bottom", "Edit bottom end" + Settings.Hint("switchEnd"), end == 0)) SetEnd(0);
            if (Icon("end-top", "Edit top end" + Settings.Hint("switchEnd"), end == 1)) SetEnd(1);
            if (Icon("link", "Same cross-section at both ends" + Settings.Hint("linkEnds"), linkEnds)) linkEnds = !linkEnds;
            if (Icon("hollow", "Hollow", tank.Shape.Hollow)) SetHollow(!tank.Shape.Hollow);
            GUILayout.Space(8);
            if (Icon("minus", "Fewer points" + Settings.Hint("fewerPoints"))) ChangeCount(-2);
            GUILayout.Label(new GUIContent(tank.Shape.Count.ToString(), "Points per end"), GUILayout.Width(22));
            if (Icon("plus", "More points" + Settings.Hint("morePoints"))) ChangeCount(2);
            GUILayout.EndHorizontal();

            PointGrid(28);

            GUILayout.BeginHorizontal();
            if (Icon("select-all", "Select all points, or back to one" + Settings.Hint("selectAll"))) ToggleSelectAll();
            if (Icon("copy-x", "Copy to the opposite point across X" + Settings.Hint("copyX"))) CopyOpposite(MirrorPlane.X);
            if (Icon("copy-z", "Copy to the opposite point across Z" + Settings.Hint("copyZ"))) CopyOpposite(MirrorPlane.Z);
            if (Icon("copy-radial", "Copy to all points radially" + Settings.Hint("copyRadial"))) CopyRadial();
            GUILayout.Space(8);
            var mode = tank.Shape.Nodes[end, node].mode;
            if (Icon("mode-mirrored", "Handles mirrored", mode == HandleMode.Mirrored)) SetHandleMode(HandleMode.Mirrored);
            if (Icon("mode-aligned", "Handles aligned: same direction, own lengths", mode == HandleMode.Aligned)) SetHandleMode(HandleMode.Aligned);
            if (Icon("mode-broken", "Handles broken: sharp corner", mode == HandleMode.Free)) SetHandleMode(HandleMode.Free);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = viewNeighbour;
            if (Icon("match-size", "Match the attached part's size" + Settings.Hint("matchSize"))) Match(false);
            if (Icon("match-curve", "Match the attached part's curvature" + Settings.Hint("matchCurvature"))) Match(true);
            GUI.enabled = true;
            GUILayout.Space(8);
            if (Icon("straight", "Straight sides")) Straighten();
            if (Icon("nose", end == 0 ? "Nose cone on the bottom end" : "Nose cone on the top end")) NoseCone();
            if (Icon("reset", "Reset the whole shape")) ResetShape();
            GUILayout.EndHorizontal();

            foreach (Field f in SizeFields()) Row(f, true);
            PointRows(true);
        }

        // ---- the window ----

        void DrawWindow(int id)
        {
            // Any click leaves the text box; clicking on a box takes the focus straight back.
            if (Event.current.type == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            int tab = GUILayout.Toolbar(Settings.Compact ? 1 : 0, new[] { "Full", "Compact" });
            if (tab != (Settings.Compact ? 1 : 0)) SwitchTab();
            if (viewCompact) CompactPanel();
            else FullPanel();
            if (viewMessage) GUILayout.Label(message);
            if (Event.current.type == EventType.Repaint)
            {
                tooltip = GUI.tooltip;
                ownFocus = GUI.GetNameOfFocusedControl().StartsWith(Control);
            }
            GUI.DragWindow();
        }

        void DrawPanel()
        {
            if (smallStyle == null)
            {
                smallStyle = new GUIStyle(GUI.skin.button) { padding = new RectOffset(2, 2, 3, 3) };
                iconStyle = new GUIStyle(GUI.skin.button) { padding = new RectOffset(2, 2, 2, 2) };
                tipStyle = new GUIStyle(GUI.skin.box);
            }
            if (Event.current.type == EventType.Layout)
            {
                int unused;
                viewCompact = Settings.Compact;
                viewSingle = Single;
                viewHollow = tank.Shape.Hollow;
                viewNeighbour = tank.Neighbour(end, out unused) != null;
                viewMessage = message.Length > 0;
                viewMode = symmetry.Mode;
                viewCount = tank.Shape.Count;
                // A GUILayout window never shrinks by itself, so reset its size when the content changes.
                string now = string.Join(",", new[] { viewCompact.ToString(), viewSingle.ToString(), viewHollow.ToString(),
                    viewNeighbour.ToString(), viewMessage.ToString(), viewMode.ToString(), viewCount.ToString() });
                if (now != layout)
                {
                    layout = now;
                    window.width = viewCompact ? CompactWidth : FullWidth;
                    window.height = 10;
                }
            }
            window = GUILayout.Window(GetInstanceID(), window, DrawWindow, "Procedural shape", HighLogic.Skin.window);

            if (tooltip.Length == 0 || tank == null) return;
            Vector2 size = tipStyle.CalcSize(new GUIContent(tooltip));
            Vector2 at = Event.current.mousePosition;
            var rect = new Rect(Mathf.Clamp(at.x + 16, 0, Screen.width - size.x - 16), Mathf.Min(at.y + 20, Screen.height - size.y - 8), size.x + 16, size.y + 8);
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
            if (ownFocus && (unfocus || tank == null)) { GUIUtility.keyboardControl = 0; ownFocus = false; }
            unfocus = false;
            typing = GUIUtility.keyboardControl != 0;
        }

        // Open the editor for the part under the mouse, or close it.
        void OpenOrClose()
        {
            Part hovered = overPanel ? null : Mouse.HoveredPart;
            ModuleShapedTank under = hovered == null ? null : hovered.FindModuleImplementing<ModuleShapedTank>();
            if (under != null && under != tank && under.Shape != null) Open(under);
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
            else if (Pressed("tab")) SwitchTab();
            else if (Pressed("gimbal")) ToggleGimbal();
            else if (Pressed("showAll")) ToggleShowAll();
            else if (Pressed("symmetry")) symmetry.Mode = (Symmetry)(((int)symmetry.Mode + 1) % 3);
            else if (Pressed("linkEnds")) linkEnds = !linkEnds;
            else if (Pressed("switchEnd")) SetEnd(1 - end);
            else if (Pressed("previousPoint")) StepPoint(-1);
            else if (Pressed("nextPoint")) StepPoint(1);
            else if (Pressed("selectAll")) ToggleSelectAll();
            else if (Pressed("fewerPoints")) ChangeCount(-2);
            else if (Pressed("morePoints")) ChangeCount(2);
            else if (Pressed("copyX")) CopyOpposite(MirrorPlane.X);
            else if (Pressed("copyZ")) CopyOpposite(MirrorPlane.Z);
            else if (Pressed("copyRadial")) CopyRadial();
            else if (Pressed("matchSize")) Match(false);
            else if (Pressed("matchCurvature")) Match(true);
        }
    }
}
