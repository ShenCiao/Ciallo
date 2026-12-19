using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;

namespace Ciallo.Prefab;

internal sealed class LayerMaskPrefab : EntityPrefab
{
    public override void CreateData(Entity target, Entity copyEntity = default, Func<Entity, Entity>? remapReference = null)
    {
        var mask = new LayerMaskSetting();
        if (!copyEntity.IsNull)
        {
            var source = copyEntity.Get<LayerMaskSetting>();
            mask.Enabled.Value = source.Enabled.Value;
            mask.Invert.Value = source.Invert.Value;
        }
        target.Add(mask);
        target.Add(new ShapeLayerSetting());
        target.Add(new LayerTreeNode());
    }

    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var mask = target.Get<LayerMaskSetting>();
        mask.BindChildren(target, document.Get<DocumentSetting>());
        var view = new LayerView();
        view.BindCoverage(mask);
        CanvasViews.Attach(target, view);
        target.Add(new LayerStrokeTopology(target));
    }
}
