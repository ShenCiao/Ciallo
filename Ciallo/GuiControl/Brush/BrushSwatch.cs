using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ciallo.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

internal sealed class BrushSwatch : Control
{
    private ImageTexture? _image;
    private IDisposable? _binding;
    private bool _inViewport;

    static BrushSwatch() => AffectsMeasure<BrushSwatch>(Avalonia.Controls.Documents.TextElement.FontSizeProperty);

    protected override Size MeasureOverride(Size availableSize)
    {
        var sample = Ciallo.Prefab.BrushPrefab.SampleSize;
        var width = Math.Min(availableSize.Width, 8 * Avalonia.Controls.Documents.TextElement.GetFontSize(this));
        return new Size(width, width * sample.Height / sample.Width);
    }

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
        if (_inViewport) Bind();
    }

    private void Bind()
    {
        if (DataContext is not BrushChoice key || _binding != null) return;
        _binding = key.Preview.Texture.Subscribe(image => { _image = image; InvalidateVisual(); });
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
        var scale = Math.Min(Bounds.Width / image.Size.Width, Bounds.Height / image.Size.Height);
        var rect = new Rect(Bounds.Size).CenterRect(new Rect(image.Size * scale));
        context.FillRectangle(TransparencyGrid.Thumbnail, rect);
        context.DrawImage(image, rect);
    }
}
