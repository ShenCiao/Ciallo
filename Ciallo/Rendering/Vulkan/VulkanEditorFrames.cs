using Avalonia;
using Avalonia.Vulkan;
using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;
using Semaphore = Silk.NET.Vulkan.Semaphore;

namespace Ciallo.Rendering.Vulkan;

// One compositor writer and one presentation reader. The reader changes slots only after its
// preceding frame fence. An unpublished copy never holds up a frame using the previous slot.
internal sealed unsafe class VulkanEditorFrames(VulkanGraphicsDevice gpu) : IDisposable
{
    internal sealed class Slot(VulkanGraphicsDevice gpu) : IDisposable
    {
        public CanvasAttachment? Image;
        public PixelSize Size;
        public readonly CanvasFrame Copy = new(gpu);
        public Semaphore Ready;
        public bool NeedsWait;
        public long Version;
        public void Dispose() { Copy.Dispose(); Image?.Dispose(); gpu.Vk.DestroySemaphore(gpu.Native, Ready, null); }
    }
    private readonly Slot[] _slots = [new(gpu), new(gpu), new(gpu)];
    private readonly object _gate = new();
    private Slot? _reading, _writing;
    private long _version;
    public Slot? Select(out bool pending)
    {
        lock (_gate)
        {
            foreach (var s in _slots)
                if (s != _writing && s.Version > (_reading?.Version ?? 0) && s.Copy.IsComplete) _reading = s;
            pending = (_reading?.Version ?? 0) < _version;
            return _reading;
        }
    }
    public void Publish(VulkanImageInfo source)
    {
        Slot s;
        lock (_gate)
        {
            s = _slots[0] == _reading ? _slots[1] : _slots[0];
            foreach (var candidate in _slots)
                if (candidate != _reading && candidate.Version < s.Version) s = candidate;
            _writing = s;
        }
        s.Copy.Wait();
        // A skipped publication signalled its semaphore but nobody consumed the signal.
        if (s.NeedsWait) { gpu.Vk.DestroySemaphore(gpu.Native, s.Ready, null); s.Ready = default; }
        if (s.Ready.Handle == 0)
        {
            var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
            Check(gpu.Vk.CreateSemaphore(gpu.Native, in info, null, out s.Ready), "create editor publication semaphore");
        }
        var extent = new Extent2D((uint)source.PixelSize.Width, (uint)source.PixelSize.Height);
        if (s.Size != source.PixelSize)
        {
            s.Image?.Dispose(); s.Image = new(gpu, extent, (Format)source.Format); s.Size = source.PixelSize;
            gpu.Labels?.Name(ObjectType.Image, s.Image.Image.Handle, $"Editor UI slot {Array.IndexOf(_slots, s)}");
        }
        s.Copy.Begin(); var cmd = s.Copy.Cmd; var src = new Image(source.Handle); var dst = s.Image!.Image;
        var attachment = ImageLayout.ColorAttachmentOptimal; var transfer = PipelineStageFlags2.AllTransferBit;
        var color = PipelineStageFlags2.ColorAttachmentOutputBit; var write = AccessFlags2.ColorAttachmentWriteBit;
        void Barrier(Image image, ImageLayout before, ImageLayout after, PipelineStageFlags2 from, AccessFlags2 reads, PipelineStageFlags2 to, AccessFlags2 writes)
        {
            var b = new ImageMemoryBarrier2 { SType = StructureType.ImageMemoryBarrier2, SrcStageMask = from, SrcAccessMask = reads, DstStageMask = to, DstAccessMask = writes, OldLayout = before, NewLayout = after, SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored, Image = image, SubresourceRange = CanvasAttachment.ColorRange };
            var dep = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = 1, PImageMemoryBarriers = &b }; gpu.Vk.CmdPipelineBarrier2(cmd, in dep);
        }
        Barrier(src, attachment, ImageLayout.TransferSrcOptimal, color, write, transfer, AccessFlags2.TransferReadBit);
        Barrier(dst, ImageLayout.Undefined, ImageLayout.TransferDstOptimal, 0, 0, transfer, AccessFlags2.TransferWriteBit);
        var sub = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1);
        var copy = new ImageCopy { SrcSubresource = sub, DstSubresource = sub, Extent = new(extent.Width, extent.Height, 1) };
        gpu.Vk.CmdCopyImage(cmd, src, ImageLayout.TransferSrcOptimal, dst, ImageLayout.TransferDstOptimal, 1, in copy);
        Barrier(src, ImageLayout.TransferSrcOptimal, attachment, transfer, AccessFlags2.TransferReadBit, color, write | AccessFlags2.ColorAttachmentReadBit);
        Barrier(dst, ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, transfer, AccessFlags2.TransferWriteBit, 0, 0);
        s.Copy.End(); s.Copy.Submit(finished: s.Ready, operation: "publish editor texture");
        lock (_gate) { s.NeedsWait = true; s.Version = ++_version; _writing = null; }
    }
    public void Dispose() { foreach (var s in _slots) s.Dispose(); }
}
