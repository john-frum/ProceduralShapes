using UnityEngine;

namespace ProceduralShapes
{
    // Whatever the shape editor can edit: a part, or one of its cutting parts.
    public interface IShapeOwner
    {
        ModuleShapedTank Main { get; }           // the part itself, or the one that is cut
        Shape Shape { get; set; }
        string SavedShape { get; set; }
        Transform ModelRoot { get; }
        Vector3 ToWorld(V3 v);
        void ShapeChanged();
        void ResetShape();
        string Summary();
        double MinLength { get; }
        double MaxLength { get; }
        double LengthLimit { get; }
        double WidthLimit { get; }
        ModuleShapedTank Neighbour(int end, out int otherEnd);
        System.Func<V3, V3> MapFrom(ModuleShapedTank other);
    }
}
