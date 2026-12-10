namespace Ciallo.Rendering;

// Both paths and independent dabs use the stroke pipeline and its incremental instance uploads.
internal abstract class BrushPrimitiveView(StrokeMaterial? material) : CanvasItemView
{
    public StrokeMaterial? Material { get => material; set => Set(ref material, value); }
    internal StrokeMesh Mesh { get; } = new();
    public void Clear() => Mesh.Clear();
}
