using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ciallo.Tool;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

internal sealed partial class ToolPopupPresenter : FlyoutPresenter, IDisposable
{
    protected override Type StyleKeyOverride => typeof(FlyoutPresenter);
    private readonly ResizableFlyout _flyout;
    private readonly CompositeDisposable _lifetime = new();
    private readonly CompositeDisposable _whileOpen = new();
    public ToolEditorContext Editors { get; private set; } = null!;

    public ToolPopupPresenter()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, PreviewKey, RoutingStrategies.Tunnel);
        _flyout = new ResizableFlyout(this)
        {
            Placement = PlacementMode.AnchorAndGravity, OverlayDismissEventPassThrough = false,
            PlacementAnchor = PopupAnchor.TopLeft, PlacementGravity = PopupGravity.BottomRight,
            PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX | PopupPositionerConstraintAdjustment.FlipY |
                PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY |
                PopupPositionerConstraintAdjustment.ResizeX | PopupPositionerConstraintAdjustment.ResizeY,
        };
        _flyout.Closed += (_, _) =>
        {
            _whileOpen.Clear();
            Content = null;
        };
        PreviewDocument.Attach(this, doc =>
        {
            Editors = new(doc);
            Content = new StrokeBrushPopup();
            return Editors;
        });
    }

    internal ToolPopupPresenter(ToolEditorContext editors) : this()
    {
        Editors = editors;
        InteractionManager.PopupRequested.Subscribe(Show).AddTo(_lifetime);
    }

    private void Show(ToolPopupRequest request)
    {
        var canvas = ToolRouter.CurrentCanvas!;
        if (canvas.Document != Editors.Document) return;
        _flyout.Hide();
        InteractionManager.CurrentTool!.Deactivated.Subscribe(_ => _flyout.Hide()).AddTo(_whileOpen);
        Content = request.Content;
        _flyout.ResizeKey = request.Content is StrokeBrushPopup or FillBrushPopup ? DocumentBrushPicker.PopupSize : null;
        var pixel = request.Pixel;
        var point = new Point(pixel.X / canvas.ViewSize.X * canvas.Bounds.Width, pixel.Y / canvas.ViewSize.Y * canvas.Bounds.Height);
        _flyout.Popup.PlacementRect = new Rect(point, new Size(1, 1));
        _flyout.ShowAt(canvas);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        // Clicking the frame or the grip must leave local gestures with the popup content.
        if (e.Source == this && Presenter?.Child is { Focusable: true } child) child.Focus();
    }

    private void PreviewKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        _flyout.Hide();
    }

    public void Dismiss() => _flyout.Hide();

    public void Dispose()
    {
        _lifetime.Dispose();
        _flyout.Hide();
        _whileOpen.Dispose();
    }
}
