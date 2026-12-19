using System.Numerics;
using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;
using Cmd = Silk.NET.Vulkan.CommandBuffer;

namespace Ciallo.Rendering.Vulkan;

internal readonly record struct VulkanDrawing(VulkanPaintScene Scene, PaintPlayback Playback, VulkanPaintScene? Inserts = null);

/// <summary>Read-only scene buffers can be bound by several viewports on the shared device.</summary>
internal sealed unsafe class VulkanPaintScene : IDisposable
{
    public readonly PaintScene Scene;
    public readonly ulong BuffersReadyAt;
    public readonly CanvasAttachment[] Textures;
    public readonly CanvasBuffer[] Lines, Fills;
    public readonly CanvasBuffer Brushes, Curves;
    public VulkanPaintScene(VulkanGraphicsDevice gpu, PaintScene scene) : this(gpu, scene, ResolveTextures(gpu, scene)) { }
    internal static CanvasAttachment[] ResolveTextures(VulkanGraphicsDevice gpu, PaintScene scene) =>
        scene.Textures.Length == 0 ? [] : Array.ConvertAll(scene.Textures, gpu.GetImage);
    internal VulkanPaintScene(VulkanGraphicsDevice gpu, PaintScene scene, CanvasAttachment[] textures)
    {
        using var queue = gpu.AcquireQueue();
        Scene = scene;
        Textures = textures;
        long lineCount = scene.LinePages.Where(p => !gpu.GeometryPages.Contains(p)).Sum(p => (long)p.Length);
        long fillCount = scene.FillPages.Where(p => !gpu.GeometryPages.Contains(p)).Sum(p => (long)p.Length);
        ulong bytes = (ulong)lineCount * (uint)sizeof(Segment) + (ulong)fillCount * (uint)sizeof(FillPatch)
            + (ulong)scene.Brushes.Length * (uint)sizeof(BrushUniform) + (ulong)scene.Curves.Length * sizeof(float);
        // Image-only overlays reference resident textures and have no buffer transfer to submit.
        using var staging = bytes == 0 ? null : new CanvasBuffer(gpu, bytes, BufferUsageFlags.TransferSrcBit);
        using var upload = bytes == 0 ? null : new CanvasFrame(gpu);
        ulong offset = 0;
        upload?.Begin();
        Lines = Array.ConvertAll(scene.LinePages, p => Page(p, BufferUsageFlags.StorageBufferBit));
        Brushes = Copy(scene.Brushes, BufferUsageFlags.StorageBufferBit);
        Curves = Copy(scene.Curves, BufferUsageFlags.StorageBufferBit);
        Fills = Array.ConvertAll(scene.FillPages, p => Page(p, BufferUsageFlags.VertexBufferBit));
        // Cached pages keep their original publication. Do not import unrelated UI captures.
        ulong written = upload?.FinishBufferUpload() ?? 0;
        ulong ready = written;
        IncludePages(Lines); IncludePages(Fills);
        BuffersReadyAt = ready;
        void IncludePages(CanvasBuffer[] pages)
        {
            foreach (var page in pages)
            {
                if (page.PageUpload == 0) page.PageUpload = written;
                ready = Math.Max(ready, page.PageUpload);
            }
        }
        CanvasBuffer Page<T>(T[] data, BufferUsageFlags usage) where T : unmanaged =>
            gpu.GeometryPages.Get(data, Math.Max(64, (long)data.Length * sizeof(T)), a => Copy((T[])a,usage));
        CanvasBuffer Copy<T>(T[] values, BufferUsageFlags usage) where T : unmanaged
        {
            ulong size = (ulong)values.Length * (uint)sizeof(T);
            var buffer = new CanvasBuffer(gpu, size, usage, CanvasBuffer.Storage.Resident);
            if (size != 0)
            {
                values.AsSpan().CopyTo(new Span<T>((byte*)staging!.Mapped + offset, values.Length));
                var copy = new BufferCopy(offset, 0, size);
                gpu.Vk.CmdCopyBuffer(upload!.Cmd, staging.Buffer, buffer.Buffer, 1, in copy);
                offset += size;
            }
            return buffer;
        }
    }
    public void Dispose() { Curves.Dispose(); Brushes.Dispose(); }
}

// A single camera and output submission; each pass owns its geometry bindings, layer targets and commands.
internal sealed unsafe class VulkanPaintViewport : VulkanPaintEncoder, IDisposable
{
    private DescriptorSet _outputSet;
    private (CanvasAttachment?, CanvasAttachment?, CanvasAttachment?) _boundOutput;
    private readonly record struct OutputConstants(uint HasOverlay, uint HasUnderlay);
    private readonly VulkanPaintPass _content;
    private VulkanPaintPass? _overlay, _underlay;
    private readonly Pipeline _present;
    private readonly ImageLayout _outputLayout;
    private readonly record struct ViewConstants(Vector2 Size, Vector2 Center, float Zoom, float Time, Vector2 Right, Vector2 Down, uint FillAA, uint Padding);

    public VulkanPaintViewport(VulkanGraphicsDevice gpu, VulkanDrawing drawing, Extent2D extent, Format outputFormat, ImageLayout outputLayout, VulkanDrawing? overlay = null, VulkanDrawing? underlay = null, bool prewarm = true)
        : base(gpu, extent, new(gpu, (ulong)sizeof(ViewConstants), BufferUsageFlags.UniformBufferBit))
    {
        _outputLayout = outputLayout;
        _present = gpu.PaintPipelines.Value.GetOutput(outputFormat);
        try
        {
            var sizes = stackalloc DescriptorPoolSize[2] { new(DescriptorType.SampledImage, 3), new(DescriptorType.UniformBuffer, 1) };
            var info = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = 2, PPoolSizes = sizes };
            Check(Api.CreateDescriptorPool(Device, in info, null, out _pool), "create canvas output descriptors");
            _gpu.Labels?.Name(ObjectType.Buffer, _view.Buffer.Handle, "Canvas camera");
            _content = new(gpu, drawing, extent, _view, "Content", prewarm);
            SetScene(drawing, overlay, underlay);
        }
        catch { Dispose(); throw; }
    }
    // Called after the previous submission retires. Each pass survives changes to the other.
    public bool SetScene(VulkanDrawing content, VulkanDrawing? overlay = null, VulkanDrawing? underlay = null)
    {
        _content.Bind(content);
        SetBatch(ref _overlay, overlay, "Overlay");
        SetBatch(ref _underlay, underlay, "Underlay");
        return _boundOutput != (_content.Output, _overlay?.Output, _underlay?.Output);
    }
    private void SetBatch(ref VulkanPaintPass? pass, VulkanDrawing? scene, string role)
    {
        if (scene == null) { pass?.Dispose(); pass = null; }
        else if (pass == null) pass = new(_gpu, scene.Value, Extent, _view, role);
        else pass.Bind(scene.Value);
    }
    // Standalone capture has no UI publisher. Interactive presentations always supply their single sample.
    public bool PrepareFrame() => PrepareFrame(_content.Latest, _overlay?.Latest, _content.Exposure, _underlay?.Latest, _content.LatestInserts);
    public bool PrepareFrame(CanvasFrames frames) => PrepareFrame(frames.Content, frames.Overlay, frames.Exposure, frames.Underlay, frames.Inserts);
    private bool PrepareFrame(PaintFrame content, PaintFrame? overlay, int index, PaintFrame? underlay, PaintFrame? inserts)
    {
        bool changed = _content.PrepareFrame(content, index, inserts);
        if (_underlay != null) changed |= _underlay.PrepareFrame(underlay!, 0);
        return (_overlay != null && _overlay.PrepareFrame(overlay!, 0)) || changed;
    }
    internal int ResourceBindings => _content.ResourceBindings;
    internal int RecordedRanges => _content.RecordedRanges;
    internal (int Resolved, int Changed, int Recorded, long RecordTicks) EditStats => _content.EditStats;
    public void SetCamera(CanvasCamera camera) => SetCamera(camera, Extent);
    public void SetCamera(CanvasCamera camera, Extent2D visible, float? seconds = null)
    {
        var (right, down) = camera.Basis;
        *(ViewConstants*)_view.Mapped = new(new(visible.Width, visible.Height), camera.Center, camera.Zoom, seconds ?? CanvasShaderSettings.Time,
            right, down, CanvasShaderSettings.FillAA ? 1u : 0u, 0);
    }
    public CanvasCommands PrepareSubmission(Extent2D visible) => new(_content.PrepareSubmission(visible),
        // An overlay has one flat plan, independent of the document's exposures.
        _overlay?.PrepareSubmission(visible).Exposure ?? default, _underlay?.PrepareSubmission(visible).Exposure ?? default,
        Math.Max(Math.Max(InputsReadyAt, _content.InputsReadyAt), Math.Max(_overlay?.InputsReadyAt ?? 0, _underlay?.InputsReadyAt ?? 0)));
    public void Record(Cmd cmd, CanvasAttachment output)
    {
        _underlay?.RecordLayers(cmd, Extent);
        _content.RecordLayers(cmd, Extent);
        _overlay?.RecordLayers(cmd, Extent);
        RecordOutput(cmd, output, Extent);
    }
    public void RecordOutput(Cmd cmd, CanvasAttachment output, Extent2D visible)
    {
        _gpu.Labels?.Begin(cmd, "Canvas output");
        var area = SetArea(cmd, visible);
        var source = _content.Output;
        if (_outputSet.Handle == 0) _outputSet = Set(_pipelines.OutputSet);
        if (_boundOutput != (source, _overlay?.Output, _underlay?.Output))
        {
            BindImage(_outputSet, 0, source);
            BindImage(_outputSet, 1, _overlay?.Output ?? source);
            BindImage(_outputSet, 3, _underlay?.Output ?? source);
            _boundOutput = (source, _overlay?.Output, _underlay?.Output);
        }
        Begin(cmd, output, AttachmentLoadOp.DontCare, area);
        Api.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _present);
        Bind(cmd, _pipelines.OutputLayout, _outputSet);
        var outputParams = new OutputConstants(_overlay != null ? 1u : 0u, _underlay != null ? 1u : 0u);
        Api.CmdPushConstants(cmd, _pipelines.OutputLayout, VulkanPaintPipelines.Both, 0, (uint)sizeof(OutputConstants), &outputParams);
        Api.CmdDraw(cmd, 3, 1, 0, 0);
        End(cmd, output, _outputLayout);
        _gpu.Labels?.End(cmd);
    }
    public void Dispose()
    {
        _underlay?.Dispose(); _overlay?.Dispose(); _content?.Dispose();
        Api.DestroyDescriptorPool(Device, _pool, null);
        _view.Dispose();
    }
}
