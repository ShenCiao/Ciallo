using Avalonia;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;

namespace Ciallo.Rendering;

internal sealed class EditorRenderContext(IPlatformRenderInterfaceContext inner) : IPlatformRenderInterfaceContext
{
    // Only main windows use our DX11 target. Keep Avalonia's surfaces for menus, dialogs and floating docks.
    private static IEnumerable<IPlatformRenderSurface> Map(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        foreach (var surface in surfaces)
        {
            if (Dx11Editor.TryMap(surface, out var editor))
            {
                yield return editor!;
                yield break;
            }
            yield return surface;
        }
    }

    public IRenderTarget CreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces) => inner.CreateRenderTarget(Map(surfaces));
    public bool IsReadyToCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces) => inner.IsReadyToCreateRenderTarget(Map(surfaces));
    public bool IsLost => inner.IsLost;
    public IReadOnlyDictionary<Type, object> PublicFeatures => inner.PublicFeatures;
    public PixelSize? MaxOffscreenRenderTargetPixelSize => inner.MaxOffscreenRenderTargetPixelSize;
    public IDrawingContextLayerImpl CreateOffscreenRenderTarget(PixelSize size, Vector scaling, bool aa) => inner.CreateOffscreenRenderTarget(size, scaling, aa);
    public object? TryGetFeature(Type type) => inner.TryGetFeature(type);
    public void Dispose() => inner.Dispose();
}
