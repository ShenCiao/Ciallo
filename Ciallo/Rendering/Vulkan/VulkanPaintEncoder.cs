using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;
using Cmd = Silk.NET.Vulkan.CommandBuffer;

namespace Ciallo.Rendering.Vulkan;

internal abstract unsafe class VulkanPaintEncoder(VulkanGraphicsDevice gpu, Extent2D extent, CanvasBuffer view)
{
    protected readonly VulkanGraphicsDevice _gpu = gpu;
    protected Vk Api => _gpu.Vk;
    protected Device Device => _gpu.Native;
    protected readonly CanvasBuffer _view = view;
    protected readonly VulkanPaintPipelines _pipelines = gpu.PaintPipelines.Value;
    protected DescriptorPool _pool;
    public readonly Extent2D Extent = extent;
    public ulong InputsReadyAt { get; protected set; }
    protected void IncludeUpload(ulong value) => InputsReadyAt = Math.Max(InputsReadyAt, value);

    protected DescriptorSet Set(DescriptorSetLayout layout) => Set(layout, _pool);
    protected DescriptorSet Set(DescriptorSetLayout layout, DescriptorPool pool)
    {
        var info = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = pool, DescriptorSetCount = 1, PSetLayouts = &layout };
        DescriptorSet set; Check(Api.AllocateDescriptorSets(Device, &info, &set), "allocate paint descriptor"); return set;
    }
    protected DescriptorSet ImageSet(DescriptorPool pool, CanvasAttachment source, CanvasAttachment? backdrop, bool raw = false)
    {
        var set = Set(_pipelines.ImagesSet, pool);
        BindImage(set, 0, source, raw);
        if (backdrop != null) BindImage(set, 1, backdrop, raw);
        BindSamplerAndCamera(set);
        return set;
    }
    protected void BindSamplerAndCamera(DescriptorSet set)
    {
        var sampler = new DescriptorImageInfo { Sampler = _pipelines.BrushSampler };
        var sampling = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = 3, DescriptorType = DescriptorType.Sampler, DescriptorCount = 1, PImageInfo = &sampler };
        Api.UpdateDescriptorSets(Device, 1, &sampling, 0, null);
        var camera = new DescriptorBufferInfo(_view.Buffer, 0, _view.Size);
        var cameraBinding = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = 2, DescriptorType = DescriptorType.UniformBuffer, DescriptorCount = 1, PBufferInfo = &camera };
        Api.UpdateDescriptorSets(Device, 1, &cameraBinding, 0, null);
    }
    protected void BindImage(DescriptorSet set, uint binding, CanvasAttachment image, bool raw = false)
    {
        IncludeUpload(image.ReadyAt);
        var info = new DescriptorImageInfo(default, raw ? image.RawView : image.View, ImageLayout.ShaderReadOnlyOptimal);
        var write = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = binding, DescriptorType = DescriptorType.SampledImage, DescriptorCount = 1, PImageInfo = &info };
        Api.UpdateDescriptorSets(Device, 1, &write, 0, null);
    }
    private const PipelineStageFlags2 ColorStage = PipelineStageFlags2.ColorAttachmentOutputBit;
    private const PipelineStageFlags2 SampleStage = PipelineStageFlags2.FragmentShaderBit;
    private const AccessFlags2 ColorWrite = AccessFlags2.ColorAttachmentWriteBit;
    private const AccessFlags2 SampleRead = AccessFlags2.ShaderSampledReadBit;

    private void Transition(Cmd cmd, Image image, ImageLayout oldLayout, ImageLayout newLayout,
        PipelineStageFlags2 srcStage, AccessFlags2 srcAccess, PipelineStageFlags2 dstStage, AccessFlags2 dstAccess)
    {
        var barrier = new ImageMemoryBarrier2
        {
            SType = StructureType.ImageMemoryBarrier2,
            SrcStageMask = srcStage, SrcAccessMask = srcAccess, DstStageMask = dstStage, DstAccessMask = dstAccess,
            OldLayout = oldLayout, NewLayout = newLayout, Image = image, SubresourceRange = CanvasAttachment.ColorRange,
            SrcQueueFamilyIndex = Vk.QueueFamilyIgnored, DstQueueFamilyIndex = Vk.QueueFamilyIgnored
        };
        var dependency = new DependencyInfo { SType = StructureType.DependencyInfo, ImageMemoryBarrierCount = 1, PImageMemoryBarriers = &barrier };
        Api.CmdPipelineBarrier2(cmd, &dependency);
    }

    protected void Begin(Cmd cmd, CanvasAttachment target, AttachmentLoadOp load, Rect2D area, bool secondary = false)
    {
        var previous = load == AttachmentLoadOp.Load ? ImageLayout.ShaderReadOnlyOptimal : ImageLayout.Undefined;
        // A reused layer slot may still have a fragment read pending even when its old pixels are discarded.
        Transition(cmd, target.Image, previous, ImageLayout.ColorAttachmentOptimal,
            SampleStage | ColorStage | PipelineStageFlags2.TransferBit, SampleRead | ColorWrite | AccessFlags2.TransferReadBit,
            ColorStage, AccessFlags2.ColorAttachmentReadBit | ColorWrite);
        var color = new RenderingAttachmentInfo
        {
            SType = StructureType.RenderingAttachmentInfo, ImageView = target.RenderView.Handle == 0 ? target.View : target.RenderView,
            ImageLayout = ImageLayout.ColorAttachmentOptimal, LoadOp = load, StoreOp = AttachmentStoreOp.Store
        };
        var rendering = new RenderingInfo
        {
            SType = StructureType.RenderingInfo, RenderArea = area, LayerCount = 1,
            Flags = secondary ? RenderingFlags.ContentsSecondaryCommandBuffersBit : 0,
            ColorAttachmentCount = 1, PColorAttachments = &color
        };
        Api.CmdBeginRendering(cmd, &rendering);
    }

    protected void End(Cmd cmd, CanvasAttachment target, ImageLayout next)
    {
        Api.CmdEndRendering(cmd);
        (PipelineStageFlags2 stage, AccessFlags2 access) = next switch
        {
            ImageLayout.ShaderReadOnlyOptimal => (SampleStage, SampleRead),
            ImageLayout.TransferSrcOptimal => (PipelineStageFlags2.TransferBit, AccessFlags2.TransferReadBit),
            _ => throw new ArgumentOutOfRangeException(nameof(next))
        };
        Transition(cmd, target.Image, ImageLayout.ColorAttachmentOptimal, next, ColorStage, ColorWrite, stage, access);
    }
    protected void Bind(Cmd cmd, PipelineLayout layout, DescriptorSet set) => Api.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, layout, 0, 1, &set, 0, null);
    protected Rect2D SetArea(Cmd cmd, Extent2D visible)
    {
        var area = new Rect2D(default, visible);
        var viewport = new Viewport(0, 0, visible.Width, visible.Height, 0, 1);
        Api.CmdSetViewport(cmd, 0, 1, &viewport);
        Api.CmdSetScissor(cmd, 0, 1, &area);
        return area;
    }
}
