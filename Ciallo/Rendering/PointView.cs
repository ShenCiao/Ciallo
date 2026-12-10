using System.Numerics;

namespace Ciallo.Rendering;

internal sealed class PointView(StrokeMaterial material) : BrushPrimitiveView(material)
{
    public void SetPoints(ReadOnlySpan<Vector2> centers, float radius) => Mesh.SetPoints(centers, radius);
}
