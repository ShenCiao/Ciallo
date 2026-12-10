using Ciallo.Geometry;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class ShapeLayerPrefab() : LayerPrefab("PaintLayer")
{
    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        base.CreateRuntime(target, document);
        target.Add(new LayerStrokeTopology(target));
    }

    protected override void AddLayerSetting(Entity target, Entity copyEntity) => target.Add(new ShapeLayerSetting());
}
