using Ciallo.Rendering;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class ImageLayerPrefab(ImageTexture? image = null) : LayerPrefab("Image")
{
    private protected override LayerView CreateView(Entity target)
    {
        var view = new ImageLayerView();
        view.BindImage(target.Get<ImageLayerSetting>());
        return view;
    }

    protected override void AddLayerSetting(Entity target, Entity copyEntity)
    {
        if (copyEntity.IsNull)
        {
            target.Add(new ImageLayerSetting { Texture = { Value = image } });
            return;
        }

        var source = copyEntity.Get<ImageLayerSetting>();
        target.Add(new ImageLayerSetting
        {
            Texture = { Value = source.Texture.Value },
            ImageTransform = { Value = source.ImageTransform.Value }
        });
    }
}
