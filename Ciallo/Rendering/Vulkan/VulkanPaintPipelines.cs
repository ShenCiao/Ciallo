using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;

namespace Ciallo.Rendering.Vulkan;

// Canvas pipelines use one color attachment, one sample, and a dynamic viewport/scissor.
internal sealed unsafe class VulkanPaintPipelines : IDisposable
{
    internal const Format WorkingFormat = Format.R16G16B16A16Sfloat;
    internal const ShaderStageFlags Both = ShaderStageFlags.VertexBit | ShaderStageFlags.FragmentBit;
    private readonly VulkanGraphicsDevice _gpu;
    private Vk Api => _gpu.Vk;
    private Device Device => _gpu.Native;
    public readonly DescriptorSetLayout GeometrySet, ImagesSet, ImageDrawSet, OutputSet;
    public readonly PipelineLayout GeometryLayout, ImagesPipelineLayout, ImageDrawLayout, OutputLayout;
    public readonly Sampler BrushSampler;
    public readonly Pipeline Stroke, Erase, Fill, Image;
    private readonly Pipeline[] _composites = new Pipeline[(int)PaintOp.ClipMultiply + 1];
    public Pipeline CompositePipeline(PaintOp op) => _composites[(int)op];
    private readonly Dictionary<Format, Pipeline> _outputPipelines = [];

    public VulkanPaintPipelines(VulkanGraphicsDevice gpu)
    {
        _gpu = gpu;
        try
        {
            var sampler = new SamplerCreateInfo { SType = StructureType.SamplerCreateInfo, MagFilter = Filter.Linear, MinFilter = Filter.Linear,
                MipmapMode = SamplerMipmapMode.Linear, AddressModeU = SamplerAddressMode.ClampToEdge, AddressModeV = SamplerAddressMode.ClampToEdge,
                AddressModeW = SamplerAddressMode.ClampToEdge, MaxLod = Vk.LodClampNone };
            Check(Api.CreateSampler(Device, in sampler, null, out BrushSampler), "create brush sampler");
            GeometrySet = SetLayout(0, 5, DescriptorType.StorageBuffer);
            ImagesSet = SetLayout(0, 4, DescriptorType.SampledImage);
            OutputSet = SetLayout(0, 4, DescriptorType.SampledImage, output: true);
            OutputLayout = Layout(OutputSet);
            ImageDrawSet = SetLayout(0, 4, DescriptorType.SampledImage, draw: true);
            ImageDrawLayout = Layout(ImageDrawSet);
            GeometryLayout = Layout(GeometrySet, ImagesSet);
            ImagesPipelineLayout = Layout(ImagesSet);
            Stroke = MakePipeline("stroke", GeometryLayout, WorkingFormat, PaintOp.Stroke);
            Erase = MakePipeline("stroke", GeometryLayout, WorkingFormat, PaintOp.Erase);
            Fill = MakePipeline("fill", GeometryLayout, WorkingFormat, PaintOp.Fill);
            Image = MakePipeline("image", ImageDrawLayout, WorkingFormat, PaintOp.Image);
            foreach (var op in new[] { PaintOp.Composite, PaintOp.Over, PaintOp.Add, PaintOp.DestinationIn, PaintOp.DestinationOut, PaintOp.ClipOver, PaintOp.ClipAdd, PaintOp.ClipMultiply })
                _composites[(int)op] = MakePipeline("composite", ImagesPipelineLayout, WorkingFormat, op);
        }
        catch { Dispose(); throw; }
    }

    public Pipeline GetOutput(Format format)
    {
        lock (_outputPipelines)
        {
            if (!_outputPipelines.TryGetValue(format, out var pipeline))
                _outputPipelines.Add(format, pipeline = MakePipeline("present", OutputLayout, format, PaintOp.Composite));
            return pipeline;
        }
    }

    private DescriptorSetLayout SetLayout(uint first, int count, DescriptorType type, bool draw = false, bool output = false)
    {
        var bindings = stackalloc DescriptorSetLayoutBinding[count];
        for (uint i = 0; i < count; i++)
        {
            var descriptor = type == DescriptorType.StorageBuffer ? (i == 0 ? DescriptorType.UniformBuffer : type)
                : i switch { 1 when draw => DescriptorType.UniformBuffer, 2 => DescriptorType.UniformBuffer, 3 when !output => DescriptorType.Sampler, _ => type };
            bindings[i] = new(first + i, descriptor, 1, Both);
        }
        var info = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = (uint)count, PBindings = bindings };
        Check(Api.CreateDescriptorSetLayout(Device, in info, null, out var result), "create paint descriptor layout"); return result;
    }
    private PipelineLayout Layout(DescriptorSetLayout set, DescriptorSetLayout extra = default)
    {
        var sets = stackalloc DescriptorSetLayout[2] { set, extra };
        var range = new PushConstantRange(Both, 0, 64);
        var info = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = extra.Handle == 0 ? 1u : 2u, PSetLayouts = sets, PushConstantRangeCount = 1, PPushConstantRanges = &range };
        Check(Api.CreatePipelineLayout(Device, in info, null, out var result), "create paint pipeline layout"); return result;
    }
    private Pipeline MakePipeline(string name, PipelineLayout layout, Format format, PaintOp mode)
    {
        using var stream = typeof(VulkanPaintPipelines).Assembly.GetManifestResourceStream($"Ciallo.Shaders.{name}.spv")!;
        var bytes = new byte[stream.Length]; stream.ReadExactly(bytes);
        fixed (byte* p = bytes, vs = "vertexMain\0"u8, fs = mode >= PaintOp.Over ? "sourceMain\0"u8 : "fragmentMain\0"u8)
        {
            var shader = new ShaderModuleCreateInfo { SType = StructureType.ShaderModuleCreateInfo, CodeSize = (nuint)bytes.Length, PCode = (uint*)p };
            var rendering = new PipelineRenderingCreateInfo { SType = StructureType.PipelineRenderingCreateInfo, ColorAttachmentCount = 1, PColorAttachmentFormats = &format };
            var stages = stackalloc PipelineShaderStageCreateInfo[2];
            stages[0] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.VertexBit, PNext = &shader, PName = vs };
            stages[1] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.FragmentBit, PNext = &shader, PName = fs };
            var binding = new VertexInputBindingDescription(0, (uint)sizeof(FillPatch), VertexInputRate.Instance);
            var attributes = FillPatch.Layout;
            var attrs = stackalloc VertexInputAttributeDescription[attributes.Length];
            for (int i = 0; i < attributes.Length; i++)
                attrs[i] = new((uint)i, 0, attributes[i].Format switch {
                    FillFormat.Float2 => Format.R32G32Sfloat, FillFormat.Float3 => Format.R32G32B32Sfloat,
                    FillFormat.Float4 => Format.R32G32B32A32Sfloat, FillFormat.UInt => Format.R32Uint,
                    _ => throw new ArgumentOutOfRangeException() }, (uint)attributes[i].Offset);
            var vi = new PipelineVertexInputStateCreateInfo { SType = StructureType.PipelineVertexInputStateCreateInfo };
            if (mode == PaintOp.Fill) { vi.VertexBindingDescriptionCount = 1; vi.PVertexBindingDescriptions = &binding; vi.VertexAttributeDescriptionCount = (uint)attributes.Length; vi.PVertexAttributeDescriptions = attrs; }
            var ia = new PipelineInputAssemblyStateCreateInfo { SType = StructureType.PipelineInputAssemblyStateCreateInfo, Topology = PrimitiveTopology.TriangleStrip };
            var dynamicStates = stackalloc DynamicState[] { DynamicState.Viewport, DynamicState.Scissor };
            var dynamic = new PipelineDynamicStateCreateInfo { SType = StructureType.PipelineDynamicStateCreateInfo, DynamicStateCount = 2, PDynamicStates = dynamicStates };
            var viewport = new PipelineViewportStateCreateInfo { SType = StructureType.PipelineViewportStateCreateInfo, ViewportCount = 1, ScissorCount = 1 };
            var raster = new PipelineRasterizationStateCreateInfo { SType = StructureType.PipelineRasterizationStateCreateInfo, PolygonMode = PolygonMode.Fill, CullMode = CullModeFlags.None, LineWidth = 1 };
            var ms = new PipelineMultisampleStateCreateInfo { SType = StructureType.PipelineMultisampleStateCreateInfo, RasterizationSamples = SampleCountFlags.Count1Bit };
            var blend = new PipelineColorBlendAttachmentState
            {
                ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit,
                BlendEnable = mode != PaintOp.Composite,
                SrcColorBlendFactor = mode switch { PaintOp.Erase or PaintOp.DestinationOut => BlendFactor.Zero, PaintOp.ClipOver or PaintOp.ClipAdd => BlendFactor.DstAlpha,
                    PaintOp.ClipMultiply => BlendFactor.DstColor, _ => BlendFactor.One },
                SrcAlphaBlendFactor = mode is PaintOp.Erase or PaintOp.DestinationOut ? BlendFactor.Zero : BlendFactor.One,
                DstColorBlendFactor = mode is PaintOp.Add or PaintOp.ClipAdd ? BlendFactor.One : BlendFactor.OneMinusSrcAlpha,
                DstAlphaBlendFactor = BlendFactor.OneMinusSrcAlpha
            };
            if (mode == PaintOp.DestinationIn)
            {
                blend.SrcColorBlendFactor = blend.SrcAlphaBlendFactor = BlendFactor.Zero;
                blend.DstColorBlendFactor = blend.DstAlphaBlendFactor = BlendFactor.SrcAlpha;
            }
            if (mode >= PaintOp.ClipOver) blend.ColorWriteMask &= ~ColorComponentFlags.ABit;
            var bs = new PipelineColorBlendStateCreateInfo { SType = StructureType.PipelineColorBlendStateCreateInfo, AttachmentCount = 1, PAttachments = &blend };
            var ci = new GraphicsPipelineCreateInfo
            {
                SType = StructureType.GraphicsPipelineCreateInfo,
                StageCount = 2,
                PStages = stages,
                PVertexInputState = &vi,
                PInputAssemblyState = &ia,
                PViewportState = &viewport,
                PDynamicState = &dynamic,
                PRasterizationState = &raster,
                PMultisampleState = &ms,
                PColorBlendState = &bs,
                Layout = layout,
                PNext = &rendering
            };
            Pipeline pipeline; Check(Api.CreateGraphicsPipelines(Device, default, 1, &ci, null, &pipeline), "create " + name + " pipeline"); return pipeline;
        }
    }
    public void Dispose()
    {
        foreach (var pipeline in _outputPipelines.Values) Api.DestroyPipeline(Device, pipeline, null);
        foreach (var pipeline in _composites) Api.DestroyPipeline(Device, pipeline, null);
        foreach (var pipeline in new[] { Stroke, Erase, Fill, Image }) Api.DestroyPipeline(Device, pipeline, null);
        Api.DestroyPipelineLayout(Device, ImageDrawLayout, null);
        Api.DestroyDescriptorSetLayout(Device, ImageDrawSet, null);
        Api.DestroyPipelineLayout(Device, GeometryLayout, null);
        Api.DestroyPipelineLayout(Device, ImagesPipelineLayout, null);
        Api.DestroyPipelineLayout(Device, OutputLayout, null);
        Api.DestroyDescriptorSetLayout(Device, OutputSet, null);
        Api.DestroyDescriptorSetLayout(Device, GeometrySet, null);
        Api.DestroyDescriptorSetLayout(Device, ImagesSet, null);
        Api.DestroySampler(Device, BrushSampler, null);
    }
}
