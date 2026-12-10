using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Ciallo.GuiControl;

// Punch the canvas through the editor layer in ordinary visual-tree order. Controls above it
// still contribute their antialiased/premultiplied pixels to the final window.
internal sealed class CanvasCutout(Rect bounds) : ICustomDrawOperation
{
    public Rect Bounds => bounds;
    public bool HitTest(Point p) => Bounds.Contains(p);
    public bool Equals(ICustomDrawOperation? other) => other is CanvasCutout cut && cut.Bounds == Bounds;
    public void Dispose() { }
    public void Render(ImmediateDrawingContext context)
    {
        using var lease = ((ISkiaSharpApiLeaseFeature)context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature))!).Lease();
        using var paint = new SKPaint { BlendMode = SKBlendMode.Clear };
        lease.SkCanvas.DrawRect(0, 0, (float)Bounds.Width, (float)Bounds.Height, paint);
    }
}
