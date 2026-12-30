// Subtracts shapes from a mesh. Pure maths (no Unity/KSP references) so it can be unit tested.
using System;
using System.Collections.Generic;

namespace ProceduralShapes
{
    // Where one copy of a cutting part sits: its own coordinates to those of the part being cut.
    public struct Placement
    {
        public M3 Turn;                  // may mirror
        public V3 Move;
        public Placement(M3 turn, V3 move) { Turn = turn; Move = move; }
        public V3 Apply(V3 v) => Turn.Apply(v) + Move;
        public static Placement operator *(Placement a, Placement b) => new Placement(a.Turn * b.Turn, a.Apply(b.Move));
    }

    // A closed triangle mesh that can be asked quickly which triangles are near a box, and
    // whether a point is inside.
    public class Solid
    {
        public readonly V3[] P;
        public readonly int[] T;
        readonly int[] order;            // triangles, sorted so that every tree node owns a run of them
        readonly List<Box> tree = new List<Box>();
        readonly Box[] boxes;

        struct Box
        {
            public double x0, y0, z0, x1, y1, z1;
            public int first, count, right;          // right: the second child (the first one follows directly)
            public void Add(V3 p)
            {
                if (p.x < x0) x0 = p.x; if (p.x > x1) x1 = p.x;
                if (p.y < y0) y0 = p.y; if (p.y > y1) y1 = p.y;
                if (p.z < z0) z0 = p.z; if (p.z > z1) z1 = p.z;
            }
            public void Add(Box b) { Add(new V3(b.x0, b.y0, b.z0)); Add(new V3(b.x1, b.y1, b.z1)); }
            public bool Meets(Box b) => x0 <= b.x1 && b.x0 <= x1 && y0 <= b.y1 && b.y0 <= y1 && z0 <= b.z1 && b.z0 <= z1;
            public static Box Empty => new Box { x0 = 1e30, y0 = 1e30, z0 = 1e30, x1 = -1e30, y1 = -1e30, z1 = -1e30 };
        }

        public Solid(V3[] points, int[] triangles)
        {
            P = points;
            T = triangles;
            int n = T.Length / 3;
            boxes = new Box[n];
            order = new int[n];
            var centre = new V3[n];
            for (int i = 0; i < n; i++)
            {
                Box b = Box.Empty;
                for (int k = 0; k < 3; k++) b.Add(P[T[3 * i + k]]);
                boxes[i] = b;
                order[i] = i;
                centre[i] = new V3(b.x0 + b.x1, b.y0 + b.y1, b.z0 + b.z1);
            }
            if (n > 0) Split(0, n, centre);
        }

        void Split(int first, int count, V3[] centre)
        {
            int self = tree.Count;
            Box b = Box.Empty, c = Box.Empty;
            for (int i = first; i < first + count; i++) { b.Add(boxes[order[i]]); c.Add(centre[order[i]]); }
            b.first = first;
            b.count = count;
            tree.Add(b);
            if (count <= 6) return;
            double x = c.x1 - c.x0, y = c.y1 - c.y0, z = c.z1 - c.z0;
            var keys = new double[count];
            for (int i = 0; i < count; i++)
            {
                V3 p = centre[order[first + i]];
                keys[i] = x >= y && x >= z ? p.x : y >= z ? p.y : p.z;
            }
            var run = new int[count];
            Array.Copy(order, first, run, 0, count);
            Array.Sort(keys, run);
            Array.Copy(run, 0, order, first, count);
            Split(first, count / 2, centre);
            b.count = 0;
            b.right = tree.Count;
            tree[self] = b;
            Split(first + count / 2, count - count / 2, centre);
        }

        public bool Meets(Solid other) => tree.Count > 0 && other.tree.Count > 0 && tree[0].Meets(other.tree[0]);

        // Triangles whose box meets that of triangle t of another solid.
        public void Near(Solid other, int t, List<int> found)
        {
            if (tree.Count > 0) Near(other.boxes[t], 0, found);
        }
        void Near(Box q, int node, List<int> found)
        {
            Box b = tree[node];
            if (!b.Meets(q)) return;
            for (int i = b.first; i < b.first + b.count; i++) if (boxes[order[i]].Meets(q)) found.Add(order[i]);
            if (b.count > 0) return;
            Near(q, node + 1, found);
            Near(q, b.right, found);
        }

        // Counts how often a ray along +X from the point leaves or enters the surface.
        public bool Contains(V3 p) => tree.Count > 0 && Crossings(p, 0) % 2 == 1;

        int Crossings(V3 p, int node)
        {
            Box b = tree[node];
            if (p.x > b.x1 || p.y < b.y0 || p.y > b.y1 || p.z < b.z0 || p.z > b.z1) return 0;
            if (b.count == 0) return Crossings(p, node + 1) + Crossings(p, b.right);
            int hits = 0;
            for (int i = b.first; i < b.first + b.count; i++)
            {
                int t = order[i] * 3;
                V3 u = P[T[t]], v = P[T[t + 1]], w = P[T[t + 2]];
                if (!(Passes(u, v, p) ^ Passes(v, w, p) ^ Passes(w, u, p))) continue;
                V3 n = V3.Cross(v - u, w - u);
                if (Math.Abs(n.x) < 1e-300) continue;
                if (u.x - (n.y * (p.y - u.y) + n.z * (p.z - u.z)) / n.x > p.x) hits++;
            }
            return hits;
        }

        // Even-odd rule for one edge. Both triangles at an edge get exactly the same answer, so
        // no ray slips through between them.
        static bool Passes(V3 a, V3 b, V3 p)
        {
            if (a.z > p.z == b.z > p.z) return false;
            if (a.z > b.z) { V3 c = a; a = b; b = c; }
            return p.y < a.y + (b.y - a.y) * ((p.z - a.z) / (b.z - a.z));
        }
    }

    // The visible mesh of a part with holes: the side walls, and everything else (ends and cut faces).
    public class MeshCut
    {
        public readonly List<V3> Vertices = new List<V3>(), Normals = new List<V3>();
        public readonly List<double> U = new List<double>(), V = new List<double>();
        public readonly List<int> Sides = new List<int>(), Ends = new List<int>();

        // A corner of a piece of a triangle; a and b say how far it is towards the second and third corner.
        struct Corner
        {
            public V3 p;
            public double a, b;
            public static Corner Between(Corner x, Corner y, double t) => new Corner
            {
                p = x.p + (y.p - x.p) * t, a = x.a + (y.a - x.a) * t, b = x.b + (y.b - x.b) * t
            };
        }

        class Source
        {
            public MeshData Mesh;
            public Solid Body;
            public V3[] Normals;
            public bool Cutter;
        }

        public class Tool { public MeshData Mesh; public Placement At; }

        public static Solid SolidOf(MeshData mesh) => new Solid(mesh.Vertices.ToArray(), mesh.Triangles.ToArray());

        // The part minus all tools. body can be kept between calls while the part itself does not change.
        public static MeshCut Subtract(MeshData part, Solid body, IList<Tool> tools)
        {
            var result = new MeshCut();
            var main = new Source { Mesh = part, Body = body, Normals = part.Normals.ToArray() };
            var cutters = new List<Source>();
            for (int i = 0; i < tools.Count; i++)
            {
                Source c = Place(tools[i], i);
                if (c.Body.Meets(body)) cutters.Add(c);
            }
            result.Collect(main, null, cutters);
            foreach (Source c in cutters) result.Collect(c, main, cutters);
            return result;
        }

        // Tools are made a hair larger and turned by next to nothing, so that faces which should
        // touch exactly (a tool as long as the part) neither flicker nor leave a skin behind.
        static Source Place(Tool tool, int index)
        {
            const double grow = 0.0003;
            MeshData mesh = tool.Mesh;
            V3 low = mesh.Vertices[0], high = low, centre;
            foreach (V3 v in mesh.Vertices)
            {
                low = new V3(Math.Min(low.x, v.x), Math.Min(low.y, v.y), Math.Min(low.z, v.z));
                high = new V3(Math.Max(high.x, v.x), Math.Max(high.y, v.y), Math.Max(high.z, v.z));
            }
            centre = (low + high) * 0.5;
            V3 size = high - low;
            double sx = 1 + 2 * grow / Math.Max(size.x, 0.01), sy = 1 + 2 * grow / Math.Max(size.y, 0.01), sz = 1 + 2 * grow / Math.Max(size.z, 0.01);
            M3 nudge = M3.Around(new V3(0.61, 0.37 + 0.13 * (index % 7), 0.69), 2.3e-5 * (1 + 0.31 * (index % 11)));
            var points = new V3[mesh.Vertices.Count];
            var normals = new V3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                V3 d = mesh.Vertices[i] - centre;
                points[i] = tool.At.Apply(centre + nudge.Apply(new V3(d.x * sx, d.y * sy, d.z * sz)));
                normals[i] = tool.At.Turn.Apply(mesh.Normals[i]);
            }
            int[] triangles = mesh.Triangles.ToArray();
            if (tool.At.Turn.Mirrors)
                for (int i = 0; i < triangles.Length; i += 3) { int t = triangles[i + 1]; triangles[i + 1] = triangles[i + 2]; triangles[i + 2] = t; }
            return new Source { Mesh = mesh, Body = new Solid(points, triangles), Normals = normals, Cutter = true };
        }

        // Adds the parts of a surface that survive. The part keeps what is outside all tools; a tool
        // contributes, turned inside out, what lies inside the part and outside the other tools.
        void Collect(Source from, Source inside, List<Source> cutters)
        {
            Solid s = from.Body;
            var map = new int[s.P.Length];
            var others = new List<Solid>();
            foreach (Source c in cutters) if (c != from && c.Body.Meets(s)) others.Add(c.Body);
            var against = new List<Solid>(others);
            if (inside != null) against.Add(inside.Body);
            var near = new List<int>();
            var pieces = new List<Corner[]>();
            var next = new List<Corner[]>();
            for (int t = 0; t < s.T.Length / 3; t++)
            {
                V3 a = s.P[s.T[3 * t]], b = s.P[s.T[3 * t + 1]], c = s.P[s.T[3 * t + 2]];
                pieces.Clear();
                pieces.Add(new[] { new Corner { p = a }, new Corner { p = b, a = 1 }, new Corner { p = c, b = 1 } });
                bool crossed = false;
                foreach (Solid other in against)
                {
                    near.Clear();
                    other.Near(s, t, near);
                    foreach (int k in near)
                    {
                        V3 x = other.P[other.T[3 * k]], y = other.P[other.T[3 * k + 1]], z = other.P[other.T[3 * k + 2]];
                        V3 normal = V3.Cross(y - x, z - x);
                        double length = normal.Length;
                        if (length < 1e-14) continue;
                        normal = normal * (1 / length);
                        next.Clear();
                        bool any = false;
                        foreach (Corner[] piece in pieces) any |= Divide(piece, x, y, z, normal, next);
                        if (!any) continue;
                        crossed = true;
                        List<Corner[]> swap = pieces; pieces = next; next = swap;
                    }
                }
                foreach (Corner[] piece in pieces)
                {
                    var middle = new V3(0, 0, 0);
                    foreach (Corner k in piece) middle += k.p * (1.0 / piece.Length);
                    if (inside != null && !inside.Body.Contains(middle)) continue;
                    bool cut = false;
                    foreach (Solid other in others) if (other.Contains(middle)) { cut = true; break; }
                    if (cut) continue;
                    List<int> into = !from.Cutter && 3 * t < from.Mesh.SideIndexCount ? Sides : Ends;
                    if (!crossed)
                    {
                        for (int k = 0; k < 3; k++) into.Add(Whole(from, s.T[3 * t + (from.Cutter && k > 0 ? 3 - k : k)], map));
                        continue;
                    }
                    int first = Vertices.Count;
                    foreach (Corner k in piece) Piece(from, t, k);
                    for (int k = 1; k + 1 < piece.Length; k++)
                    {
                        into.Add(first);
                        into.Add(first + (from.Cutter ? k + 1 : k));
                        into.Add(first + (from.Cutter ? k : k + 1));
                    }
                }
            }
        }

        int Whole(Source from, int vertex, int[] map)
        {
            if (map[vertex] > 0) return map[vertex] - 1;
            map[vertex] = Vertices.Count + 1;
            Vertices.Add(from.Body.P[vertex]);
            Normals.Add(from.Normals[vertex] * (from.Cutter ? -1 : 1));
            U.Add(from.Mesh.U[vertex]);
            V.Add(from.Mesh.V[vertex]);
            return Vertices.Count - 1;
        }

        void Piece(Source from, int t, Corner c)
        {
            int i = from.Body.T[3 * t], j = from.Body.T[3 * t + 1], k = from.Body.T[3 * t + 2];
            double r = 1 - c.a - c.b;
            Vertices.Add(c.p);
            Normals.Add((from.Normals[i] * r + from.Normals[j] * c.a + from.Normals[k] * c.b).Normalized * (from.Cutter ? -1 : 1));
            U.Add(from.Mesh.U[i] * r + from.Mesh.U[j] * c.a + from.Mesh.U[k] * c.b);
            V.Add(from.Mesh.V[i] * r + from.Mesh.V[j] * c.a + from.Mesh.V[k] * c.b);
        }

        // Splits a flat piece along the plane of triangle xyz, if that triangle really goes through it.
        static bool Divide(Corner[] piece, V3 x, V3 y, V3 z, V3 normal, List<Corner[]> into)
        {
            const double close = 1e-9;
            int n = piece.Length, above = 0, below = 0;
            var side = new double[n];
            for (int i = 0; i < n; i++)
            {
                side[i] = V3.Dot(piece[i].p - x, normal);
                if (side[i] > close) above++;
                else if (side[i] < -close) below++;
                else side[i] = 0;
            }
            if (above == 0 || below == 0) { into.Add(piece); return false; }

            var up = new List<Corner>(n + 1);
            var down = new List<Corner>(n + 1);
            V3 from = new V3(0, 0, 0), to = from;
            int ends = 0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Corner c = piece[i];
                if (side[i] >= 0) up.Add(c);
                if (side[i] <= 0) down.Add(c);
                bool on = side[i] == 0;
                if (!on && side[i] * side[j] >= 0) continue;
                if (!on)
                {
                    c = Corner.Between(piece[i], piece[j], side[i] / (side[i] - side[j]));
                    up.Add(c);
                    down.Add(c);
                }
                if (ends++ == 0) from = c.p; else to = c.p;
            }
            // Does the line across the piece touch the triangle? Cut it down to what lies within its three edges.
            double low = 0, high = 1;
            V3 along = to - from;
            for (int e = 0; e < 3; e++)
            {
                V3 a = e == 0 ? x : e == 1 ? y : z, b = e == 0 ? y : e == 1 ? z : x;
                V3 inward = V3.Cross(normal, b - a).Normalized;
                double p = V3.Dot(from - a, inward) + close, d = V3.Dot(along, inward);
                if (Math.Abs(d) < 1e-15) { if (p < 0) high = -1; }
                else if (d > 0) low = Math.Max(low, -p / d);
                else high = Math.Min(high, -p / d);
            }
            if (ends < 2 || low > high) { into.Add(piece); return false; }
            into.Add(up.ToArray());
            into.Add(down.ToArray());
            return true;
        }
    }
}
