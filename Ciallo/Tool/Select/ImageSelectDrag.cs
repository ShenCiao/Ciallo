using System.Numerics;
using Ciallo.Command;
using Ciallo.Rendering;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class ImageSelectDrag : CapturingInteraction
{
    [StateAccess]
    internal ImageLayerSelectTool Tool = null!;
    private SelectionBox _box;
    internal Grip Grip { get; private set; }
    private Vector2 _start;
    private SceneValue<Matrix3x2> _transform = null!;
    private CompositeDisposable _lifetime = null!;

    public override void BeforeSourceExit(Interaction source, InteractionExit exit)
    {
        var hover = (ImageSelectHover)source;
        _box = hover.Box;
        Grip = hover.PressGrip;
    }

    public override void Start(ToolCursor cursor)
    {
        _start = cursor.Position;
        _lifetime = new();
        var image = (ImageLayerView)PrimaryLayer.Get<LayerView>();
        _transform = image.Transform.In(Scene).AddTo(_lifetime);
        Tool.Image.ImageTransform.Skip(1).Subscribe(_ => InteractionManager.Cancel("ImageTransformChanged")).AddTo(_lifetime);
        Tool.Image.Texture.Skip(1).Subscribe(_ => InteractionManager.Cancel("ImageTextureChanged")).AddTo(_lifetime);
    }

    public override void Moving(ToolCursor cursor) => Preview(cursor);
    public override void RefreshCursor(CursorRefresh reason) => Preview(LatestCursor);
    private void Preview(ToolCursor cursor) =>
        _transform.Value = _box.Transform * _box.Delta(Grip, _start, cursor, false);

    public override Action? End(ToolCursor cursor)
    {
        var transform = _transform.Value;
        var image = Tool.Image;
        _lifetime.Dispose();
        _transform = null!;
        return transform == _box.Transform ? null : () =>
            CommandBuffer.Begin(Document, "Transform image").Set(image.ImageTransform, transform).Commit();
    }

    public override Action? Cancel()
    {
        _lifetime.Dispose();
        _transform = null!;
        return null;
    }
}
