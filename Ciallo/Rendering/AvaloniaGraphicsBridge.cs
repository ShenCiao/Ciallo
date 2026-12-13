using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;

namespace Ciallo.Rendering;

// This is the only service-registration bridge to Avalonia's private rendering API.
// Observe the exact context passed to Skia, keeping Avalonia's native MetalDevice intact.
internal sealed class AvaloniaGraphicsBridge(
    IPlatformRenderInterface inner,
    Action<IPlatformGraphicsContext> onContextCreated,
    Action<Exception> onContextFailed) : IPlatformRenderInterface
{
    public static void Install(Action<IPlatformGraphicsContext> onContextCreated, Action<Exception> onContextFailed)
    {
        var inner = AvaloniaLocator.Current.GetRequiredService<IPlatformRenderInterface>();
        AvaloniaLocator.CurrentMutable.Bind<IPlatformRenderInterface>()
            .ToConstant(new AvaloniaGraphicsBridge(inner, onContextCreated, onContextFailed));
    }

    public IPlatformRenderInterfaceContext CreateBackendContext(IPlatformGraphicsContext? graphicsApiContext)
    {
        IPlatformRenderInterfaceContext? backend = null;
        try
        {
            backend = inner.CreateBackendContext(graphicsApiContext);
            if (graphicsApiContext is not null)
                onContextCreated(graphicsApiContext);
            return OperatingSystem.IsWindows() && graphicsApiContext != null
                ? new EditorRenderContext(backend) : backend;
        }
        catch (Exception error)
        {
            if (graphicsApiContext is not null)
                onContextFailed(error);
            backend?.Dispose();
            throw;
        }
    }

    public IGeometryImpl CreateEllipseGeometry(Rect rect) => inner.CreateEllipseGeometry(rect);
    public IGeometryImpl CreateLineGeometry(Point p1, Point p2) => inner.CreateLineGeometry(p1, p2);
    public IGeometryImpl CreateRectangleGeometry(Rect rect) => inner.CreateRectangleGeometry(rect);
    public IStreamGeometryBuilder CreateStreamGeometryBuilder(IGeometryImpl? source = null) =>
        inner.CreateStreamGeometryBuilder(source);
    public IGeometryImpl CreateGeometryGroup(FillRule fillRule, IReadOnlyList<IGeometryImpl> children) =>
        inner.CreateGeometryGroup(fillRule, children);
    public IGeometryImpl CreateCombinedGeometry(GeometryCombineMode combineMode, IGeometryImpl g1, IGeometryImpl g2) =>
        inner.CreateCombinedGeometry(combineMode, g1, g2);
    public IGeometryImpl BuildGlyphRunGeometry(GlyphRun glyphRun) => inner.BuildGlyphRunGeometry(glyphRun);
    public IRenderTargetBitmapImpl CreateRenderTargetBitmap(PixelSize size, Vector dpi) =>
        inner.CreateRenderTargetBitmap(size, dpi);
    public IWriteableBitmapImpl CreateWriteableBitmap(PixelSize size, Vector dpi, PixelFormat format, AlphaFormat alphaFormat) =>
        inner.CreateWriteableBitmap(size, dpi, format, alphaFormat);
    public IBitmapImpl LoadBitmap(string fileName) => inner.LoadBitmap(fileName);
    public IBitmapImpl LoadBitmap(Stream stream) => inner.LoadBitmap(stream);
    public IWriteableBitmapImpl LoadWriteableBitmapToWidth(Stream stream, int width,
        BitmapInterpolationMode interpolationMode = BitmapInterpolationMode.HighQuality) =>
        inner.LoadWriteableBitmapToWidth(stream, width, interpolationMode);
    public IWriteableBitmapImpl LoadWriteableBitmapToHeight(Stream stream, int height,
        BitmapInterpolationMode interpolationMode = BitmapInterpolationMode.HighQuality) =>
        inner.LoadWriteableBitmapToHeight(stream, height, interpolationMode);
    public IWriteableBitmapImpl LoadWriteableBitmap(string fileName) => inner.LoadWriteableBitmap(fileName);
    public IWriteableBitmapImpl LoadWriteableBitmap(Stream stream) => inner.LoadWriteableBitmap(stream);
    public IBitmapImpl LoadBitmapToWidth(Stream stream, int width,
        BitmapInterpolationMode interpolationMode = BitmapInterpolationMode.HighQuality) =>
        inner.LoadBitmapToWidth(stream, width, interpolationMode);
    public IBitmapImpl LoadBitmapToHeight(Stream stream, int height,
        BitmapInterpolationMode interpolationMode = BitmapInterpolationMode.HighQuality) =>
        inner.LoadBitmapToHeight(stream, height, interpolationMode);
    public IBitmapImpl ResizeBitmap(IBitmapImpl bitmapImpl, PixelSize destinationSize,
        BitmapInterpolationMode interpolationMode = BitmapInterpolationMode.HighQuality) =>
        inner.ResizeBitmap(bitmapImpl, destinationSize, interpolationMode);
    public IBitmapImpl LoadBitmap(PixelFormat format, AlphaFormat alphaFormat, nint data,
        PixelSize size, Vector dpi, int stride) => inner.LoadBitmap(format, alphaFormat, data, size, dpi, stride);
    public IGlyphRunImpl CreateGlyphRun(GlyphTypeface glyphTypeface, double fontRenderingEmSize,
        IReadOnlyList<GlyphInfo> glyphInfos, Point baselineOrigin) =>
        inner.CreateGlyphRun(glyphTypeface, fontRenderingEmSize, glyphInfos, baselineOrigin);
    public bool SupportsIndividualRoundRects => inner.SupportsIndividualRoundRects;
    public AlphaFormat DefaultAlphaFormat => inner.DefaultAlphaFormat;
    public PixelFormat DefaultPixelFormat => inner.DefaultPixelFormat;
    public bool IsSupportedBitmapPixelFormat(PixelFormat format) => inner.IsSupportedBitmapPixelFormat(format);
    public bool SupportsRegions => inner.SupportsRegions;
    public IPlatformRenderInterfaceRegion CreateRegion() => inner.CreateRegion();
}
