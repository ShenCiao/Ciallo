using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;

namespace Ciallo.Widget;

// Share the key between presenters that should remember the same user preference, not their positions.
internal sealed class FlyoutSizeKey(Size minimumEms)
{
    internal Size MinimumEms { get; } = minimumEms;
    internal Size? Preferred { get; set; }
}

internal sealed class ResizableFlyout(FlyoutPresenter presenter) : PopupFlyoutBase
{
    // Null keeps the ordinary, content-sized FlyoutPresenter with no resize grip.
    public FlyoutSizeKey? ResizeKey { get; set; }
    private Size _dragLimit;

    protected override Control CreatePresenter()
    {
        presenter.AddHandler(Thumb.DragStartedEvent, BeginResize);
        presenter.AddHandler(Thumb.DragDeltaEvent, Resize);
        return presenter;
    }

    protected override void OnOpening(CancelEventArgs args)
    {
        presenter.Classes.Set("resizable", ResizeKey != null);
        ApplySize(ResizeKey?.Preferred);
        base.OnOpening(args);
    }

    private void ApplySize(Size? size)
    {
        presenter.Classes.Set("userSized", size.HasValue);
        Popup.Width = size?.Width ?? double.NaN;
        Popup.Height = size?.Height ?? double.NaN;
    }

    private void BeginResize(object? sender, VectorEventArgs e)
    {
        if (e.Source is not Thumb { Name: "PART_ResizeGrip" }) return;
        var owner = TopLevel.GetTopLevel(Target!)!;
        var origin = presenter.PointToScreen(default);
        var location = owner.PointToClient(origin);
        var corner = TopLevel.GetTopLevel(presenter) == owner
            ? owner.PointToScreen(new Rect(owner.ClientSize).BottomRight)
            : owner.Screens!.ScreenFromPoint(origin)!.WorkingArea.BottomRight;
        var available = presenter.PointToClient(corner);
        _dragLimit = new Size(available.X, available.Y);

        // Pin the actual corner after Avalonia has flipped/slid the popup away from a screen edge.
        // Only change this open Popup: ShowAt reapplies the flyout's placement next time.
        Popup.CustomPopupPlacementCallback = placement =>
        {
            placement.AnchorRectangle = new Rect(location, new Size(1, 1));
            placement.Anchor = PopupAnchor.TopLeft;
            placement.Gravity = PopupGravity.BottomRight;
            placement.Offset = default;
            placement.ConstraintAdjustment = PopupPositionerConstraintAdjustment.None;
        };
        Popup.Placement = PlacementMode.Custom;
    }

    private void Resize(object? sender, VectorEventArgs e)
    {
        if (e.Source is not Thumb { Name: "PART_ResizeGrip" }) return;
        // Thumb reports movement relative to its current position, not the original popup size.
        var current = presenter.Bounds.Size;
        var min = ResizeKey!.MinimumEms * presenter.FontSize;
        var size = new Size(Math.Max(min.Width, current.Width + e.Vector.X),
            Math.Max(min.Height, current.Height + e.Vector.Y)).Constrain(_dragLimit);
        if (size == current) return;
        ResizeKey.Preferred = size;
        ApplySize(size);
    }
}
