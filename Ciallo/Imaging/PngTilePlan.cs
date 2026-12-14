using System.Numerics;
using Avalonia;
using Ciallo.Rendering;

namespace Ciallo.Imaging;

internal sealed record PngTilePlan(PixelSize Image, PixelSize Tile, int WorkingTargets)
{
    private const long TargetBudget = 1536L << 20, BandBudget = 64L << 20;
    public int Columns => (Image.Width - 1) / Tile.Width + 1;
    public int Bands => (Image.Height - 1) / Tile.Height + 1;
    public long EstimatedGpuBytes => (long)Tile.Width * Tile.Height * BytesPerPixel(WorkingTargets);
    public int BandBytes => Columns == 1 || Tile.Height == 1 ? 0 : checked(Image.Width * Tile.Height * 4);
    private static long BytesPerPixel(int targets) => 8L * targets + 4 + 4; // RGBA16F layers, RGBA8 output and staging.

    public static PngTilePlan For(PixelSize image, CanvasPresentation scene)
    {
        int targets = scene.Content.Playback.TargetCount + (scene.Underlay?.Playback.TargetCount ?? 0) + (scene.Overlay?.Playback.TargetCount ?? 0);
        long pixels = TargetBudget / BytesPerPixel(targets);
        int w = Math.Min(image.Width, 4096), h = Math.Min(image.Height, 4096);
        if ((long)w * h > pixels)
        {
            w = Math.Min(w, (int)Math.Sqrt(pixels));
            h = (int)Math.Min(h, pixels / w);
        }
        if (w < image.Width) h = (int)Math.Min(h, Math.Max(1, BandBudget / (4L * image.Width)));
        return new(image, new(w, h), targets);
    }

    public CanvasSubmission At(CanvasSubmission frame, int x, int y)
    {
        // The physical tile stays the same size at the right/bottom edge. Crop only after readback.
        var offset = new Vector2((float)((Image.Width - Tile.Width) * .5 - x), (float)((Image.Height - Tile.Height) * .5 - y));
        return frame with { Size = Tile, Camera = frame.Camera.Pan(offset) };
    }
}
