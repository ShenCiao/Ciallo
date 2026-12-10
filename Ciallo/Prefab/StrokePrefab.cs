using Ciallo.Rendering;
using System.Numerics;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class StrokePrefab(Entity brush = default, Vector4? color = null) : ShapePrefab(color)
{
    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        var view = new StrokeView();
        view.Bind(target);
        CanvasViews.Attach(target, view);
    }

    protected override void AddShapeSetting(Entity target, Entity copyEntity, Func<Entity, Entity>? remapReference)
    {
        var value = copyEntity.IsNull ? brush : RemapBrush(copyEntity.Get<StrokeSetting>().Brush.Value, remapReference);
        target.Add(new StrokeSetting { Brush = { Value = value } });
    }
}
