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

    public ToolPopupPresenter()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, PreviewKey, RoutingStrategies.Tunnel);
        _flyout = new ResizableFlyout(this)
        {
            Placement = PlacementMode.AnchorAndGravity, OverlayDismissEventPassThrough = false,
            PlacementGravity = PopupGravity.BottomRight,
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
            var options = new DocumentBrushOptions(doc, stroke: true);
            Content = BrushPickerModel.Working(options);
            return options;
        });
    }

    internal ToolPopupPresenter(ToolEditorContext editors) : this()
    {
        InteractionManager.PopupRequested.Subscribe(request => Show(editors, request)).AddTo(_lifetime);
    }

    private void Show(ToolEditorContext editors, ToolPopupRequest request)
    {
        var canvas = ToolRouter.CurrentCanvas!;
        if (canvas.Document != editors.Document) return;
        var pixel = request.Pixel;
        var point = new Point(pixel.X / canvas.ViewSize.X * canvas.Bounds.Width, pixel.Y / canvas.ViewSize.Y * canvas.Bounds.Height);
        object content = request.Content switch
        {
            StrokeBrushPopup => BrushPickerModel.Working(editors.StrokeBrush),
            FillBrushPopup fill => BrushPickerModel.Working(editors.FillBrush, fill.ShowMarker),
            _ => request.Content,
        };
        ShowAt(canvas, content, new Rect(point, new Size(1, 1)));
    }

    internal void ShowAt(Control owner, object content, Rect? placement = null)
    {
        _flyout.Hide();
        InteractionManager.CurrentTool!.Deactivated.Subscribe(_ => _flyout.Hide()).AddTo(_whileOpen);
        Content = content;
        _flyout.ResizeKey = content is BrushPickerModel ? DocumentBrushPicker.PopupSize : null;
        _flyout.PlacementAnchor = placement.HasValue ? PopupAnchor.TopLeft : PopupAnchor.BottomLeft;
        _flyout.Popup.PlacementRect = placement;
        _flyout.ShowAt(owner);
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
