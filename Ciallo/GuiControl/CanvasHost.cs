using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Diagnostics;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;

namespace Ciallo.GuiControl;

// Presentation only. The HWND swapchain and the composited surface consume the same viewport.
internal class CanvasHost : Decorator
{
    internal VulkanCanvasLoop? Presenter { get; private set; }
    private Dx11Editor? _dx11;
    private Window? _owner;
    private CanvasVisual? _handler;
    private CompositionCustomVisual? _visual;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private (PixelRect Visible, PixelSize Size)? _area;
    private IDisposable? _layoutPause;
    private int _pauses;

    public CanvasHost() => _settle.Tick += (_, _) => EndLayoutPause();

    // UI thread. Pauses this host's live output, not the viewport, document, or offscreen renders.
    public IDisposable SuspendPresentation()
    {
        if (++_pauses == 1)
        {
            if (_dx11 != null) { _dx11.Suspend(this); InvalidateVisual(); }
            if (Presenter != null) { Presenter.Suspend(); InvalidateVisual(); }
            if (_visual != null) { _handler!.Update(null); _visual.Visible = false; }
        }
        return R3.Disposable.Create(() => { if (--_pauses == 0) ResumePresentation(); });
    }

    public CanvasViewport? Viewport
    {
        get;
        set
        {
            if (field == value) return;
            if (this.IsAttachedToVisualTree()) Disconnect();
            field = value;
            if (this.IsAttachedToVisualTree()) Connect();
        }
    }
    protected virtual Vector2? MousePanAnchor => null;
    protected Vector2 Pixel(Point point)
    {
        var origin = this.PointToScreen(default); var p = this.PointToScreen(point);
        return new(p.X - origin.X, p.Y - origin.Y);
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    { base.OnAttachedToVisualTree(e); Connect(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    { Disconnect(); base.OnDetachedFromVisualTree(e); }
    private void Connect()
    {
        if (Viewport == null) return;
        Viewport.Changed += ViewportChanged;
        if (Viewport.Update == ViewportUpdate.Always) OpenSurface();
    }
    private void ViewportChanged()
    {
        if (Viewport!.Update == ViewportUpdate.Manual) { CloseSurface(); return; }
        if (_handler == null && Presenter == null && _dx11 == null) OpenSurface(); else Present();
    }
    private void OpenSurface()
    {
        _owner = TopLevel.GetTopLevel(this) as Window;
        if (_owner != null) _owner.PropertyChanged += WindowChanged;
        // The document canvas lives in the non-floating workspace dock.
        if (GraphicsBackend.UseWindowsDx11) _dx11 = ((MainWindow)_owner!).Dx11Presenter!;
        else if (_owner is MainWindow { WindowPresenter: { } presenter })
            Presenter = presenter;
        else
        {
            var compositor = ElementComposition.GetElementVisual(this)!.Compositor;
            _handler = new(); _visual = compositor.CreateCustomVisual(_handler);
            _visual.Visible = false;
            ElementComposition.SetElementChildVisual(this, _visual);
        }
        var origin = Viewport!.Origin;
        Serilog.Log.Information("WindowSurfaceOpened {SceneId} {ViewportId} {Purpose} {PresentationPath}",
            origin.SceneId, origin.ViewportId, origin.Purpose, (_dx11 != null || Presenter != null) ? "WindowComposite" : "AvaloniaCompositor");
        LayoutUpdated += LayoutChanged;
        UpdateDisplayArea();
    }
    private void Disconnect()
    {
        if (Viewport == null) return;
        Viewport.Changed -= ViewportChanged; CloseSurface();
    }
    private void CloseSurface()
    {
        LayoutUpdated -= LayoutChanged;
        if (_owner != null) _owner.PropertyChanged -= WindowChanged;
        _owner = null;
        _dx11?.Suspend(this); _dx11 = null;
        Presenter?.Suspend(); Presenter = null;
        if (_visual != null)
        {
            _visual.SendHandlerMessage(CanvasVisual.Close);
            ElementComposition.SetElementChildVisual(this, null);
            _visual = null; _handler = null;
        }
        _area = null;
        EndLayoutPause();
    }
    // Temporary test C: sample the same 2-second figure eight directly on the recorder.
    private Func<CanvasCamera, CanvasCamera>? _figureEight;
    internal void SetFigureEight(bool enabled)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        _figureEight = enabled ? camera =>
        {
            double t = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalSeconds * Math.PI;
            return camera.Pan(new((float)(220 * Math.Sin(t)), (float)(110 * Math.Sin(2 * t))));
        } : null;
        Present();
    }

    protected void Present()
    {
        if (_pauses != 0 || _area is not { Size.Width: > 0, Size.Height: > 0 }) return;
        var view = Viewport!.Submission;
        _handler?.Update(view);
        _dx11?.Update(this, view, _canvasOrigin, _area.Value.Visible,
            _figureEight ?? (MousePanAnchor is { } pan ? CanvasPointerRouting.SamplePanAtDraw(_windowHandle, _canvasOrigin + pan) : null));
        if (Presenter != null)
        {
            var origin = _canvasOrigin;
            Presenter.Update(view, origin, MousePanAnchor is { } anchor ? CanvasPointerRouting.SamplePanAtDraw(_windowHandle, origin + anchor) : null);
        }
    }
    private Vector2 _canvasOrigin;
    private nint _windowHandle;
    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    { if (e.Property == Window.WindowStateProperty) UpdateDisplayArea(); }
    private void LayoutChanged(object? sender, EventArgs e) => UpdateDisplayArea();
    private void UpdateDisplayArea()
    {
        (PixelRect Visible, PixelSize Size) next = default;
        if (_owner?.WindowState != WindowState.Minimized && this.GetTransformedBounds() is { } bounds)
        {
            // In window coordinates: moving the entire window doesn't change the canvas area.
            var visible = bounds.Bounds.TransformToAABB(bounds.Transform).Intersect(bounds.Clip);
            if (visible.Width > 0 && visible.Height > 0)
            {
                if (Presenter != null || _dx11 != null)
                {
                    var zero = _owner!.PointToScreen(default); var pos = this.PointToScreen(default);
                    _canvasOrigin = new(pos.X - zero.X, pos.Y - zero.Y); _windowHandle = _owner!.TryGetPlatformHandle()!.Handle;
                }
                var pixels = Pixel(new(Bounds.Width, Bounds.Height));
                next = (PixelRect.FromRect(visible, TopLevel.GetTopLevel(this)!.RenderScaling), new((int)pixels.X, (int)pixels.Y));
            }
        }
        if (_area == next)
        {
            // A UI-scale change can preserve physical pixels but change the visual's local bounds.
            if (_visual is { Visible: true }) _visual.Size = new((float)Bounds.Width, (float)Bounds.Height);
            return;
        }
        var debounce = _layoutPause != null || _area is { Size.Width: > 0, Size.Height: > 0 };
        _area = next;
        DockResizeTrace.Mark(ResizePhase.LayoutPixels, next.Size.Width, next.Size.Height);
        if (debounce)
        {
            _layoutPause ??= SuspendPresentation();
            _settle.Stop(); _settle.Start();
        }
        else if (_pauses == 0) ResumePresentation(); // First layout needs no settling time.
    }
    private void EndLayoutPause()
    {
        _settle.Stop();
        var pause = _layoutPause;
        _layoutPause = null;
        pause?.Dispose();
    }
    private void ResumePresentation()
    {
        if (_area is not { } area) return; // No live surface is attached.
        if (Viewport!.Size != area.Size) { Viewport.Size = area.Size; OnViewportResized(); }
        if (_pauses != 0 || area.Size.Width == 0 || area.Size.Height == 0) return;
        if (_visual != null) { _visual.Size = new((float)Bounds.Width, (float)Bounds.Height); _visual.Visible = true; }
        if (Presenter != null || _dx11 != null) InvalidateVisual();
        Present();
        _visual?.SendHandlerMessage(CanvasVisual.Start);
    }
    protected virtual void OnViewportResized() { }
    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if ((Presenter != null || _dx11 != null) && _pauses == 0 && _area is { Size.Width: > 0, Size.Height: > 0 }) context.Custom(new CanvasCutout(bounds));
        else context.FillRectangle(Brushes.Transparent, bounds);
    }
}
