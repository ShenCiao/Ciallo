using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

// Move the seed and resolve its fill together, only in the editing scene.
internal sealed class MarkerPreview
{
    private readonly SceneValue<ImmutableArray<Vector2>> _seeds;
    private readonly SceneValue<(PolygonMesh Mesh, Matrix3x2 Transform)> _fill;
    private readonly ReadOnlyReactiveProperty<StrokeArrangement?> _topology;

    public MarkerPreview(Entity marker, CanvasScene scene, CompositeDisposable lifetime)
    {
        _seeds = marker.Get<VectorFillMarkerView>().Positions.In(scene).AddTo(lifetime);
        _fill = marker.Get<PolygonFillView>().Geometry.In(scene).AddTo(lifetime);
        _topology = LayerStrokeTopology.For(marker.ParentLayer());
        _topology.Skip(1).Subscribe(Locate).AddTo(lifetime);
    }

    public void Move(ImmutableArray<Vector2> positions)
    {
        _seeds.Value = positions;
        Locate(_topology.CurrentValue);
    }

    private void Locate(StrokeArrangement? topology)
    {
        var face = _seeds.Value.IsEmpty ? null : topology?.Locate(_seeds.Value[0]);
        _fill.Value = (face is { IsExterior: false } hit ? hit.Mesh : PolygonMesh.Empty, Matrix3x2.Identity);
    }
}
