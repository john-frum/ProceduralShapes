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

    static Shape Odd(int count, bool offsets = true)
    {
        var s = new Shape(1.4, 2.5); s.SetNodeCount(count);
        var r = new Random(count);
        for (int e = 0; e < 2; e++)
        {
            for (int n = 0; n < count; n++)
            {
                s.Nodes[e, n][Param.Radius] += r.NextDouble() * 0.2; s.Nodes[e, n][Param.Slide] = r.NextDouble() * 0.1;
                s.Nodes[e, n][Param.OutAngle] = s.Nodes[e, n][Param.InAngle] = r.NextDouble() * 10; s.Nodes[e, n][Param.Flare] = r.NextDouble() * 10;
            }
            if (offsets) { s.OffX[e] = r.NextDouble() * 0.2; s.OffZ[e] = r.NextDouble() * 0.2; }
        }
        return s;
    }

    // Do both shapes fill the same space, one seen through map? Compared by their outlines, whichever way round.
    static double Gap(Shape a, Shape b, Func<V3, V3> map)
    {
        double worst = 0;
        for (int i = 0; i <= 4; i++)
        {
            V3[] x = a.Ring(i / 4.0, 12), y = b.Ring(i / 4.0, 12), z = b.Ring(1 - i / 4.0, 12);
            foreach (V3 v in x)
            {
                V3 p = map(v); double best = 1e9;
                foreach (V3 u in y) best = Math.Min(best, (u - p).Length);
                foreach (V3 u in z) best = Math.Min(best, (u - p).Length);
                worst = Math.Max(worst, best);
            }
        }
        return worst;
    }

    static double Leak;
    // Volume of a cut part. Leak says how far the surface is from being closed.
    static double CutVolume(Shape s, params CutPart[] cuts)
    {
        Solid body = null;
        MeshData plain = MeshData.Build(s);
        MeshCut c = CutPart.Cut(plain, ref body, new List<CutPart>(cuts));
        if (c == null) return plain.Volume;
        double v = 0; var flux = new V3(0, 0, 0);
        foreach (var list in new[] { c.Sides, c.Ends })
            for (int i = 0; i < list.Count; i += 3)
            {
                V3 a = c.Vertices[list[i]], b = c.Vertices[list[i + 1]], d = c.Vertices[list[i + 2]];
                v += V3.Dot(a, V3.Cross(b, d)) / 6; flux += V3.Cross(b - a, d - a) * 0.5;
            }
        Leak = flux.Length;
        return v;
    }

    // Matching by the closest position, linked ends, and points collapsed onto a line.
    static void Closest(Func<Shape, Shape, Func<V3, V3>, double> stray)
    {
        Func<V3, V3> up = v => new V3(v.x, v.y - 3, v.z);
        foreach (int theirs in new[] { 4, 8 })
            foreach (int count in new[] { 4, 8, 12 })
            {
                var them = new Shape(2, 4); them.SetNodeCount(theirs); them.ApplyProfile(1, Profile.Oval);
                var s = new Shape(2.2, 2); s.SetNodeCount(count);
                var before = new List<V3>(); for (int n = 0; n < count; n++) before.Add(s.NodePos(0, n));
                int size = s.MatchSizeNear(0, them, 1, up, 1).Count, curve = s.MatchCurvatureNear(0, them, 1, up, 1).Count;
                double off = stray(s, them, up);
                Check(size == count && curve == count && off < 0.03, count + " points on the closest places of " + theirs + ", off by " + off.ToString("F4"));
                bool closest = true;
                foreach (V3 v in them.Ring(1, 40))
                    for (int n = 0; n < count; n++) closest &= (before[n] - s.NodePos(0, n)).Length <= (before[n] - up(v)).Length + 1e-3;
                Check(closest, "no other place on the edge is closer, " + count + " to " + theirs);
            }

        // Only what is within reach changes.
        var round = new Shape(2, 4);
        var part = new Shape(2.2, 2); part.Nodes[0, 1][Param.Radius] = 1.6; part.Nodes[0, 1][Param.OutAngle] = part.Nodes[0, 1][Param.InAngle] = 7; part.Nodes[0, 1][Param.Flare] = 9;
        var near = part.MatchSizeNear(0, round, 1, up, 0.25);
        Check(near.Count == 3 && !near.Contains(1) && part.Nodes[0, 1][Param.Radius] == 1.6 && Near(part.Nodes[0, 0][Param.Radius], 1, 1e-6), "a point out of reach stays");
        near = part.MatchCurvatureNear(0, round, 1, up, 0.25);
        Node far = part.Nodes[0, 1];
        Check(near.Count == 3 && far[Param.OutAngle] == 7 && far[Param.InAngle] == 7 && far[Param.Flare] == 9 && far[Param.OutLength] == 1, "its curves stay too");
        Check(Math.Abs(part.Nodes[0, 0][Param.OutAngle]) < 1 && Math.Abs(part.Nodes[0, 0][Param.InAngle]) < 1 && part.Nodes[0, 0].mode != HandleMode.Free, "the curve beside it follows the edge");
        string same = part.Serialize();
        Check(new Shape(9, 2).MatchSizeNear(0, round, 1, up, 0.25).Count == 0 && part.MatchCurvatureNear(0, new Shape(9, 4), 1, up, 0.25).Count == 0 && part.Serialize() == same, "nothing within reach, nothing changes");
        var aside = new Shape(2.2, 2); near = aside.MatchSizeNear(0, round, 1, v => new V3(v.x + 0.5, v.y - 3, v.z), 0.45);
        Check(!near.Contains(2) && near.Contains(0) && Near(aside.Nodes[0, 0][Param.Radius], 1.5, 1e-3), "the edge is taken where it really is");

        // Turned and mirrored parts.
        Shape low = Odd(6); low.SetTilt(1, 20, -10); low.Twist[1] = 33;
        var top = new Shape(1.5, 2, 8); top.SetTilt(0, 15, 5); top.Twist[0] = -20;
        foreach (bool mirror in new[] { false, true })
        {
            // Placed so that both faces lie on each other.
            M3 mine = top.Frame(0), other = low.Frame(1);
            Func<V3, V3> map = v => { V3 q = other.Inverse(v - low.Center(1)); if (mirror) q.x = -q.x; return top.Center(0) + mine.Apply(q); };
            Shape s = top.Copy();
            int all = s.MatchSizeNear(0, low, 1, map, 5).Count; s.MatchCurvatureNear(0, low, 1, map, 5);
            double off = stray(s, low, map);
            Check(all == 8 && off < 0.04, "closest position on turned ends" + (mirror ? ", mirrored" : "") + ", off by " + off.ToString("F4"));
        }
        // A tip and a line as neighbours.
        var tip = new Shape(2, 4); tip.NoseCone(1);
        var flat = new Shape(2, 4, 8); flat.Collapse(Ids(16, 17, 18, 19, 20, 21, 22, 23), true);
        foreach (Shape thin in new[] { tip, flat })
        {
            var s = new Shape(1, 2, 8);
            s.MatchSizeNear(0, thin, 1, up, 5); s.MatchCurvatureNear(0, thin, 1, up, 5);
            bool good = !double.IsNaN(Vol(s)) && Vol(s) > 0;
            for (int n = 0; n < 8; n++) { foreach (double v in s.Nodes[0, n].v) good &= !double.IsNaN(v) && !double.IsInfinity(v); good &= Math.Abs(s.NodePos(0, n).x) < 1e-9; }
            Check(good, "closest position on a " + (thin == tip ? "tip" : "line"));
        }

        // Both ends the same: the matched cross-section goes to the other end, the side handles do not.
        var oval = new Shape(3, 4, 8); oval.ApplyProfile(1, Profile.Oval); oval.Nodes[1, 0][Param.Flare] = 12;
        var linked = new Shape(1, 2, 8);
        linked.MatchSize(0, oval, 1, up); linked.MatchCurvature(0, oval, 1, up); linked.CopyToOtherEnd(0, Ids(0, 1, 2, 3, 4, 5, 6, 7), true, true);
        double gap = 0; V3[] bottom = linked.Ring(0, 12), upper = linked.Ring(1, 12);
        for (int i = 0; i < bottom.Length; i++) gap = Math.Max(gap, (upper[i] - bottom[i] - new V3(0, 2, 0)).Length);
        Check(gap < 1e-9 && stray(linked, oval, up) < 0.01 && linked.Nodes[0, 0][Param.Flare] != 0 && linked.Nodes[1, 0][Param.Flare] == 0, "a match goes to both ends");

        // Collapsing.
        foreach (int count in new[] { 4, 6, 8, 16 })
            foreach (bool alongZ in new[] { true, false })
            {
                Shape s = Odd(count); string bottomBefore = s.NodePos(0, 0).x + ";" + s.NodePos(0, 1).z;
                var ids = new List<int>(); for (int n = 0; n < count; n++) ids.Add(Shape.Id(1, n));
                var kept = new List<double>(); for (int n = 0; n < count; n++) kept.Add(alongZ ? s.NodePos(1, n).z : s.NodePos(1, n).x);
                s.Collapse(ids, alongZ);
                double low0 = 1e9, high0 = -1e9; bool stay = true;
                foreach (V3 v in s.Ring(1, 12)) { double x = alongZ ? v.x : v.z; low0 = Math.Min(low0, x); high0 = Math.Max(high0, x); }
                for (int n = 0; n < count; n++) stay &= Math.Abs(kept[n] - (alongZ ? s.NodePos(1, n).z : s.NodePos(1, n).x)) < 1e-9;
                MeshData mesh = MeshData.Build(s); bool sound = mesh.Volume > 0;
                foreach (V3 v in mesh.Vertices) sound &= !double.IsNaN(v.x + v.y + v.z);
                foreach (V3 v in mesh.Normals) sound &= !double.IsNaN(v.x + v.y + v.z);
                Check(high0 - low0 < 1e-6 && stay && sound && bottomBefore == s.NodePos(0, 0).x + ";" + s.NodePos(0, 1).z,
                    "collapse along " + (alongZ ? "Z" : "X") + ", " + count + " points, " + (high0 - low0).ToString("E1") + " wide");
            }
        var side = new Shape(2, 2, 8); side.Collapse(Ids(7, 0, 1), true);
        V3[] edge = side.Ring(0, 10); double lowest = 1e9, highest = -1e9;
        for (int q = 0; q < 8; q++) for (int i = 0; i <= 10; i++) if (q == 7 || q == 0) { double x = edge[q * 11 + i].x; lowest = Math.Min(lowest, x); highest = Math.Max(highest, x); }
        Check(highest - lowest < 1e-6 && Near(side.NodePos(0, 0).x, (1 + Math.Sqrt(2)) / 3, 1e-6) && Same(side.NodePos(0, 4), new Shape(2, 2, 8).NodePos(0, 4)), "collapsing some points makes one flat side");
        var once = side.Serialize(); side.Collapse(Ids(3), true);
        Check(side.Serialize() == once, "one point alone has nothing to join");
        var both = new Shape(2, 2); both.Collapse(Ids(0, 1, 2, 3, 16, 17, 18, 19), true);
        Check(Math.Abs(Vol(both)) < 1e-6, "both ends flat the same way have no volume");
        both = new Shape(2, 2); both.Collapse(Ids(0, 1, 2, 3), true); both.Collapse(Ids(16, 17, 18, 19), false);
        Check(Vol(both) > 0.5, "flat crosswise, they do");
    }

    static double Apart(V3[] a, V3[] b)
    {
        double worst = 0;
        foreach (V3 p in a) { double best = 1e9; for (int i = 0; i < b.Length; i++) { V3 d = b[(i + 1) % b.Length] - b[i]; double s = V3.Dot(d, d) < 1e-20 ? 0 : Math.Max(0, Math.Min(1, V3.Dot(p - b[i], d) / V3.Dot(d, d))); best = Math.Min(best, (b[i] + d * s - p).Length); } worst = Math.Max(worst, best); }
        return worst;
    }

    // Ends with different numbers of points.
    static void MixedCounts()
    {
        int[] all = { 4, 6, 8, 10, 14, 16 };
        foreach (int low in all) foreach (int high in all)
        {
            if (low == high) continue;
            string name = low + " and " + high + " points";
            var s = new Shape(2, 3, low); s.SetNodeCount(1, high);
            double round = 0;
            for (int i = 0; i <= 10; i++) foreach (V3 v in s.Ring(i / 10.0, 5)) round = Math.Max(round, Math.Abs(Math.Sqrt(v.x * v.x + v.z * v.z) - 1));
            var tapered = new Shape(1, 3, low); tapered.SetNodeCount(1, high);
            for (int n = 0; n < high; n++) tapered.Nodes[1, n][Param.Radius] = 1;
            tapered.Straighten(); double cone = Vol(tapered), taper = 0;
            for (int i = 0; i <= 10; i++) foreach (V3 v in tapered.Ring(i / 10.0, 5)) taper = Math.Max(taper, Math.Abs(Math.Sqrt(v.x * v.x + v.z * v.z) - 0.75 - v.y / 6));
            Check(round < 1.5e-3 && taper < 4e-3 && Near(cone, Math.PI * 3 * (0.25 + 0.5 + 1) / 3, 0.01), name + " keep a cylinder and a cone, off by " + round.ToString("E1") + ", " + taper.ToString("E1"));

            // Each end keeps exactly its own outline.
            Shape a = Odd(low), b = Odd(high), c = a.Copy(); c.SetNodeCount(1, high);
            for (int n = 0; n < high; n++) { Array.Copy(b.Nodes[1, n].v, c.Nodes[1, n].v, 9); c.Nodes[1, n].mode = b.Nodes[1, n].mode; }
            c.OffX[1] = b.OffX[1]; c.OffZ[1] = b.OffZ[1];
            Check(Apart(c.Ring(0, 10), a.Ring(0, 100)) < 1e-4 && Apart(c.Ring(1, 10), b.Ring(1, 100)) < 1e-4, name + ": both outlines unchanged");
            // No jumps from one height to the next, no broken numbers.
            c.SetTilt(1, 25, -10); c.Twist[1] = 30;
            double jump = 0; V3[] before = null; bool sound = true;
            for (int i = 0; i <= 200; i++)
            {
                V3[] ring = c.Ring(i / 200.0, 6);
                for (int k = 0; k < ring.Length; k++) { sound &= !double.IsNaN(ring[k].x + ring[k].y + ring[k].z); if (before != null) jump = Math.Max(jump, (ring[k] - before[k]).Length); }
                before = ring;
            }
            Check(sound && jump < 0.06 && Vol(c) > 1, name + ": smooth walls, largest step " + jump.ToString("F3"));
            Shape back;
            Check(Shape.TryParse(c.Serialize(), out back) && back.Serialize() == c.Serialize() && back.CountAt(0) == low && back.CountAt(1) == high && Apart(c.Ring(0.4, 6), back.Ring(0.4, 6)) < 1e-12, name + ": saves and loads");
            foreach (Func<V3, V3> map in new Func<V3, V3>[] { v => new V3(-v.x, v.y, v.z), v => new V3(v.z, v.y, -v.x), v => new V3(v.x, -v.y, -v.z), v => { double q = 0.6; return new V3(v.x * Math.Cos(q) - v.z * Math.Sin(q), v.y, v.x * Math.Sin(q) + v.z * Math.Cos(q)); } })
            {
                // Leaning ends turned by an odd angle are only close, so this is without the lean.
                Shape plain = c.Copy(); plain.SetTilt(1, 0, 0);
                Shape twin = plain.Transformed(map); double off = 0; bool over = map(new V3(0, 1, 0)).y < 0;
                for (int i = 0; i <= 3; i++)
                {
                    V3[] mine = plain.Ring(i / 3.0, 4);
                    for (int k = 0; k < mine.Length; k++) mine[k] = map(mine[k]);
                    off = Math.Max(off, Apart(mine, twin.Ring(over ? 1 - i / 3.0 : i / 3.0, 40)));
                }
                Check(off < 2e-3, name + ": symmetry counterpart, off by " + off.ToString("E1"));
            }
            c.Hollow = true;
            Check(Vol(c) > 0.1, name + ": hollow");
        }
        // The same number again: the ordinary way of building gives the same shape.
        Shape odd = Odd(4); Shape finer = odd.Copy(); finer.SetNodeCount(1, 8);
        double change = 0; for (int i = 0; i <= 8; i++) change = Math.Max(change, Apart(finer.Ring(i / 8.0, 20), odd.Ring(i / 8.0, 80)));
        Check(change < 0.03, "more points on one end barely change the part, " + change.ToString("F4"));
        // Tips, collapsed ends, matching, symmetry.
        var nose = new Shape(2, 3, 4); nose.SetNodeCount(1, 8); nose.NoseCone(1);
        Check(nose.SameCounts && nose.CountAt(0) == 4 && Vol(nose) > 3, "a nose takes the number of its wide end");
        nose.NoseCone(0);
        Check(nose.Nodes[0, 0][Param.Radius] == 0 && Near(nose.Nodes[1, 3][Param.Radius], 1, 1e-9), "and can be turned round");
        var tip = new Shape(2, 3, 4); tip.SetNodeCount(1, 8); for (int n = 0; n < 8; n++) tip.Nodes[1, n][Param.Radius] = 0;
        double unround = 0; foreach (V3 v in tip.Ring(0.5, 8)) unround = Math.Max(unround, Math.Abs(Math.Sqrt(v.x * v.x + v.z * v.z) - 0.5));
        Check(unround < 0.01, "round up to a tip, off by " + unround.ToString("F4"));
        var wing = new Shape(2, 3, 4); wing.SetNodeCount(1, 12); var top = new List<int>(); for (int n = 0; n < 12; n++) top.Add(Shape.Id(1, n));
        wing.Collapse(top, true);
        double wide = 0; foreach (V3 v in wing.Ring(1, 8)) wide = Math.Max(wide, Math.Abs(v.x));
        double most = 0; for (int i = 0; i <= 20; i++) foreach (V3 v in wing.Ring(i / 20.0, 8)) most = Math.Max(most, Math.Max(Math.Abs(v.x), Math.Abs(v.z)));
        Check(wide < 1e-9 && most < 1.02 && Vol(wing) > 2, "an end collapsed to a line, widest " + most.ToString("F3"));
        var sym = new SymmetrySetting { Mode = Symmetry.Mirror, Plane = MirrorPlane.Both };
        var part = new Shape(2, 3, 4); part.SetNodeCount(1, 8);
        Check(part.Targets(Ids(Shape.Id(1, 1)), Shape.Id(1, 1), sym, true).Count == 4 && part.Targets(Ids(1), 1, sym, true).Count == 2, "symmetry goes by the points of its own end");
        Check(part.Across(0, 1) == 2 && part.Across(1, 2) == 1 && part.Across(1, 7) == 0, "the closest point of the other end");
        part.Nodes[1, 1][Param.Radius] = 1.4; part.Nodes[0, 1][Param.Radius] = 1.2; part.RestoreSymmetry(MirrorPlane.X, 1, 1);
        Check(part.Nodes[1, 3][Param.Radius] == 1.4 && part.Nodes[0, 1][Param.Radius] == 1.2, "restore symmetry");
        // A nose keeps the curves of both ends.
        var shaped = Odd(8, false); shaped.ApplyProfile(1, Profile.Box); shaped.Nodes[0, 2].mode = HandleMode.Free; shaped.Nodes[0, 2][Param.InAngle] = 30;
        Shape was = shaped.Copy(); shaped.NoseCone(1);
        bool kept = Apart(shaped.Ring(0, 10), was.Ring(0, 80)) < 1e-9, curves = true;
        for (int n = 0; n < 8; n++)
        {
            kept &= shaped.Nodes[0, n][Param.Flare] == was.Nodes[0, n][Param.Flare];
            foreach (Param p in new[] { Param.InAngle, Param.InLength, Param.OutAngle, Param.OutLength }) curves &= shaped.Nodes[1, n][p] == was.Nodes[1, n][p];
        }
        V3[] close = shaped.Ring(0.999, 10), box = was.Ring(1, 80); double big = 0, bigBox = 0;
        foreach (V3 v in close) big = Math.Max(big, Math.Sqrt(v.x * v.x + v.z * v.z)); foreach (V3 v in box) bigBox = Math.Max(bigBox, Math.Sqrt(v.x * v.x + v.z * v.z));
        for (int i = 0; i < close.Length; i++) close[i] = new V3(close[i].x * bigBox / big, 0, close[i].z * bigBox / big);
        for (int i = 0; i < box.Length; i++) box[i].y = 0;
        Check(kept && curves && Apart(close, box) < 0.02, "a nose keeps the wide end, and the outline of its tip, off by " + Apart(close, box).ToString("F4"));
        string first = shaped.Serialize(); shaped.NoseCone(1);
        Check(Apart(shaped.Ring(0.5, 10), was.Ring(0.5, 10)) > 0 && Shape.TryParse(first, out was) && Apart(shaped.Ring(0.7, 10), was.Ring(0.7, 80)) < 1e-6, "pressing it again changes nothing");
        // A crease that starts along the part comes in gradually.
        var channel = new Shape(1.25, 6, 8); Node nd = channel.Nodes[1, 0]; nd[Param.Radius] = 0.35; nd.mode = HandleMode.Free; nd[Param.InAngle] = 60; nd[Param.OutAngle] = -60;
        MeshData mesh = MeshData.Build(channel); double step = 0, last = 0;
        for (int i = 0; i <= 48; i++)
        {
            V3 x = mesh.Normals[i * 72 + 71], y = mesh.Normals[i * 72]; double angle = Math.Acos(Math.Max(-1, Math.Min(1, V3.Dot(x, y)))) * 180 / Math.PI;
            if (i > 0) step = Math.Max(step, Math.Abs(angle - last)); last = angle;
        }
        Check(step < 15 && last > 60, "a crease fades in, largest step " + step.ToString("F1") + " degrees, at the end " + last.ToString("F0"));
    }

    static void Cutting()
    {
        var s = new Shape(1.25, 2); double full = Vol(s), r = 0.25;
        Check(Near(full - CutVolume(s, new CutPart { Shape = new Shape(0.5, 2) }), Math.PI * r * r * 2, 0.02) && Leak < 1e-9, "a hole as long as the part goes right through it");
        double cross = full - CutVolume(s, new CutPart { Shape = new Shape(0.5, 2), TurnZ = 90 });
        Check(cross > Math.PI * r * r * 1.1 && cross < Math.PI * r * r * 1.25 && Leak < 1e-9, "a hole across");
        Check(CutVolume(s, new CutPart { Shape = new Shape(1.25, 2) }) < 0.01, "cutting a part with itself leaves nothing");
        Check(CutVolume(s, new CutPart { Position = new V3(5, 0, 0) }) == full && CutVolume(s, new CutPart { On = false }) == full, "a cut that misses or is off changes nothing");
        double pocket = full - CutVolume(s, new CutPart { Shape = new Shape(0.4, 0.4) });
        Check(Near(pocket, Math.PI * 0.04 * 0.4, 0.02) && Leak < 1e-9, "a cut inside the part makes a cavity");
        double two = full - CutVolume(s, new CutPart { Shape = new Shape(0.4, 3), TurnZ = 90, Position = new V3(0, 0.1, 0) }, new CutPart { Shape = new Shape(0.4, 3), TurnZ = 90, Position = new V3(0, -0.1, 0) });
        double one = full - CutVolume(s, new CutPart { Shape = new Shape(0.4, 3), TurnZ = 90 });
        Check(two > one * 1.3 && two < one * 2 - 0.01 && Leak < 1e-9, "overlapping cuts are not counted twice");
        var hollow = new Shape(1.25, 2) { Hollow = true };
        double window = Vol(hollow) - CutVolume(hollow, new CutPart { Shape = new Shape(0.5, 1), TurnZ = 90, Position = new V3(0.6, 0, 0) });
        Check(window > 0.018 && window < 0.026 && Leak < 1e-9, "a window in a hollow part takes only wall " + window);

        // Copies.
        var hole = new CutPart { Shape = new Shape(0.2, 0.5), TurnZ = 90, Position = new V3(0.625, 0, 0) };
        double bite = full - CutVolume(s, hole);
        hole.MirrorX = true; Check(hole.Placements().Count == 2 && Near(full - CutVolume(s, hole), 2 * bite, 0.02) && Leak < 1e-9, "mirrored across X");
        hole.MirrorZ = true; Check(hole.Placements().Count == 2, "a mirror image that lands on the original is left out");
        hole.MirrorX = hole.MirrorZ = false; hole.Circle = 12; hole.Row = 3; hole.Step = new V3(0, 0.3, 0);
        Check(hole.Placements().Count == 36 && Near(full - CutVolume(s, hole), 36 * bite, 0.06) && Leak < 1e-9, "3 in a row, 12 around");
        hole.Spread = 90; Check(hole.Placements().Count == 36 && Same(hole.Placements()[33].Move, new V3(0, 0, -0.625)), "a quarter circle ends at 90 degrees");

        var odd = new CutPart { Shape = Odd(6), Position = new V3(0.2, 0.3, 0.4), TurnX = 25, TurnY = -40, TurnZ = 130, Row = 2, Circle = 3, CircleAxis = 0, Spread = 100, MirrorY = true, Step = new V3(0.1, 0.2, -0.3) };
        CutPart back; Check(CutPart.TryParse(odd.Serialize(), out back) && back.Serialize() == odd.Serialize() && CutPart.ParseAll(odd.Serialize() + "|junk|" + odd.Serialize()).Count == 2, "saved and read");
        M3 turn = odd.Turn; back.Turn = turn; Check(Same(back.Turn.x, turn.x) || (back.Turn.x - turn.x).Length < 1e-5, "angles of a direction");
        back.TurnX = 30; back.TurnY = 90; back.TurnZ = 20; turn = back.Turn; back.Turn = turn; Check((back.Turn.x - turn.x).Length + (back.Turn.z - turn.z).Length < 1e-4, "angles at the quarter turn");
        var places = odd.Placements(); var parts = odd.Separate(); double gap = 0;
        for (int i = 0; i < parts.Count; i++) gap = Math.Max(gap, Gap(odd.Shape, parts[i].Shape, v => { V3 p = places[i].Apply(v) - parts[i].Position; return parts[i].Turn.Inverse(p); }));
        Check(parts.Count == 12 && gap < 1e-4, "separate copies stay where they were " + gap);
        foreach (Func<V3, V3> map in new Func<V3, V3>[] { v => new V3(-v.x, v.y, v.z), v => new V3(v.x, -v.y, -v.z), v => new V3(v.z, v.y, v.x) })
        {
            var there = new List<Placement>(); var shapes = new List<Shape>(); foreach (CutPart c in odd.Transformed(map)) foreach (Placement p in c.Placements()) { there.Add(p); shapes.Add(c.Shape); }
            double worst = 0;
            foreach (Placement p in places)
            {
                double best = 1e9;
                for (int i = 0; i < there.Count; i++) if ((there[i].Apply(shapes[i].Center(0) * 0.5 + shapes[i].Center(1) * 0.5) - map(p.Apply(odd.Shape.Center(0) * 0.5 + odd.Shape.Center(1) * 0.5))).Length < 1e-3)
                    { Placement q = there[i]; best = Math.Min(best, Gap(odd.Shape, shapes[i], v => q.Turn.Inverse(map(p.Apply(v)) - q.Move))); }
                worst = Math.Max(worst, best);
            }
            Check(there.Count == 12 && worst < 1e-3, "cuts of a symmetry counterpart " + worst);
        }
        // Any mix of shapes has to give a closed surface.
        var random = new Random(5); double leak = 0;
        for (int i = 0; i < 40; i++)
        {
            Shape body = Odd(4 + 2 * (i % 3)); if (i % 4 == 0) body.Hollow = true; body.SetTilt(1, i, -i / 2.0); body.Twist[1] = i * 3;
            var cuts = new CutPart[1 + i % 3];
            for (int k = 0; k < cuts.Length; k++) cuts[k] = new CutPart { Shape = Odd(4 + 2 * ((i + k) % 4)), Position = new V3(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5), TurnX = random.Next(360), TurnY = random.Next(360), TurnZ = 45 * random.Next(8), Circle = 1 + i % 4 };
            CutVolume(body, cuts); leak = Math.Max(leak, Leak);
        }
        Check(leak < 1e-6, "40 random cuts leave closed surfaces " + leak);
    }

    static void Rotation()
    {
        var s = new Shape(1, 3);
        s.Twist[1] = 90;
        Check(Near(Vol(s), Math.PI * 0.75, 0.01), "a twisted cylinder is still a cylinder");
        s.ApplyProfile(0, Profile.Box); s.ApplyProfile(1, Profile.Box);
        double box = Vol(s); s.Twist[1] = 0;
        Check(Near(box, Vol(s), 0.01), "twisting a box keeps its volume");

        s = new Shape(1, 3); s.SetTilt(1, 30, 0);
        V3 up = s.Up(1);
        Check(Near(up.x, 0.5, 1e-9) && Near(up.z, 0, 1e-9), "tilt X leans towards +X");
        var ring = s.Ring(1, 8); double off = 0; foreach (V3 v in ring) off = Math.Max(off, Math.Abs(V3.Dot(v - s.Center(1), up)));
        Check(off < 1e-9, "a tilted end stays flat");
        Check(Vol(s) > 2.1 && Vol(s) < 2.6, "a bent cylinder has a sensible volume " + Vol(s));
        for (int e = 0; e < 2; e++) for (int n = 0; n < 4; n++)
        {
            var odd = Odd(4); odd.SetTilt(e, 20, -35); odd.Twist[e] = 50; odd.SetTilt(1 - e, -10, 5);
            var r = odd.Ring(e, 200); int k = n * 201;
            if (!Same(r[k], odd.NodePos(e, n))) Check(false, "the end's points lie on the outline");
            V3 want = (odd.RingTip(e, n, true) - odd.NodePos(e, n)).Normalized, got = (r[k + 1] - r[k]).Normalized;
            if ((want - got).Length > 0.03) Check(false, "curve handles follow the turned end");
        }
        for (int count = 4; count <= 8; count += 2)
        {
            var o = Odd(count); o.SetTilt(0, 25, 10); o.SetTilt(1, -15, 30); o.Twist[0] = 20; o.Twist[1] = -70;
            Shape back; Check(Shape.TryParse(o.Serialize(), out back) && back.Serialize() == o.Serialize() && Gap(o, back, v => v) < 1e-9, "a turned shape is saved and read, " + count);
            foreach (Grip g in new[] { Grip.Node, Grip.OutHandle, Grip.Side })
            {
                var c = o.Copy(); foreach (Node nd in c.Nodes) nd.mode = HandleMode.Free;
                V3 d = c.Frame(1).Apply(g == Grip.Side ? new V3(0, -0.05, 0) : new V3(0.05, 0, 0.03));
                Func<V3> at = () => g == Grip.Node ? c.NodePos(1, 1) : g == Grip.Side ? c.FlareTip(1, 1) : c.RingTip(1, 1, true);
                V3 from = at(); c.Move(g, c.Targets(Ids(17), 17, new SymmetrySetting(), false), d);
                Check((at() - from - d).Length < (g == Grip.Side ? 0.03 : 1e-6), "a dragged " + g + " follows the mouse on a turned end " + (at() - from - d).Length.ToString("0.0000"));
            }
            Func<V3, V3> flip = v => new V3(-v.x, v.y, v.z);
            Check(Gap(o, o.Transformed(flip), flip) < 1e-6, "mirrored counterpart of a turned shape " + Gap(o, o.Transformed(flip), flip));
            M3 aside = M3.Around(new V3(0, 1, 0), 0.3); Func<V3, V3> slant = v => aside.Apply(flip(v));
            Check(Gap(o, o.Transformed(slant), slant) < 0.04, "counterpart turned by an odd angle " + Gap(o, o.Transformed(slant), slant));
            Func<V3, V3> over = v => new V3(v.x, -v.y, -v.z);
            Check(Gap(o, o.Transformed(over), over) < 1e-6, "upside-down counterpart of a turned shape " + Gap(o, o.Transformed(over), over));
        }
        var st = Odd(4, false); st.SetTilt(1, 20, 0); foreach (Node nd in st.Nodes) nd[Param.Slide] = 0; st.Straighten();
        double bow = 0;
        for (int i = 0; i <= 10; i++) { V3 a = st.NodePos(0, 0), b = st.NodePos(1, 0), p = st.Ring(i / 10.0, 1)[0]; bow = Math.Max(bow, V3.Cross(p - a, (b - a).Normalized).Length); }
        Check(bow < 0.01, "straight sides with a tilted end, bow " + bow);
        var count8 = Odd(4); count8.SetTilt(1, 30, 0); var was = count8.Copy(); count8.SetNodeCount(8);
        Check(Gap(was, count8, v => v) < 0.06, "changing the point count keeps the tilt " + Gap(was, count8, v => v));

        // A part stacked on a tilted, twisted end: it is turned with the end and matches it.
        var low = Odd(4); low.SetTilt(1, 25, -10); low.Twist[1] = 15;
        M3 f = low.Frame(1); var top = new Shape(1, 2);
        Func<V3, V3> map = v => f.Inverse(v - low.Center(1)) + top.Center(0);
        top.MatchSize(0, low, 1, map); top.MatchCurvature(0, low, 1, map);
        double worst = 0; var ra = low.Ring(1, 32); var rb = top.Ring(0, 32);
        for (int i = 0; i < ra.Length; i++) worst = Math.Max(worst, (map(ra[i]) - rb[i]).Length);
        Check(worst < 1e-6, "matching a turned end " + worst);
        low.RestoreSymmetry(MirrorPlane.X, 0); Func<V3, V3> mirror = v => new V3(-v.x, v.y, v.z);
        Check(Gap(low, low, mirror) < 1e-6 && low.TiltZ[1] == -10, "restoring X symmetry levels only the lean across X");
        // Turning about the end's own directions, again and again.
        var g3 = Odd(4); var dice = new Random(4); double slip = 0;
        for (int i = 0; i < 60; i++)
        {
            M3 f0 = g3.Frame(1); V3 axis = i % 2 == 0 ? f0.x : f0.z; double angle = dice.NextDouble() * 0.6 - 0.3;
            M3 f1 = M3.Around(axis, angle) * f0; g3.Turn(1, axis, angle); M3 now = g3.Frame(1);
            if (f1.y.y > Math.Cos(79 * Math.PI / 180)) slip = Math.Max(slip, (now.x - f1.x).Length + (now.y - f1.y).Length);
        }
        Check(slip < 1e-3, "an end turns about its own directions, slip " + slip);
        g3.Turn(1, new V3(1, 0, 0), 2); Check(Math.Sqrt(g3.TiltX[1] * g3.TiltX[1] + g3.TiltZ[1] * g3.TiltZ[1]) < 80.02, "never past the limit");

        // Pulling a point.
        for (int e = 0; e < 2; e++) for (int n = 0; n < 4; n++)
        {
            var pull = new Shape(1.25, 2); V3 was0 = pull.NodePos(e, n), across0 = pull.NodePos(e, (n + 2) % 4);
            pull.Pull(e, n, Ids(Shape.Id(e, n)), 0.2);
            Check(Near((pull.NodePos(e, n) - was0).y, 0.2, 1e-3) && Near((pull.NodePos(e, (n + 2) % 4) - across0).y, -0.2, 1e-3) && pull.Length == 2 && pull.Twist[e] == 0
                  && pull.Nodes[e, n][Param.Radius] == 0.625, "pulling point " + n + " of end " + e + " tilts it");
        }
        Check(!new Shape().CanPull(1, Ids(16, 17, 18, 19)) && new Shape().CanPull(1, Ids(16, 17)), "all points together do not tilt");

        // Side handles stand on the end face, wherever the point or the end goes.
        var sq = new Shape(1.25, 2); sq.OffX[1] = 0.5; sq.OffZ[0] = -0.3; sq.SetTilt(1, 20, 35); sq.SetTilt(0, -15, 5); sq.Twist[1] = 25;
        sq.Move(Grip.Node, sq.Targets(Ids(17), 17, new SymmetrySetting(), false), new V3(0.2, 0, 0.3)); double lean3 = 0;
        for (int e = 0; e < 2; e++) for (int n = 0; n < 4; n++) lean3 = Math.Max(lean3, V3.Cross((sq.FlareTip(e, n) - sq.NodePos(e, n)).Normalized, sq.Up(e)).Length);
        Check(lean3 < 1e-9, "side handles stay at a right angle to the end face");
        sq = new Shape(1.25, 2); sq.OffX[1] = 0.8; sq.OffZ[1] = 0.4; sq.Straighten(); double bow3 = 0;
        for (int i = 0; i <= 10; i++) for (int n = 0; n < 4; n++) { V3 a = sq.NodePos(0, n), b = sq.NodePos(1, n), p = sq.Ring(i / 10.0, 1)[n * 2]; bow3 = Math.Max(bow3, V3.Cross(p - a, (b - a).Normalized).Length); }
        Check(bow3 < 1e-9, "Straight still gives straight walls on a skewed part");
        Shape again3; Check(Shape.TryParse(sq.Serialize(), out again3) && Gap(sq, again3, v => v) < 1e-12 && new Shape().Serialize().StartsWith("v3"), "saved with its side handles");
        sq.SetNodeCount(8); Check(Gap(sq, again3, v => v) < 0.045, "8 points on a skewed part " + Gap(sq, again3, v => v));

        var hollow = Odd(4); hollow.Hollow = true; hollow.SetTilt(1, 30, 10); hollow.Twist[1] = 30;
        Check(Vol(hollow) > 0 && Vol(hollow) < Vol(Odd(4)), "a turned hollow part");
    }

    static int Main()
    {
        Rotation();
        Cutting();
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
            Check(c.CountAt(0) == count && Near(Vol(c), Math.PI * 3, 0.01), count + " points keeps a cylinder");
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
            bool fits = mine.CountAt(0) == 8;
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
            Check(Shape.TryParse(old.ToString(), out back) && back.CountAt(0) == 4 && !back.Hollow && back.Length == 2, "older save loads " + header);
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
            double turn = r.Angle(0, n) - r.Angle(0, 1);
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
        Check(few.CountAt(0) == 4 && Near(few.Nodes[0, 1][Param.OutLength], 1, 0.02) && Math.Abs(few.Nodes[0, 1][Param.OutAngle]) < 1,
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
                Check(fit.CountAt(0) == mineCount && miss < 0.03 && far == fit.Nodes[1, 0][Param.Radius] + ";" + fit.Nodes[1, 1][Param.Radius],
                      mineCount + " points match " + theirs + ", off by " + miss.ToString("F4"));
            }

        MixedCounts();
        Closest(stray);

        // Handles of points on a mirror line move both ways, and past the old limit of 2.
        foreach (MirrorPlane plane in new[] { MirrorPlane.X, MirrorPlane.Z, MirrorPlane.Both })
            for (int n = 0; n < 4; n++)
                foreach (Grip grip in new[] { Grip.InHandle, Grip.OutHandle })
                {
                    var sym = new SymmetrySetting { Mode = Symmetry.Mirror, Plane = plane };
                    var g = new Shape(2, 3);
                    bool outgoing = grip == Grip.OutHandle;
                    V3 start = g.RingTip(0, n, outgoing), move = g.Tangent(0, n) * (outgoing ? 0.9 : -0.9);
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
                Check(c.CountAt(0) == count && Near(area, wanted, 0.05) && Near(c.Width(), 2, 0.03) && !c.Serialize().Contains("NaN"),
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
                    double lean = keep < 0 ? 0 : plane == MirrorPlane.X ? Math.Cos(g.Angle(0, keep)) : Math.Sin(g.Angle(0, keep));
                    if (Math.Abs(lean) > 1e-6) good &= g.Nodes[0, keep][Param.Radius] == was.Nodes[0, keep][Param.Radius] && g.Nodes[0, keep][Param.Slide] == was.Nodes[0, keep][Param.Slide];
                    Check(good, "restore symmetry " + plane + ", " + count + " points, keep " + keep);
                }

        var snap = new Shape(2, 3);
        var snapTargets = snap.Targets(Ids(0), 0, both, false);
        snap.Move(Grip.Node, snapTargets, new V3(0.137, 0, 0), both); snap.Snap(Grip.Node, snapTargets);
        Check(Near(snap.Nodes[0, 0][Param.Radius], 1.15, 1e-9) && Near(snap.Nodes[0, 2][Param.Radius], 1.15, 1e-9), "snapping");

        foreach (double roundSize in new[] { 0.3, 2, 10.0 })
            foreach (int count in new[] { 4, 8, 16 })
                Check(Near(ToolingSize.Diameter(new Shape(roundSize, 2, count)), roundSize, 5e-4), "tooling size of a round part, " + roundSize + " m, " + count + " points");
        var tilted = new Shape(2, 6); tilted.SetLean(1, new V3(0.6, 0.8, 0));
        Check(Near(ToolingSize.Diameter(tilted), 2, 0.03), "tooling size of a round part with a leaning end");
        var cone = new Shape(1, 3); for (int n = 0; n < 4; n++) cone.Nodes[1, n][Param.Radius] = 1.5;
        Check(Near(ToolingSize.Diameter(cone), 3, 5e-3), "tooling size of a cone is that of its wide end");
        Func<double, double, Shape> Wing = (span, thick) =>
        {
            var wing = new Shape(span, 2);
            for (int e = 0; e < 2; e++) wing.Nodes[e, 1][Param.Radius] = wing.Nodes[e, 3][Param.Radius] = thick / 2;
            return wing;
        };
        Func<double, double> price = size0 => 0.0625 * (3250 * size0 * size0 + 7000 * size0 + 500);     // RP-1, first tooling, 2 m long
        foreach (double span in new[] { 4, 10, 20.0 })
        {
            double size = ToolingSize.Diameter(Wing(span, 0.3));
            Console.WriteLine("     " + span + " m wing, 0.3 m thick: tooled as " + size.ToString("0.00") + " m, " + price(size).ToString("0") + " instead of " + price(span).ToString("0"));
            Check(price(size) < price(span) * 0.35, "a wing is much cheaper to tool, " + span + " m");
        }
        Check(ToolingSize.Diameter(Wing(10, 0.02)) > 2, "a paper-thin wing still pays for its skin");
        double last = 0; bool rising = true;
        for (double thick = 0.02; thick <= 10; thick += 0.1) { double size = ToolingSize.Diameter(Wing(10, thick)); rising &= size >= last - 1e-9; last = size; }
        Check(rising, "a thicker part never costs less");
        var box = new Shape(2, 2); box.ApplyProfile(0, Profile.Box); box.ApplyProfile(1, Profile.Box);
        Check(ToolingSize.Diameter(box) <= box.Width() + 1e-9, "never dearer than by the widest measure");
        return failed;
    }
}
