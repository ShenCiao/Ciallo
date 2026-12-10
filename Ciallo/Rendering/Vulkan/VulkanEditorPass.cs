using System.Numerics;
using Avalonia;
using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;
using Cmd = Silk.NET.Vulkan.CommandBuffer;

namespace Ciallo.Rendering.Vulkan;

internal readonly record struct NavigatorGuide(Vector4 Clip, Vector2 Origin, float Fit, float Stroke);

internal sealed unsafe class VulkanEditorPass : VulkanPaintEncoder, IDisposable
{
    private readonly record struct Constants(Vector2 Origin, Vector2 Size, Vector4 Clip, Vector2 Center, Vector2 HalfSize, Vector2 Right, float Stroke, float Pad);
    private readonly DescriptorSet _set;
    private readonly Pipeline _pipeline;
    private (CanvasAttachment? Ui, CanvasAttachment? Art) _bound;
    public VulkanEditorPass(VulkanGraphicsDevice gpu, Extent2D extent, Format format) : base(gpu, extent, new(gpu, (ulong)sizeof(Constants), BufferUsageFlags.UniformBufferBit))
    {
        var sizes = stackalloc DescriptorPoolSize[2] { new(DescriptorType.SampledImage, 3), new(DescriptorType.UniformBuffer, 1) };
        var info = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = 2, PPoolSizes = sizes };
        Check(Api.CreateDescriptorPool(Device, in info, null, out _pool), "create editor descriptors");
        _pipeline = _pipelines.CreateEditorPipeline(format);
        gpu.Labels?.Name(ObjectType.Pipeline, _pipeline.Handle, "Window composite");
        _set = Set(_pipelines.OutputSet);
        var buffer = new DescriptorBufferInfo(_view.Buffer, 0, _view.Size);
        var write = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = _set, DstBinding = 2, DescriptorType = DescriptorType.UniformBuffer, DescriptorCount = 1, PBufferInfo = &buffer };
        Api.UpdateDescriptorSets(Device, 1, &write, 0, null);
    }
    public bool Update(CanvasAttachment ui, CanvasAttachment? art, CanvasView view)
    {
        bool changed = _bound != (ui, art);
        if (changed)
        {
            BindImage(_set, 0, ui);
            BindImage(_set, 1, art ?? ui);
            _bound = (ui, art);
        }
        var g = view.Guide; var size = art == null ? Vector2.Zero : new Vector2(view.Size.Width, view.Size.Height);
        var center = g.Origin + view.Camera.Center * g.Fit;
        *(Constants*)_view.Mapped = new(view.Origin, size, g.Clip, new(MathF.Round(center.X), MathF.Round(center.Y)),
            g.Stroke == 0 ? default : size * (g.Fit / view.Camera.Zoom) * .5f, view.Camera.Basis.Right, art == null ? 0 : g.Stroke, 0);
        return changed;
    }
    public void Record(Cmd cmd, CanvasAttachment target)
    {
        var area = SetArea(cmd, Extent); Begin(cmd, target, AttachmentLoadOp.DontCare, area);
        Api.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipeline); Bind(cmd, _pipelines.OutputLayout, _set);
        Api.CmdDraw(cmd, 3, 1, 0, 0); End(cmd, target, ImageLayout.PresentSrcKhr);
    }
    public void Dispose() { Api.DestroyPipeline(Device, _pipeline, null); Api.DestroyDescriptorPool(Device, _pool, null); _view.Dispose(); }
}
