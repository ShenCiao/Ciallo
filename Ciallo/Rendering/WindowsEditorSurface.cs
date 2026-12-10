using Ciallo.Diagnostics;
using System.Collections.Concurrent;
using Avalonia.Vulkan;
using Ciallo.Rendering.Vulkan;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;

namespace Ciallo.Rendering;

// Re-route just registered main windows. Menus, dialogs and floating Dock windows keep Avalonia's target.
internal sealed class WindowsEditorSurface(INativePlatformHandleSurface owner, VulkanCanvasLoop editor) : IVulkanFrameSink
{
    private static readonly ConcurrentDictionary<nint, VulkanCanvasLoop> Editors = new();
    public nint Handle => owner.Handle;
    public string? HandleDescriptor => owner.HandleDescriptor;
    public PixelSize Size => owner.Size;
    public double Scaling => owner.Scaling;
    public bool IsReady => owner.IsReady;
    public void OnFrameRendered(VulkanImageInfo image) => editor.Publish(image);
    // Win32 Vulkan presentation may need the UI thread to process window messages. Never
    // synchronously wait for the compositor in WM_PAINT, including on native menu/tooltip HWNDs.
    public static IDisposable InstallDeferredPaint() =>
        TemplatedControl.TemplateAppliedEvent.AddClassHandler<TopLevel>((root, _) =>
        {
            root.PlatformImpl!.Paint = _ =>
            {
                DockResizeTrace.Mark(ResizePhase.EditorPaint);
                root.InvalidateVisual();
            };
        });

    public static VulkanCanvasLoop Attach(Window window, nint handle)
    {
        var editor = new VulkanCanvasLoop(handle);
        Editors[handle] = editor;
        window.PropertyChanged += (_, e) => { if (e.Property == Window.WindowStateProperty) editor.SetVisible(window.WindowState != WindowState.Minimized); };
        window.Closed += (_, _) => Editors.TryRemove(handle, out _);
        return editor;
    }
    public static IEnumerable<IPlatformRenderSurface> Map(IEnumerable<IPlatformRenderSurface> surfaces)
    {
        foreach (var surface in surfaces)
        {
            if (Dx11Editor.TryMap(surface, out var dx11)) { yield return dx11!; yield break; }
            if (surface is INativePlatformHandleSurface { HandleDescriptor: "HWND" } window)
            {
                if (Editors.TryGetValue(window.Handle, out var editor)) { yield return new WindowsEditorSurface(window, editor); continue; }
            }
            yield return surface;
        }
    }


}

internal sealed class EditorRenderContext(IPlatformRenderInterfaceContext inner) : IPlatformRenderInterfaceContext
{
    public IRenderTarget CreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces) => inner.CreateRenderTarget(WindowsEditorSurface.Map(surfaces));
    public bool IsReadyToCreateRenderTarget(IEnumerable<IPlatformRenderSurface> surfaces) => inner.IsReadyToCreateRenderTarget(WindowsEditorSurface.Map(surfaces));
    public bool IsLost => inner.IsLost;
    public IReadOnlyDictionary<Type, object> PublicFeatures => inner.PublicFeatures;
    public PixelSize? MaxOffscreenRenderTargetPixelSize => inner.MaxOffscreenRenderTargetPixelSize;
    public IDrawingContextLayerImpl CreateOffscreenRenderTarget(PixelSize size, Vector scaling, bool aa) => inner.CreateOffscreenRenderTarget(size, scaling, aa);
    public object? TryGetFeature(Type type) => inner.TryGetFeature(type);
    public void Dispose() => inner.Dispose();
}
