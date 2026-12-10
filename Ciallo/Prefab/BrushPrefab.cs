using Ciallo.Data;
using Frent;
using Ciallo.Rendering;
using Frent.Components;
using R3;
using Avalonia;
using ObservableCollections;

namespace Ciallo.Prefab;

public abstract partial class BrushPrefab : EntityPrefab
{
    internal static readonly PixelSize SampleSize = new(256,96);
    private sealed partial class SampleAssets(CompositeDisposable lifetime) : IDestroyable
    {
        public void Destroy() => lifetime.Dispose();
    }
    private protected static void AttachSample(Entity target, CompositeDisposable lifetime, params CanvasItemView[] views)
    {
        var scene = new CanvasScene().AddTo(lifetime);
        foreach (var view in views) scene.Add(view.AddTo(lifetime));
        var thumbnail = new CanvasViewport(scene) { Purpose = "BrushThumbnail", Size = SampleSize };
        thumbnail.Render();
        scene.Changed += () => thumbnail.Render();
        target.Add(new SampleAssets(lifetime));
        target.Add(thumbnail);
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
