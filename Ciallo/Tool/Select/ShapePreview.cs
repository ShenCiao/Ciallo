using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

// Edit fields of the resident drawables in this scene; the sampled document data changes only on commit.
internal sealed class ShapePreview
{
    public Entity Owner { get; }
    public ImmutableArray<Vector2> Original { get; }
    private ImmutableArray<Vector2> _positions;
    private Matrix3x2 _affine;
    // Affine drags keep their original geometry. Document samples are needed only on commit.
    public ImmutableArray<Vector2> Positions => _positions.IsDefault
        ? _positions = [.. Original.Select(p => Vector2.Transform(p, _affine))] : _positions;
    private readonly SceneValue<StrokeSamples>? _stroke;
    private readonly SceneValue<(PolygonMesh Mesh, Matrix3x2 Transform)>? _fill;
    private readonly PolygonMesh _originalMesh;
    private readonly MarkerPreview? _marker;
    private readonly float[]? _ts;
    private readonly Vector2[]? _closest;

    public ShapePreview(
        Entity owner,
        BezierPoint[]? curve,
        CanvasScene scene,
        CompositeDisposable lifetime
    )
    {
        Owner = owner;
        _positions = Original = owner.Get<SampledPolyline>().Positions.Value;
        if (curve != null)
            (_closest, _ts) = curve.GetClosestPoint(Original);
        if (owner.Has<StrokeSetting>())
            _stroke = owner.Get<StrokeView>().Geometry.In(scene).AddTo(lifetime);
        else if (owner.Has<VectorFillMarkerSetting>())
            _marker = new(owner, scene, lifetime);
        else
        {
            var fill = owner.Get<PolygonFillView>();
            _originalMesh = fill.Mesh;
            _fill = fill.Geometry.In(scene).AddTo(lifetime);
        }
        Transform(Matrix3x2.Identity);
    }

    public void Transform(Matrix3x2 m)
    {
        _affine = m; _positions = m.IsIdentity ? Original : default;
        if (_stroke != null) _stroke.Value = _stroke.Value with { Positions = Original.AsMemory(), Transform = m.IsIdentity ? null : m };
        else if (_marker != null) Draw(Positions); // A seed must locate its new face.
        else _fill!.Value = (_originalMesh, m);
    }

    public void Deform(BezierPoint[] curve) =>
        Draw([.. Original.Select((p, i) => p + (curve.Sample(_ts![i]) - _closest![i]))]);

    private void Draw(ImmutableArray<Vector2> positions)
    {
        _positions = positions;
        if (_stroke != null)
            _stroke.Value = _stroke.Value with { Positions = positions.AsMemory(), Transform = null };
        else if (_marker != null) _marker.Move(positions);
        else
            _fill!.Value = (PolygonMesh.FromRing(positions.AsSpan()), Matrix3x2.Identity);
    }
}
