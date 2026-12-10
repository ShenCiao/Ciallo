using Ciallo.Rendering;
using Ciallo.Geometry;
using System.Numerics;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class FilledPolygonPrefab(Entity brush = default, Vector4? color = null) : ShapePrefab(color)
{
    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var geometry = new FilledPolygonGeometry(target.Get<SampledPolyline>());
        target.Add(geometry);
        var view = new PolygonFillView();
        view.BindAppearance(target, target.Get<FilledPolygonSetting>().BrushE);
        view.BindTriangles(geometry.Mesh);
        CanvasViews.Attach(target, view);
    }

    protected override void AddShapeSetting(Entity target, Entity copyEntity, Func<Entity, Entity>? remapReference)
    {
        var value = copyEntity.IsNull ? brush : RemapBrush(copyEntity.Get<FilledPolygonSetting>().BrushE.Value, remapReference);
        target.Add(new FilledPolygonSetting { BrushE = { Value = value } });
    }
}
