using Silk.NET.Vulkan;

namespace Ciallo.Rendering.Vulkan;

internal sealed unsafe class VulkanFrameReadback(VulkanGraphicsDevice gpu, int width, int height) : FrameReadback(gpu)
{
    private readonly Extent2D _extent = new((uint)width, (uint)height);
    private readonly CanvasFrame _frame = new(gpu);
    private readonly CanvasAttachment _output = new(gpu, new((uint)width,(uint)height), Format.R8G8B8A8Unorm);
    private readonly CanvasBuffer _pixels = new(gpu, checked((ulong)width*(ulong)height*4), BufferUsageFlags.TransferDstBit);
    private VulkanPaintViewport? _viewport;
    protected override void Render(CanvasSubmission frame, Span<byte> rgba)
    {
        var scene = frame.Scene;
        _viewport ??= new(gpu, scene.Content.Vulkan, _extent, Format.R8G8B8A8Unorm, ImageLayout.TransferSrcOptimal, scene.Content.Playback, prewarm: false);
        _viewport.SetScene(scene.Content.Vulkan, scene.Content.Playback, scene.Overlay?.Vulkan, scene.Underlay?.Vulkan);
        _viewport.PrepareFrame(scene.Frames);
        _viewport.SetCamera(frame.Camera, _extent, frame.Seconds);
        _frame.Begin();
        _viewport.RecordOutput(_frame.Cmd, _output, _extent);
        var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(_extent.Width,_extent.Height,1) };
        gpu.Vk.CmdCopyImageToBuffer(_frame.Cmd, _output.Image, ImageLayout.TransferSrcOptimal, _pixels.Buffer, 1, in copy);
        var host = new MemoryBarrier2 { SType = StructureType.MemoryBarrier2, SrcStageMask = PipelineStageFlags2.CopyBit,
            SrcAccessMask = AccessFlags2.TransferWriteBit, DstStageMask = PipelineStageFlags2.HostBit, DstAccessMask = AccessFlags2.HostReadBit };
        var dependency = new DependencyInfo { SType = StructureType.DependencyInfo, MemoryBarrierCount = 1, PMemoryBarriers = &host };
        gpu.Vk.CmdPipelineBarrier2(_frame.Cmd, &dependency);
        _frame.End(); _frame.Submit(layers: _viewport.PrepareSubmission(_extent)); _frame.Wait();
        new ReadOnlySpan<byte>(_pixels.Mapped, rgba.Length).CopyTo(rgba);
    }
    protected override void ReleaseOutput() { _viewport?.Dispose(); _output.Dispose(); _pixels.Dispose(); _frame.Dispose(); }
}
