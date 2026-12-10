using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Ciallo.GuiControl;

// Re-evaluate a stationary pointer when timeline geometry changes under it.
internal sealed class TimelineCursor
{
    internal static readonly Cursor Hand = new(StandardCursorType.Hand);
    internal static readonly Cursor Resize = new(StandardCursorType.SizeWestEast);

    private readonly Control _owner;
    private readonly Func<Point, Cursor> _hit;
    private Point? _position;

    internal TimelineCursor(Control owner, Func<Point, Cursor> hit)
    {
        _owner = owner;
        _hit = hit;
        owner.PointerEntered += Moved;
        owner.AddHandler(InputElement.PointerMovedEvent, Moved, handledEventsToo: true);
        owner.PointerExited += (_, _) =>
        {
            _position = null;
            Refresh();
        };
        owner.SizeChanged += (_, _) => Refresh();
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        _position = e.GetPosition(_owner);
        Refresh();
    }

    internal void Refresh()
    {
        var cursor = _position is { } point && new Rect(_owner.Bounds.Size).Contains(point)
            ? _hit(point) : Cursor.Default;
        if (_owner.Cursor != cursor)
            _owner.Cursor = cursor;
    }
}
