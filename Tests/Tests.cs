using System;
using System.Collections.Generic;
using ProceduralShapes;

class Tests
{
    static int failed;
    static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failed++; }
    static bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol * Math.Max(1, Math.Abs(b));
    static bool Same(V3 a, V3 b) => (a - b).Length < 1e-9;
    static double Vol(Shape s) => MeshData.Build(s).Volume;
    static int[] Ids(params int[] x) => x;

    static int Main()
    {
        var s = new Shape(2, 3);
        var m = MeshData.Build(s);
        Check(Near(m.Volume, Math.PI * 3, 0.005) && Near(m.Area, 8 * Math.PI, 0.005), "cylinder volume and area");
        s.OffX[1] = 1;
        Check(Near(Vol(s), m.Volume, 0.002), "skew keeps volume");

        var nose = new Shape(2, 3);
        nose.Set(nose.Targets(Ids(16, 17, 18, 19), 16, new SymmetrySetting(), false), Param.Radius, 0);
        nose.Straighten();
        Check(Near(Vol(nose), Math.PI, 0.005), "pointed cone volume");

        foreach (int count in new[] { 6, 8, 16 })
        {
            var c = new Shape(2, 3);
            c.SetNodeCount(count);
            Check(c.Count == count && Near(Vol(c), Math.PI * 3, 0.01), count + " points keeps a cylinder");
        }

        var off0 = new SymmetrySetting();
        var two = new SymmetrySetting { Mode = Symmetry.Radial, Order = 2 };
        var four = new SymmetrySetting { Mode = Symmetry.Radial, Order = 4 };
        var mx0 = new SymmetrySetting { Mode = Symmetry.Mirror, Plane = MirrorPlane.X };
        var both = new SymmetrySetting { Mode = Symmetry.Mirror, Plane = MirrorPlane.Both };
        var t = new Shape(2, 3);
        Check(t.Targets(Ids(0), 0, off0, false).Count == 1 && t.Targets(Ids(0), 0, two, false).Count == 2
              && t.Targets(Ids(0), 0, four, false).Count == 4 && t.Targets(Ids(0), 0, off0, true).Count == 2, "radial targets");
        Check(t.Targets(Ids(0, 1), 0, four, false).Count == 2, "multi-selection is not expanded");

        var off = new Shape(2, 3);
        V3 p0 = off.NodePos(0, 0), p2 = off.NodePos(0, 2), right = new V3(0.3, 0, 0);
        off.Move(Grip.Node, off.Targets(Ids(0, 2), 0, off0, false), right);
        Check(Same(off.NodePos(0, 0), p0 + right) && Same(off.NodePos(0, 2), p2 + right), "off moves together");

        V3 drag = new V3(0.2, 0, 0.4);
        var all = new Shape(2, 3); var opp = new Shape(2, 3);
        all.Move(Grip.Node, all.Targets(Ids(0, 2), 0, two, false), drag);
        opp.Move(Grip.Node, opp.Targets(Ids(0), 0, two, false), drag);
        Check(all.Serialize() == opp.Serialize() && Same(all.NodePos(0, 2), new V3(-1, -1.5, 0) - drag), "pair matches opposite");

        var eight = new Shape(2, 3); eight.SetNodeCount(8);
        var group = eight.Targets(Ids(1), 1, both, false);
        eight.Move(Grip.Node, group, drag, both);
        V3 q = eight.NodePos(0, 1);
        Check(group.Count == 4 && Same(eight.NodePos(0, 3), new V3(-q.x, q.y, q.z)) && Same(eight.NodePos(0, 7), new V3(q.x, q.y, -q.z)), "mirror moves points");
        V3 before = eight.RingTip(0, 1, true);
        eight.Move(Grip.OutHandle, group, new V3(0.1, 0, 0.05), both);
        V3 after = eight.RingTip(0, 1, true) - before, partner = eight.RingTip(0, 3, false);
        V3 own = eight.RingTip(0, 1, true);
        Check(after.Length > 0.01 && Same(partner, new V3(-own.x, own.y, own.z)), "mirror swaps handles");
        var onPlane = new Shape(2, 3);
        onPlane.Move(Grip.Node, onPlane.Targets(Ids(1), 1, mx0, false), drag, mx0);
        Check(Math.Abs(onPlane.NodePos(0, 1).x) < 1e-9, "point on the mirror stays on it");
        eight.Set(eight.Targets(Ids(1), 1, both, false), Param.Slide, 0.2, both);
        q = eight.NodePos(0, 1);
        Check(Same(eight.NodePos(0, 5), new V3(-q.x, q.y, -q.z)) && Same(eight.NodePos(0, 3), new V3(-q.x, q.y, q.z)), "mirrored slider values");

        V3 side = all.FlareTip(1, 1);
        all.Move(Grip.Side, all.Targets(Ids(17), 17, off0, false), new V3(0, -0.2, 0.3));
        Check(Same(all.FlareTip(1, 1) - side, new V3(0, -0.2, 0.3)), "side handle follows the mouse");

        // Matching a neighbour below, turned by a quarter and optionally mirrored.
        foreach (bool mirror in new[] { false, true })
        {
            Func<V3, V3> map = v => { double z = mirror ? -v.z : v.z; return new V3(-z, v.y - 3, v.x); };
            var below = new Shape(2, 3); below.SetNodeCount(8);
            below.Set(below.Targets(Ids(17), 17, off0, false), Param.Radius, 1.7);
            below.Set(below.Targets(Ids(17), 17, off0, false), Param.OutAngle, 20);
            below.Set(below.Targets(Ids(18), 18, off0, false), Param.Flare, 15);
            var mine = new Shape(3, 2); mine.SetNodeCount(8);
            mine.MatchSize(0, below, 1, map);
            bool fits = mine.Count == 8;
            for (int n = 0; n < 8; n++)
            {
                bool found = false;
                for (int k = 0; k < 8; k++) found |= Same(mine.NodePos(0, n) - mine.Center(0), map(below.NodePos(1, k)) - map(below.Center(1)));
                fits &= found;
            }
            Check(fits, "match size, mirrored " + mirror);
            mine.MatchCurvature(0, below, 1, map);
            bool curves = true;
            for (int n = 0; n < 8; n++)
                for (int k = 0; k < 8; k++)
                    if (Same(mine.NodePos(0, n) - mine.Center(0), map(below.NodePos(1, k)) - map(below.Center(1))))
                    {
                        Func<V3, V3, bool> same = (a1, b1) => Same(a1 - mine.NodePos(0, n), map(b1) - map(below.NodePos(1, k)));
                        curves &= same(mine.RingTip(0, n, true), below.RingTip(1, k, !mirror))
                               && same(mine.RingTip(0, n, false), below.RingTip(1, k, mirror))
                               && Near(mine.Nodes[0, n][Param.Flare], -below.Nodes[1, k][Param.Flare], 1e-9);
                    }
            Check(curves, "match curvature, mirrored " + mirror);
        }

        var odd = new Shape(2, 3); odd.SetNodeCount(8); odd.OffX[1] = 0.4;
        odd.Set(odd.Targets(Ids(1), 1, off0, false), Param.Radius, 1.6);
        odd.Set(odd.Targets(Ids(1), 1, off0, false), Param.OutAngle, 25);
        Func<V3, V3> flipX = v => new V3(-v.x, v.y, v.z);
        var twin = odd.Transformed(flipX);
        Check(Same(twin.NodePos(0, 3), flipX(odd.NodePos(0, 1))) && Same(twin.RingTip(0, 3, false), flipX(odd.RingTip(0, 1, true)))
              && Near(Vol(twin), Vol(odd), 1e-4) && twin.Transformed(flipX).Serialize() == odd.Serialize(), "mirrored counterpart");

        // Moving a whole cross-section must not change its shape.
        var shift = new Shape(2, 3);
        shift.Move(Grip.Node, shift.Targets(Ids(0, 1, 2, 3), 0, off0, true), new V3(2, 0, 1));
        Check(Near(Vol(shift), Math.PI * 3, 0.005), "moving every point keeps the shape " + Vol(shift));

        var h = new Shape(2, 3); h.Hollow = true; h.Wall = new[] { 0.2, 0.2 };
        var hm = MeshData.Build(h);
        Check(Near(hm.Volume, Math.PI * (1 - 0.64) * 3, 0.01), "hollow volume " + hm.Volume);
        Check(Near(hm.Area, 2 * Math.PI * 1.8 * 3 + 2 * Math.PI * 0.36, 0.01), "hollow area " + hm.Area);
        h.Wall = new[] { 5.0, 5.0 };
        Check(Near(Vol(h), Math.PI * 3, 0.005), "very thick wall is solid");

        h.SetNodeCount(8);
        Shape back;
        Check(Shape.TryParse(h.Serialize(), out back) && back.Serialize() == h.Serialize() && back.Hollow, "save/load round trip");
        Check(!Shape.TryParse("garbage", out back) && !Shape.TryParse("v3;4", out back), "bad data rejected");
        foreach (string header in new[] { "", "v2;4;" })
        {
            var old = new System.Text.StringBuilder(header + "2;0;0;0;0");
            for (int i = 0; i < 8; i++) old.Append(";0.625;1;0;1;0;0;0.333;0");
            Check(Shape.TryParse(old.ToString(), out back) && back.Count == 4 && !back.Hollow && back.Length == 2, "older save loads " + header);
        }
        var n1 = new Shape(2, 3);
        n1.NoseCone(1);
        double nose1 = Vol(n1);
        var n0 = new Shape(2, 3);
        n0.NoseCone(0);
        Check(n0.Nodes[0, 0][Param.Radius] == 0 && n0.Nodes[1, 0][Param.Radius] == 1 && Near(Vol(n0), nose1, 1e-6), "nose cone on the bottom end");
        n0.NoseCone(1);
        Check(n0.Nodes[1, 0][Param.Radius] == 0 && n0.Nodes[0, 0][Param.Radius] == 1 && Near(Vol(n0), nose1, 1e-6), "nose cone moves to the other end");
        Check(nose1 > Math.PI && nose1 < Math.PI * 3, "nose cone is between a cone and a cylinder " + nose1);

        foreach (bool hollow in new[] { false, true })
        {
            var x = new Shape(2, 3); x.Hollow = hollow;
            var mx = MeshData.Build(x);
            bool ok = mx.SideIndexCount > 0 && mx.SideIndexCount < mx.Triangles.Count;
            for (int i = 0; i < mx.Triangles.Count; i++)
            {
                int v = mx.Triangles[i];
                bool flat = Math.Abs(Math.Abs(mx.Vertices[v].y) - 1.5) < 1e-9;
                if (i >= mx.SideIndexCount) ok &= flat;
                ok &= mx.U[v] >= -1e-9 && mx.U[v] <= 1 + 1e-9 && mx.V[v] >= -1e-9 && mx.V[v] <= 1 + 1e-9;
            }
            Check(ok, "sides and ends split, hollow " + hollow);
        }

        var hist = new History();
        Check(!hist.Record("a") && hist.Record("b") && !hist.Record("b"), "history records changes");
        Check(hist.Undo() == "a" && hist.CanRedo && hist.Redo() == "b", "undo and redo");
        hist.Sync("a");
        Check(!hist.CanUndo && hist.CanRedo, "outside undo keeps redo");
        // Copy a point to its opposite.
        foreach (MirrorPlane plane in new[] { MirrorPlane.X, MirrorPlane.Z })
        {
            var y = new Shape(2, 3); y.SetNodeCount(8);
            var one = y.Targets(Ids(1), 1, new SymmetrySetting(), false);
            y.Set(one, Param.Radius, 1.5); y.Set(one, Param.Slide, 0.2); y.Set(one, Param.Flare, 20);
            y.SetMode(Ids(1), HandleMode.Free); y.Set(one, Param.OutAngle, 30);
            int twinNode = plane == MirrorPlane.X ? 3 : 7;
            Func<V3, V3> flip = v => plane == MirrorPlane.X ? new V3(-v.x, v.y, v.z) : new V3(v.x, v.y, -v.z);
            int written = y.MirrorToOpposite(Ids(1), 1, plane, false);
            Check(written == 1 && Same(y.NodePos(0, twinNode), flip(y.NodePos(0, 1)))
                  && Same(y.FlareTip(0, twinNode), flip(y.FlareTip(0, 1)))
                  && y.Nodes[0, twinNode][Param.InAngle] == -30 && y.Nodes[0, twinNode].mode == HandleMode.Free
                  && Near(y.Nodes[1, twinNode][Param.Radius], 1, 1e-3), "copy to opposite " + plane);
        }
        var w = new Shape(2, 3);
        Check(w.MirrorToOpposite(Ids(1), 1, MirrorPlane.X, false) == 0, "point on the line has no opposite");
        w.Set(w.Targets(Ids(0), 0, new SymmetrySetting(), false), Param.Radius, 1.8);
        w.MirrorToOpposite(Ids(0, 2), 0, MirrorPlane.X, true);
        Check(w.Nodes[0, 2][Param.Radius] == 1.8 && w.Nodes[0, 0][Param.Radius] == 1.8, "primary side is the source");
        var r = new Shape(2, 3); r.SetNodeCount(8);
        var first = r.Targets(Ids(1), 1, new SymmetrySetting(), false);
        r.Set(first, Param.Radius, 1.4); r.Set(first, Param.OutAngle, 15); r.Set(first, Param.Flare, 10);
        r.CopyToAll(1, false);
        bool round = true;
        V3 d = r.RingTip(0, 1, true) - r.Center(0);
        for (int n = 0; n < 8; n++)
        {
            double turn = r.Angle(n) - r.Angle(1);
            V3 want = r.Center(0) + new V3(d.x * Math.Cos(turn) - d.z * Math.Sin(turn), d.y, d.x * Math.Sin(turn) + d.z * Math.Cos(turn));
            round &= Same(r.RingTip(0, n, true), want) && r.Nodes[0, n][Param.Flare] == 10 && Near(r.Nodes[1, n][Param.Radius], 1, 1e-3);
        }
        Check(round, "copy to all radially");
        // Curvature matching in the awkward cases.
        Func<V3, V3> above = v => new V3(v.x, v.y - 4, v.z);
        var tall = new Shape(2, 8);
        for (int n = 0; n < 4; n++) tall.Nodes[1, n][Param.Flare] = 25;
        var tiny = new Shape(2, 0.4);
        tiny.MatchCurvature(0, tall, 1, above);
        V3 theirTangent = (tall.FlareTip(1, 0) - tall.NodePos(1, 0)).Normalized;
        V3 ourTangent = (tiny.FlareTip(0, 0) - tiny.NodePos(0, 0)).Normalized;
        Check(Same(theirTangent * -1, ourTangent) && tiny.Nodes[0, 0][Param.FlareLength] <= 0.5
              && (tiny.FlareTip(0, 0) - tiny.NodePos(0, 0)).Length <= 0.2 + 1e-9, "short tank keeps short side handles, same slope");
        tall.OffX[0] = 1.5;
        tiny.MatchCurvature(0, tall, 1, above);
        theirTangent = (tall.FlareTip(1, 0) - tall.NodePos(1, 0)).Normalized;
        ourTangent = (tiny.FlareTip(0, 0) - tiny.NodePos(0, 0)).Normalized;
        Check(Same(theirTangent * -1, ourTangent), "skewed neighbour joins smoothly");

        // How far our outline strays from theirs, seen from the centre.
        Func<Shape, Shape, Func<V3, V3>, double> stray = (ours, them, map) =>
        {
            double worst = 0;
            V3[] mineRing = ours.Ring(0, 64), theirRing = them.Ring(1, 256);
            foreach (V3 p in mineRing)
            {
                V3 a1 = p - ours.Center(0);
                double best = double.MaxValue;
                foreach (V3 q1 in theirRing)
                {
                    V3 b1 = map(q1 - them.Center(1)) - map(new V3(0, 0, 0));
                    best = Math.Min(best, new V3(a1.x - b1.x, 0, a1.z - b1.z).Length);
                }
                worst = Math.Max(worst, best);
            }
            return worst;
        };
        var squarish = new Shape(2, 3);
        for (int n = 0; n < 4; n++) squarish.Nodes[1, n][Param.InLength] = squarish.Nodes[1, n][Param.OutLength] = 1.5;
        foreach (double degrees in new[] { 45.0, 30.0 })
        {
            double a1 = degrees * Math.PI / 180;
            Func<V3, V3> turned = v => new V3(v.x * Math.Cos(a1) - v.z * Math.Sin(a1), v.y - 3, v.x * Math.Sin(a1) + v.z * Math.Cos(a1));
            var ours = new Shape(2, 3);
            ours.MatchSize(0, squarish, 1, turned);
            ours.MatchCurvature(0, squarish, 1, turned);
            double off1 = stray(ours, squarish, turned);
            Check(off1 < 0.04, "turned " + degrees + " degrees follows the outline, off by " + off1.ToString("F4"));
        }
        var many = new Shape(2, 3); many.SetNodeCount(16);
        var few = new Shape(2, 3);
        few.MatchCurvature(0, many, 1, v => new V3(v.x, v.y - 3, v.z));
        Check(few.Count == 4 && Near(few.Nodes[0, 1][Param.OutLength], 1, 0.02) && Math.Abs(few.Nodes[0, 1][Param.OutAngle]) < 1,
              "different point counts keep a circle");
        var tip = new Shape(2, 3);
        for (int n = 0; n < 4; n++) tip.Nodes[1, n][Param.Radius] = 0;
        few.MatchCurvature(0, tip, 1, v => new V3(v.x, v.y - 3, v.z));
        Check(!few.Serialize().Contains("NaN"), "matching a pointed end is safe");
        // Matching never changes the number of points, and stays close with too few or too many.
        foreach (int theirs in new[] { 4, 8, 12 })
            foreach (int mineCount in new[] { 4, 6, 8, 12 })
            {
                var them = new Shape(2, 3); them.SetNodeCount(theirs);
                them.ApplyProfile(1, Profile.Oval);
                them.OffX[1] = 0.4;
                var fit = new Shape(3, 2); fit.SetNodeCount(mineCount);
                string far = fit.Nodes[1, 0][Param.Radius] + ";" + fit.Nodes[1, 1][Param.Radius];
                Func<V3, V3> up = v => new V3(v.x, v.y - 3, v.z);
                fit.MatchSize(0, them, 1, up);
                fit.MatchCurvature(0, them, 1, up);
                double miss = stray(fit, them, up);
                Check(fit.Count == mineCount && miss < 0.03 && far == fit.Nodes[1, 0][Param.Radius] + ";" + fit.Nodes[1, 1][Param.Radius],
                      mineCount + " points match " + theirs + ", off by " + miss.ToString("F4"));
            }

        // Handles of points on a mirror line move both ways, and past the old limit of 2.
        foreach (MirrorPlane plane in new[] { MirrorPlane.X, MirrorPlane.Z, MirrorPlane.Both })
            for (int n = 0; n < 4; n++)
                foreach (Grip grip in new[] { Grip.InHandle, Grip.OutHandle })
                {
                    var sym = new SymmetrySetting { Mode = Symmetry.Mirror, Plane = plane };
                    var g = new Shape(2, 3);
                    bool outgoing = grip == Grip.OutHandle;
                    V3 start = g.RingTip(0, n, outgoing), move = g.Tangent(n) * (outgoing ? 0.9 : -0.9);
                    g.Move(grip, g.Targets(Ids(n), n, sym, false), move, sym);
                    bool follows = Same(g.RingTip(0, n, outgoing), start + move);
                    // The whole outline is still symmetric.
                    var other = g.Transformed(v => new V3(plane == MirrorPlane.Z ? v.x : -v.x, v.y, plane == MirrorPlane.X ? v.z : -v.z));
                    for (int k = 0; k < 4; k++)
                        for (int side1 = 0; side1 < 2; side1++)
                            follows &= Same(other.RingTip(0, k, side1 == 0), g.RingTip(0, k, side1 == 0));
                    Check(follows && g.Nodes[0, n][Param.OutLength] > 2, "handle slides along the mirror line: " + plane + " " + n + " " + grip);
                }
        var bend = new Shape(2, 3);
        bend.Move(Grip.OutHandle, bend.Targets(Ids(0), 0, both, false), new V3(-0.4, 0, 0), both);
        Check(bend.Nodes[0, 0].mode == HandleMode.Free && Near(bend.Nodes[0, 0][Param.InAngle], -bend.Nodes[0, 0][Param.OutAngle], 1e-9)
              && Near(bend.Nodes[0, 2][Param.OutAngle], bend.Nodes[0, 0][Param.OutAngle], 1e-9), "bent handles on the mirror make a corner");
        bend.SetMode(Ids(0), HandleMode.Mirrored, both);
        Check(bend.Nodes[0, 0][Param.InAngle] == 0 && bend.Nodes[0, 0][Param.OutAngle] == 0, "smooth again on the mirror is flat");
        // Pulling a handle through its point and back must not lose it.
        var pulled = new Shape(2, 3);
        pulled.Move(Grip.OutHandle, pulled.Targets(Ids(0), 0, off0, false), new V3(0, 0, -5));
        Check(pulled.Nodes[0, 0][Param.OutLength] < 0.5, "handle pulled through its point shrinks");
        pulled.Move(Grip.OutHandle, pulled.Targets(Ids(0), 0, off0, false), new V3(0, 0, 0.6));
        Check(pulled.Nodes[0, 0][Param.OutLength] > 0.5, "and can be pulled out again");
        pulled.Move(Grip.OutHandle, pulled.Targets(Ids(0), 0, off0, false), new V3(0, 0, 50));
        Check(pulled.Nodes[0, 0][Param.OutLength] == 4, "handles reach 4");

        // Ready-made cross-sections.
        foreach (Profile profile in new[] { Profile.Round, Profile.Oval, Profile.Box, Profile.FlatSide })
            foreach (int count in new[] { 4, 6, 8, 16 })
            {
                var c = new Shape(2, 3); c.SetNodeCount(count);
                c.ApplyProfile(0, profile); c.ApplyProfile(1, profile);
                double area = Vol(c) / 3;
                // Exact areas: circle, ellipse, |x|^5+|z|^5=1, and roughly the circle without its cut-off side.
                double wanted = profile == Profile.Round ? Math.PI : profile == Profile.Oval ? 0.6 * Math.PI : profile == Profile.Box ? 3.80 : 2.67;
                Check(c.Count == count && Near(area, wanted, 0.05) && Near(c.Width(), 2, 0.03) && !c.Serialize().Contains("NaN"),
                      profile + " with " + count + " points, area " + area.ToString("F3") + " width " + c.Width().ToString("F3"));
            }

        // Career size limits.
        var narrow = new Shape(1.25, 3);
        var wide = narrow.Copy();
        wide.Move(Grip.Node, wide.Targets(Ids(0), 0, off0, true), new V3(3, 0, 0));
        double limited = wide.FitWidth(narrow, 2.5).Width();
        Check(limited > 2.45 && limited < 2.51, "width stops at the limit " + limited);
        var pasted = new Shape(5, 3); pasted.SetNodeCount(8);
        limited = pasted.FitWidth(narrow, 2.5).Width();
        Check(limited > 2.45 && limited < 2.51, "pasted shape is scaled down " + limited);
        Check(wide.FitWidth(wide, 1).Serialize() == wide.Serialize(), "a shape that was too wide already is left alone");
        Check(Math.Abs(wide.Width() - MeshData.Build(wide).MaxWidth) < 0.01, "quick width agrees with the mesh");

        // Restoring symmetry after free-hand edits.
        foreach (int count in new[] { 4, 6, 8 })
            foreach (MirrorPlane plane in new[] { MirrorPlane.X, MirrorPlane.Z })
                foreach (int keep in new[] { -1, 0, 1, 2 })
                {
                    var g = new Shape(2, 3); g.SetNodeCount(count);
                    var random = new Random(count * 10 + keep);
                    foreach (Node node in g.Nodes)
                    {
                        node[Param.Radius] += random.NextDouble() * 0.5;
                        node[Param.Slide] = random.NextDouble() * 0.3;
                        node[Param.InLength] = 1 + random.NextDouble();
                        node[Param.OutAngle] = random.NextDouble() * 30;
                        node[Param.Flare] = random.NextDouble() * 20;
                        node.mode = HandleMode.Free;
                    }
                    g.OffX[1] = 0.3; g.OffZ[1] = 0.2;
                    var was = g.Copy();
                    g.RestoreSymmetry(plane, keep);
                    Func<V3, V3> mirrorIt = v => plane == MirrorPlane.X ? new V3(-v.x, v.y, v.z) : new V3(v.x, v.y, -v.z);
                    var image = g.Transformed(mirrorIt);
                    bool good = (plane == MirrorPlane.X ? g.OffZ[1] == 0.2 : g.OffX[1] == 0.3);
                    for (int e = 0; e < 2; e++)
                        for (int n = 0; n < count; n++)
                            good &= Same(image.NodePos(e, n), g.NodePos(e, n)) && Same(image.RingTip(e, n, true), g.RingTip(e, n, true))
                                 && Same(image.RingTip(e, n, false), g.RingTip(e, n, false)) && Same(image.FlareTip(e, n), g.FlareTip(e, n));
                    double lean = keep < 0 ? 0 : plane == MirrorPlane.X ? Math.Cos(g.Angle(keep)) : Math.Sin(g.Angle(keep));
                    if (Math.Abs(lean) > 1e-6) good &= g.Nodes[0, keep][Param.Radius] == was.Nodes[0, keep][Param.Radius] && g.Nodes[0, keep][Param.Slide] == was.Nodes[0, keep][Param.Slide];
                    Check(good, "restore symmetry " + plane + ", " + count + " points, keep " + keep);
                }

        var snap = new Shape(2, 3);
        var snapTargets = snap.Targets(Ids(0), 0, both, false);
        snap.Move(Grip.Node, snapTargets, new V3(0.137, 0, 0), both); snap.Snap(Grip.Node, snapTargets);
        Check(Near(snap.Nodes[0, 0][Param.Radius], 1.15, 1e-9) && Near(snap.Nodes[0, 2][Param.Radius], 1.15, 1e-9), "snapping");
        return failed;
    }
}
