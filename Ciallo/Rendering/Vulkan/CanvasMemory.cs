using Silk.NET.Vulkan;
using VmaApi = Vortice.Vulkan.Vma;
using Vma = Vortice.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;
using Buffer = Silk.NET.Vulkan.Buffer;

namespace Ciallo.Rendering.Vulkan;

internal static unsafe class CanvasMemory
{
    private static readonly Vma.VkResult Loader = Vma.Vulkan.vkInitialize();

    public static Vma.VmaAllocator CreateAllocator(VulkanGraphicsDevice gpu)
    {
        Check((Result)Loader, "initialize Vulkan loader for VMA");
        var info = new Vma.VmaAllocatorCreateInfo
        {
            instance = new(gpu.VkInstance.Handle),
            physicalDevice = new(gpu.Physical.Handle),
            device = new(gpu.Native.Handle),
            vulkanApiVersion = new(VulkanInstance.RequiredApiVersion)
        };
        Check((Result)VmaApi.vmaCreateAllocator(in info, out var allocator), "create Vulkan memory allocator");
        return allocator;
    }
}

internal sealed unsafe class CanvasBuffer : IDisposable
{
    private readonly Vma.VmaAllocator _allocator;
    private readonly Vma.VmaAllocation _allocation;
    public readonly Buffer Buffer;
    internal ulong PageUpload; // Immutable geometry pages may be reused by a later scene.
    public readonly ulong Size;
    public readonly void* Mapped;

    private readonly CanvasBuffer? _staging;
    internal enum Storage { Mapped, Resident, Editable }
    public CanvasBuffer(VulkanGraphicsDevice gpu, ulong size, BufferUsageFlags flags, Storage storage = Storage.Mapped)
    {
        _allocator = gpu.Allocator;
        Size = Math.Max(size, 64);
        bool readback = flags == BufferUsageFlags.TransferDstBit;
        if (storage != Storage.Mapped) flags |= BufferUsageFlags.TransferDstBit;
        var bufferInfo = new Vma.VkBufferCreateInfo { size = Size, usage = (Vma.VkBufferUsageFlags)flags };
        var memory = new Vma.VmaAllocationCreateInfo
        {
            usage = readback ? Vma.VmaMemoryUsage.AutoPreferHost : Vma.VmaMemoryUsage.AutoPreferDevice,
            flags = Vma.VmaAllocationCreateFlags.Mapped | (readback ? Vma.VmaAllocationCreateFlags.HostAccessRandom : Vma.VmaAllocationCreateFlags.HostAccessSequentialWrite),
            requiredFlags = Vma.VkMemoryPropertyFlags.HostVisible | Vma.VkMemoryPropertyFlags.HostCoherent,
            preferredFlags = readback ? Vma.VkMemoryPropertyFlags.HostCached : Vma.VkMemoryPropertyFlags.DeviceLocal
        };
        if (storage == Storage.Resident) memory = new() { usage = Vma.VmaMemoryUsage.AutoPreferDevice, requiredFlags = Vma.VkMemoryPropertyFlags.DeviceLocal };
        if (storage == Storage.Editable)
        {
            memory.requiredFlags = Vma.VkMemoryPropertyFlags.DeviceLocal;
            memory.preferredFlags = Vma.VkMemoryPropertyFlags.HostVisible | Vma.VkMemoryPropertyFlags.HostCoherent;
            memory.flags |= Vma.VmaAllocationCreateFlags.HostAccessAllowTransferInstead;
        }
        Check((Result)VmaApi.vmaCreateBuffer(_allocator, &bufferInfo, &memory, out var buffer, out _allocation, out var allocationInfo), "allocate canvas buffer");
        Buffer = new(buffer.Handle);
        Mapped = allocationInfo.pMappedData;
        if (storage == Storage.Editable && Mapped == null)
        {
            _staging = new(gpu, Size, BufferUsageFlags.TransferSrcBit);
            Mapped = _staging.Mapped;
        }
    }

    // Editable geometry stays device-local even when this heap cannot be mapped. Copy only on an edit.
    public ulong Publish(VulkanGraphicsDevice gpu, ulong size, ulong offset = 0)
    {
        if (size == 0) return 0;
        if (_staging == null)
        {
            Check((Result)VmaApi.vmaFlushAllocation(_allocator, _allocation, offset, size), "publish mapped canvas geometry");
            return 0;
        }
        using var frame = new CanvasFrame(gpu);
        frame.Begin();
        var copy = new BufferCopy(offset, offset, size);
        gpu.Vk.CmdCopyBuffer(frame.Cmd, _staging.Buffer, Buffer, 1, in copy);
        return frame.FinishBufferUpload();
    }

    public byte[] Read(int size) => new ReadOnlySpan<byte>(Mapped, size).ToArray();

    public void Dispose() { _staging?.Dispose(); VmaApi.vmaDestroyBuffer(_allocator, new(Buffer.Handle), _allocation); }
}

internal sealed unsafe class CanvasAttachment : IDisposable
{
    private readonly VulkanGraphicsDevice _gpu;
    private readonly Vma.VmaAllocation _allocation;
    public readonly Image Image;
    internal ulong ReadyAt; // Editor timeline value for the immutable texture contents.
    public readonly ImageView View, RawView, RenderView;
    internal const ImageUsageFlags Usage = ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.SampledBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit;
    public static ImageSubresourceRange ColorRange => new(ImageAspectFlags.ColorBit, 0, 1, 0, 1);
    public CanvasAttachment(VulkanGraphicsDevice gpu, Extent2D extent, Format format, Image swapchainImage = default, uint textureLevels = 0, bool renderableTexture = false)
    {
        _gpu = gpu;
        try
        {
            if (swapchainImage.Handle != 0) Image = swapchainImage;
            else
            {
                var ii = new ImageCreateInfo
                {
                    SType = StructureType.ImageCreateInfo,
                    ImageType = ImageType.Type2D,
                    Flags = textureLevels != 0 ? ImageCreateFlags.CreateMutableFormatBit : 0,
                    Format = format,
                    Extent = new(extent.Width, extent.Height, 1),
                    MipLevels = Math.Max(1u, textureLevels),
                    ArrayLayers = 1,
                    Samples = SampleCountFlags.Count1Bit,
                    Tiling = ImageTiling.Optimal,
                    Usage = Usage
                };
                var memory = new Vma.VmaAllocationCreateInfo { usage = Vma.VmaMemoryUsage.AutoPreferDevice, requiredFlags = Vma.VkMemoryPropertyFlags.DeviceLocal };
                // Both bindings describe the native VkImageCreateInfo ABI.
                Check((Result)VmaApi.vmaCreateImage(gpu.Allocator, (Vma.VkImageCreateInfo*)&ii, &memory, out var image, out _allocation, out _), "allocate layer image");
                Image = new(image.Handle);
            }
            var vi = new ImageViewCreateInfo { SType = StructureType.ImageViewCreateInfo, Image = Image, Format = format, ViewType = ImageViewType.Type2D, SubresourceRange = ColorRange };
            if (textureLevels != 0)
            {
                if (renderableTexture)
                    Check(gpu.Vk.CreateImageView(gpu.Native, in vi, null, out RenderView), "create viewport output view");
                vi.SubresourceRange.LevelCount = textureLevels;
                Check(gpu.Vk.CreateImageView(gpu.Native, in vi, null, out RawView), "create linear brush image view");
                vi.Format = Format.R8G8B8A8Srgb;
            }
            Check(gpu.Vk.CreateImageView(gpu.Native, in vi, null, out View), "create canvas image view");
        }
        catch { Dispose(); throw; }
    }
    public static CanvasAttachment Upload(VulkanGraphicsDevice gpu, Data.ImageTexture data)
    {
        var size = new Extent2D((uint)data.Width, (uint)data.Height);
        uint levels = data.Levels;
        var texture = new CanvasAttachment(gpu, size, Format.R8G8B8A8Unorm, textureLevels: levels);
        using var staging = new CanvasBuffer(gpu, (ulong)data.Pixels.Length, BufferUsageFlags.TransferSrcBit);
        data.Pixels.CopyTo(new Span<byte>(staging.Mapped, data.Pixels.Length));
        using var frame = new CanvasFrame(gpu);
        frame.Begin();
        texture.Barrier(frame, 0, levels, ImageLayout.Undefined, ImageLayout.TransferDstOptimal, 0, 0, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit);
        var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(size.Width, size.Height, 1) };
        gpu.Vk.CmdCopyBufferToImage(frame.Cmd, staging.Buffer, texture.Image, ImageLayout.TransferDstOptimal, 1, in copy);
        texture.GenerateMips(frame, data.Width, data.Height, levels);
        frame.End();
        texture.ReadyAt = frame.FinishUpload();
        return texture;
    }
    private void Barrier(CanvasFrame frame, uint level, uint count, ImageLayout before, ImageLayout after, PipelineStageFlags2 src, AccessFlags2 srcAccess, PipelineStageFlags2 dst, AccessFlags2 dstAccess)
    {
        var barrier = new ImageMemoryBarrier2 { SType = StructureType.ImageMemoryBarrier2, Image = Image,
            SubresourceRange = new(ImageAspectFlags.ColorBit, level, count, 0, 1), OldLayout = before, NewLayout = after, SrcStageMask = src, SrcAccessMask = srcAccess,
            DstStageMask = dst, DstAccessMask = dstAccess, SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored };
        var dependency = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = 1, PImageMemoryBarriers = &barrier };
        _gpu.Vk.CmdPipelineBarrier2(frame.Cmd, &dependency);
    }

    private void GenerateMips(CanvasFrame frame, int width, int height, uint levels, ImageLayout baseLayout = ImageLayout.TransferDstOptimal)
    {
        int w = width, h = height;
        for (uint i = 1; i < levels; i++)
        {
            Barrier(frame, i-1, 1, i == 1 ? baseLayout : ImageLayout.TransferDstOptimal, ImageLayout.TransferSrcOptimal, PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryWriteBit,
                PipelineStageFlags2.BlitBit, AccessFlags2.TransferReadBit);
            var blit = new ImageBlit { SrcSubresource = new(ImageAspectFlags.ColorBit, i-1, 0, 1), DstSubresource = new(ImageAspectFlags.ColorBit, i, 0, 1) };
            blit.SrcOffsets[1] = new(w, h, 1);
            w = Math.Max(1, w/2); h = Math.Max(1,h/2); blit.DstOffsets[1] = new(w,h,1);
            _gpu.Vk.CmdBlitImage(frame.Cmd, Image, ImageLayout.TransferSrcOptimal, Image, ImageLayout.TransferDstOptimal, 1, in blit, Filter.Linear);
        }
        if (levels > 1) Barrier(frame, 0, levels-1, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlags2.AllTransferBit,
            AccessFlags2.TransferReadBit | AccessFlags2.TransferWriteBit, PipelineStageFlags2.FragmentShaderBit, AccessFlags2.ShaderSampledReadBit);
        Barrier(frame, levels-1, 1, levels == 1 ? baseLayout : ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryWriteBit,
            PipelineStageFlags2.FragmentShaderBit, AccessFlags2.ShaderSampledReadBit);
    }

    // Mip zero is already shader-readable. Finish the chain in the same render submission.
    internal void RecordRenderedMips(CanvasFrame frame, int width, int height, uint levels)
    {
        if (levels == 1) return;
        Barrier(frame, 1, levels-1, ImageLayout.Undefined, ImageLayout.TransferDstOptimal,
            0, 0, PipelineStageFlags2.AllTransferBit, AccessFlags2.TransferWriteBit);
        GenerateMips(frame, width, height, levels, ImageLayout.ShaderReadOnlyOptimal);
    }

    internal byte[] ReadPixels(int width, int height)
    {
        // Explicit CPU read only: no canvas queue may sample mip zero during its layout transition.
        using var queue = _gpu.LockQueue();
        using var canvas = _gpu.LockCanvasQueue();
        Check(_gpu.Vk.DeviceWaitIdle(_gpu.Native), "synchronize texture readback");
        using var frame = new CanvasFrame(_gpu);
        using var buffer = new CanvasBuffer(_gpu, checked((ulong)width*(ulong)height*4), BufferUsageFlags.TransferDstBit);
        frame.Begin();
        Barrier(frame, 0, 1, ImageLayout.ShaderReadOnlyOptimal, ImageLayout.TransferSrcOptimal,
            PipelineStageFlags2.AllCommandsBit, AccessFlags2.MemoryReadBit | AccessFlags2.MemoryWriteBit,
            PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit);
        var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new((uint)width,(uint)height,1) };
        _gpu.Vk.CmdCopyImageToBuffer(frame.Cmd, Image, ImageLayout.TransferSrcOptimal, buffer.Buffer, 1, &copy);
        Barrier(frame, 0, 1, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlags2.CopyBit, AccessFlags2.TransferReadBit, PipelineStageFlags2.FragmentShaderBit, AccessFlags2.ShaderSampledReadBit);
        frame.End(); _gpu.AfterReadback = frame.FinishUpload();
        return buffer.Read(checked(width*height*4));
    }
    public void Dispose()
    {
        _gpu.Vk.DestroyImageView(_gpu.Native, RenderView, null);
        _gpu.Vk.DestroyImageView(_gpu.Native, RawView, null);
        _gpu.Vk.DestroyImageView(_gpu.Native, View, null);
        if (_allocation.IsNotNull) VmaApi.vmaDestroyImage(_gpu.Allocator, new(Image.Handle), _allocation);
    }
}
