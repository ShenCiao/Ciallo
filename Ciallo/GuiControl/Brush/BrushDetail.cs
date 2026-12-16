using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Ciallo.Rendering;
using Ciallo.Widget;

namespace Ciallo.GuiControl;

internal sealed class BrushDetail(BrushPreview thumbnail) : Control
{
    private CanvasViewport? _viewport;
    private bool _dirty = true;
    private PixelSize _size;
    private Vector2 _center;
    private float _zoom = 1;
    private Point? _last;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _viewport = new(thumbnail.Scene) { Purpose = "BrushPreview" };
        thumbnail.Scene.Changed += Expire;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        thumbnail.Scene.Changed -= Expire;
        _viewport!.Dispose(); _viewport = null;
        Expire();
        base.OnDetachedFromVisualTree(e);
    }

    private void Expire()
    {
        _dirty = true;
        InvalidateVisual();
    }

    private CanvasCamera Camera =>
        new(
            _center,
            CanvasCamera.Fit(new((float)thumbnail.SampleFrame.Width, (float)thumbnail.SampleFrame.Height), new(_size.Width, _size.Height)).Zoom * _zoom
        );

    public override void Render(DrawingContext context)
    {
        var root = TopLevel.GetTopLevel(this)!;
        var transform = this.TransformToVisual(root)!.Value;
        var size = PixelSize.FromSize(
            new Size(Bounds.Width * transform.M11, Bounds.Height * transform.M22),
            root.RenderScaling
        );
        if (size.Width == 0 || size.Height == 0)
            return;
        if (_size != size)
        {
            _size = size;
            _dirty = true;
        }
        var viewport = _viewport!;
        if (_dirty)
        {
            viewport.Size = size; viewport.Camera = Camera;
            viewport.Render(); _dirty = false;
        }
        TransparencyGrid.DrawThumbnail(context, viewport.Texture.CurrentValue!, new Rect(Bounds.Size));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        _zoom = Math.Clamp(
            _zoom * MathF.Pow(1 + AppPreference.MouseWheelZoomFactor.Value, (float)e.Delta.Y),
            .25f,
            16
        );
        Expire();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed)
            return;
        if (e.ClickCount == 2)
        {
            _center = default;
            _zoom = 1;
            Expire();
        }
        _last = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_last is not { } last)
            return;
        var p = e.GetPosition(this);
        var delta = p - last;
        _center = Camera
            .Pan(
                new(
                    (float)(delta.X * _size.Width / Bounds.Width),
                    (float)(delta.Y * _size.Height / Bounds.Height)
                )
            )
            .Center;
        _last = p;
        Expire();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_last != null)
        {
            _last = null;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _last = null;
}
