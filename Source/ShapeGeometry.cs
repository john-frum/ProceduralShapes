// Pure shape maths (no Unity/KSP references) so it can be unit tested.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProceduralShapes
{
    public struct V3
    {
        public double x, y, z;
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator *(V3 a, double s) => new V3(a.x * s, a.y * s, a.z * s);
        public static double Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static V3 Cross(V3 a, V3 b) => new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public double Length => Math.Sqrt(Dot(this, this));
        public V3 Normalized { get { double l = Length; return l > 1e-12 ? this * (1 / l) : new V3(0, 0, 0); } }
    }

    // Three directions a frame's own x, y and z point in. Also used for mirrored frames.
    public struct M3
    {
        public V3 x, y, z;
        public M3(V3 x, V3 y, V3 z) { this.x = x; this.y = y; this.z = z; }
        public static readonly M3 Identity = new M3(new V3(1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
        public V3 Apply(V3 v) => x * v.x + y * v.y + z * v.z;
        public V3 Inverse(V3 v) => new V3(V3.Dot(x, v), V3.Dot(y, v), V3.Dot(z, v));
        public static M3 operator *(M3 a, M3 b) => new M3(a.Apply(b.x), a.Apply(b.y), a.Apply(b.z));
        public bool Mirrors => V3.Dot(V3.Cross(x, y), z) < 0;

        // Turns by an angle in radians around a direction, counter-clockwise seen from its tip.
        public static M3 Around(V3 axis, double angle)
        {
            V3 k = axis.Normalized;
            double c = Math.Cos(angle), s = Math.Sin(angle);
            Func<V3, V3> turn = v => v * c + V3.Cross(k, v) * s + k * (V3.Dot(k, v) * (1 - c));
            return new M3(turn(new V3(1, 0, 0)), turn(new V3(0, 1, 0)), turn(new V3(0, 0, 1)));
        }
    }

    public enum HandleMode { Mirrored, Aligned, Free }
    public enum Symmetry { Off, Radial, Mirror }
    public enum MirrorPlane { X, Z, Both }     // X: left and right of the X = 0 plane swap

    // Point symmetry as chosen in the editor.
    public class SymmetrySetting
    {
        public Symmetry Mode = Symmetry.Off;
        public int Order = 2;                    // radial copies of a single selected point
        public MirrorPlane Plane = MirrorPlane.X;
        public bool MirrorsX => Mode == Symmetry.Mirror && Plane != MirrorPlane.Z;
        public bool MirrorsZ => Mode == Symmetry.Mirror && Plane != MirrorPlane.X;
    }

    // A point an edit applies to, and how the edit is turned (and mirrored) on the way there.
    public struct Target
    {
        public int Id;
        public double Turn;
        public bool Flip;
        public V3 Apply(V3 v)
        {
            double z = Flip ? -v.z : v.z, c = Math.Cos(Turn), s = Math.Sin(Turn);
            return new V3(v.x * c - z * s, v.y, v.x * s + z * c);
        }
    }
    public enum Param { Radius, InLength, InAngle, OutLength, OutAngle, Flare, FlareLength, Slide, FlareSide }
    public enum Grip { Node, InHandle, OutHandle, Side }

    public class Node
    {
        public double[] v = { 0.625, 1, 0, 1, 0, 0, 1.0 / 3, 0, 0 };
        public HandleMode mode = HandleMode.Mirrored;
        public double this[Param p] { get => v[(int)p]; set => v[(int)p] = value; }
    }

    // Ready-made cross-sections.
    public enum Profile { Round, Oval, Box, FlatSide }

    public class Shape
    {
        public const int MinNodes = 4, MaxNodes = 16;
        public const double MaxHandle = 4, MaxAngle = 85;     // limits of the cross-section handles
        readonly int[] counts = new int[2];           // points of each end, always even
        public int CountAt(int end) => counts[end];
        public bool SameCounts => counts[0] == counts[1];
        public double Length = 2;
        public double[] OffX = new double[2], OffZ = new double[2];   // end centres (0 bottom, 1 top)
        // How each end is turned, in degrees: leaning towards X and Z, and around the part's axis (from X to Z).
        public double[] TiltX = new double[2], TiltZ = new double[2], Twist = new double[2];
        public const double MaxTilt = 80, MaxTwist = 360;
        // [end, node], node 0 = +X, towards +Z. An end with fewer points than the other leaves the last ones unused.
        public Node[,] Nodes;
        public bool Hollow;
        public double[] Wall = { 0.1, 0.1 };                          // wall thickness at each end

        public Shape(double diameter = 1.25, double length = 2, int count = 4)
        {
            Length = length;
            counts[0] = counts[1] = count;
            Nodes = new Node[2, count];
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < count; n++) Nodes[e, n] = new Node { v = new[] { diameter / 2, 1, 0, 1, 0, 0, 1.0 / 3, 0, 0 } };
        }

        public double Angle(int end, int n) => 2 * Math.PI * (n % counts[end]) / counts[end];
        public V3 Dir(int end, int n) => new V3(Math.Cos(Angle(end, n)), 0, Math.Sin(Angle(end, n)));
        public V3 Tangent(int end, int n) => new V3(-Math.Sin(Angle(end, n)), 0, Math.Cos(Angle(end, n)));

        public bool Leans => TiltX[0] != 0 || TiltZ[0] != 0 || TiltX[1] != 0 || TiltZ[1] != 0;
        public bool Rotated => Leans || Twist[0] != 0 || Twist[1] != 0;

        static M3 Lean(double x, double z)
        {
            double angle = Math.Sqrt(x * x + z * z);
            return angle < 1e-9 ? M3.Identity : M3.Around(new V3(z, 0, -x), angle * Math.PI / 180);
        }
        static M3 Turned(double degrees)
        {
            double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
            return new M3(new V3(c, 0, s), new V3(0, 1, 0), new V3(-s, 0, c));
        }
        M3 Lean(int end) => TiltX[end] == 0 && TiltZ[end] == 0 ? M3.Identity : Lean(TiltX[end], TiltZ[end]);

        // The directions an end's points are measured in. Its y stands straight up from the end face.
        public M3 Frame(int end) => Twist[end] == 0 ? Lean(end) : Lean(end) * Turned(Twist[end]);
        public V3 Up(int end) => Frame(end).y;
        public V3 DirAt(int end, int n) => Frame(end).Apply(Dir(end, n));
        public V3 TangentAt(int end, int n) => Frame(end).Apply(Tangent(end, n));

        // Leans an end so that its upward side points along up. Beyond the limit it goes as far as it can.
        public void SetLean(int end, V3 up)
        {
            up = up.Normalized;
            double flat = Math.Sqrt(up.x * up.x + up.z * up.z);
            double angle = Math.Min(MaxTilt, Math.Atan2(flat, up.y) * 180 / Math.PI);
            TiltX[end] = flat < 1e-9 ? 0 : up.x / flat * angle;
            TiltZ[end] = flat < 1e-9 ? 0 : up.z / flat * angle;
        }

        public void SetTilt(int end, double x, double z)
        {
            double angle = Math.Sqrt(x * x + z * z), scale = angle > MaxTilt ? MaxTilt / angle : 1;
            TiltX[end] = x * scale;
            TiltZ[end] = z * scale;
        }

        // Turns an end around a direction of the part, points and all, as far as the limit allows.
        public void Turn(int end, V3 axis, double angle)
        {
            M3 from = Frame(end);
            Func<double, M3> at = f => M3.Around(axis, angle * f) * from;
            Func<double, bool> fits = f => at(f).y.y >= Math.Cos(MaxTilt * Math.PI / 180) - 1e-9;
            double low = 0, high = 1;
            if (fits(1)) low = 1;
            else for (int i = 0; i < 24; i++) { double f = (low + high) / 2; if (fits(f)) low = f; else high = f; }
            M3 to = at(low);
            SetLean(end, to.y);
            V3 x = Lean(end).Inverse(to.x);
            double change = Math.Atan2(x.z, x.x) * 180 / Math.PI - Twist[end];
            Twist[end] += change - 360 * Math.Round(change / 360);
            if (Math.Abs(Twist[end]) > MaxTwist) Twist[end] -= 360 * Math.Sign(Twist[end]);
            // Without this, a slip of the last digit would count as a turned end.
            TiltX[end] = Math.Round(TiltX[end], 2) + 0.0;
            TiltZ[end] = Math.Round(TiltZ[end], 2) + 0.0;
            Twist[end] = Math.Round(Twist[end], 2) + 0.0;
        }

        // Tilts the end so that point n goes along the end's upward direction by rise.
        // The end turns around its centre, towards the middle of the given points of it.
        public void Pull(int end, int n, ICollection<int> selection, double rise, double step = 0)
        {
            V3 to = PullDirection(end, n, selection);
            double reach = Math.Max(V3.Dot(LocalPos(end, n), to), 0.05);
            double angle = Math.Asin(Math.Max(-1, Math.Min(1, rise / reach)));
            if (step > 0) angle = Math.Round(angle * 180 / Math.PI / step) * step * Math.PI / 180;
            Turn(end, Frame(end).Apply(V3.Cross(to, new V3(0, 1, 0))), angle);
        }

        // Points all around an end have no side to tilt to: pulled together they change the length.
        public bool CanPull(int end, ICollection<int> selection)
        {
            var middle = new V3(0, 0, 0);
            int count = 0;
            foreach (int id in selection) if (id / MaxNodes == end) { middle += Dir(end, id % MaxNodes); count++; }
            return count > 0 && middle.Length / count > 0.1;
        }

        V3 PullDirection(int end, int n, ICollection<int> selection)
        {
            var middle = new V3(0, 0, 0);
            foreach (int id in selection) if (id / MaxNodes == end) middle += Dir(end, id % MaxNodes);
            // The pulled point has to be on the side that goes up.
            if (middle.Length < 0.1 || V3.Dot(middle.Normalized, Dir(end, n)) < 0.3) middle = Dir(end, n);
            return middle.Normalized * (Nodes[end, n][Param.Radius] < 0 ? -1 : 1);
        }

        public void ClearRotation() { TiltX = new double[2]; TiltZ = new double[2]; Twist = new double[2]; }

        // Runs something that works on the plain cross-sections, as if no end were turned.
        void Unrotated(Action action)
        {
            double[] x = TiltX, z = TiltZ, t = Twist;
            ClearRotation();
            try { action(); }
            finally { TiltX = x; TiltZ = z; Twist = t; }
        }

        public static double Clamp(Param p, double x)
        {
            switch (p)
            {
                case Param.Radius: case Param.Slide: return Math.Max(-25, Math.Min(25, x));
                case Param.InLength: case Param.OutLength: return Math.Max(0, Math.Min(MaxHandle, x));
                case Param.InAngle: case Param.OutAngle: return Math.Max(-MaxAngle, Math.Min(MaxAngle, x));
                case Param.Flare: case Param.FlareSide: return Math.Max(-85, Math.Min(85, x));
                default: return Math.Max(0, Math.Min(1, x));
            }
        }

        // A selected point is identified by end * MaxNodes + node.
        public static int Id(int end, int node) => end * MaxNodes + node;

        static int Side(double x) => x > 1e-9 ? 1 : x < -1e-9 ? -1 : 0;

        // The point of the other end that is closest around the axis.
        public int Across(int end, int n) => SameCounts ? n : (int)Math.Round((double)n * counts[1 - end] / counts[end]) % counts[1 - end];

        Target Mirrored(int id, bool x, bool z)
        {
            var t = new Target { Id = id };
            if (x && z) t.Turn = Math.PI;
            else if (x) { t.Flip = true; t.Turn = Math.PI; }
            else if (z) t.Flip = true;
            return t;
        }

        // Every point an edit applies to. Symmetry adds partners only for a single selected point;
        // several selected points stay exactly those. Linked ends add the same point at the other end.
        public List<Target> Targets(ICollection<int> selection, int primary, SymmetrySetting sym, bool linkEnds)
        {
            var list = new List<Target>();
            var seen = new HashSet<int>();
            Action<Target> add = t => { if (seen.Add(t.Id)) list.Add(t); };
            linkEnds &= SameCounts;
            bool single = IsSingle(selection, linkEnds);
            int pe = primary / MaxNodes, pn = primary % MaxNodes;
            var order = new List<int>(selection);
            order.Remove(primary);
            order.Insert(0, primary);
            foreach (int id in order)
            {
                int e = id / MaxNodes, n = id % MaxNodes;
                if (sym.Mode == Symmetry.Radial)
                {
                    int copies = single ? Math.Max(1, sym.Order) : 1;
                    if (CountAt(e) % copies != 0) copies = CountAt(e);
                    for (int j = 0; j < copies; j++)
                    {
                        int m = (n + j * (CountAt(e) / copies)) % CountAt(e);
                        add(new Target { Id = Id(e, m), Turn = Angle(e, m) - Angle(pe, pn) });
                    }
                }
                else if (sym.Mode == Symmetry.Mirror && single)
                {
                    add(new Target { Id = id });
                    if (sym.MirrorsX) add(Mirrored(Id(e, (CountAt(e) + CountAt(e) / 2 - n) % CountAt(e)), true, false));
                    if (sym.MirrorsZ) add(Mirrored(Id(e, (CountAt(e) - n) % CountAt(e)), false, true));
                    if (sym.Plane == MirrorPlane.Both) add(Mirrored(Id(e, (n + CountAt(e) / 2) % CountAt(e)), true, true));
                }
                else if (sym.Mode == Symmetry.Mirror)
                {
                    // Points on the other side of a mirror plane from the primary move mirrored.
                    int sx = Side(Math.Cos(Angle(pe, pn))), sz = Side(Math.Sin(Angle(pe, pn)));
                    int nx = Side(Math.Cos(Angle(e, n))), nz = Side(Math.Sin(Angle(e, n)));
                    add(Mirrored(id, sym.MirrorsX && nx != 0 && nx != (sx == 0 ? 1 : sx),
                                     sym.MirrorsZ && nz != 0 && nz != (sz == 0 ? 1 : sz)));
                }
                else add(new Target { Id = id });
            }
            if (linkEnds)
                foreach (Target t in list.ToArray())
                {
                    Target other = t;
                    other.Id = Id(1 - t.Id / MaxNodes, t.Id % MaxNodes);
                    add(other);
                }
            return list;
        }

        // Is the point its own mirror image? Then its two handles have to stay mirrored.
        public bool OnMirror(int end, int n, SymmetrySetting sym) =>
            sym.MirrorsX && Side(Math.Cos(Angle(end, n))) == 0 || sym.MirrorsZ && Side(Math.Sin(Angle(end, n))) == 0;

        static void KeepMirrored(Node node, bool fromIn)
        {
            node[fromIn ? Param.OutLength : Param.InLength] = node[fromIn ? Param.InLength : Param.OutLength];
            node[fromIn ? Param.OutAngle : Param.InAngle] = -node[fromIn ? Param.InAngle : Param.OutAngle];
            // Two mirrored handles that are not flat meet in a corner.
            if (Math.Abs(node[Param.OutAngle]) > 1e-6) node.mode = HandleMode.Free;
        }

        public static bool IsSingle(ICollection<int> selection, bool linkEnds)
        {
            var seen = new HashSet<int>();
            foreach (int id in selection) seen.Add(linkEnds ? id % MaxNodes : id);
            return seen.Count <= 1;
        }

        // Sliders and typed numbers: give every target the same value (mirrored where it applies).
        public void Set(IEnumerable<Target> targets, Param p, double value, SymmetrySetting sym = null)
        {
            foreach (Target t in targets)
            {
                Node node = Nodes[t.Id / MaxNodes, t.Id % MaxNodes];
                Param q = p;
                double v = value;
                if (t.Flip)
                {
                    if (p == Param.InLength) q = Param.OutLength;
                    else if (p == Param.OutLength) q = Param.InLength;
                    else if (p == Param.InAngle) { q = Param.OutAngle; v = -v; }
                    else if (p == Param.OutAngle) { q = Param.InAngle; v = -v; }
                    else if (p == Param.Slide) v = -v;
                }
                SetOne(node, q, Clamp(q, v));
                if (sym == null || !OnMirror(t.Id / MaxNodes, t.Id % MaxNodes, sym)) continue;
                if (q == Param.InLength || q == Param.InAngle) KeepMirrored(node, true);
                if (q == Param.OutLength || q == Param.OutAngle) KeepMirrored(node, false);
                if (q == Param.Slide) node[Param.Slide] = 0;
            }
        }

        // Dragging: move what was grabbed on the primary point by delta, and the matching thing on
        // every other target, turned or mirrored into its place.
        public void Move(Grip grip, IEnumerable<Target> targets, V3 delta, SymmetrySetting sym = null)
        {
            bool first = true;
            foreach (Target target in targets)
            {
                // From the part's directions to those of the end that was grabbed. Others move alike in their own.
                if (first) delta = Frame(target.Id / MaxNodes).Inverse(delta);
                first = false;
                int e = target.Id / MaxNodes, n = target.Id % MaxNodes;
                V3 d = target.Apply(delta);
                bool mirrored = sym != null && OnMirror(e, n, sym);
                // The point itself has to stay on the mirror line. Its handles do not: they are
                // each other's mirror image and may move both ways.
                if (mirrored && grip == Grip.Node)
                {
                    if (sym.MirrorsX && Side(Math.Cos(Angle(e, n))) == 0) d.x = 0;
                    if (sym.MirrorsZ && Side(Math.Sin(Angle(e, n))) == 0) d.z = 0;
                }
                Grip g = !target.Flip ? grip : grip == Grip.InHandle ? Grip.OutHandle : grip == Grip.OutHandle ? Grip.InHandle : grip;
                V3 u = Dir(e, n), t = Tangent(e, n);
                Node node = Nodes[e, n];
                if (g == Grip.Node)
                {
                    node[Param.Radius] = Clamp(Param.Radius, node[Param.Radius] + V3.Dot(d, u));
                    node[Param.Slide] = Clamp(Param.Slide, node[Param.Slide] + V3.Dot(d, t));
                }
                else if (g == Grip.Side)
                {
                    M3 frame = Frame(e);
                    V3 rel = frame.Inverse(FlareTip(e, n) - NodePos(e, n)) + d;
                    double along = Math.Max(0.02, rel.y * Inward(e) / Length), radial = V3.Dot(rel, u);
                    node[Param.FlareLength] = Clamp(Param.FlareLength, along);
                    node[Param.Flare] = Clamp(Param.Flare, Math.Atan(radial / (along * Length)) * 180 / Math.PI);
                }
                else
                {
                    bool outgoing = g == Grip.OutHandle;
                    double scale = HandleScale(e, LocalPos(e, n), LocalPos(e, Neighbour(e, n, outgoing)), n);
                    if (scale < 1e-6) continue;
                    V3 rel = (LocalTip(e, n, outgoing) + d) * (outgoing ? 1 : -1);
                    double x = V3.Dot(rel, t), y = V3.Dot(rel, u);
                    Param angle = outgoing ? Param.OutAngle : Param.InAngle, length = outgoing ? Param.OutLength : Param.InLength;
                    double a = Clamp(angle, Math.Atan2(-y, x) * 180 / Math.PI);
                    // A smooth point on the mirror line has flat handles, so small slips are ignored.
                    if (mirrored && node.mode != HandleMode.Free && Math.Abs(a) < 6) a = 0;
                    SetOne(node, angle, a);
                    // At an angle limit the handle keeps following the mouse as far as it can.
                    double reach = x * Math.Cos(a * Math.PI / 180) - y * Math.Sin(a * Math.PI / 180);
                    SetOne(node, length, Clamp(length, reach / scale));
                    if (mirrored) KeepMirrored(node, !outgoing);
                }
            }
        }

        static void SetOne(Node n, Param p, double value)
        {
            n[p] = value;
            if (n.mode == HandleMode.Free) return;
            if (p == Param.InAngle) n[Param.OutAngle] = value;
            if (p == Param.OutAngle) n[Param.InAngle] = value;
            if (n.mode != HandleMode.Mirrored) return;
            if (p == Param.InLength) n[Param.OutLength] = value;
            if (p == Param.OutLength) n[Param.InLength] = value;
        }

        // Rounds what was dragged: 5 cm, 5 degrees, a tenth of a handle length.
        public void Snap(Grip grip, IEnumerable<Target> targets)
        {
            Func<double, double, double> round = (x, step) => Math.Round(Math.Round(x / step) * step, 6);
            foreach (Target t in targets)
            {
                Node n = Nodes[t.Id / MaxNodes, t.Id % MaxNodes];
                var steps = grip == Grip.Node ? new[] { Param.Radius, Param.Slide }
                    : grip == Grip.Side ? new[] { Param.Flare, Param.FlareLength }
                    : new[] { Param.InAngle, Param.InLength, Param.OutAngle, Param.OutLength };
                foreach (Param p in steps)
                    n[p] = round(n[p], p == Param.Radius || p == Param.Slide || p == Param.FlareLength ? 0.05
                        : p == Param.InLength || p == Param.OutLength ? 0.1 : 5);
            }
        }

        public void SetMode(IEnumerable<int> ids, HandleMode mode, SymmetrySetting sym = null)
        {
            foreach (int id in ids)
            {
                Node n = Nodes[id / MaxNodes, id % MaxNodes];
                n.mode = mode;
                // On a mirror line only flat handles are both smooth and symmetric.
                bool flat = mode != HandleMode.Free && sym != null && OnMirror(id / MaxNodes, id % MaxNodes, sym);
                SetOne(n, Param.OutAngle, flat ? 0 : n[Param.OutAngle]);
                SetOne(n, Param.OutLength, n[Param.OutLength]);
            }
        }

        // Makes the side walls straight lines (plain cylinder / cone). No ids means every point.
        public void Straighten(ICollection<int> ids = null)
        {
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < counts[e]; n++)
                {
                    if (ids != null && !ids.Contains(Id(e, n)) && !(SameCounts && ids.Contains(Id(1 - e, n)))) continue;
                    // The straight line to the other end, seen from this one.
                    V3 line = UntwistedAt(1 - e, (double)n / counts[e]) - UntwistedPos(e, n);
                    if (!PointSide(e, n, Lean(e).Inverse(line))) PointSide(e, n, new V3(0, Inward(e), 0));
                    Nodes[e, n][Param.FlareLength] = 1.0 / 3;
                }
        }

        public V3 Center(int end) => new V3(OffX[end], (end - 0.5) * Length, OffZ[end]);
        // A point in its end's own directions, from the end's centre.
        V3 LocalPos(int end, int n) => Dir(end, n) * Nodes[end, n][Param.Radius] + Tangent(end, n) * Nodes[end, n][Param.Slide];
        public V3 NodePos(int end, int n) => Center(end) + Frame(end).Apply(LocalPos(end, n));
        V3 UntwistedPos(int end, int n) => Center(end) + Lean(end).Apply(LocalPos(end, n));

        // The place on an end's outline that is this share of the way around.
        V3 UntwistedAt(int end, double around)
        {
            int n = (int)Math.Round(around * counts[end]);
            if (Math.Abs(around * counts[end] - n) < 1e-9) return UntwistedPos(end, n % counts[end]);
            return Center(end) + Lean(end).Apply(Divided(end, new List<double> { around })[0].At);
        }

        // The way from an end into the part, along the end's own y.
        static int Inward(int end) => end == 0 ? 1 : -1;

        // Side handle from its point. Without tilts it stands straight on the end face, wherever the point is moved.
        V3 SideHandle(int end, int n, M3 frame)
        {
            Node nd = Nodes[end, n];
            return frame.Apply(new V3(0, Inward(end), 0) + Dir(end, n) * Slope(nd[Param.Flare]) + Tangent(end, n) * Slope(nd[Param.FlareSide]))
                * (Length * nd[Param.FlareLength]);
        }
        static double Slope(double degrees) => Math.Tan(degrees * Math.PI / 180);
        static double Degrees(double slope) => Math.Atan(slope) * 180 / Math.PI;

        // Turns a side handle to a direction in the end's own directions. False if that leads out of the part.
        bool PointSide(int end, int n, V3 d)
        {
            double inward = d.y * Inward(end);
            if (inward < 1e-6 * d.Length || inward <= 0) return false;
            Nodes[end, n][Param.Flare] = Clamp(Param.Flare, Degrees(V3.Dot(d, Dir(end, n)) / inward));
            double side = Clamp(Param.FlareSide, Degrees(V3.Dot(d, Tangent(end, n)) / inward));
            Nodes[end, n][Param.FlareSide] = Math.Abs(side) < 1e-9 ? 0 : side;
            return true;
        }

        // Stands the side handles straight on the end faces. No ids means every point.
        public void SquareSides(ICollection<int> ids = null)
        {
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < CountAt(e); n++)
                    if (ids == null || ids.Contains(Id(e, n))) Nodes[e, n][Param.Flare] = Nodes[e, n][Param.FlareSide] = 0;
        }

        // How far the walls lean to one side as a whole where they leave an end, per unit of length.
        V3 Drift(int end)
        {
            var d = new V3(0, 0, 0);
            for (int n = 0; n < CountAt(end); n++) d += Tangent(end, n) * (Slope(Nodes[end, n][Param.FlareSide]) * 2 / CountAt(end));
            return d;
        }
        public V3 FlareTip(int end, int n) => NodePos(end, n) + SideHandle(end, n, Frame(end));

        int Neighbour(int end, int n, bool outgoing) => (n + (outgoing ? 1 : counts[end] - 1)) % counts[end];

        // Length of a handle set to 1. Based on the gap to the neighbour, so moving a whole
        // cross-section does not change its shape.
        // The first factor is the handle length that turns the end's points into a circle.
        double HandleScale(int end, V3 point, V3 neighbour, int n) =>
            4.0 / 3 * Math.Tan(Math.PI / (2 * counts[end])) / Math.Sin(2 * Math.PI / counts[end]) * Math.Abs(V3.Dot(neighbour - point, Tangent(end, n)));

        // Cross-section handle offset from its node.
        V3 RingHandle(int end, int n, bool outgoing, double len, double angle, double scale)
        {
            double a = angle * Math.PI / 180;
            V3 t = Tangent(end, n) * Math.Cos(a) - Dir(end, n) * Math.Sin(a);
            return t * ((outgoing ? 1 : -1) * len * scale);
        }

        V3 LocalTip(int end, int n, bool outgoing)
        {
            Node nd = Nodes[end, n];
            return RingHandle(end, n, outgoing,
                nd[outgoing ? Param.OutLength : Param.InLength], nd[outgoing ? Param.OutAngle : Param.InAngle],
                HandleScale(end, LocalPos(end, n), LocalPos(end, Neighbour(end, n, outgoing)), n));
        }
        public V3 RingTip(int end, int n, bool outgoing) => NodePos(end, n) + Frame(end).Apply(LocalTip(end, n, outgoing));

        static V3 Bezier(V3 a, V3 b, V3 c, V3 d, double t)
        {
            double u = 1 - t;
            return a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
        }

        // The middle line. It leaves both end faces the way the walls do.
        V3 Spine(double t) => Bezier(Center(0), Center(0) + SpineHandle(0), Center(1) + SpineHandle(1), Center(1), t);
        V3 SpineHandle(int end) => Lean(end).Apply(new V3(0, Inward(end), 0) + Drift(end)) * (Length / 3);

        // Which way the cross-section at height t faces.
        M3 LeanAt(double t) => !Leans ? M3.Identity
            : Lean(TiltX[0] * (1 - t) + TiltX[1] * t, TiltZ[0] * (1 - t) + TiltZ[1] * t);

        // ---- ends with different numbers of points ----

        // Where the curves of a cross-section start, as shares of the way around: at the points of both ends.
        public List<double> Starts()
        {
            var starts = new List<double>();
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < counts[e]; n++)
                {
                    double at = (double)n / counts[e];
                    if (!starts.Exists(x => Math.Abs(x - at) < 1e-9)) starts.Add(at);
                }
            starts.Sort();
            return starts;
        }

        // How many curves a cross-section has.
        public int Curves => SameCounts ? counts[0] : Starts().Count;

        // A place on an end's outline where a curve starts, in the end's own directions.
        struct Joint
        {
            public V3 At, Out, In, Dir, Tangent;             // position, curve handles from it, and its directions
            public double Flare, FlareSide, Reach;           // slopes and length of its side handle
        }

        // An end's outline divided at these shares of the way around. The outline itself stays exactly the same.
        Joint[] Divided(int end, List<double> starts)
        {
            int count = counts[end];
            var joints = new Joint[starts.Count];
            V3 drift = Drift(end);
            for (int i = 0; i < joints.Length; i++)
            {
                double turn = 2 * Math.PI * starts[i], place = starts[i] * count;
                int a = (int)Math.Floor(place + 1e-9), b = (a + 1) % count;
                double u = Math.Max(0, place - a);
                Node from = Nodes[end, a], to = Nodes[end, b];
                var j = new Joint { Dir = new V3(Math.Cos(turn), 0, Math.Sin(turn)), Tangent = new V3(-Math.Sin(turn), 0, Math.Cos(turn)) };
                if (u < 1e-9)
                {
                    j.At = LocalPos(end, a);
                    j.Flare = Slope(from[Param.Flare]);
                    j.FlareSide = Slope(from[Param.FlareSide]);
                    j.Reach = from[Param.FlareLength];
                }
                else
                {
                    V3 p = LocalPos(end, a), q = LocalPos(end, b);
                    j.At = Bezier(p, p + LocalTip(end, a, true), q + LocalTip(end, b, false), q, u);
                    // Between two points the wall goes on from one slope to the other.
                    double x = Slope(from[Param.Flare]) - V3.Dot(drift, Dir(end, a)), y = Slope(to[Param.Flare]) - V3.Dot(drift, Dir(end, b));
                    j.Flare = (x == y ? x : Slope(Degrees(x) * (1 - u) + Degrees(y) * u)) + V3.Dot(drift, j.Dir);
                    j.FlareSide = V3.Dot(drift, j.Tangent);
                    j.Reach = from[Param.FlareLength] * (1 - u) + to[Param.FlareLength] * u;
                }
                joints[i] = j;
            }
            // The curve from each joint to the next is a piece of one of the end's own curves.
            for (int i = 0; i < joints.Length; i++)
            {
                double start = starts[i] * count, stop = (i + 1 < joints.Length ? starts[i + 1] : 1 + starts[0]) * count;
                int a = (int)Math.Floor(start + 1e-9), b = (a + 1) % count, next = (i + 1) % joints.Length;
                if (stop > a + 1 + 1e-9) continue;                   // a single place was asked for, not a whole outline
                V3 p0 = LocalPos(end, a), p3 = LocalPos(end, b), p1 = p0 + LocalTip(end, a, true), p2 = p3 + LocalTip(end, b, false);
                Func<double, V3> slope = u => ((p1 - p0) * ((1 - u) * (1 - u)) + (p2 - p1) * (2 * u * (1 - u)) + (p3 - p2) * (u * u)) * (stop - start);
                joints[i].Out = slope(Math.Max(0, start - a));
                joints[next].In = slope(Math.Min(1, stop - a)) * -1;
            }
            return joints;
        }

        // A handle next to the straight line between the ends of its curve: turned by how much, and how long compared to it.
        static bool Beside(V3 handle, V3 line, out double angle, out double share)
        {
            angle = share = 0;
            double length = line.Length;
            if (length < 1e-7) return false;
            share = handle.Length / length;
            if (share > 1e-9) angle = Math.Atan2(line.x * handle.z - line.z * handle.x, V3.Dot(line, handle));
            return true;
        }

        // The handle at height w between two handles, for a curve that now ends at line.
        static V3 HandleBetween(V3 handle0, V3 line0, V3 handle1, V3 line1, V3 line, double w)
        {
            double a0, s0, a1, s1;
            bool first = Beside(handle0, line0, out a0, out s0), second = Beside(handle1, line1, out a1, out s1);
            if (!first && !second) return new V3(0, 0, 0);
            if (!first || first && second && s0 <= 1e-9) a0 = a1;    // a tip has no directions of its own
            if (!second || first && second && s1 <= 1e-9) a1 = a0;
            if (!first) s0 = s1;
            if (!second) s1 = s0;
            double angle = a0 * (1 - w) + a1 * w, share = s0 * (1 - w) + s1 * w, c = Math.Cos(angle), s = Math.Sin(angle);
            return new V3(line.x * c - line.z * s, 0, line.x * s + line.z * c) * share;
        }

        V3[] MixedRing(double t, int segments)
        {
            List<double> starts = Starts();
            int count = starts.Count;
            Joint[] low = Divided(0, starts), high = Divided(1, starts);
            double w = t * t * (3 - 2 * t), height = 0;
            M3 lean = LeanAt(t), under = Lean(0), over = Lean(1);
            V3 middle = Leans ? Spine(t) : new V3(0, 0, 0);
            var p = new V3[count];
            Func<Joint, int, M3, V3> side = (j, e, frame) =>
                frame.Apply(new V3(0, Inward(e), 0) + j.Dir * j.Flare + j.Tangent * j.FlareSide) * (Length * j.Reach);
            for (int n = 0; n < count; n++)
            {
                V3 a = Center(0) + under.Apply(low[n].At), b = Center(1) + over.Apply(high[n].At);
                p[n] = Bezier(a, a + side(low[n], 0, under), b + side(high[n], 1, over), b, t);
                double h = p[n].y / Length + 0.5;
                height += h / count;
                if (V3.Dot(low[n].At, low[n].Dir) < 0 || V3.Dot(high[n].At, high[n].Dir) < 0) continue;
                V3 axis = Leans ? middle : Spine(h), u = lean.Apply(low[n].Dir);
                double r = V3.Dot(p[n] - axis, u);
                if (r < 0) p[n] = p[n] - u * r;
            }
            var ring = new V3[count * (segments + 1)];
            for (int q = 0; q < count; q++)
            {
                int m = (q + 1) % count;
                V3 line = lean.Inverse(p[m] - p[q]), line0 = low[m].At - low[q].At, line1 = high[m].At - high[q].At;
                V3 c1 = p[q] + lean.Apply(HandleBetween(low[q].Out, line0, high[q].Out, line1, line, w));
                V3 c2 = p[m] + lean.Apply(HandleBetween(low[m].In, line0 * -1, high[m].In, line1 * -1, line * -1, w));
                for (int s = 0; s <= segments; s++) ring[q * (segments + 1) + s] = Bezier(p[q], c1, c2, p[m], (double)s / segments);
            }
            return Wring(ring, t, lean, middle, height);
        }

        // Cross-section at height t (0..1): as many Bezier curves as Curves says, of (segments + 1) points each.
        // The twist comes last: the straight part is wrung around its middle line, so it stays as wide.
        public V3[] Ring(double t, int segments)
        {
            if (!SameCounts) return MixedRing(t, segments);
            int count = counts[0];
            var p = new V3[count];
            double w = t * t * (3 - 2 * t), height = 0;
            M3 lean = LeanAt(t), low = Lean(0), high = Lean(1);
            V3 middle = Leans ? Spine(t) : new V3(0, 0, 0);
            for (int n = 0; n < count; n++)
            {
                V3 a = UntwistedPos(0, n), b = UntwistedPos(1, n);
                p[n] = Bezier(a, a + SideHandle(0, n, low), b + SideHandle(1, n, high), b, t);
                height += (p[n].y / Length + 0.5) / count;
                if (Nodes[0, n][Param.Radius] < 0 || Nodes[1, n][Param.Radius] < 0) continue;
                // A tilted side may not carry a point across the axis.
                double h = p[n].y / Length + 0.5;
                V3 axis = Leans ? middle : Spine(h), u = lean.Apply(Dir(0, n));
                double r = V3.Dot(p[n] - axis, u);
                if (r < 0) p[n] = p[n] - u * r;
            }
            var ring = new V3[count * (segments + 1)];
            for (int q = 0; q < count; q++)
            {
                int m = (q + 1) % count;
                Func<int, Param, double> mix = (n, k) => Nodes[0, n][k] * (1 - w) + Nodes[1, n][k] * w;
                V3 gap = lean.Inverse(p[m] - p[q]), zero = new V3(0, 0, 0);
                V3 c1 = p[q] + lean.Apply(RingHandle(0, q, true, mix(q, Param.OutLength), mix(q, Param.OutAngle), HandleScale(0, zero, gap, q)));
                V3 c2 = p[m] + lean.Apply(RingHandle(0, m, false, mix(m, Param.InLength), mix(m, Param.InAngle), HandleScale(0, gap, zero, m)));
                for (int s = 0; s <= segments; s++)
                    ring[q * (segments + 1) + s] = Bezier(p[q], c1, c2, p[m], (double)s / segments);
            }
            return Wring(ring, t, lean, middle, height);
        }

        V3[] Wring(V3[] ring, double t, M3 lean, V3 middle, double height)
        {
            double twist = Twist[0] * (1 - t) + Twist[1] * t;
            if (twist == 0) return ring;
            if (!Leans) middle = Spine(height);
            M3 turn = Turned(twist);
            for (int i = 0; i < ring.Length; i++) ring[i] = middle + lean.Apply(turn.Apply(lean.Inverse(ring[i] - middle)));
            return ring;
        }

        // The matching outline of the hole: each point pulled towards the middle by the wall thickness.
        public V3[] InnerRing(V3[] ring, double t)
        {
            var c = new V3(0, 0, 0);
            foreach (V3 p in ring) c += p * (1.0 / ring.Length);
            double wall = Wall[0] * (1 - t) + Wall[1] * t;
            var inner = new V3[ring.Length];
            V3 up = LeanAt(t).y;
            for (int i = 0; i < ring.Length; i++)
            {
                V3 d = ring[i] - c, rise = up * V3.Dot(d, up);
                d -= rise;
                double r = d.Length;
                inner[i] = c + rise + d * (r > wall ? (r - wall) / r : 0);
            }
            return inner;
        }

        // Changes the number of points of both ends, following the current outline as closely as it can.
        public void SetNodeCount(int count)
        {
            SetNodeCount(0, count);
            SetNodeCount(1, count);
        }

        // The same for one end only.
        public void SetNodeCount(int end, int count)
        {
            count = Math.Max(MinNodes, Math.Min(MaxNodes, count & ~1));
            if (count == counts[end]) return;
            Unrotated(() => ChangeNodeCount(end, count));
        }

        // Another number of points for one end. The points it had are kept as far as they fit.
        void Resize(int end, int count)
        {
            var nodes = new Node[2, Math.Max(count, counts[1 - end])];
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < nodes.GetLength(1); n++) nodes[e, n] = n < Nodes.GetLength(1) ? Nodes[e, n] : new Node();
            Nodes = nodes;
            counts[end] = count;
        }

        void ChangeNodeCount(int e, int count)
        {
            var result = new Shape(0, Length, count);
            {
                // The current outline without the repeated points between segments.
                V3[] ring = Ring(e, 96);
                var clean = new List<V3>();
                for (int i = 0; i < ring.Length; i++) if (i % 97 != 96) clean.Add(ring[i]);
                V3[] outline = clean.ToArray();
                var middle = new V3(0, 0, 0);
                for (int n = 0; n < counts[e]; n++) middle += NodePos(e, n) * (1.0 / counts[e]);
                for (int n = 0; n < count; n++)
                {
                    double pos = (double)n * counts[e] / count;       // position in old node numbers
                    int a = (int)Math.Floor(pos + 1e-9), b = (a + 1) % counts[e];
                    double f = Math.Max(0, pos - a);
                    Node node = result.Nodes[e, n];
                    if (f < 1e-6)
                    {
                        Array.Copy(Nodes[e, a].v, node.v, node.v.Length);
                        node.mode = Nodes[e, a].mode;
                        continue;
                    }
                    V3 drift = Drift(e);
                    Func<int, double> own = k => Slope(Nodes[e, k][Param.Flare]) - V3.Dot(drift, Dir(e, k));
                    double flare = own(a) == own(b) ? own(a) : Slope(Degrees(own(a)) * (1 - f) + Degrees(own(b)) * f);
                    node[Param.Flare] = Clamp(Param.Flare, Degrees(flare + V3.Dot(drift, result.Dir(e, n))));
                    node[Param.FlareSide] = Clamp(Param.FlareSide, Degrees(V3.Dot(drift, result.Tangent(e, n))));
                    node[Param.FlareLength] = Nodes[e, a][Param.FlareLength] * (1 - f) + Nodes[e, b][Param.FlareLength] * f;

                    // Where the ray at the new angle meets the old outline.
                    V3 u = result.Dir(e, n), t = result.Tangent(e, n), along = new V3(0, 0, 0);
                    double radius = 0;
                    for (int i = 0; i < outline.Length; i++)
                    {
                        V3 p = outline[i] - middle, d = outline[(i + 1) % outline.Length] - middle - p;
                        double denom = u.x * d.z - u.z * d.x;
                        if (Math.Abs(denom) < 1e-12) continue;
                        double s = -(u.x * p.z - u.z * p.x) / denom;
                        if (s < -1e-9 || s > 1 + 1e-9) continue;      // the ray may go exactly through a corner
                        double hit = V3.Dot(p + d * s, u);
                        if (hit <= radius) continue;
                        radius = hit;
                        // Slope from both sides of each corner of the outline, so symmetry is kept.
                        int len = outline.Length;
                        V3 d0 = (outline[(i + 1) % len] - outline[(i + len - 1) % len]).Normalized;
                        V3 d1 = (outline[(i + 2) % len] - outline[i]).Normalized;
                        along = d0 * (1 - s) + d1 * s;
                    }
                    V3 offset = middle + u * radius - Center(e);
                    node[Param.Radius] = Clamp(Param.Radius, V3.Dot(offset, u));
                    node[Param.Slide] = Clamp(Param.Slide, V3.Dot(offset, t));
                    double angle = Math.Atan2(-V3.Dot(along, u), V3.Dot(along, t)) * 180 / Math.PI;
                    node[Param.InAngle] = node[Param.OutAngle] = Clamp(Param.OutAngle, angle);
                }
            }
            Resize(e, count);
            for (int n = 0; n < count; n++) Nodes[e, n] = result.Nodes[e, n];
        }

        // Rounds the part into a point (a tangent-ogive-like nose) with the tip on the given end. The wide end stays as it
        // is, and so do the curves of the tip's points: close to the tip, the part has the outline that end had.
        public void NoseCone(int tip)
        {
            int wide = 1 - tip;
            // If the other end is already a point, the nose is turned round: both ends cannot be points.
            bool pointed = true;
            for (int n = 0; n < counts[wide]; n++) if (Nodes[wide, n][Param.Radius] > 0.001) pointed = false;
            if (pointed) Resize(wide, counts[tip]); else SetNodeCount(tip, counts[wide]);
            int count = counts[tip];
            OffX[tip] = OffX[wide]; OffZ[tip] = OffZ[wide];
            TiltX[tip] = TiltZ[tip] = 0;
            Twist[tip] = Twist[wide];
            for (int n = 0; pointed && n < count; n++)
            {
                Array.Copy(Nodes[tip, n].v, Nodes[wide, n].v, Nodes[tip, n].v.Length);
                Nodes[wide, n].mode = Nodes[tip, n].mode;
            }
            // Untouched side handles are made longer, for a rounder nose. Ones that were set stay.
            bool plain = true;
            for (int n = 0; n < count; n++)
                plain &= Nodes[wide, n][Param.Flare] == 0 && Nodes[wide, n][Param.FlareSide] == 0 && Math.Abs(Nodes[wide, n][Param.FlareLength] - 1.0 / 3) < 1e-6;

            // The outline close to the tip, given by how the walls spread from there: that of this end, or of the nose
            // that was here before, in the size of the wide end.
            var outline = new V3[count];
            double size = 0, wanted = 0;
            for (int source = 0; source < 3 && size < 1e-6; source++)
            {
                size = 0;
                for (int n = 0; n < count; n++)
                {
                    Node node = Nodes[source == 2 ? wide : tip, n];
                    outline[n] = source == 1 ? new V3(Slope(node[Param.Flare]), 0, Slope(node[Param.FlareSide])) : new V3(node[Param.Radius], 0, node[Param.Slide]);
                    size += outline[n].Length;
                }
                if (source == 0 && size < 0.001 * count) size = 0;
            }
            for (int n = 0; n < count; n++) wanted += new V3(Nodes[wide, n][Param.Radius], 0, Nodes[wide, n][Param.Slide]).Length;
            double spread = size < 1e-6 ? 0 : 1.1 / Length * wanted / size;
            for (int n = 0; n < count; n++)
            {
                if (plain) Nodes[wide, n][Param.FlareLength] = 0.5;
                Node node = Nodes[tip, n];
                node[Param.Radius] = node[Param.Slide] = 0;
                node[Param.FlareLength] = 0.5;
                node[Param.Flare] = Clamp(Param.Flare, Degrees(outline[n].x * spread));
                node[Param.FlareSide] = Clamp(Param.FlareSide, Degrees(outline[n].z * spread));
            }
        }

        // Copies each selected point onto its mirror image across the X (or Z) plane: same position
        // and curves, mirrored. Where both of a pair are selected, the primary's side is the source.
        // Returns how many points were written; a point on the plane has no opposite.
        public int MirrorToOpposite(ICollection<int> selection, int primary, MirrorPlane plane, bool linkEnds)
        {
            bool acrossX = plane == MirrorPlane.X;
            linkEnds &= SameCounts;
            Func<int, int> side = id => { double a = Angle(id / MaxNodes, id % MaxNodes); return Side(acrossX ? Math.Cos(a) : Math.Sin(a)); };
            var sources = new List<int> { primary };
            foreach (int id in selection) if (side(id) == side(primary)) sources.Add(id);
            foreach (int id in selection) sources.Add(id);

            var done = new HashSet<int>();
            int written = 0;
            foreach (int id in sources)
            {
                int n = id % MaxNodes, count = counts[id / MaxNodes];
                int m = (acrossX ? count + count / 2 - n : count - n) % count;
                if (m == n) continue;
                for (int e = 0; e < 2; e++)
                {
                    if (e != id / MaxNodes && !linkEnds) continue;
                    if (done.Contains(Id(e, n)) || done.Contains(Id(e, m))) continue;
                    done.Add(Id(e, n));
                    done.Add(Id(e, m));
                    CopyMirrored(Nodes[e, n], Nodes[e, m]);
                    written++;
                }
            }
            return written;
        }

        static void CopyMirrored(Node from, Node to)
        {
            Array.Copy(from.v, to.v, from.v.Length);
            to.mode = from.mode;
            to[Param.Slide] = -from[Param.Slide];
            to[Param.FlareSide] = -from[Param.FlareSide];
            to[Param.InLength] = from[Param.OutLength];
            to[Param.OutLength] = from[Param.InLength];
            to[Param.InAngle] = -from[Param.OutAngle];
            to[Param.OutAngle] = -from[Param.InAngle];
        }

        // Makes the whole part its own mirror image across the X (or Z) plane. The side that point
        // keep is on stays as it is. With keep below 0, or on the plane, both sides meet halfway.
        public void RestoreSymmetry(MirrorPlane plane, int keep, int keepEnd = 0)
        {
            bool acrossX = plane == MirrorPlane.X;
            Func<int, int, int> side = (e, n) => Side(acrossX ? Math.Cos(Angle(e, n)) : Math.Sin(Angle(e, n)));
            int kept = keep < 0 ? 0 : side(keepEnd, keep);
            for (int e = 0; e < 2; e++)
            {
                if (acrossX) OffX[e] = TiltX[e] = 0; else OffZ[e] = TiltZ[e] = 0;
                Twist[e] = 0;
                for (int n = 0; n < CountAt(e); n++)
                {
                    int m = (acrossX ? CountAt(e) + CountAt(e) / 2 - n : CountAt(e) - n) % CountAt(e);
                    Node a = Nodes[e, n], b = Nodes[e, m];
                    if (m == n)
                    {
                        // On the plane: it may not lean to either side, and its handles are a pair.
                        a[Param.Slide] = a[Param.FlareSide] = 0;
                        if (a.mode != HandleMode.Free) a[Param.InAngle] = a[Param.OutAngle] = 0;
                        if (kept == 0)
                        {
                            a[Param.OutLength] = (a[Param.InLength] + a[Param.OutLength]) / 2;
                            a[Param.OutAngle] = (a[Param.OutAngle] - a[Param.InAngle]) / 2;
                        }
                        KeepMirrored(a, kept != 0 && side(e, (n + 1) % counts[e]) != kept);
                    }
                    else if (kept != 0) { if (side(e, n) == kept) CopyMirrored(a, b); }
                    else if (n < m)
                    {
                        var image = new Node();
                        CopyMirrored(b, image);
                        for (int i = 0; i < a.v.Length; i++) a.v[i] = (a.v[i] + image.v[i]) / 2;
                        a.mode = (HandleMode)Math.Max((int)a.mode, (int)b.mode);
                        CopyMirrored(a, b);
                    }
                }
            }
        }

        // Gives every point of the end the primary point's position and curves, turned around the centre.
        public void CopyToAll(int primary, bool linkEnds)
        {
            int source = primary % MaxNodes;
            linkEnds &= SameCounts;
            for (int e = 0; e < 2; e++)
            {
                if (e != primary / MaxNodes && !linkEnds) continue;
                Node from = Nodes[e, source];
                for (int n = 0; n < CountAt(e); n++)
                {
                    if (n == source) continue;
                    Array.Copy(from.v, Nodes[e, n].v, from.v.Length);
                    Nodes[e, n].mode = from.mode;
                }
            }
        }

        public Shape Copy()
        {
            Shape copy;
            TryParse(Serialize(), out copy);
            return copy;
        }

        // Which point of a neighbouring shape sits where our point n is. map takes the neighbour's
        // coordinates to ours; flipped means the map also mirrors the cross-section.
        int Partner(int end, Shape other, int otherEnd, Func<V3, V3> map, int n, out bool flipped)
        {
            V3 zero = map(new V3(0, 0, 0)), x = map(other.Dir(otherEnd, 0)) - zero, z = map(new V3(0, 0, 1)) - zero;
            flipped = x.x * z.z - x.z * z.x < 0;
            double turn = (Angle(end, n) - Math.Atan2(x.z, x.x)) * (flipped ? -1 : 1);
            int m = (int)Math.Round(turn / (2 * Math.PI / other.counts[otherEnd]));
            return ((m % other.counts[otherEnd]) + other.counts[otherEnd]) % other.counts[otherEnd];
        }

        // True if the neighbour's points sit exactly where ours do around the axis (same count,
        // turned by a whole number of point spacings), so values can be copied one to one.
        bool Aligned(int end, Shape other, int otherEnd, Func<V3, V3> map)
        {
            if (other.counts[otherEnd] != counts[end]) return false;
            V3 x = map(other.Dir(otherEnd, 0)) - map(new V3(0, 0, 0));
            double steps = Math.Atan2(x.z, x.x) / (2 * Math.PI / counts[end]);
            return Math.Abs(steps - Math.Round(steps)) < 0.02;
        }

        // The neighbour's cross-section at one end in our directions, around its centre,
        // counter-clockwise and without repeated points.
        static V3[] Outline(Shape other, int otherEnd, Func<V3, V3> map)
        {
            V3[] ring = other.Ring(otherEnd, 96);
            V3 zero = map(new V3(0, 0, 0));
            var points = new List<V3>();
            for (int i = 0; i < ring.Length; i++)
            {
                if (i % 97 == 96) continue;
                V3 p = map(ring[i] - other.Center(otherEnd)) - zero;
                points.Add(new V3(p.x, 0, p.z));
            }
            V3 x = map(new V3(1, 0, 0)) - zero, z = map(new V3(0, 0, 1)) - zero;
            if (x.x * z.z - x.z * z.x < 0) points.Reverse();
            return points.ToArray();
        }

        // Where a ray from the centre in direction u leaves the outline.
        static bool Hit(V3[] outline, V3 u, out int segment, out V3 point)
        {
            segment = -1;
            point = new V3(0, 0, 0);
            double best = 1e-6;
            for (int i = 0; i < outline.Length; i++)
            {
                V3 p = outline[i], d = outline[(i + 1) % outline.Length] - p;
                double denominator = u.x * d.z - u.z * d.x;
                if (Math.Abs(denominator) < 1e-14) continue;
                double s = -(u.x * p.z - u.z * p.x) / denominator;
                if (s < -1e-9 || s > 1 + 1e-9) continue;
                double distance = V3.Dot(p + d * s, u);
                if (distance <= best) continue;
                best = distance;
                segment = i;
                point = p + d * s;
            }
            return segment >= 0;
        }

        // The outline's furthest point in direction u, for outlines the centre lies outside of.
        static V3 Furthest(V3[] outline, V3 u)
        {
            V3 best = outline[0];
            foreach (V3 p in outline) if (V3.Dot(p, u) > V3.Dot(best, u)) best = p;
            return best;
        }

        // Puts the points of one end on the neighbour's outline, keeping our curve handles.
        // The number of points never changes, so with fewer points than the neighbour the
        // result is as close as our points allow.
        public void MatchSize(int end, Shape other, int otherEnd, Func<V3, V3> map) =>
            FaceToFace(end, other, otherEnd, map, (o, m) => PlainMatchSize(end, o, otherEnd, m));

        // Compares two touching ends as if neither were turned.
        void FaceToFace(int end, Shape other, int otherEnd, Func<V3, V3> map, Action<Shape, Func<V3, V3>> match)
        {
            if (!Rotated && !other.Rotated) { match(other, map); return; }
            M3 mine = Frame(end), theirs = other.Frame(otherEnd);
            V3 centre = other.Center(otherEnd);
            Shape plain = other.Copy();
            plain.ClearRotation();
            Unrotated(() => match(plain, v => mine.Inverse(map(centre + theirs.Apply(v - centre)))));
        }

        void PlainMatchSize(int end, Shape other, int otherEnd, Func<V3, V3> map)
        {
            bool aligned = Aligned(end, other, otherEnd, map);
            V3[] outline = aligned ? null : Outline(other, otherEnd, map);
            V3 middle = map(other.Center(otherEnd));
            for (int n = 0; n < CountAt(end); n++)
            {
                double radius = 0, slide = 0;
                if (aligned)
                {
                    bool flipped;
                    V3 p = map(other.NodePos(otherEnd, Partner(end, other, otherEnd, map, n, out flipped))) - middle;
                    radius = V3.Dot(p, Dir(end, n));
                    slide = V3.Dot(p, Tangent(end, n));
                }
                else
                {
                    // Other points: keep our own point directions, so the handles stay valid.
                    int segment;
                    V3 point;
                    if (!Hit(outline, Dir(end, n), out segment, out point)) point = Furthest(outline, Dir(end, n));
                    radius = V3.Dot(point, Dir(end, n));
                    slide = V3.Dot(point, Tangent(end, n));
                }
                Nodes[end, n][Param.Radius] = Clamp(Param.Radius, radius);
                Nodes[end, n][Param.Slide] = Clamp(Param.Slide, slide);
            }
            if (Hollow && other.Hollow) Wall[end] = other.Wall[otherEnd];
        }

        // Gives one end the neighbour's curvature, keeping our points where they are.
        // Side handles continue the neighbour's slope so that the joint is smooth.
        public void MatchCurvature(int end, Shape other, int otherEnd, Func<V3, V3> map) =>
            FaceToFace(end, other, otherEnd, map, (o, m) => PlainMatchCurvature(end, o, otherEnd, m));

        void PlainMatchCurvature(int end, Shape other, int otherEnd, Func<V3, V3> map)
        {
            if (Aligned(end, other, otherEnd, map)) CopyHandles(end, other, otherEnd, map);
            else FitHandles(end, Outline(other, otherEnd, map));
            MatchSides(end, other, otherEnd, map);
        }

        void CopyHandles(int end, Shape other, int otherEnd, Func<V3, V3> map)
        {
            V3 zero = map(new V3(0, 0, 0));
            for (int n = 0; n < CountAt(end); n++)
            {
                bool flipped;
                int m = Partner(end, other, otherEnd, map, n, out flipped);
                Node from = other.Nodes[otherEnd, m], to = Nodes[end, n];
                for (int side = 0; side < 2; side++)
                {
                    bool outgoing = side == 0;
                    bool theirs = flipped ? !outgoing : outgoing;
                    double a = from[theirs ? Param.OutAngle : Param.InAngle] * Math.PI / 180;
                    V3 handle = (other.Tangent(otherEnd, m) * Math.Cos(a) - other.Dir(otherEnd, m) * Math.Sin(a)) * (theirs ? 1 : -1);
                    V3 rel = (map(handle) - zero) * (outgoing ? 1 : -1);
                    Param angle = outgoing ? Param.OutAngle : Param.InAngle;
                    to[angle] = Clamp(angle, Math.Atan2(-V3.Dot(rel, Dir(end, n)), V3.Dot(rel, Tangent(end, n))) * 180 / Math.PI);
                    to[outgoing ? Param.OutLength : Param.InLength] = from[theirs ? Param.OutLength : Param.InLength];
                }
                to.mode = from.mode;
            }
        }

        // How far our points lie from the outline when it is placed around this origin.
        double Misfit(int end, V3[] outline, V3 origin)
        {
            double total = 0;
            for (int n = 0; n < CountAt(end); n++)
            {
                V3 p = NodePos(end, n) - origin, hit;
                int segment;
                total += p.Length < 1e-6 ? 0 : Hit(outline, p.Normalized, out segment, out hit) ? (hit - p).Length : p.Length;
            }
            return total;
        }

        // Point counts or rotation differ: fit each of our curves to the matching piece of the outline.
        void FitHandles(int end, V3[] outline)
        {
            for (int n = 0; n < CountAt(end); n++)
            {
                Node node = Nodes[end, n];
                node[Param.InLength] = node[Param.OutLength] = 1;
                node[Param.InAngle] = node[Param.OutAngle] = 0;
            }
            var middle = new V3(0, 0, 0);
            for (int n = 0; n < CountAt(end); n++) middle += NodePos(end, n) * (1.0 / CountAt(end));
            // The outline sits around the end's centre, unless our whole cross-section was moved off it.
            if (Misfit(end, outline, Center(end)) <= Misfit(end, outline, middle) + 1e-9) middle = Center(end);

            for (int n = 0; n < CountAt(end); n++)
            {
                int m = (n + 1) % CountAt(end), first, last;
                V3 a, b;
                V3 from = NodePos(end, n) - middle, to = NodePos(end, m) - middle;
                if (from.Length < 1e-6 || to.Length < 1e-6) continue;
                if (!Hit(outline, from.Normalized, out first, out a) || !Hit(outline, to.Normalized, out last, out b)) continue;

                var line = new List<V3> { a };
                for (int i = first; i != last && line.Count <= outline.Length;)
                {
                    i = (i + 1) % outline.Length;
                    if ((outline[i] - line[line.Count - 1]).Length > 1e-9) line.Add(outline[i]);
                }
                if ((b - line[line.Count - 1]).Length > 1e-9) line.Add(b);

                V3 t0, t1;
                double alpha, beta;
                if (!FitCurve(line, out t0, out t1, out alpha, out beta)) continue;
                double outScale = HandleScale(end, a, b, n), inScale = HandleScale(end, b, a, m);
                if (outScale > 1e-6)
                {
                    Nodes[end, n][Param.OutAngle] = Clamp(Param.OutAngle, Math.Atan2(-V3.Dot(t0, Dir(end, n)), V3.Dot(t0, Tangent(end, n))) * 180 / Math.PI);
                    Nodes[end, n][Param.OutLength] = Clamp(Param.OutLength, alpha / outScale);
                }
                if (inScale > 1e-6)
                {
                    V3 forward = t1 * -1;
                    Nodes[end, m][Param.InAngle] = Clamp(Param.InAngle, Math.Atan2(-V3.Dot(forward, Dir(end, m)), V3.Dot(forward, Tangent(end, m))) * 180 / Math.PI);
                    Nodes[end, m][Param.InLength] = Clamp(Param.InLength, beta / inScale);
                }
            }

            for (int n = 0; n < CountAt(end); n++) Settle(Nodes[end, n]);
        }

        // The handle mode that fits freely set handles. Ones that are nearly alike become alike.
        static void Settle(Node node)
        {
            if (Math.Abs(node[Param.InAngle] - node[Param.OutAngle]) > 1.5) { node.mode = HandleMode.Free; return; }
            node[Param.InAngle] = node[Param.OutAngle] = (node[Param.InAngle] + node[Param.OutAngle]) / 2;
            node.mode = HandleMode.Aligned;
            if (Math.Abs(node[Param.InLength] - node[Param.OutLength]) > 0.02) return;
            node[Param.InLength] = node[Param.OutLength] = (node[Param.InLength] + node[Param.OutLength]) / 2;
            node.mode = HandleMode.Mirrored;
        }

        // Turns one curve handle along a direction, given the way the outline runs. Its length stays.
        void PointHandle(int end, int n, bool outgoing, V3 forward)
        {
            Param angle = outgoing ? Param.OutAngle : Param.InAngle;
            Nodes[end, n][angle] = Clamp(angle, Math.Atan2(-V3.Dot(forward, Dir(end, n)), V3.Dot(forward, Tangent(end, n))) * 180 / Math.PI);
        }

        // ---- matching by the closest position ----

        // The neighbour's outline where it really is, in our end's own directions and seen from its centre.
        V3[] OutlineHere(int end, Shape other, int otherEnd, Func<V3, V3> map, out V3 centre)
        {
            M3 frame = Frame(end);
            V3 mine = Center(end);
            Func<V3, V3> local = v => { V3 p = frame.Inverse(map(v) - mine); return new V3(p.x, 0, p.z); };
            var points = new List<V3>();
            foreach (V3 v in other.Ring(otherEnd, 96))
            {
                V3 p = local(v);
                if (points.Count == 0 || (p - points[points.Count - 1]).Length > 1e-9) points.Add(p);
            }
            if (points.Count > 1 && (points[0] - points[points.Count - 1]).Length <= 1e-9) points.RemoveAt(points.Count - 1);
            M3 theirs = other.Frame(otherEnd);
            centre = local(other.Center(otherEnd));
            V3 x = local(other.Center(otherEnd) + theirs.x) - centre, z = local(other.Center(otherEnd) + theirs.z) - centre;
            if (x.x * z.z - x.z * z.x < 0) points.Reverse();
            return points.ToArray();
        }

        // The closest place on an outline: number of the piece, plus how far along it.
        static double Closest(V3[] outline, V3 p, out V3 found)
        {
            double best = double.MaxValue, place = 0;
            found = outline[0];
            for (int i = 0; i < outline.Length; i++)
            {
                V3 a = outline[i], d = outline[(i + 1) % outline.Length] - a;
                double square = V3.Dot(d, d), s = square < 1e-18 ? 0 : Math.Max(0, Math.Min(1, V3.Dot(p - a, d) / square));
                V3 q = a + d * s;
                double distance = (q - p).Length;
                if (distance >= best - 1e-12) continue;
                best = distance;
                place = i + s;
                found = q;
            }
            return place;
        }

        // The part of an outline that starts at a place and goes on for so many pieces.
        static List<V3> Stretch(V3[] outline, double from, double pieces)
        {
            int count = outline.Length;
            Func<double, V3> at = x =>
            {
                int i = (int)Math.Floor(x);
                V3 a = outline[(i % count + count) % count], b = outline[((i + 1) % count + count) % count];
                return a + (b - a) * (x - i);
            };
            var line = new List<V3> { at(from) };
            Action<V3> add = p => { if ((p - line[line.Count - 1]).Length > 1e-9) line.Add(p); };
            for (double i = Math.Floor(from) + 1; i < from + pieces; i++) add(at(i));
            add(at(from + pieces));
            return line;
        }

        static double LengthOf(IList<V3> line)
        {
            double length = 0;
            for (int i = 1; i < line.Count; i++) length += (line[i] - line[i - 1]).Length;
            return length;
        }

        // Moves each point of one end to the closest place on the neighbour's outline, if that is no
        // further than reach. Returns the points that were within reach.
        public List<int> MatchSizeNear(int end, Shape other, int otherEnd, Func<V3, V3> map, double reach)
        {
            V3 centre, to;
            V3[] outline = OutlineHere(end, other, otherEnd, map, out centre);
            var near = new List<int>();
            for (int n = 0; n < CountAt(end); n++)
            {
                V3 from = LocalPos(end, n);
                Closest(outline, from, out to);
                if ((to - from).Length > reach + 1e-9) continue;
                near.Add(n);
                Nodes[end, n][Param.Radius] = Clamp(Param.Radius, V3.Dot(to, Dir(end, n)));
                Nodes[end, n][Param.Slide] = Clamp(Param.Slide, V3.Dot(to, Tangent(end, n)));
            }
            if (near.Count > 0 && Hollow && other.Hollow) Wall[end] = other.Wall[otherEnd];
            return near;
        }

        // Gives each point the curvature the neighbour has at the closest place on its outline, if that is
        // no further than reach. The points stay where they are. Returns the points that were within reach.
        public List<int> MatchCurvatureNear(int end, Shape other, int otherEnd, Func<V3, V3> map, double reach)
        {
            V3 centre;
            V3[] outline = OutlineHere(end, other, otherEnd, map, out centre);
            var near = new List<int>();
            var place = new double[CountAt(end)];
            var spot = new V3[CountAt(end)];
            var angles = new double[CountAt(end)];
            for (int n = 0; n < CountAt(end); n++)
            {
                place[n] = Closest(outline, LocalPos(end, n), out spot[n]);
                angles[n] = double.NaN;
                if ((spot[n] - LocalPos(end, n)).Length > reach + 1e-9) continue;
                near.Add(n);
                V3 around = spot[n] - centre;
                angles[n] = around.Length < 1e-6 ? Angle(end, n) : Math.Atan2(around.z, around.x);
            }
            if (outline.Length > 2)                        // a tip has no curves to take over
            {
                double whole = LengthOf(outline);
                foreach (int n in near)
                {
                    int m = (n + 1) % CountAt(end), before = (n + CountAt(end) - 1) % CountAt(end);
                    V3 t0, t1;
                    double alpha, beta;
                    if (near.Contains(m))
                    {
                        double pieces = place[m] - place[n];
                        if (pieces < 0) pieces += outline.Length;
                        List<V3> line = Stretch(outline, place[n], pieces);
                        double outScale = HandleScale(end, spot[n], spot[m], n), inScale = HandleScale(end, spot[m], spot[n], m);
                        // Nearly all the way around means that the two places are in the other order.
                        if (LengthOf(line) < whole * 0.75 && FitCurve(line, out t0, out t1, out alpha, out beta))
                        {
                            PointHandle(end, n, true, t0);
                            PointHandle(end, m, false, t1 * -1);
                            if (outScale > 1e-6) Nodes[end, n][Param.OutLength] = Clamp(Param.OutLength, alpha / outScale);
                            if (inScale > 1e-6) Nodes[end, m][Param.InLength] = Clamp(Param.InLength, beta / inScale);
                        }
                    }
                    // Next to a point out of reach: only the direction of the outline.
                    double some = outline.Length / 16.0;
                    if (!near.Contains(m) && FitCurve(Stretch(outline, place[n], some), out t0, out t1, out alpha, out beta))
                        PointHandle(end, n, true, t0);
                    if (!near.Contains(before) && FitCurve(Stretch(outline, place[n] - some, some), out t0, out t1, out alpha, out beta))
                        PointHandle(end, n, false, t1 * -1);
                }
                foreach (int n in near) Settle(Nodes[end, n]);
            }
            if (near.Count > 0) FaceToFace(end, other, otherEnd, map, (o, m) => MatchSides(end, o, otherEnd, m, angles));
            return near;
        }

        // Gives the other end what these points of one end just took over from a neighbour.
        // The side handles are not part of the cross-section, so they stay as they are.
        public void CopyToOtherEnd(int end, IEnumerable<int> nodes, bool size, bool curvature)
        {
            foreach (int n in nodes)
            {
                Node from = Nodes[end, n], to = Nodes[1 - end, n];
                if (size) foreach (Param p in new[] { Param.Radius, Param.Slide }) to[p] = from[p];
                if (!curvature) continue;
                foreach (Param p in new[] { Param.InLength, Param.InAngle, Param.OutLength, Param.OutAngle }) to[p] = from[p];
                to.mode = from.mode;
            }
        }

        // Puts points of an end on one straight line along the end's Z (or X), halfway between them,
        // and flattens the curves from one to the next.
        public void Collapse(ICollection<int> ids, bool alongZ)
        {
            V3 across = alongZ ? new V3(1, 0, 0) : new V3(0, 0, 1);
            for (int e = 0; e < 2; e++)
            {
                var chosen = new List<int>();
                double middle = 0;
                for (int n = 0; n < CountAt(e); n++)
                    if (ids.Contains(Id(e, n))) { chosen.Add(n); middle += V3.Dot(LocalPos(e, n), across); }
                if (chosen.Count < 2) continue;
                middle /= chosen.Count;
                Func<double, double> clean = x => Math.Abs(x) < 1e-12 ? 0 : x;
                foreach (int n in chosen)
                {
                    V3 p = LocalPos(e, n);
                    p += across * (clean(middle) - V3.Dot(p, across));
                    Nodes[e, n][Param.Radius] = Clamp(Param.Radius, clean(V3.Dot(p, Dir(e, n))));
                    Nodes[e, n][Param.Slide] = Clamp(Param.Slide, clean(V3.Dot(p, Tangent(e, n))));
                }
                foreach (int n in chosen)
                {
                    int m = (n + 1) % CountAt(e);
                    if (!chosen.Contains(m)) continue;
                    V3 way = LocalPos(e, m) - LocalPos(e, n);
                    LayHandle(e, n, true, way);
                    LayHandle(e, m, false, way);
                }
                foreach (int n in chosen)
                {
                    Node node = Nodes[e, n];
                    if (Math.Abs(node[Param.InAngle] - node[Param.OutAngle]) > 1e-6) node.mode = HandleMode.Free;
                    else if (node.mode == HandleMode.Mirrored && Math.Abs(node[Param.InLength] - node[Param.OutLength]) > 1e-6) node.mode = HandleMode.Aligned;
                }
            }
        }

        // Lays a curve handle on the straight line to the next point, a third of the way.
        void LayHandle(int end, int n, bool outgoing, V3 way)
        {
            double scale = HandleScale(end, way, new V3(0, 0, 0), n);
            if (scale < 1e-6) return;                      // no length at any setting
            Param length = outgoing ? Param.OutLength : Param.InLength;
            double angle = Math.Atan2(-V3.Dot(way, Dir(end, n)), V3.Dot(way, Tangent(end, n))) * 180 / Math.PI;
            // A handle cannot turn that far, but without length it does not bend the line either.
            if (Math.Abs(angle) > MaxAngle) { Nodes[end, n][length] = 0; return; }
            PointHandle(end, n, outgoing, way);
            Nodes[end, n][length] = Clamp(length, way.Length / 3 / scale);
        }

        // Gives one end a ready-made cross-section of the same width, with the points it has.
        public void ApplyProfile(int end, Profile profile)
        {
            double r = 0;
            for (int n = 0; n < CountAt(end); n++) r = Math.Max(r, Nodes[end, n][Param.Radius]);
            if (r < 0.001) r = 0.625;                  // was a tip
            for (int n = 0; n < CountAt(end); n++)
            {
                Node node = Nodes[end, n];
                node[Param.Radius] = r;
                node[Param.Slide] = node[Param.InAngle] = node[Param.OutAngle] = 0;
                node[Param.InLength] = node[Param.OutLength] = 1;
                node.mode = HandleMode.Mirrored;
            }
            if (profile == Profile.Round) return;

            const int steps = 384;
            var outline = new V3[steps];
            for (int i = 0; i < steps; i++)
            {
                double a = 2 * Math.PI * i / steps, c = Math.Cos(a), s = Math.Sin(a), distance;
                if (profile == Profile.Oval) distance = 1 / Math.Sqrt(c * c + s * s / (0.6 * 0.6));
                else if (profile == Profile.Box) distance = Math.Pow(Math.Pow(Math.Abs(c), 5) + Math.Pow(Math.Abs(s), 5), -0.2);
                else distance = Math.Pow(1 + Math.Pow(Math.Max(0, -s) / 0.6, 12), -1.0 / 12);     // a circle cut off at one side
                outline[i] = new V3(c * r * distance, 0, s * r * distance);
            }
            for (int n = 0; n < CountAt(end); n++)
            {
                int segment;
                V3 point;
                if (Hit(outline, Dir(end, n), out segment, out point)) Nodes[end, n][Param.Radius] = V3.Dot(point, Dir(end, n));
            }
            Unrotated(() => FitHandles(end, outline));
        }

        // Widest measure of the part, across X or Z, as used for tooling and size limits.
        public double Width()
        {
            const int along = 16;
            double width = 0;
            for (int i = 0; i <= along; i++)
            {
                double x0 = double.MaxValue, x1 = double.MinValue, z0 = x0, z1 = x1;
                foreach (V3 v in Ring((double)i / along, Math.Max(2, 32 / Curves)))
                {
                    x0 = Math.Min(x0, v.x); x1 = Math.Max(x1, v.x);
                    z0 = Math.Min(z0, v.z); z1 = Math.Max(z1, v.z);
                }
                width = Math.Max(width, Math.Max(x1 - x0, z1 - z0));
            }
            return width;
        }

        // This shape if it fits the width, or else the closest one to it that does. before is the
        // shape the edit started from; one that was already too wide may be edited, not widened.
        public Shape FitWidth(Shape before, double max)
        {
            double width = Width();
            if (width <= max + 1e-6) return this;
            max = Math.Max(max, before.Width());
            if (width <= max + 1e-6) return this;
            double low = 0, high = 1;
            bool same = before.counts[0] == counts[0] && before.counts[1] == counts[1];
            Shape best = same ? before : null;
            for (int i = 0; i < 14; i++)
            {
                double f = (low + high) / 2;
                Shape s = Copy();
                foreach (Param p in same ? (Param[])Enum.GetValues(typeof(Param)) : new[] { Param.Radius, Param.Slide })
                    for (int e = 0; e < 2; e++)
                        for (int n = 0; n < counts[e]; n++)
                            // Part of the way from the old shape, or simply smaller if the points differ.
                            s.Nodes[e, n][p] = (same ? before.Nodes[e, n][p] * (1 - f) : 0) + Nodes[e, n][p] * f;
                if (s.Width() <= max + 1e-6) { low = f; best = s; }
                else high = f;
            }
            if (best == before) { best = before.Copy(); best.Length = Length; }
            return best ?? this;
        }

        // Least-squares cubic through a polyline with the end directions fixed.
        static bool FitCurve(List<V3> line, out V3 t0, out V3 t1, out double alpha, out double beta)
        {
            t0 = t1 = new V3(0, 0, 0);
            alpha = beta = 0;
            if (line.Count < 3) return false;
            var run = new double[line.Count];
            for (int i = 1; i < line.Count; i++) run[i] = run[i - 1] + (line[i] - line[i - 1]).Length;
            double total = run[line.Count - 1];
            if (total < 1e-6) return false;
            Func<double, V3> at = s =>
            {
                int i = 1;
                while (i < line.Count - 1 && run[i] < s) i++;
                double f = (s - run[i - 1]) / (run[i] - run[i - 1]);
                return line[i - 1] + (line[i] - line[i - 1]) * f;
            };
            V3 a = line[0], b = line[line.Count - 1];
            double h = total / 100;
            t0 = (at(h) * 4 - at(2 * h) - a * 3).Normalized;
            t1 = (at(total - h) * 4 - at(total - 2 * h) - b * 3).Normalized;

            const int samples = 32;
            var target = new V3[samples];
            var t = new double[samples];
            for (int i = 0; i < samples; i++)
            {
                t[i] = (i + 1.0) / (samples + 1);
                target[i] = at(t[i] * total);
            }
            for (int pass = 0; pass < 8; pass++)
            {
                double c00 = 0, c01 = 0, c11 = 0, x0 = 0, x1 = 0;
                for (int i = 0; i < samples; i++)
                {
                    double v = t[i], u = 1 - v, b1 = 3 * u * u * v, b2 = 3 * u * v * v;
                    V3 g = t0 * b1, k = t1 * b2;
                    V3 rest = target[i] - (a * (u * u * u + b1) + b * (b2 + v * v * v));
                    c00 += V3.Dot(g, g); c01 += V3.Dot(g, k); c11 += V3.Dot(k, k);
                    x0 += V3.Dot(g, rest); x1 += V3.Dot(k, rest);
                }
                double det = c00 * c11 - c01 * c01;
                if (Math.Abs(det) < 1e-12) { alpha = beta = total / 3; break; }
                alpha = Math.Max(0, (x0 * c11 - x1 * c01) / det);
                beta = Math.Max(0, (c00 * x1 - c01 * x0) / det);
                // Move each sample's parameter to the closest point of the new curve.
                V3 p1 = a + t0 * alpha, p2 = b + t1 * beta;
                for (int i = 0; i < samples; i++)
                {
                    double v = t[i], u = 1 - v;
                    V3 off = Bezier(a, p1, p2, b, v) - target[i];
                    V3 d1 = (p1 - a) * (3 * u * u) + (p2 - p1) * (6 * u * v) + (b - p2) * (3 * v * v);
                    V3 d2 = (p2 - p1 * 2 + a) * (6 * u) + (b - p2 * 2 + p1) * (6 * v);
                    double slope = V3.Dot(d1, d1) + V3.Dot(off, d2);
                    if (Math.Abs(slope) > 1e-12) t[i] = Math.Max(0, Math.Min(1, v - V3.Dot(off, d1) / slope));
                }
            }
            return true;
        }

        // Side handles take the neighbour's slope, but their length is a share of OUR length.
        // at: where around the neighbour's centre each of our points looks; it skips those that are not a number.
        void MatchSides(int end, Shape other, int otherEnd, Func<V3, V3> map, double[] at = null)
        {
            V3 zero = map(new V3(0, 0, 0)), centre = map(other.Center(otherEnd));
            for (int n = 0; n < CountAt(end); n++)
            {
                if (at != null && double.IsNaN(at[n])) continue;
                double angle = at == null ? Angle(end, n) : at[n];
                // Their two points on either side of ours, going around the axis.
                int below = 0, above = 0;
                double gapBelow = double.MaxValue, gapAbove = double.MaxValue;
                for (int m = 0; m < other.counts[otherEnd]; m++)
                {
                    V3 p = map(other.NodePos(otherEnd, m)) - centre;
                    if (p.x * p.x + p.z * p.z < 1e-10) p = map(other.Dir(otherEnd, m)) - zero;
                    double gap = Math.Atan2(p.z, p.x) - angle;
                    gap -= 2 * Math.PI * Math.Floor(gap / (2 * Math.PI));
                    if (gap > 2 * Math.PI - 1e-6) gap = 0;
                    if (gap < gapAbove) { gapAbove = gap; above = m; }
                    double back = gap < 1e-6 ? 0 : 2 * Math.PI - gap;
                    if (back < gapBelow) { gapBelow = back; below = m; }
                }
                double f = gapBelow + gapAbove < 1e-9 ? 0 : gapBelow / (gapBelow + gapAbove);

                Func<int, V3> slope = m => (map(other.SideHandle(otherEnd, m, M3.Identity)
                    * (1 / Math.Max(1e-9, other.Length * other.Nodes[otherEnd, m][Param.FlareLength]))) - zero).Normalized;
                Node node = Nodes[end, n];
                PointSide(end, n, (slope(below) * (1 - f) + slope(above) * f) * -1);
                double share = other.Nodes[otherEnd, below][Param.FlareLength] * (1 - f) + other.Nodes[otherEnd, above][Param.FlareLength] * f;
                if (share < 0.05) share = 1.0 / 3;
                // The handle never reaches further than half of this part's length.
                node[Param.FlareLength] = Math.Max(0.02, Math.Min(share, 0.5 * Math.Cos(node[Param.Flare] * Math.PI / 180)));
            }
        }

        // The same shape seen through a mirror or turn, for KSP symmetry counterparts.
        // map takes directions from this part into the counterpart.
        public Shape Transformed(Func<V3, V3> map)
        {
            V3 x = map(new V3(1, 0, 0)), z = map(new V3(0, 0, 1));
            bool flipped = x.x * z.z - x.z * z.x < 0, upsideDown = map(new V3(0, 1, 0)).y < 0;
            var result = new Shape(0, Length) { Hollow = Hollow };
            for (int e = 0; e < 2; e++) result.Resize(upsideDown ? 1 - e : e, counts[e]);
            // Usually our points land on points of the counterpart. If it is turned otherwise, its ends are twisted to fit.
            // Both by the same angle, or the walls between them would be wrung.
            int shared = counts[0], other = counts[1];
            while (other != 0) { int left = shared % other; shared = other; other = left; }
            double first = Math.Atan2(x.z, x.x) / (2 * Math.PI / shared), rest = (first - Math.Round(first)) * 360 / shared;
            if (Math.Abs(rest) < 0.1) rest = 0;
            for (int e = 0; e < 2; e++)
            {
                int to = upsideDown ? 1 - e : e;
                result.Wall[to] = Wall[e];
                V3 offset = map(new V3(OffX[e], 0, OffZ[e]));
                result.OffX[to] = offset.x;
                result.OffZ[to] = offset.z;
                V3 lean = map(new V3(TiltX[e], 0, TiltZ[e])) * (upsideDown ? -1 : 1);
                result.TiltX[to] = lean.x;
                result.TiltZ[to] = lean.z;
                result.Twist[to] = (flipped ? -Twist[e] : Twist[e]) + rest;
                double spacing = 2 * Math.PI / counts[e];
                for (int n = 0; n < counts[e]; n++)
                {
                    V3 dir = map(Dir(e, n));
                    int m = ((int)Math.Round((Math.Atan2(dir.z, dir.x) - rest * Math.PI / 180) / spacing) + 2 * counts[e]) % counts[e];
                    Node a = Nodes[e, n], b = result.Nodes[to, m];
                    Array.Copy(a.v, b.v, a.v.Length);
                    b.mode = a.mode;
                    if (!flipped) continue;
                    b[Param.Slide] = -a[Param.Slide];
                    b[Param.FlareSide] = -a[Param.FlareSide];
                    b[Param.InLength] = a[Param.OutLength];
                    b[Param.OutLength] = a[Param.InLength];
                    b[Param.InAngle] = -a[Param.OutAngle];
                    b[Param.OutAngle] = -a[Param.InAngle];
                }
            }
            return result;
        }

        // Up to 1.1 the side handles leaned along with the line to the other end. True if that makes no difference.
        bool SidesAsBefore
        {
            get
            {
                if (!SameCounts) return false;
                if (OffX[0] != OffX[1] || OffZ[0] != OffZ[1]) return false;
                for (int n = 0; n < counts[0]; n++)
                    if (Nodes[0, n][Param.Slide] != Nodes[1, n][Param.Slide] || Nodes[0, n][Param.FlareSide] != 0 || Nodes[1, n][Param.FlareSide] != 0) return false;
                return true;
            }
        }

        // Writes that old lean into the handles, so that an older shape looks as it did.
        void KeepOldSides()
        {
            V3 line = Center(1) - Center(0);
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < counts[0]; n++)
                {
                    Node node = Nodes[e, n];
                    double across = V3.Dot(line, Dir(e, n)) * Inward(e) / Length;
                    double aside = (V3.Dot(line, Tangent(e, n)) + Nodes[1, n][Param.Slide] - Nodes[0, n][Param.Slide]) * Inward(e) / Length;
                    if (Math.Abs(across) > 1e-12) node[Param.Flare] = Clamp(Param.Flare, Degrees(Slope(node[Param.Flare]) + across));
                    if (Math.Abs(aside) > 1e-12) node[Param.FlareSide] = Clamp(Param.FlareSide, Degrees(aside));
                }
        }

        public string Serialize()
        {
            // Version 1.1 of the mod can still read the shape if it has nothing that is new since then.
            bool now = Rotated || !SidesAsBefore;
            var parts = new List<string> { !SameCounts ? "v6" : now ? "v5" : "v3", SameCounts ? counts[0].ToString() : counts[0] + "/" + counts[1], Hollow ? "1" : "0", F(Wall[0]), F(Wall[1]) };
            for (int e = 0; e < 2 && now; e++) parts.AddRange(new[] { F(TiltX[e]), F(TiltZ[e]), F(Twist[e]) });
            parts.AddRange(new[] { F(Length), F(OffX[0]), F(OffZ[0]), F(OffX[1]), F(OffZ[1]) });
            foreach (Node n in UsedNodes())
            {
                for (int i = 0; i < (now ? 9 : 8); i++) parts.Add(F(n.v[i]));
                parts.Add(((int)n.mode).ToString());
            }
            return string.Join(";", parts.ToArray());
        }
        IEnumerable<Node> UsedNodes()
        {
            for (int e = 0; e < 2; e++)
                for (int n = 0; n < counts[e]; n++) yield return Nodes[e, n];
        }
        static string F(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        // Reads the current format and all earlier ones.
        public static bool TryParse(string s, out Shape shape)
        {
            shape = new Shape();
            var a = (s ?? "").Split(';');
            int count = 4, upper = 4, first = 0, values = 7;
            bool v6 = a[0] == "v6", v5 = a[0] == "v5" || v6, v4 = a[0] == "v4" || v5, v3 = a[0] == "v3" || v4;
            if (v3 || a[0] == "v2")
            {
                if (a.Length < 5) return false;
                string[] both = a[1].Split('/');             // from v6 on the ends may differ
                if (both.Length != (v6 ? 2 : 1) || !int.TryParse(both[0], out count) || !int.TryParse(both[both.Length - 1], out upper)) return false;
                first = v4 ? 11 : v3 ? 5 : 2;
                if (v3) values = v5 ? 9 : 8;
            }
            if (count < MinNodes || count > MaxNodes || count % 2 != 0) return false;
            if (upper < MinNodes || upper > MaxNodes || upper % 2 != 0) return false;
            if (a.Length - first != 5 + (count + upper) * (values + 1)) return false;
            Func<int, double?> read = i =>
            {
                double x;
                if (!double.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    || double.IsNaN(x) || double.IsInfinity(x)) return null;
                return x;
            };
            var d = new double[a.Length - first];
            for (int i = 0; i < d.Length; i++)
            {
                double? x = read(i + first);
                if (x == null) return false;
                d[i] = x.Value;
            }
            var result = new Shape(1.25, Math.Max(0.05, d[0]), count);
            result.Resize(1, upper);
            if (v3)
            {
                result.Hollow = a[2] == "1";
                double? w0 = read(3), w1 = read(4);
                if (w0 == null || w1 == null) return false;
                result.Wall = new[] { Math.Max(0.01, w0.Value), Math.Max(0.01, w1.Value) };
                for (int e = 0; e < 2 && v4; e++)
                {
                    double? x = read(5 + 3 * e), z = read(6 + 3 * e), t = read(7 + 3 * e);
                    if (x == null || z == null || t == null) return false;
                    result.SetTilt(e, x.Value, z.Value);
                    result.Twist[e] = Math.Max(-MaxTwist, Math.Min(MaxTwist, t.Value));
                }
            }
            result.OffX[0] = d[1]; result.OffZ[0] = d[2]; result.OffX[1] = d[3]; result.OffZ[1] = d[4];
            int k = 5;
            foreach (Node n in result.UsedNodes())
            {
                for (int i = 0; i < values; i++) n.v[i] = Clamp((Param)i, d[k++]);
                n.mode = (HandleMode)Math.Max(0, Math.Min(2, (int)d[k++]));
            }
            if (!v5) result.KeepOldSides();
            shape = result;
            return true;
        }
    }

    // Undo/redo of one part's shape strings.
    public class History
    {
        readonly List<string> states = new List<string>();
        int index = -1;
        public bool CanUndo => index > 0;
        public bool CanRedo => index < states.Count - 1;
        public string Undo() => states[--index];
        public string Redo() => states[++index];

        // Adds a new state. True if that changed an existing history.
        public bool Record(string state)
        {
            if (index >= 0 && states[index] == state) return false;
            states.RemoveRange(index + 1, states.Count - index - 1);
            states.Add(state);
            index++;
            return index > 0;
        }

        // The shape was changed from outside (the game's own undo): move within the history if we can.
        public void Sync(string state)
        {
            if (CanUndo && states[index - 1] == state) index--;
            else if (CanRedo && states[index + 1] == state) index++;
            else Record(state);
        }
    }

    public class MeshData
    {
        public int SideIndexCount;       // Triangles before this are sides (and hole); the rest are ends
        public List<V3> Vertices = new List<V3>();
        public List<V3> Normals = new List<V3>();
        public List<double> U = new List<double>(), V = new List<double>();
        public List<int> Triangles = new List<int>();
        public double Volume, Area, MaxWidth;

        public static MeshData Build(Shape shape, int around = 0, int along = 48)
        {
            var m = new MeshData();
            List<double> starts = shape.Starts();
            int count = starts.Count;
            starts.Add(1);
            if (around == 0) around = Math.Max(4, 64 / count);
            var rings = new V3[along + 1][];
            for (int i = 0; i <= along; i++)
            {
                var r = rings[i] = shape.Ring((double)i / along, around);
                double x0 = double.MaxValue, x1 = double.MinValue, z0 = x0, z1 = x1;
                for (int k = 0; k < r.Length; k++)
                {
                    V3 v = r[k];
                    x0 = Math.Min(x0, v.x); x1 = Math.Max(x1, v.x);
                    z0 = Math.Min(z0, v.z); z1 = Math.Max(z1, v.z);
                    int q = k / (around + 1), s = k % (around + 1);
                    m.Add(v, starts[q] + (starts[q + 1] - starts[q]) * s / around, (double)i / along);
                }
                m.MaxWidth = Math.Max(m.MaxWidth, Math.Max(x1 - x0, z1 - z0));
            }
            int n = rings[0].Length;
            for (int i = 0; i < along; i++)
                for (int q = 0; q < count; q++)
                    for (int s = 0; s < around; s++)
                    {
                        int a = i * n + q * (around + 1) + s, b = a + n;
                        m.Tri(a, b, a + 1);
                        m.Tri(a + 1, b, b + 1);
                    }
            int sideVertices = m.Vertices.Count;
            if (shape.Hollow) m.AddHole(shape, rings, around, starts);
            // End caps get their own vertices so the rim stays sharp.
            if (!shape.Hollow) m.SideIndexCount = m.Triangles.Count;
            for (int e = 0; e < 2 && !shape.Hollow; e++)
            {
                int center = m.Vertices.Count;
                m.Add(shape.Center(e), 0.5, 0.5);
                M3 frame = shape.Frame(e);
                double size = Size(rings[e * along], shape.Center(e), frame);
                foreach (V3 v in rings[e * along]) m.AddFlat(v, shape.Center(e), size, frame);
                for (int q = 0; q < count; q++)
                    for (int s = 0; s < around; s++)
                    {
                        int a = center + 1 + q * (around + 1) + s;
                        if (e == 0) m.Tri(center, a, a + 1); else m.Tri(center, a + 1, a);
                    }
            }
            m.SmoothSeams(0, sideVertices, n, count, around);
            if (shape.Hollow) m.SmoothSeams(sideVertices, sideVertices * 2, n, count, around);
            for (int i = 0; i < m.Normals.Count; i++) m.Normals[i] = m.Normals[i].Normalized;
            return m;
        }

        void AddHole(Shape shape, V3[][] rings, int around, List<double> starts)
        {
            int along = rings.Length - 1, count = starts.Count - 1, n = rings[0].Length, first = Vertices.Count;
            var inner = new V3[along + 1][];
            for (int i = 0; i <= along; i++)
            {
                inner[i] = shape.InnerRing(rings[i], (double)i / along);
                for (int k = 0; k < n; k++)
                {
                    int q = k / (around + 1);
                    Add(inner[i][k], starts[q] + (starts[q + 1] - starts[q]) * (k % (around + 1)) / around, (double)i / along);
                }
            }
            for (int i = 0; i < along; i++)
                for (int q = 0; q < count; q++)
                    for (int s = 0; s < around; s++)
                    {
                        int a = first + i * n + q * (around + 1) + s, b = a + n;
                        Tri(a, a + 1, b);
                        Tri(a + 1, b + 1, b);
                    }
            SideIndexCount = Triangles.Count;
            for (int e = 0; e < 2; e++)
            {
                int outer = Vertices.Count;
                M3 frame = shape.Frame(e);
                double size = Size(rings[e * along], shape.Center(e), frame);
                foreach (V3 v in rings[e * along]) AddFlat(v, shape.Center(e), size, frame);
                foreach (V3 v in inner[e * along]) AddFlat(v, shape.Center(e), size, frame);
                for (int q = 0; q < count; q++)
                    for (int s = 0; s < around; s++)
                    {
                        int o = outer + q * (around + 1) + s, h = o + n;
                        if (e == 1) { Tri(h, o + 1, o); Tri(h, h + 1, o + 1); }
                        else { Tri(h, o, o + 1); Tri(h, o + 1, h + 1); }
                    }
            }
        }

        static double Size(V3[] ring, V3 center, M3 frame)
        {
            double size = 1e-3;
            foreach (V3 v in ring)
            {
                V3 d = frame.Inverse(v - center);
                size = Math.Max(size, 2 * Math.Max(Math.Abs(d.x), Math.Abs(d.z)));
            }
            return size;
        }

        // Ends are textured flat, seen along the axis, like Procedural Parts ends.
        void AddFlat(V3 v, V3 center, double size, M3 frame)
        {
            V3 d = frame.Inverse(v - center);
            Add(v, 0.5 + d.x / size, 0.5 + d.z / size);
        }

        void Add(V3 v, double u, double w) { Vertices.Add(v); Normals.Add(new V3(0, 0, 0)); U.Add(u); V.Add(w); }

        // Neighbouring segments have separate vertices. Join their shading unless it is a real crease. In between
        // it fades from one to the other, so that a crease that begins along the part has no visible start.
        void SmoothSeams(int from, int to, int perRing, int count, int around)
        {
            for (int ring = from; ring < to; ring += perRing)
                for (int q = 0; q < count; q++)
                {
                    int a = ring + q * (around + 1) + around, b = ring + ((q + 1) % count) * (around + 1);
                    V3 x = Normals[a].Normalized, y = Normals[b].Normalized;
                    if (x.Length < 0.5) Normals[a] = Normals[b];
                    else if (y.Length < 0.5) Normals[b] = Normals[a];
                    else
                    {
                        // Smooth up to about 20 degrees, sharp from about 50.
                        double joined = Math.Max(0, Math.Min(1, (V3.Dot(x, y) - 0.64) / 0.3));
                        joined = joined * joined * (3 - 2 * joined);
                        V3 between = (x + y).Normalized * joined;
                        Normals[a] = x * (1 - joined) + between;
                        Normals[b] = y * (1 - joined) + between;
                    }
                }
        }

        // Outward normal is cross(b-a, c-a), which is Unity's front face.
        void Tri(int a, int b, int c)
        {
            Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
            V3 p = Vertices[a], q = Vertices[b], r = Vertices[c];
            V3 normal = V3.Cross(q - p, r - p);
            Normals[a] += normal; Normals[b] += normal; Normals[c] += normal;
            Volume += V3.Dot(p, V3.Cross(q, r)) / 6;
            Area += normal.Length / 2;
        }
    }
}
