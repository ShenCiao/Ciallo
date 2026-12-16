using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Ciallo.Widget;

internal static class TransparencyGrid
{
    internal static readonly IBrush Thumbnail = Tile(8, Brushes.LightGray, Brushes.Gray);
    public static readonly IBrush Swatch = Tile(6,
        new ImmutableSolidColorBrush(Color.FromRgb(190, 190, 190)), new ImmutableSolidColorBrush(Color.FromRgb(135, 135, 135)));

    public static void DrawThumbnail(DrawingContext context, IImage image, Rect bounds)
    {
        // Fractional bounds must cover the same pixels in both layers. Otherwise the checker
        // shows through the antialiased outer edge even when the bitmap is fully opaque.
        using var edges = context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });
        context.FillRectangle(Thumbnail, bounds);
        context.DrawImage(image, bounds);
    }

    private static DrawingBrush Tile(int cell, IBrush light, IBrush dark)
    {
        var bounds = new Rect(0, 0, 2 * cell, 2 * cell);
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.FillRectangle(light, bounds);
            dc.FillRectangle(dark, new Rect(0, 0, cell, cell));
            dc.FillRectangle(dark, new Rect(cell, cell, cell, cell));
        }
        return new DrawingBrush(drawing) { DestinationRect = new RelativeRect(bounds, RelativeUnit.Absolute), TileMode = TileMode.Tile };
    }
}
