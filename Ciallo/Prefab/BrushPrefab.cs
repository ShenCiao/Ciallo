using Avalonia;
using Ciallo.Data;
using Ciallo.Rendering;
using Frent;
using ObservableCollections;

namespace Ciallo.Prefab;

public abstract class BrushPrefab : EntityPrefab
{
    private protected static void AttachSample(Entity target, PixelSize frame, params CanvasItemView[] views)
    {
        var scene = new CanvasScene().AddTo(target);
        foreach (var view in views) scene.Add(view.AddTo(target));
        target.Add(new BrushPreview(scene, frame));
    }

    protected abstract ObservableList<Entity> Brushes(BrushManager manager);

    public sealed override void EnterDocument(Entity target, Entity document)
    {
        base.EnterDocument(target, document);
        Brushes(document.Get<BrushManager>()).Add(target);
    }

    public sealed override void LeaveDocument(Entity target, Entity document)
    {
        Brushes(document.Get<BrushManager>()).Remove(target);
        base.LeaveDocument(target, document);
    }
}
