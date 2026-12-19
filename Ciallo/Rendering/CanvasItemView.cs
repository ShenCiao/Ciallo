using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using Frent.Components;
using R3;

namespace Ciallo.Rendering;

[Flags]
internal enum RenderChange
{
    None = 0,
    Geometry = 1,
    Parameters = 2,
    Composition = 4,
    Structure = 8
}

internal abstract class RenderResource : IDestroyable, IDisposable
{
    internal event Action<RenderResource, RenderChange>? Changed;
    protected readonly CompositeDisposable Bindings = new();
    internal long Revision { get; private set; }
    protected void Change(RenderChange change = RenderChange.Structure) { ++Revision; Changed?.Invoke(this, change); }
    protected void Set<T>(ref T field, T value, RenderChange change = RenderChange.Structure)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Change(change);
    }
    protected void Watch<T>(ReadOnlyReactiveProperty<T> property, RenderChange change = RenderChange.Structure) => property.Skip(1).Subscribe(_ => Change(change)).AddTo(Bindings);
    public virtual void Dispose() { Bindings.Dispose(); Changed = null; }
    void IDestroyable.Destroy() => Dispose();
}

internal abstract class CanvasItemView : RenderResource
{
    private Vector4 _color = new(0, 0, 0, 1);
    public virtual Vector4 ShapeColor { get => _color; set => Set(ref _color, value, RenderChange.Parameters); }
    protected void BindColor(Entity shape) => shape.Get<ShapeSetting>().Color.Subscribe(c => ShapeColor = c).AddTo(Bindings);
}

// Slots keep their identity when an image is moved, hidden, or its texture is replaced.
internal interface IImagePrimitives
{
    int ImageCount { get; }
    ImagePrimitive ReadImage(int slot);
    ImagePrimitive ReadImage(int slot, SceneFields? fields) => ReadImage(slot);
}

internal readonly record struct ImagePrimitive(ImageTexture? Texture, ImageDraw Draw)
{
    internal PaintBounds Bounds => Texture == null ? PaintBounds.Empty : Draw.Bounds;
    internal static readonly ImageTexture White = new(1, 1, [255, 255, 255, 255]);
}
