using Ciallo.Rendering;
using System.Numerics;
using Ciallo.Geometry;
using R3;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class VectorFillMarkerPrefab(Entity brush = default, Vector4? color = null) : ShapePrefab(color)
{
    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var fill = new PolygonFillView();
        fill.BindAppearance(target, target.Get<VectorFillMarkerSetting>().BrushE);
        var seeds = target.Get<SampledPolyline>().Positions;
        fill.BindTriangles(target.Node().Parent.Select(layer => layer.IsNull
            ? Observable.Return(PolygonMesh.Empty)
            : LayerStrokeTopology.For(layer).CombineLatest(seeds, (map, points) => (map, points))
                .Where(pair => pair.points.IsEmpty || pair.map != null)
                .Select(pair => !pair.points.IsEmpty && pair.map!.Locate(pair.points[0]) is { IsExterior: false } face
                    ? face.Mesh : PolygonMesh.Empty)
                .Prepend(PolygonMesh.Empty)).Switch());
        CanvasViews.Attach(target, fill);

        var overlay = new VectorFillMarkerView();
        overlay.Bind(target);
        target.Add(overlay);
    }

    protected override void AddShapeSetting(Entity target, Entity copyEntity, Func<Entity, Entity>? remapReference)
    {
        var value = copyEntity.IsNull ? brush : RemapBrush(copyEntity.Get<VectorFillMarkerSetting>().BrushE.Value, remapReference);
        target.Add(new VectorFillMarkerSetting { BrushE = { Value = value } });
    }
}
