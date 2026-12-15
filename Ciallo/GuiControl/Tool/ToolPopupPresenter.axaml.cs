using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Styling;
using Ciallo.Tool;
using R3;

namespace Ciallo.GuiControl;

internal sealed partial class ToolPopupPresenter : ContentControl, IDisposable
{
    private readonly Flyout _flyout;
    private readonly CompositeDisposable _lifetime = new();
    private readonly CompositeDisposable _whileOpen = new();
    public ToolEditorContext Editors { get; private set; } = null!;

    public ToolPopupPresenter()
    {
        InitializeComponent();
        _flyout = new Flyout
        {
            Content = this, FlyoutPresenterTheme = (ControlTheme)Resources["ToolFlyout"]!,
            Placement = PlacementMode.Custom, OverlayDismissEventPassThrough = false,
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
        Observable.FromEvent(h => InteractionManager.StateChanged += h, h => InteractionManager.StateChanged -= h)
            .Subscribe(_ => CheckContext()).AddTo(_whileOpen);
        Content = request.Content;
        var pixel = request.Pixel;
        var point = new Point(pixel.X / canvas.ViewSize.X * canvas.Bounds.Width, pixel.Y / canvas.ViewSize.Y * canvas.Bounds.Height);
        _flyout.CustomPopupPlacementCallback = placement =>
        {
            var origin = placement.AnchorRectangle.Position;
            placement.AnchorRectangle = new Rect(origin + point, new Size(1, 1));
            placement.Anchor = PopupAnchor.TopLeft;
            placement.Gravity = PopupGravity.BottomRight;
        };
        _flyout.ShowAt(canvas);
    }

    private void CheckContext()
    {
        if (InteractionManager.IsCapturing || _flyout.Target != ToolRouter.CurrentCanvas) _flyout.Hide();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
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
