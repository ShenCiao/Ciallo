using Ciallo.Geometry;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class ResizeDocumentHover : Interaction
{
    [StateAccess] internal ResizeDocumentTool Tool = null!;
    internal Grip Grip { get; private set; }
    private CompositeDisposable _lifetime = null!;
    private static readonly HitSource Frame = new(100, "document.resize");
    internal Grip PressGrip { get; private set; }
    internal bool CanBegin(ToolCursor cursor) => (PressGrip = Pick(cursor)) != Grip.None;
    private Grip Pick(ToolCursor cursor) => Picking.First(HitQuery.At(cursor.Position).From(Frame))?.Target is Grip grip ? grip : Grip.None;
    public override void Start(ToolCursor cursor)
    {
        var bounds = ResizeDocumentTool.Saved.Value;
        var box = ResizeDocumentTool.Box(bounds);
        _lifetime = new();
        box.Draw(new SelectionGuides(Scene).AddTo(_lifetime), rotate: false);
        RegisterHitSource(Frame, HitChannel.Controls, test =>
        {
            box.SubmitHandles(test, rotate: false);
            if (!test.Done) test.Box(Grip.Move, bounds);
        }).AddTo(_lifetime);
        Tool.Display(bounds);
        Tool.RefreshEditing();
        SetGrip(InteractionManager.HasCursor ? Pick(cursor) : Grip.None);
    }
    private void SetGrip(Grip value) { if (Grip != value) { Grip = value; RefreshPointerShape(); } }
    public override void Moving(ToolCursor cursor) => SetGrip(Pick(cursor));
    public override void RefreshCursor(CursorRefresh reason) => SetGrip(InteractionManager.HasCursor ? Pick(LatestCursor) : Grip.None);
    public override void PointerLeft() => SetGrip(Grip.None);
    public override Action? End(ToolCursor cursor) { _lifetime.Dispose(); return null; }
}
