using Avalonia.Input;
using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using Ciallo.Rendering;

namespace Ciallo.Tool;

internal enum Grip
{
    None,
    Move,
    Rotate,
    Corner0,
    Corner1,
    Corner2,
    Corner3,
    Left,
    Bottom,
    Right,
    Top,
}

internal static class GripGeometry
{
    internal static Vector2 Direction(this Grip grip) => grip switch
    {
        Grip.Corner0 => new(-1, -1),
        Grip.Corner1 => new(-1, 1),
        Grip.Corner2 => new(1, 1),
        Grip.Corner3 => new(1, -1),
        Grip.Left => -Vector2.UnitX,
        Grip.Bottom => Vector2.UnitY,
        Grip.Right => Vector2.UnitX,
        Grip.Top => -Vector2.UnitY,
        _ => throw new ArgumentOutOfRangeException(nameof(grip)),
    };

    internal static StandardCursorType Pointer(this Grip grip, Matrix3x2 transform)
    {
        if (grip == Grip.None) return StandardCursorType.Arrow;
        if (grip == Grip.Move) return StandardCursorType.SizeAll;
        if (grip == Grip.Rotate) return StandardCursorType.Hand;
        var direction = Vector2.TransformNormal(grip.Direction(), transform);
        var (right, down) = ToolRouting.CurrentCanvas!.Camera.Basis;
        var angle = MathF.Atan2(Vector2.Dot(direction, down), Vector2.Dot(direction, right));
        return ((int)MathF.Round(angle / (MathF.PI / 4)) & 3) switch
        {
            0 => StandardCursorType.SizeWestEast,
            1 => StandardCursorType.TopLeftCorner,
            2 => StandardCursorType.SizeNorthSouth,
            _ => StandardCursorType.TopRightCorner,
        };
    }
}

// Row-vector convention: local box -> document. Picking and drawing share the same handle positions.
internal readonly record struct SelectionBox(Vector2 Size, Matrix3x2 Transform, bool EdgeHandles = false)
{
    public Vector2 Center => Transform.Translation;
    private int ResizeHandleCount => EdgeHandles ? 8 : 4;
    private Vector2 Handle(Grip grip) => Vector2.Transform(grip.Direction() * Size * .5f, Transform);

    private Vector2 RotationPoint()
    {
        var mid = Handle(Grip.Top);
        var side = mid - Center;
        return side == Vector2.Zero ? mid : mid + Vector2.Normalize(side) * (4 * AppPreference.StrokeDotRadius);
    }

    internal static readonly HitSource Handles = new(100, "selection.box");

    public void SubmitHandles(HitTest test, bool rotate = true)
    {
        if (Size == default) return;
        float halfSizePixels = 100f / 6;
        if (EdgeHandles)
        {
            // Leave room between adjacent handles and for grabbing the interior when zoomed out.
            var spacing = MathF.Min(Vector2.Distance(Center, Handle(Grip.Right)), Vector2.Distance(Center, Handle(Grip.Top)));
            if (rotate && AppPreference.StrokeDotRadius > 0) spacing = MathF.Min(spacing, 4 * AppPreference.StrokeDotRadius);
            halfSizePixels = MathF.Min(halfSizePixels, spacing * test.Zoom / 3);
        }
        for (int i = 0; i < ResizeHandleCount && !test.Done; i++)
        {
            var grip = Grip.Corner0 + i;
            test.ScreenBox(grip, Handle(grip), halfSizePixels);
        }
        if (rotate && !test.Done) test.ScreenBox(Grip.Rotate, RotationPoint(), halfSizePixels);
    }

    public PickShape Interior() => PickShape.Rectangle(new(-Size / 2, Size / 2), Transform);

    public void Draw(SelectionGuides guide, bool rotate = true)
    {
        if (Size == default)
        {
            guide.Clear();
            return;
        }
        Span<Vector2> handles = stackalloc Vector2[ResizeHandleCount + (rotate ? 1 : 0)];
        for (int i = 0; i < ResizeHandleCount; i++) handles[i] = Handle(Grip.Corner0 + i);
        var top = Handle(Grip.Top);
        if (rotate) handles[^1] = RotationPoint();
        ImmutableArray<Vector2> outline = rotate
            ? [handles[^1], top, handles[0], handles[1], handles[2], handles[3], top]
            : [handles[0], handles[1], handles[2], handles[3], handles[0]];
        guide.SetGuide(outline, handles, AppPreference.StrokeWireframeRadius, 2 * AppPreference.StrokeDotRadius);
    }

    public Matrix3x2 Delta(Grip grip, Vector2 start, ToolCursor cursor, bool allowFlip = true)
    {
        var delta = cursor.Position - start;
        if (delta == default)
            return Matrix3x2.Identity;
        if (grip == Grip.Move)
            return Matrix3x2.CreateTranslation(delta);
        if (grip == Grip.Rotate)
            return Matrix3x2.CreateRotation(
                (cursor.Position - Center).Angle() - (start - Center).Angle(),
                Center
            );
        var direction = grip.Direction();
        var handle = direction * Size * .5f;
        var pivot = cursor.Modifiers.HasFlag(KeyModifiers.Alt) ? Vector2.Zero : -handle;
        var span = handle - pivot;
        Matrix3x2.Invert(Transform, out var toLocal);
        // Use displacement, not absolute position, so grabbing off-centre never snaps the handle.
        var offset = Vector2.TransformNormal(delta, toLocal);
        var scale = new Vector2(span.X == 0 ? 1 : 1 + offset.X / span.X, span.Y == 0 ? 1 : 1 + offset.Y / span.Y);
        if (!allowFlip) scale = Vector2.Max(grip >= Grip.Left ? scale : Vector2.Abs(scale), new(1e-6f));
        if (cursor.Modifiers.HasFlag(KeyModifiers.Shift))
        {
            float factor = direction.X == 0 ? MathF.Abs(scale.Y) : direction.Y == 0 ? MathF.Abs(scale.X)
                : MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y));
            scale = new(MathF.CopySign(factor, scale.X), MathF.CopySign(factor, scale.Y));
        }
        if (scale == Vector2.One) return Matrix3x2.Identity;
        return toLocal * Matrix3x2.CreateScale(scale, pivot) * Transform;
    }
}
