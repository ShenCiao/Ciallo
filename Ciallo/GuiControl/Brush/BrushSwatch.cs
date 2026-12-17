using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Ciallo.Rendering;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

// The overlay shares the image bounds but never determines the thumbnail size.
internal sealed class BrushSwatch : Decorator
{
    private Size _frame;
    private BrushPreview? _preview;
    private ScalingTileGrid? _grid;
    private TopLevel? _root;
    private IDisposable? _binding;
    private bool _inViewport;

    // Raster resolution follows layout. Never use the cached image to measure the tile.
    private Size Fit(Size available) =>
        Stretch.Uniform.CalculateSize(available, _frame);

    protected override Size MeasureOverride(Size availableSize)
    {
        // Offscreen items still participate in grid layout, without subscribing to repaints.
        _frame = Design.IsDesignMode ? PreviewSamples.StrokeImage.Size
            : ((BrushChoice)DataContext!).Preview.SampleFrame;
        var size = Fit(availableSize);
        base.MeasureOverride(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize) => base.ArrangeOverride(Fit(finalSize));

    public BrushSwatch()
    {
        if (Design.IsDesignMode) return; // Designer samples have no GPU viewport.
        EffectiveViewportChanged += (_, e) =>
        {
            _inViewport = e.EffectiveViewport.Intersects(new Rect(Bounds.Size));
            UpdatePreviewSubscription();
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _grid = this.FindAncestorOfType<ScalingTileGrid>();
        _root = TopLevel.GetTopLevel(this)!;
        _root.ScalingChanged += ScalingChanged;
    }

    private void ScalingChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _root!.ScalingChanged -= ScalingChanged;
        _root = null;
        _grid = null;
        _inViewport = false;
        UpdatePreviewSubscription();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        InvalidateMeasure();
        UpdatePreviewSubscription();
    }

    private void UpdatePreviewSubscription()
    {
        var preview = _inViewport && DataContext is BrushChoice choice ? choice.Preview : null;
        if (ReferenceEquals(_preview, preview)) return;

        _binding?.Dispose();
        _preview = preview;
        _binding = preview?.Invalidated.Subscribe(_ => InvalidateVisual());
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // Standalone swatches (e.g. replacement combo boxes) have no grid wrap limit.
        if (Bounds.Width == 0) return;
        IImage? image = Design.IsDesignMode ? PreviewSamples.StrokeImage
            : _preview?.ImageForWidth((_grid?.MaximumTileWidth ?? Bounds.Width) * _root!.RenderScaling);
        if (image is null) return;
        TransparencyGrid.DrawThumbnail(context, image, new Rect(Bounds.Size));
    }
}
