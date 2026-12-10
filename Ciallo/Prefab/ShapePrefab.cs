using System.Numerics;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public abstract class ShapePrefab(Vector4? color) : EntityPrefab
{
    protected internal abstract override void CreateRuntime(Entity target, Entity document);

    public sealed override void CreateData(Entity target, Entity copyEntity = default, Func<Entity, Entity>? remapReference = null)
    {
        var shape = new ShapeSetting();
        if (!copyEntity.IsNull) shape.Color.Value = copyEntity.Get<ShapeSetting>().Color.Value;
        else if (color is { } initial) shape.Color.Value = initial;
        var samples = copyEntity.IsNull ? new SampledPolyline() : copyEntity.Get<SampledPolyline>().CopySamples();

        AddShapeSetting(target, copyEntity, remapReference);
        target.Add(new LayerTreeNode());
        target.Add(shape);
        target.Add(samples);
    }

    protected abstract void AddShapeSetting(Entity target, Entity copyEntity, Func<Entity, Entity>? remapReference);

    protected static Entity RemapBrush(Entity source, Func<Entity, Entity>? remapReference) =>
        source.IsNull || remapReference is null ? source : remapReference(source);
}
