using System;
using Avalonia.Platform;
using Avalonia.Platform.Surfaces;
using Avalonia.Vulkan.Interop;
using Avalonia.Vulkan.UnmanagedInterop;

namespace Avalonia.Vulkan;

/// <summary>Opt a native window out of WSI. The compositor retains and incrementally updates one backing image.</summary>
public interface IVulkanFrameSink : INativePlatformHandleSurface, IVulkanRenderTargetPlatformSurface
{
    IVulkanRenderTarget IVulkanRenderTargetPlatformSurface.CreateRenderTarget(IVulkanPlatformGraphicsContext context) =>
        new VulkanFrameSinkTarget(context, this);

    /// <summary>Borrow the completed drawing on the device's main queue, not a CPU-completion notification.
    /// Enqueue any reads on that queue before returning, restoring ImageInfo.Layout. Never retain the source handle.</summary>
    void OnFrameRendered(VulkanImageInfo image);
}

internal sealed class VulkanFrameSinkTarget(IVulkanPlatformGraphicsContext context, IVulkanFrameSink sink) : IVulkanRenderTarget
{
    private readonly VulkanCommandBufferPool _pool = new(context, true);
    private VulkanImage? _backing;
    public PlatformRenderTargetState State => PlatformRenderTargetState.Ready;

    public IVulkanRenderSession BeginDraw()
    {
        var lease = context.EnsureCurrent();
        try
        {
            var size = sink.Size;
            if (_backing?.Size != size)
            {
                ReleaseImage();
                _backing = new VulkanImage(context, _pool, VkFormat.VK_FORMAT_B8G8R8A8_UNORM, size, 1);
            }
            return new Session(_backing, sink, lease);
        }
        catch { lease.Dispose(); throw; }
    }

    private sealed class Session(VulkanImage image, IVulkanFrameSink sink, IDisposable lease) : IVulkanRenderSession
    {
        public double Scaling { get; } = sink.Scaling;
        public PixelSize Size => image.Size;
        public bool IsYFlipped => true;
        public VulkanImageInfo ImageInfo => image.ImageInfo;
        public bool IsRgba => false;
        public void Dispose() { try { sink.OnFrameRendered(ImageInfo); } finally { lease.Dispose(); } }
    }

    private void ReleaseImage()
    {
        if (_backing == null) return;
        context.DeviceApi.QueueWaitIdle(context.MainQueueHandle).ThrowOnError("retire compositor image");
        _backing.Dispose(); _backing = null;
    }
    public void Dispose() { using (context.EnsureCurrent()) { ReleaseImage(); _pool.Dispose(); } }
}
