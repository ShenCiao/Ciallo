using Vector2 = System.Numerics.Vector2;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Ciallo.Data;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;
using Avalonia.VisualTree;

namespace Ciallo.GuiControl;

internal sealed class NavigatorPreview : Grid, IDisposable
{
    private readonly Canvas _guideLayer = new() { IsHitTestVisible = false };
    private readonly MatrixTransform _placement = new();
    private readonly Rectangle _outline = new() { Classes = { "viewOutline" }, StrokeThickness = 1, RenderTransformOrigin = RelativePoint.TopLeft };
    private DocumentCanvas? _canvas;
    private NavigatorThumbnail _thumbnail = null!;
    private IPointer? _drag;
    private Vector2 _offset;
    private (CanvasCamera Axes, Vector2 View, float Fit) _shape;
    private Matrix _basis;
    private Vector2 _halfDiagonal;
    private VulkanCanvasLoop? _presenter;
    private NavigatorGuide _nativeGuide;
    internal ImageTexture? Image => _thumbnail.Image;

    internal void Connect(DocumentCanvas canvas, Action readCamera)
    {
        _canvas = canvas;
        Background = Brushes.Transparent; ClipToBounds = true;
        _outline.RenderTransform = _placement;
        _thumbnail = new(canvas, () => { UpdateNativeGuide(); readCamera(); });
        Children.Add(_thumbnail);
        _guideLayer.Children.Add(_outline);
        Children.Add(_guideLayer);
        LayoutUpdated += (_, _) => UpdateNativeGuide();
        EffectiveViewportChanged += (_, _) => UpdateNativeGuide();
        DetachedFromVisualTree += (_, _) => ClearNativeGuide();
    }

    internal void SetGuideVisible(bool visible)
    {
        if (visible)
        {
            Children.Add(_guideLayer);
            RefreshGuide();
        }
        else Children.Remove(_guideLayer);
        UpdateNativeGuide();
    }

    private void ClearNativeGuide()
    {
        _presenter?.SetGuide(default); _presenter = null; _nativeGuide = default; _shape = default;
    }
    private void UpdateNativeGuide()
    {
        var root = TopLevel.GetTopLevel(this) as MainWindow;
        var presenter = root?.WindowPresenter;
        if (presenter != _canvas?.Presenter) presenter = null;
        if (presenter != _presenter)
        {
            ClearNativeGuide(); _presenter = presenter;
            if (presenter != null) _outline.IsVisible = false;
            else RefreshGuide();
        }
        if (presenter == null) return;
        NavigatorGuide guide = default;
        if (_guideLayer.Parent != null && IsEffectivelyVisible && Bounds.Width > 0 && Bounds.Height > 0 && this.GetTransformedBounds() is { } bounds)
        {
            var scale = root!.RenderScaling; var area = bounds.Bounds.TransformToAABB(bounds.Transform); var clip = area.Intersect(bounds.Clip);
            if (clip.Width > 0 && clip.Height > 0)
            {
                var k = (float)(area.Width / Bounds.Width * scale);
                guide = new(new((float)(clip.X * scale), (float)(clip.Y * scale), (float)(clip.Right * scale), (float)(clip.Bottom * scale)),
                    new Vector2((float)(area.Center.X * scale), (float)(area.Center.Y * scale)) - _thumbnail.DocumentCenter * (OverviewZoom * k), OverviewZoom * k, k);
            }
        }
        if (_nativeGuide != guide) { _nativeGuide = guide; presenter.SetGuide(guide); }
    }
    private Vector2 PanelSize => new((float)Bounds.Width, (float)Bounds.Height);
    private float OverviewZoom => CanvasCamera.Fit(_thumbnail.DocumentSize, PanelSize).Zoom;
    private Vector2 DocumentAt(Point p) => (new Vector2((float)p.X, (float)p.Y) - PanelSize / 2) / OverviewZoom + _thumbnail.DocumentCenter;

    // Keep the four sides as one retained shape. Panning changes its transform, not its drawing or layout.
    internal void RefreshGuide()
    {
        if (_presenter != null) return;
        if (_guideLayer.Parent == null || _canvas == null || Bounds.Width == 0 || Bounds.Height == 0) return;
        var view = _canvas.ViewSize;
        var camera = _canvas.Camera; var fit = OverviewZoom;
        var axes = camera with { Center = default };
        if ((axes, view, fit) != _shape)
        {
            _shape = (axes, view, fit);
            _outline.IsVisible = view.X > 0 && view.Y > 0;
            var size = view * (fit / camera.Zoom);
            _outline.Width = size.X; _outline.Height = size.Y;
            var (right, down) = camera.Basis;
            _basis = new Matrix(right.X, right.Y, down.X, down.Y, 0, 0);
            _halfDiagonal = (right * size.X + down * size.Y) / 2;
        }
        if (!_outline.IsVisible) return;
        var center = PanelSize / 2 + (camera.Center - _thumbnail.DocumentCenter) * fit;
        // Align only the displayed position to physical pixels, never the camera or drag coordinates.
        var scale = _thumbnail.Scale;
        double x = Math.Round(center.X * scale.X) / scale.X, y = Math.Round(center.Y * scale.Y) / scale.Y;
        var matrix = new Matrix(_basis.M11, _basis.M12, _basis.M21, _basis.M22, x - _halfDiagonal.X, y - _halfDiagonal.Y);
        if (_placement.Matrix != matrix) _placement.Matrix = matrix;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_canvas == null || _drag != null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _canvas.StopCameraTransition();
        var p = DocumentAt(e.GetPosition(this)); var camera = _canvas.Camera; var size = _canvas.ViewSize;
        if (size.X == 0 || size.Y == 0) return;
        var v = camera.ToPixel(p, size);
        bool inside = v.X >= 0 && v.Y >= 0 && v.X <= size.X && v.Y <= size.Y;
        _offset = inside ? camera.Center - p : Vector2.Zero;
        if (!inside) _canvas.SetCamera(camera with { Center = p });
        _drag = e.Pointer; e.Pointer.Capture(this); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag != e.Pointer) return;
        Move(e); e.Handled = true;
    }
    private void Move(PointerEventArgs e)
    {
        var camera = _canvas!.Camera; var center = DocumentAt(e.GetPosition(this)) + _offset;
        if (center != camera.Center) _canvas.SetCamera(camera with { Center = center });
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag != e.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        Move(e); e.Pointer.Capture(null); e.Handled = true;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _drag = null; }
    public void Dispose()
    {
        ClearNativeGuide(); Children.Clear(); _thumbnail.Dispose(); _canvas = null;
    }
}
