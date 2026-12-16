using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using R3;

namespace Ciallo.Rendering;

// The drawing is independent of whether its triangles came from a raw ring, a face query or a tool.
internal sealed class PolygonFillView : CanvasItemView, IInstanceSource<FillPatch>
{
    public PolygonFillView(FillMaterial? material = null)
    {
        Material = material;
        Bindings.Add(Disposable.Create(() => { if (Material != null) Material.Changed -= AppearanceChanged; }));
    }
    public FillMaterial? Material
    {
        get;
        set
        {
            if (field == value) return;
            // A new document material needs a scene slot. Unshared fills can always use slot zero.
            bool rebind = value?.Shared != null && field?.Shared != value.Shared;
            if (field != null) field.Changed -= AppearanceChanged;
            field = value;
            if (field != null) field.Changed += AppearanceChanged;
            Change(rebind ? RenderChange.Structure : RenderChange.Parameters);
        }
    }
    private void AppearanceChanged(RenderResource _, RenderChange change) => Change(change);
    private PolygonMesh _mesh = PolygonMesh.Empty;
    private Matrix3x2 _transform = Matrix3x2.Identity;
    internal PolygonMesh Mesh => _mesh;
    public ViewField<(PolygonMesh Mesh, Matrix3x2 Transform)> Geometry => field ??= new(this, () => (_mesh, _transform));
    public void SetTriangles(ImmutableArray<Vector2> vertices, ImmutableArray<int> indices) => SetTriangles(new(vertices,indices), Matrix3x2.Identity);
    public void SetTriangles(PolygonMesh mesh, Matrix3x2 transform)
    {
        if (_mesh == mesh && _transform == transform) return;
        (_mesh, _transform) = (mesh, transform);
        Change(RenderChange.Geometry);
    }
    public void Clear() => SetTriangles(PolygonMesh.Empty, Matrix3x2.Identity);
    public void SetGeometry(ImmutableArray<Vector2> ring) => SetTriangles(PolygonMesh.FromRing(ring.AsSpan()), Matrix3x2.Identity);
    private (PolygonMesh Mesh, Matrix3x2 Transform, FillContourMesh? Contour) _prepared;
    Piece<FillPatch> IInstanceSource<FillPatch>.Capture(int style, bool measure, SceneFields? fields)
    {
        var (mesh, transform) = fields == null ? (_mesh, _transform) : Geometry.Read(fields);
        var origin = transform.Translation;
        transform.Translation = default;
        if (Material == null) mesh = PolygonMesh.Empty;
        if (_prepared.Contour == null || mesh != _prepared.Mesh || transform != _prepared.Transform)
            _prepared = (mesh, transform, new(mesh, transform));
        var instances = new PolygonInstances(_prepared.Contour, origin, Material?.ResolveColor(ShapeColor) ?? default, Material == FillMaterial.Hint ? 1u : 0u, Material?.Shared == null ? 0 : (uint)style);
        var bounds = _prepared.Contour.Bounds;
        return new(default, measure ? new PaintBounds(bounds.Min + origin, bounds.Max + origin) : PaintBounds.Empty, instances);
    }
    private readonly record struct PolygonInstances(FillContourMesh Mesh, Vector2 Origin, Vector4 Color, uint Hint, uint MaterialIndex) : IInstanceWriter<FillPatch>
    {
        public int Count => Mesh.Patches.Length;
        public void Write(Span<FillPatch> target)
        {
            for (int i = 0; i < Count; i++)
            {
                var p = Mesh.Patches[i];
                target[i] = new(p.A+Origin,p.B+Origin,p.C+Origin,Color,Hint | p.Flags,p.JoinA,p.JoinB,p.JoinC,MaterialIndex);
            }
        }
    }
    internal void BindTriangles(Observable<PolygonMesh> source) =>
        source.Subscribe(mesh => SetTriangles(mesh.Vertices, mesh.Indices)).AddTo(Bindings);
    internal void BindAppearance(Entity shape, ReadOnlyReactiveProperty<Entity> brush)
    {
        BindColor(shape);
        brush.Subscribe(b => Material = FillMaterial.From(b)).AddTo(Bindings);
    }
}
