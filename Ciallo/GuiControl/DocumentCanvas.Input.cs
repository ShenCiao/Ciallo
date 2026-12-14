using System.Buffers;
using System.Numerics;
using Avalonia;
using Avalonia.Input;
using Ciallo.Input;
using Ciallo.Tool;
using Ciallo.Rendering;

namespace Ciallo.GuiControl;

internal sealed partial class DocumentCanvas
{
    private MouseButton _panButton;
    protected override Vector2? MousePanAnchor => _panPointer?.Type == PointerType.Mouse ? _dragPoint : null;

    private void ReleaseToolCapture()
    {
        var pointer = _toolPointer!;
        _toolPointer = null;
        if (pointer.Captured == this) pointer.Capture(null);
        UpdateCursor();
    }

    private void Deactivated(object? sender, EventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        StopCameraTransition();
        _panPointer?.Capture(null);
        UpdateCursor();
        if (ToolRouter.CurrentCanvas == this) InteractionManager.Cancel("WindowDeactivated");
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnPointerExited(e);
        if (ToolRouter.CurrentCanvas == this) InteractionManager.PointerLeft();
    }
    private static readonly Dictionary<StandardCursorType, Cursor> Cursors = new() { [StandardCursorType.Arrow] = Cursor.Default };
    private void ToolChanged()
    {
        UpdateCursor();
        if ((!InteractionManager.IsCapturing || ToolRouter.CurrentCanvas != this) && _toolPointer != null) ReleaseToolCapture();
    }
    internal void UpdateCursor()
    {
        var shape = _panPointer != null || (_toolPointer == null && AppHotkeys.Interaction.PanCanvas.IsPressed)
            ? StandardCursorType.Hand
            : (ToolRouter.CurrentCanvas == this ? InteractionManager.CurrentTool?.PointerShape : null) ?? StandardCursorType.Arrow;
        if (!Cursors.TryGetValue(shape, out var cursor)) Cursors.Add(shape, cursor = new(shape));
        Cursor = cursor;
    }
    private void PanKeyChanged(object? sender, KeyEventArgs e)
    {
        var pan = AppHotkeys.Interaction.PanCanvas;
        if (pan.IsPressedBy(e) || pan.IsReleasedBy(e)) UpdateCursor();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnPointerWheelChanged(e);
        if (!AcceptInput(e)) return;
        if (ViewSize.X <= 0 || ViewSize.Y <= 0) return;
        if (InteractionManager.DispatchWheel((float)e.Delta.Y, e.KeyModifiers)) { e.Handled = true; return; }
        var anchor = CameraInputPixel(e.Pointer.Type, e.GetPosition(this));
        var delta = (float)e.Delta.Y;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            StepCamera(anchor, radians: delta * AppPreference.MouseWheelRotateFactor.Value);
        else
            StepCamera(anchor, zoomFactor: MathF.Pow(1 + AppPreference.MouseWheelZoomFactor.Value, delta));
        e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnPointerPressed(e);
        if (!AcceptInput(e)) return;
        Diagnostics.AppLog.Input(e.Pointer.Type);
        Focus();
        var point = e.GetCurrentPoint(this);
        StopCameraTransition(); // Hit testing and pen-down use the last published camera, not its destination.
        var middle = point.Properties.IsMiddleButtonPressed;
        var panWithTip = point.Properties.IsLeftButtonPressed && e.Pointer.Type != PointerType.Touch && AppHotkeys.Interaction.PanCanvas.IsPressed;
        if (!middle && !panWithTip)
        {
            if (AcceptToolPointer(e)) PressTool(e, point, e.ClickCount);
            return;
        }
        if (_panPointer != null || _toolPointer != null) return;
        if (middle && e.ClickCount == 2) SetCamera(new CanvasCamera(BackgroundView.Bounds.Center, 1));
        else
        {
            _dragPoint = CameraInputPixel(e.Pointer.Type, point.Position);
            _panButton = middle ? MouseButton.Middle : MouseButton.Left;
            _panPointer = e.Pointer;
            e.Pointer.Capture(this);
            UpdateCursor();
            if (MousePanAnchor.HasValue) Present();
        }
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnPointerMoved(e);
        if (!AcceptInput(e)) return;
        if (_panPointer == e.Pointer)
        {
            PanTo(e);
            var edge = e.Properties.PointerUpdateKind;
            if (edge is PointerUpdateKind.LeftButtonReleased or PointerUpdateKind.MiddleButtonReleased && edge.GetMouseButton() == _panButton)
                e.Pointer.Capture(null);
            e.Handled = true; return;
        }
        if (!AcceptToolPointer(e)) return;
        // Avalonia reports additional mouse-button transitions during a chord as a move.
        // Deliver button edges once, not once per coalesced motion sample.
        var kind = e.Properties.PointerUpdateKind;
        switch (kind)
        {
            case PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.RightButtonPressed or
                PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed:
                PressTool(e, e.GetCurrentPoint(this), 1);
                return;
            case PointerUpdateKind.LeftButtonReleased or PointerUpdateKind.RightButtonReleased or
                PointerUpdateKind.XButton1Released or PointerUpdateKind.XButton2Released:
                e.Handled |= InteractionManager.DispatchMouseButton(kind.GetMouseButton(), false, CursorSample(e, e.GetCurrentPoint(this)));
                return;
        }
        // GetIntermediatePoints allocates an array even for a single point.
        if (!InteractionManager.NeedsIntermediatePoints)
        {
            e.Handled |= InteractionManager.DispatchMotion([CursorSample(e, e.GetCurrentPoint(this))]);
            return;
        }
        var points = e.GetIntermediatePoints(this);
        ToolCursor[]? rented = null;
        Span<ToolCursor> samples = points.Count <= 16 ? stackalloc ToolCursor[points.Count]
            : (rented = ArrayPool<ToolCursor>.Shared.Rent(points.Count)).AsSpan(0, points.Count);
        try
        {
            for (int i = 0; i < samples.Length; i++) samples[i] = CursorSample(e, points[i]);
            e.Handled |= InteractionManager.DispatchMotion(samples);
        }
        finally { if (rented != null) ArrayPool<ToolCursor>.Shared.Return(rented); }
    }
    private void PanTo(PointerEventArgs e)
    {
        var next = CameraInputPixel(e.Pointer.Type, e.GetPosition(this));
        var delta = next - _dragPoint;
        _dragPoint = next;
        if (delta != Vector2.Zero) SetCamera(Camera.Pan(delta));
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnPointerReleased(e);
        if (!AcceptInput(e)) return;
        if (_panPointer != e.Pointer)
        {
            if (AcceptToolPointer(e))
            {
                var point = e.GetCurrentPoint(this);
                var button = point.Properties.PointerUpdateKind.GetMouseButton();
                if (button == MouseButton.None) button = e.InitialPressMouseButton;
                if (button != MouseButton.Middle) e.Handled |= InteractionManager.DispatchMouseButton(button, false, CursorSample(e, point));
            }
            // A multi-click interaction can outlive the physical press. A normal release is not cancellation.
            if (_toolPointer == e.Pointer) ReleaseToolCapture();
            if (!new Rect(Bounds.Size).Contains(e.GetPosition(this))) InteractionManager.PointerLeft();
            return;
        }
        if (e.InitialPressMouseButton != _panButton) return;
        PanTo(e);
        e.Pointer.Capture(null); e.Handled = true;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnPointerCaptureLost(e);
        if (_toolPointer == e.Pointer) { _toolPointer = null; InteractionManager.Cancel("InputCaptureLost"); }
        if (_panPointer != e.Pointer) return;
        _panPointer = null;
        UpdateCursor();
        if (e.Pointer.Type == PointerType.Mouse) Present();
    }
    // Gate before focus, pan/zoom, shortcuts or tool dispatch. Consuming blocked routed
    // events also prevents a window shortcut from handling a passive canvas's key.
    private bool AcceptInput(Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_inputBinding != null && ToolRouter.AcceptInput(this)) return true;
        e.Handled = true;
        return false;
    }
    internal void HandleToolShortcut(KeyEventArgs e)
    {
        if (e.Handled || !AcceptInput(e)) return;
        var pan = AppHotkeys.Interaction.PanCanvas;
        if (e.Source == this && (pan.IsPressedBy(e, allowEcho: true) || pan.IsReleasedBy(e))) e.Handled = true;
        else ToolShortcuts.Handle(e);
    }
    private void PressTool(PointerEventArgs e, PointerPoint point, int clicks)
    {
        var properties = point.Properties;
        var button = properties.PointerUpdateKind.GetMouseButton();
        if (button == MouseButton.None)
            button = properties.IsLeftButtonPressed ? MouseButton.Left : properties.IsRightButtonPressed ? MouseButton.Right : MouseButton.None;
        if (!InteractionManager.DispatchMouseButton(button, true, CursorSample(e, point, clicks))) return;
        if (InteractionManager.IsCapturing) { _toolPointer = e.Pointer; e.Pointer.Capture(this); }
        e.Handled = true;
    }

    private bool AcceptToolPointer(PointerEventArgs e) => e.Pointer.Type != PointerType.Touch && _panPointer == null &&
        (_toolPointer == null || _toolPointer == e.Pointer) && InteractionManager.CurrentTool != null && ViewSize.X > 0 && ViewSize.Y > 0;

    // Mouse pan uses the same physical-pixel grid as the late Win32 cursor sample.
    // Pen camera gestures use the same fractional viewport coordinates as pen strokes.
    private Vector2 CameraInputPixel(PointerType type, Point point) =>
        type == PointerType.Pen ? ViewportPixel(point) : Pixel(point);

    private Vector2 ViewportPixel(Point point) =>
        new((float)(point.X / Bounds.Width * ViewSize.X), (float)(point.Y / Bounds.Height * ViewSize.Y));

    private ToolCursor CursorSample(PointerEventArgs e, PointerPoint point, int clicks = 0)
    {
        var p = point.Properties;
        var pixel = ViewportPixel(point.Position);
        bool pen = e.Pointer.Type == PointerType.Pen;
        return new(pixel, Camera.ToDocument(pixel, ViewSize),
            pen ? _pressure.Sample(p.Pressure) : p.IsLeftButtonPressed ? 1 : 0, new(p.XTilt, p.YTilt), e.Timestamp,
            e.KeyModifiers, e.Pointer.Type, p, e.Pointer.Id, clicks);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnKeyDown(e);
        HandleToolShortcut(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        base.OnKeyUp(e);
        HandleToolShortcut(e);
    }

}
