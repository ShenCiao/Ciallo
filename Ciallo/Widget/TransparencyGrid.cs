using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

namespace Ciallo.Widget;

internal static class TransparencyGrid
{
    internal static readonly IBrush Thumbnail = Tile(8, Brushes.LightGray, Brushes.Gray);
    public static readonly IBrush Swatch = Tile(6,
        new ImmutableSolidColorBrush(Color.FromRgb(190, 190, 190)), new ImmutableSolidColorBrush(Color.FromRgb(135, 135, 135)));

    public static void Fill(DrawingContext context, IBrush pattern, Rect bounds)
    {
        // Keep checker edges sharp at fractional DPI without changing the image sampling.
        using var sampling = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None });
        context.FillRectangle(pattern, bounds);
    }

    public static void DrawThumbnail(DrawingContext context, IImage image, Rect bounds)
    {
        // Fractional bounds must cover the same pixels in both layers. Otherwise the checker
        // shows through the antialiased outer edge even when the bitmap is fully opaque.
        using var edges = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });
        Fill(context, Thumbnail, bounds);
        context.DrawImage(image, bounds);
    }

    // The compositor replays the background even when the preview is unchanged.
    // Rasterize one repeat per pattern, shared by all consumers.
    private static ImageBrush Tile(int cell, IBrush light, IBrush dark)
    {
        var bounds = new Rect(0, 0, 2 * cell, 2 * cell);
        var tile = new RenderTargetBitmap(new PixelSize(2 * cell, 2 * cell));
        using (var dc = tile.CreateDrawingContext())
        {
            dc.FillRectangle(light, bounds);
            dc.FillRectangle(dark, new Rect(0, 0, cell, cell));
            dc.FillRectangle(dark, new Rect(cell, cell, cell, cell));
        }
        return new ImageBrush(tile) { DestinationRect = new RelativeRect(bounds, RelativeUnit.Absolute), TileMode = TileMode.Tile };
    }
}
