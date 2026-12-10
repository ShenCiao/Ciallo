using Ciallo.Geometry;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class VectorFillLayerPrefab() : LayerPrefab("VectorFillLayer")
{
    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        base.CreateRuntime(target, document);
        target.Add(new LayerStrokeTopology(target));
    }

    protected override void AddLayerSetting(Entity target, Entity copyEntity) => target.Add(new VectorFillLayerSetting());

    /// <summary>Populate the new fill layer's reference set after all referenced shape layers are ready.</summary>
    public static void CopyReferenceLayers(Entity target, Entity copyEntity, Func<Entity, Entity> remapReference)
    {
        var references = target.Get<VectorFillLayerSetting>().ReferenceLayers;
        references.AddRange(copyEntity.Get<VectorFillLayerSetting>().ReferenceLayers.Select(remapReference));
    }
}
