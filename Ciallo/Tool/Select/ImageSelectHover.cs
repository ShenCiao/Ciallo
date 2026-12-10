using Ciallo.Geometry;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class ImageSelectHover : Interaction
{
    [StateAccess]
    internal ImageLayerSelectTool Tool = null!;
    private SelectionGuides _frame = null!;
    private CompositeDisposable _lifetime = null!;
    internal Grip Grip { get; private set; }

    private static readonly HitSource ImageBody = new(0, "document.image");
    private PickShape? _interior;
    internal SelectionBox Box { get; private set; }
    internal Grip PressGrip { get; private set; }
    private SelectionBox ReadBox() =>
        Tool.Image.Texture.Value is { } texture
            ? new(new(texture.Width, texture.Height), Tool.Image.ImageTransform.Value, EdgeHandles: true)
            : default;
    private Grip Hit(ToolCursor cursor)
    {
        var hit = Picking.First(HitQuery.At(cursor.Position));
        if (hit is not { } h) return Grip.None;
        return h.Source == ImageBody ? Grip.Move : h.Source == SelectionBox.Handles ? (Grip)h.Target : Grip.None;
    }
    internal bool CanBegin(ToolCursor cursor) => (PressGrip = Hit(cursor)) != Grip.None;

    public override void Start(ToolCursor cursor)
    {
        _lifetime = new();
        _frame = new SelectionGuides(Scene).AddTo(_lifetime);
        RegisterHitSource(SelectionBox.Handles, HitChannel.Controls, test => Box.SubmitHandles(test)).AddTo(_lifetime);
        RegisterHitSource(ImageBody, HitChannel.Document, test =>
        {
            if (_interior != null) test.Shape(PrimaryLayer, _interior);
        }).AddTo(_lifetime);
        Box = ReadBox();
        _interior = Box.Size == default ? null : Box.Interior();
        Box.Draw(_frame);
        SetGrip(InteractionManager.HasCursor ? Hit(cursor) : Grip.None);
    }

    private void SetGrip(Grip grip)
    {
        if (Grip == grip) return;
        Grip = grip;
        RefreshPointerShape();
    }

    public override void Moving(ToolCursor cursor) => SetGrip(Hit(cursor));
    public override void RefreshCursor(CursorRefresh reason)
    {
        if (reason == CursorRefresh.ViewportChanged) SetGrip(InteractionManager.HasCursor ? Hit(LatestCursor) : Grip.None);
    }
    public override void PointerLeft() => SetGrip(Grip.None);

    public override Action? End(ToolCursor cursor)
    {
        _lifetime.Dispose();
        _frame = null!;
        _interior = null;
        SetGrip(Grip.None);
        return null;
    }
}
