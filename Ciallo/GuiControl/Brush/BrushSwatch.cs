using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ciallo.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

// The overlay shares the image bounds but never determines the thumbnail size.
internal sealed class BrushSwatch : Decorator
{
    private Size _textureSize;
    private ImageTexture? _image;
    private IDisposable? _binding;
    private bool _inViewport;

    // IImage.Size is the natural size in DIPs. Display scaling must not change the grid layout.
    private Size Fit(Size available) =>
        Stretch.Uniform.CalculateSize(available, _textureSize, StretchDirection.DownOnly);

    protected override Size MeasureOverride(Size availableSize)
    {
        // Offscreen items still participate in grid layout, without subscribing to repaints.
        _textureSize = Design.IsDesignMode ? PreviewSamples.StrokeImage.Size
            : ((BrushChoice)DataContext!).Preview.Texture.CurrentValue!.Size;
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
            if (_inViewport) Bind();
            else Unbind();
        };
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _inViewport = false;
        Unbind();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Unbind();
        InvalidateMeasure();
        if (_inViewport) Bind();
    }

    private void Bind()
    {
        if (DataContext is not BrushChoice key || _binding != null) return;
        _binding = key.Preview.Texture.Subscribe(image =>
        {
            _image = image;
            if (image!.Size != _textureSize) InvalidateMeasure();
            InvalidateVisual();
        });
    }

    private void Unbind()
    {
        _binding?.Dispose(); _binding = null;
        _image = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        IImage? image = Design.IsDesignMode ? PreviewSamples.StrokeImage : _image;
        if (image is null) return;
        var rect = new Rect(Bounds.Size);
        context.FillRectangle(TransparencyGrid.Thumbnail, rect);
        context.DrawImage(image, rect);
    }
}
