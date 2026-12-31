// A cutting part: a shape that takes a bite out of the part it belongs to. Pure maths, unit tested.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProceduralShapes
{
    // It is not a KSP part, only data saved with the part it cuts, so it has no mass, drag or colliders.
    public class CutPart
    {
        public const int MaxRow = 32, MaxCircle = 64, MaxCopies = 128;     // MaxCopies: of one cutting part, all in all

        public Shape Shape = new Shape(0.5, 2);
        public bool On = true;
        public V3 Position;                                  // of its middle, in the cut part's coordinates
        public double TurnX, TurnY, TurnZ;                   // degrees around the cut part's axes, in this order
        // Copies that follow the original: a row first, that around an axis, and all of it mirrored.
        public int Row = 1, Circle = 1;
        public V3 Step = new V3(0, 0.5, 0);
        public int CircleAxis = 1;                           // 0 X, 1 Y (along the part), 2 Z
        public double Spread = 360;                          // degrees the circle covers
        public bool MirrorX, MirrorY, MirrorZ;

        public bool Repeats => Row > 1 || Circle > 1 || MirrorX || MirrorY || MirrorZ;

        static V3 AxisOf(int axis) => axis == 0 ? new V3(1, 0, 0) : axis == 1 ? new V3(0, 1, 0) : new V3(0, 0, 1);

        public M3 Turn
        {
            get => M3.Around(AxisOf(2), TurnZ * Math.PI / 180) * M3.Around(AxisOf(1), TurnY * Math.PI / 180) * M3.Around(AxisOf(0), TurnX * Math.PI / 180);
            set
            {
                // Entry in row r of column c: x.y is row 2 of column 1.
                double sy = Math.Max(-1, Math.Min(1, -value.x.z));
                double y = Math.Asin(sy), x, z;
                if (Math.Abs(sy) < 0.9999999)
                {
                    x = Math.Atan2(value.y.z, value.z.z);
                    z = Math.Atan2(value.x.y, value.x.x);
                }
                else { z = 0; x = Math.Atan2(-value.z.y, value.y.y); }
                TurnX = Tidy(x);
                TurnY = Tidy(y);
                TurnZ = Tidy(z);
            }
        }
        static double Tidy(double radians) => Math.Round(radians * 180 / Math.PI, 4) + 0.0;

        public Placement Place => new Placement(Turn, Position);

        // Every place it cuts, the original first.
        public List<Placement> Placements()
        {
            var list = new List<Placement>();
            var marks = new List<V3[]>();
            V3[] sample = Sample();
            int around = Math.Max(1, Circle);
            double angle = Math.Abs(Spread) >= 359.9 || around == 1 ? Spread / around : Spread / (around - 1);
            for (int m = 0; m < 8; m++)
            {
                if ((m & 1) != 0 && !MirrorX || (m & 2) != 0 && !MirrorY || (m & 4) != 0 && !MirrorZ) continue;
                var mirror = new M3(AxisOf(0) * ((m & 1) != 0 ? -1 : 1), AxisOf(1) * ((m & 2) != 0 ? -1 : 1), AxisOf(2) * ((m & 4) != 0 ? -1 : 1));
                for (int k = 0; k < around; k++)
                {
                    M3 turn = k == 0 ? mirror : mirror * M3.Around(AxisOf(CircleAxis), k * angle * Math.PI / 180);
                    for (int j = 0; j < Math.Max(1, Row) && list.Count < MaxCopies; j++)
                    {
                        var place = new Placement(turn, new V3(0, 0, 0)) * new Placement(Turn, Position + Step * j);
                        // A copy that lands exactly on another one (the mirror image of a centred hole) is left out.
                        V3[] mark = Array.ConvertAll(sample, place.Apply);
                        if (marks.Exists(other => Same(mark, other))) continue;
                        marks.Add(mark);
                        list.Add(place);
                    }
                }
            }
            return list;
        }

        // Points that say where the shape is, the same ones whichever way it is mirrored.
        V3[] Sample()
        {
            var points = new List<V3>();
            for (int i = 0; i < 3; i++)
            {
                V3[] ring = Shape.Ring(i / 2.0, 2);
                for (int k = 0; k < ring.Length; k++) if (k % 3 != 2) points.Add(ring[k]);
            }
            return points.ToArray();
        }

        static bool Same(V3[] a, V3[] b)
        {
            V3 gap = new V3(0, 0, 0);
            for (int i = 0; i < a.Length; i++) gap += a[i] - b[i];
            if (gap.Length > 1e-4 * a.Length) return false;
            foreach (V3 p in a) if (!Array.Exists(b, q => (p - q).Length < 1e-4)) return false;
            return true;
        }

        public CutPart Copy()
        {
            CutPart c;
            TryParse(Serialize(), out c);
            return c;
        }

        // Each copy as a cutting part of its own.
        public List<CutPart> Separate()
        {
            var list = new List<CutPart>();
            foreach (Placement p in Placements()) list.Add(At(p));
            return list;
        }

        // A single one of the same shape at another place. A mirrored place gets a mirrored shape.
        CutPart At(Placement p)
        {
            var c = new CutPart { Shape = Shape.Copy(), On = On, Position = p.Move, Step = Step };
            M3 turn = p.Turn;
            if (turn.Mirrors)
            {
                turn = turn * new M3(new V3(-1, 0, 0), new V3(0, 1, 0), new V3(0, 0, 1));
                c.Shape = Shape.Transformed(v => new V3(-v.x, v.y, v.z));
            }
            c.Turn = turn;
            return c;
        }

        // The same cut in a KSP symmetry counterpart; map takes directions from this part to that one.
        public List<CutPart> Transformed(Func<V3, V3> map)
        {
            var g = new M3(map(AxisOf(0)), map(AxisOf(1)), map(AxisOf(2)));
            Placement place = new Placement(g, new V3(0, 0, 0));
            // The copies' settings only carry over if the axes land on themselves.
            bool straight = Math.Abs(g.x.x) > 0.99999 && Math.Abs(g.y.y) > 0.99999 && Math.Abs(g.z.z) > 0.99999;
            var list = new List<CutPart>();
            if (!Repeats || straight)
            {
                CutPart c = At(place * Place);
                c.Row = Row; c.Circle = Circle; c.CircleAxis = CircleAxis;
                c.MirrorX = MirrorX; c.MirrorY = MirrorY; c.MirrorZ = MirrorZ;
                c.Step = g.Apply(Step);
                double along = CircleAxis == 0 ? g.x.x : CircleAxis == 1 ? g.y.y : g.z.z;
                c.Spread = Spread * (along > 0 ? 1 : -1) * (g.Mirrors ? -1 : 1);
                list.Add(c);
            }
            else foreach (Placement p in Placements()) list.Add(At(place * p));
            return list;
        }

        // Long enough to go all the way through a part of this size, from its middle.
        public void ReachThrough(IEnumerable<V3> corners)
        {
            V3 axis = Turn.y;
            double reach = 0.1;
            foreach (V3 v in corners) reach = Math.Max(reach, Math.Abs(V3.Dot(v - Position, axis)));
            Shape.Length = Math.Round(2 * reach + 0.1, 2);
        }

        static string F(double d) => d.ToString("R", CultureInfo.InvariantCulture);

        public string Serialize() => string.Join(",", new[]
        {
            "c1", On ? "1" : "0", F(Position.x), F(Position.y), F(Position.z), F(TurnX), F(TurnY), F(TurnZ),
            Row.ToString(), F(Step.x), F(Step.y), F(Step.z), Circle.ToString(), CircleAxis.ToString(), F(Spread),
            (MirrorX ? "X" : "") + (MirrorY ? "Y" : "") + (MirrorZ ? "Z" : ""), Shape.Serialize()
        });

        public static bool TryParse(string s, out CutPart part)
        {
            part = null;
            string[] a = (s ?? "").Split(',');
            Shape shape;
            if (a.Length != 17 || a[0] != "c1" || !Shape.TryParse(a[16], out shape)) return false;
            var d = new double[15];
            for (int i = 2; i < 15; i++)
                if (!double.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d[i])
                    || double.IsNaN(d[i]) || double.IsInfinity(d[i])) return false;
            part = new CutPart
            {
                Shape = shape, On = a[1] == "1", Position = new V3(d[2], d[3], d[4]), TurnX = d[5], TurnY = d[6], TurnZ = d[7],
                Row = Math.Max(1, Math.Min(MaxRow, (int)d[8])), Step = new V3(d[9], d[10], d[11]),
                Circle = Math.Max(1, Math.Min(MaxCircle, (int)d[12])), CircleAxis = Math.Max(0, Math.Min(2, (int)d[13])), Spread = d[14],
                MirrorX = a[15].Contains("X"), MirrorY = a[15].Contains("Y"), MirrorZ = a[15].Contains("Z")
            };
            return true;
        }

        public static string SerializeAll(List<CutPart> parts) => string.Join("|", parts.ConvertAll(p => p.Serialize()).ToArray());

        // Leaves out what cannot be read.
        public static List<CutPart> ParseAll(string s)
        {
            var list = new List<CutPart>();
            foreach (string one in (s ?? "").Split('|'))
            {
                CutPart p;
                if (TryParse(one, out p)) list.Add(p);
            }
            return list;
        }

        // The mesh used for cutting: no finer than needed to look round, since every facet costs time.
        public MeshData Mesh(int copies = 1) =>
            MeshData.Build(Shape, Math.Max(2, (copies > 60 ? 20 : copies > 20 ? 28 : 40) / Shape.Curves), Straight() ? 1 : copies > 20 ? 8 : 12);

        // Are all side walls straight lines? Then no rings are needed between the ends.
        bool Straight()
        {
            V3[] low = Shape.Ring(0, 4), high = Shape.Ring(1, 4);
            for (int i = 1; i < 8; i++)
            {
                V3[] ring = Shape.Ring(i / 8.0, 4);
                double height = 0;
                for (int k = 0; k < ring.Length; k++)
                {
                    V3 along = (high[k] - low[k]).Normalized, d = ring[k] - low[k];
                    if ((d - along * V3.Dot(d, along)).Length > 0.002) return false;
                    // The points must also move up together, or the walls between them are twisted.
                    double h = V3.Dot(d, along) / Math.Max(1e-9, (high[k] - low[k]).Length);
                    if (k == 0) height = h;
                    else if (Math.Abs(h - height) > 0.01) return false;
                }
            }
            return true;
        }

        // Cuts a part. Returns null if nothing is cut.
        public static MeshCut Cut(MeshData part, ref Solid body, List<CutPart> cuts)
        {
            var tools = new List<MeshCut.Tool>();
            foreach (CutPart c in cuts)
            {
                if (!c.On) continue;
                List<Placement> places = c.Placements();
                MeshData mesh = c.Mesh(places.Count);
                if (Math.Abs(mesh.Volume) < 1e-9) continue;
                foreach (Placement p in places) tools.Add(new MeshCut.Tool { Mesh = mesh, At = p });
            }
            if (tools.Count == 0) return null;
            if (body == null) body = MeshCut.SolidOf(part);
            return MeshCut.Subtract(part, body, tools);
        }
    }
}
