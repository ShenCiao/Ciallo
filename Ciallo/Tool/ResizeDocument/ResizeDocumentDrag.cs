using System.Numerics;
using Avalonia.Input;
using Ciallo.Geometry;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class ResizeDocumentDrag : CapturingInteraction
{
    [StateAccess] internal ResizeDocumentTool Tool = null!;
    internal Grip Grip { get; private set; }
    private Bounds2D _initial;
    private Vector2 _press;
    private SelectionGuides _guide = null!;
    private CompositeDisposable _lifetime = null!;
    public override void BeforeSourceExit(Interaction source, InteractionExit exit) => Grip = ((ResizeDocumentHover)source).PressGrip;
    public override void Start(ToolCursor cursor)
    {
        _initial = ResizeDocumentTool.Saved.Value;
        _press = cursor.Position;
        _lifetime = new();
        _guide = new SelectionGuides(Scene).AddTo(_lifetime);
        ResizeDocumentTool.Saved.Skip(1).Subscribe(_ => InteractionManager.Cancel("BoundsChanged")).AddTo(_lifetime);
        Tool.RefreshEditing();
        Preview(cursor);
    }
    public override void Moving(ToolCursor cursor) => Preview(cursor);
    public override void RefreshCursor(CursorRefresh reason) => Preview(LatestCursor);
    private void Preview(ToolCursor cursor)
    {
        var delta = cursor.Position - _press;
        var bounds = _initial;
        if (Grip == Grip.Move) bounds = new(_initial.Min + delta, _initial.Max + delta);
        else if (delta * Grip.Direction() != Vector2.Zero)
        {
            var sign = Grip.Direction();
            bool centered = cursor.Modifiers.HasFlag(KeyModifiers.Alt);
            bool uniform = Tool.LockRatio.Value || cursor.Modifiers.HasFlag(KeyModifiers.Shift);
            var wanted = _initial.Size + delta * sign * (centered ? 2 : 1);
            var relative = wanted / _initial.Size;
            bool useWidth = sign.Y == 0 || sign.X != 0 && MathF.Abs(relative.X - 1) >= MathF.Abs(relative.Y - 1);
            var size = ResizeDocumentTool.FitSize(_initial.Size, wanted, uniform, useWidth);
            if (!uniform && sign.X == 0) size.X = _initial.Size.X;
            if (!uniform && sign.Y == 0) size.Y = _initial.Size.Y;
            bounds = ResizeDocumentTool.Resize(_initial, size, centered ? new(.5f) : (Vector2.One - sign) / 2);
        }
        ResizeDocumentTool.Paper = bounds;
        Tool.Display(bounds);
        ResizeDocumentTool.Box(bounds).Draw(_guide, rotate: false);
    }
    public override Action? End(ToolCursor cursor)
    {
        var bounds = ResizeDocumentTool.Paper;
        _lifetime.Dispose();
        return () => ResizeDocumentTool.Commit(bounds);
    }
    public override Action? Cancel()
    {
        _lifetime.Dispose();
        ResizeDocumentTool.Paper = ResizeDocumentTool.Saved.Value;
        return null;
    }
}
