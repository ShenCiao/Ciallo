using Ciallo.Rendering;
using Ciallo.Data;
using Ciallo.Localization;
using Ciallo.GuiControl;
using Frent;

namespace Ciallo.Prefab;

public abstract class LayerPrefab(string defaultNameKey) : EntityPrefab
{
    public sealed override void CreateData(Entity target, Entity copyEntity = default, Func<Entity, Entity>? remapReference = null)
    {
        var common = copyEntity.IsNull
            ? new CommonLayerSetting { Name = { Value = Localizer.Current[defaultNameKey] } }
            : copyEntity.Get<CommonLayerSetting>().CopySettings();
        AddLayerSetting(target, copyEntity);
        target.Add(new LayerTreeNode());
        target.Add(common);
    }

    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        target.Get<CommonLayerSetting>().BindMask(target, document.Get<DocumentSetting>());
        target.Add(new LayerPresentation());
        LayerView view = CreateView(target);
        view.BindLayer(target.Get<CommonLayerSetting>());
        CanvasViews.Attach(target, view);
    }

    private protected virtual LayerView CreateView(Entity target) => new();

    protected abstract void AddLayerSetting(Entity target, Entity copyEntity);
}
