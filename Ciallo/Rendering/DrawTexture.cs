using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Ciallo.Data;
using Ciallo.Rendering.Metal;
using Ciallo.Rendering.Vulkan;
using SkiaSharp;

namespace Ciallo.Rendering;

internal sealed class DrawTexture(ImageTexture source, Rect crop, Rect destination)
    : ICustomDrawOperation
{
    public Rect Bounds => destination;

    public bool HitTest(Point point) => Bounds.Contains(point);

    public bool Equals(ICustomDrawOperation? other) =>
        other is DrawTexture op && op.Source == source && op.Bounds == Bounds && op.Crop == crop;

    private ImageTexture Source => source;
    private Rect Crop => crop;

    // The compositor can replay the same operation when only a sibling changes. Keep one Skia
    // view of this immutable GPU texture for the lifetime of the recorded drawing, not per frame.
    private GRContext? _context;
    private SKImage? _image;
    public void Dispose()
    {
        _image?.Dispose(); _image = null; _context = null;
    }

    public void Render(ImmediateDrawingContext context)
    {
        if (GraphicsBackend.UseWindowsDx11){context.DrawBitmap(source.WindowsBitmap,crop,destination);return;}
        using var lease = (
            context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature))
            as ISkiaSharpApiLeaseFeature
        )?.Lease();
        if (lease?.GrContext is not { } skia)
            return; // Bitmap-only inspection has no GPU queue.
        // An immediate DrawingContext can execute Custom once without owning/disposal of the
        // operation. Only retain a handle if the compositor actually replays it in this context.
        SKImage Borrow() => Open(source, GraphicsBackend.Device.GetAwaiter().GetResult(), skia);
        bool firstDraw = _context != skia;
        if (firstDraw) { _image?.Dispose(); _image = null; _context = skia; }
        using var temporary = firstDraw ? Borrow() : null;
        var image = temporary ?? (_image ??= Borrow());
        lease.SkCanvas.DrawImage(
            image,
            new SKRect((float)crop.X, (float)crop.Y, (float)crop.Right, (float)crop.Bottom),
            new SKRect(
                (float)Bounds.X,
                (float)Bounds.Y,
                (float)Bounds.Right,
                (float)Bounds.Bottom
            ),
            SKSamplingOptions.Default
        );
    }

    internal static SKImage Open(ImageTexture source, SharedGraphicsDevice device, GRContext context)
    {
        // Skia's release context holds the cache key through the last GPU read.
        if (OperatingSystem.IsMacOS())
            return MetalCanvasTexture.BorrowTexture(
                context,
                ((MetalGraphicsDevice)device).GetImage(source),
                source.Width,
                source.Height,
                source.Levels > 1,
                SKColorType.Rgba8888,
                SKAlphaType.Unpremul,
                GC.KeepAlive,
                source
            );
        var gpu = (VulkanGraphicsDevice)device;

        return VulkanCanvasTexture.BorrowTexture(
            context,
            gpu.GetImage(source),
            gpu.GraphicsQueueFamilyIndex,
            source.Width,
            source.Height,
            source.Levels,
            SKAlphaType.Unpremul,
            GC.KeepAlive,
            source
        );
    }
}
