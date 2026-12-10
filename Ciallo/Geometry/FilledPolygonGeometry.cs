using Ciallo.Data;
using Frent.Components;
using R3;

namespace Ciallo.Geometry;

// The ring owns one derived triangulation, shared by picking, painting and export.
internal sealed class FilledPolygonGeometry(SampledPolyline samples) : IDestroyable
{
    public ReadOnlyReactiveProperty<PolygonMesh> Mesh { get; } = samples.Positions
        .Select(points => PolygonMesh.FromRing(points.AsSpan())).ToReadOnlyReactiveProperty();
    public void Destroy() => Mesh.Dispose();
}
