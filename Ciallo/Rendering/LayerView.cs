using System.Numerics;
using Ciallo.Data;
using Frent;
using R3;
using ObservableCollections;

namespace Ciallo.Rendering;

// Formal child order always comes from LayerTreeNode. These are the projection and compositing inputs.
internal class LayerView : CanvasItemView
{
    public bool Visible { get; private set; } = true;
    public float Opacity { get; private set; } = 1;
    public LayerBlendMode BlendMode { get; private set; }
    public bool ClippingMask { get; private set; }
    internal bool Enabled { get; private set; } = true;
    internal bool Invert { get; private set; }
    internal void BindCoverage(LayerMaskSetting coverage)
    {
        coverage.Enabled.Subscribe(v => { Enabled = v; Change(RenderChange.Composition); }).AddTo(Bindings);
        coverage.Invert.Subscribe(v => { Invert = v; Change(RenderChange.Composition); }).AddTo(Bindings);
    }
    internal void BindLayer(CommonLayerSetting layer)
    {
        layer.IsVisible.Subscribe(v => { Visible = v; Change(RenderChange.Composition); }).AddTo(Bindings);
        layer.Opacity.Subscribe(v => { Opacity = v; Change(RenderChange.Composition); }).AddTo(Bindings);
        layer.BlendMode.Subscribe(v => { BlendMode = v; Change(RenderChange.Composition); }).AddTo(Bindings);
        layer.ClippingMask.Subscribe(v => { ClippingMask = v; Change(RenderChange.Composition); }).AddTo(Bindings);
    }
}

internal sealed class CelFolderView : LayerView
{
    private readonly Entity _folder;
    public CelFolderView(Entity folder)
    {
        _folder = folder;
        folder.Get<FolderLayerSetting>().Exposures!.ObserveChanged().Subscribe(_ => Change(RenderChange.Composition)).AddTo(Bindings);
    }
    internal IEnumerable<int> ExposureKeys => _folder.Get<FolderLayerSetting>().Exposures!.Select(pair => pair.Key);
    public IEnumerable<LayerInstance> LayersAt(int frame, OnionSkin? onion = null)
    {
        var cel = VisibleCel(frame);
        if (onion?.Track == _folder)
        {
            // A held/reused cel is a single layer even if several exposure offsets refer to it.
            var ghosts = new Dictionary<Entity, LayerAppearance>();
            foreach (int offset in onion.Offsets.Order())
            {
                var ghost = AdjacentCel(frame, offset);
                if (!ghost.IsNull && ghost != cel) ghosts[ghost] = offset < 0 ? onion.Past : onion.Future;
            }
            foreach (var (ghost, appearance) in ghosts.OrderBy(p => p.Value == onion.Future)) yield return new(ghost, appearance);
        }
        if (!cel.IsNull) yield return new(cel);
    }
    public Entity AdjacentCel(int frame, int delta)
    {
        var exposures = _folder.Get<FolderLayerSetting>().Exposures!;
        int index = exposures.FloorIndex(frame);
        long neighbor = (long)index + delta;
        if (index < 0 || neighbor < 0 || neighbor >= exposures.Count) return Entity.Null;
        var cel = exposures.GetValueAtIndex((int)neighbor);
        return cel == _folder ? Entity.Null : cel;
    }
    public Entity VisibleCel(int frame)
    {
        var cel = _folder.Exposed(frame);
        return cel == _folder ? Entity.Null : cel;
    }
}

internal sealed class ImageLayerView : LayerView, IImagePrimitives
{
    private ImageTexture? _texture;
    private Matrix3x2 _transform = Matrix3x2.Identity;
    public ImageTexture? Texture { get => _texture; set => Set(ref _texture, value, RenderChange.Parameters); }
    public ViewField<Matrix3x2> Transform => field ??= new(this, () => _transform);
    int IImagePrimitives.ImageCount => 1;
    ImagePrimitive IImagePrimitives.ReadImage(int slot) => Image(_transform);
    ImagePrimitive IImagePrimitives.ReadImage(int slot, SceneFields? fields) => Image(fields == null ? _transform : Transform.Read(fields));
    private ImagePrimitive Image(Matrix3x2 transform) => Texture is { } t ? new(t,
        new(transform.Translation, new Vector2(transform.M11, transform.M12) * t.Width,
            new Vector2(transform.M21, transform.M22) * t.Height, 0, 0, Vector4.One)) : default;
    internal void BindImage(ImageLayerSetting image)
    {
        image.Texture.Subscribe(t => Texture = t).AddTo(Bindings);
        image.ImageTransform.Subscribe(t => Set(ref _transform, t, RenderChange.Geometry)).AddTo(Bindings);
    }
}

internal static class CanvasViews
{
    internal readonly record struct Drawable(CanvasItemView View);

    // The document owns the order; there is no second scene tree to keep in sync.
    internal static IEnumerable<(Entity Id, CanvasItemView View)> ChildrenOf(Entity parent)
    {
        foreach (var child in parent.Node().Children) yield return (child, child.Get<Drawable>().View);
    }

    internal static void Attach<T>(Entity entity, T view) where T : CanvasItemView
    {
        entity.Add(view);
        entity.Add(new Drawable(view));
    }

}
