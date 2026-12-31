// Pure shape maths (no Unity/KSP references) so it can be unit tested.
using System;

namespace ProceduralShapes
{
    // The size a shape is tooled as when it is not priced by its widest measure.
    //
    // RP-1's price has a part that grows with the diameter squared and a part that grows with the diameter.
    // Going by the widest measure, a thin wing pays as much as a full round body of that span. Here the squared
    // part follows the area of the cross-section (the frames inside), and the other part follows the distance
    // around it (the skin). The result is the diameter of the round part that has the same price, so a round
    // part keeps its normal price, and RP-1 needs to know nothing about this.
    public static class ToolingSize
    {
        // RP-1's ModuleTooling: 3000 d^2 + 6000 d for the diameter, and 250 d^2 + 1000 d for the length.
        const double Squared = 3250, Linear = 7000;

        public static double Diameter(Shape shape)
        {
            const int along = 16;
            double largest = 0;
            for (int i = 0; i <= along; i++)
                largest = Math.Max(largest, Diameter(shape.Ring((double)i / along, 256 / shape.Curves)));
            return Math.Min(largest, shape.Width());        // never dearer than by the widest measure
        }

        // Of one closed outline, which may be tilted.
        public static double Diameter(V3[] ring)
        {
            double around = 0;
            var area = new V3(0, 0, 0);
            for (int i = 0; i < ring.Length; i++)
            {
                V3 a = ring[i], b = ring[(i + 1) % ring.Length];
                around += (b - a).Length;
                area += V3.Cross(a - ring[0], b - ring[0]) * 0.5;
            }
            double price = Squared * 4 * area.Length / Math.PI + Linear * around / Math.PI;
            return (Math.Sqrt(Linear * Linear + 4 * Squared * price) - Linear) / (2 * Squared);
        }
    }
}
