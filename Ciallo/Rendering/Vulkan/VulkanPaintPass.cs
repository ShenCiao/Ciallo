using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;
using Cmd = Silk.NET.Vulkan.CommandBuffer;

namespace Ciallo.Rendering.Vulkan;

internal sealed unsafe class VulkanPaintPass : VulkanPaintEncoder, IDisposable
{
    private readonly string _role;
    private readonly VulkanPaintInput _document;
    private VulkanPaintInput? _inserts;
    private DescriptorPool _compositionPool;
    internal int ResourceBindings { get; private set; }
    internal int RecordedRanges => _document.RecordedRanges;
    private PaintPlayback _playback = null!;
    private int _index;
    private ExposureSteps[] _commands = [];
    private readonly Dictionary<(int, int), DescriptorSet> _pairs = [];
    private CommandPool _commandsPool;
    private Cmd[] _buffers = [];
    private ExposureCommands[] _exposures = [];
    private Extent2D _encodedExtent;
    private bool[] _recorded = [];
    private readonly bool _prewarm;
    private int _head, _tail;
    private Cmd _background, _foreground;
    internal (int Resolved, int Changed, int Recorded, long RecordTicks) EditStats => (_resolved, _changed, _recordedCount, _recordTicks);
    private int _resolved, _changed, _recordedCount;
    private long _recordTicks;
    private CanvasAttachment[] _targets = [];
    private readonly record struct BlendConstants(float Opacity, uint Tint, PaintBounds Bounds);

    public VulkanPaintPass(VulkanGraphicsDevice gpu, VulkanDrawing drawing, Extent2D extent, CanvasBuffer view, string role, bool prewarm = true) : base(gpu, extent, view)
    {
        _document = new(gpu, extent, view);
        _role = role; _prewarm = prewarm;
        try
        {
            Bind(drawing);
        }
        catch { Dispose(); throw; }
    }

    // Previous commands have completed before rebinding. Pipelines, camera and layer images survive edits.
    public void Bind(VulkanDrawing drawing)
    {
        if (_document.Scene == drawing.Scene && _inserts?.Scene == drawing.Inserts && _playback == drawing.Playback) return;
        if (_document.Scene != drawing.Scene)
        {
            ResourceBindings++;
            _document.Bind(drawing.Scene);
        }
        if (_inserts?.Scene != drawing.Inserts)
        {
            if (drawing.Inserts == null) { _inserts?.Dispose(); _inserts = null; }
            else (_inserts ??= new(_gpu, Extent, _view)).Bind(drawing.Inserts);
        }
        InputsReadyAt = Math.Max(_document.InputsReadyAt, _inserts?.InputsReadyAt ?? 0);
        BindPlayback(drawing.Playback);
    }

    private void BindPlayback(PaintPlayback playback)
    {
        // Plans are built against Initial, even if this pass has already uploaded later edits.
        if (_commands.Length != playback.Plans.Length) ReleaseCommands();
        _encodedExtent = default;
        _playback = playback;
        _index = playback.Index;
        _commands = playback.Plans.Select(p => new ExposureSteps(p, _document.Scene.Scene.Edits.Initial, _inserts?.Scene.Scene.Edits.Initial)).ToArray();
        (_head, _tail) = SharedPasses(playback.Plans);
        int oldCapacity = _targets.Length;
        if (_playback.TargetCount > oldCapacity)
        {
            Array.Resize(ref _targets, _playback.TargetCount);
            for (int i = oldCapacity; i < _targets.Length; i++)
            {
                _targets[i] = new(_gpu, Extent, VulkanPaintPipelines.WorkingFormat);
                _gpu.Labels?.Name(ObjectType.Image, _targets[i].Image.Handle, $"{_role} target {i}");
            }
        }
        BindCompositeInputs(playback.Plans);
    }

    // These bindings name working images, never document resources. Reuse them across plans.
    private void BindCompositeInputs(PaintPlan[] plans)
    {
        var pairs = new HashSet<(int, int)>();
        foreach (var plan in plans)
            foreach (var s in plan.Steps)
                if (s.IsComposite) pairs.Add(Inputs(s));
        if (pairs.IsSubsetOf(_pairs.Keys)) return;
        _pairs.Clear();
        Api.DestroyDescriptorPool(Device, _compositionPool, null);
        uint n = (uint)pairs.Count;
        var sizes = stackalloc DescriptorPoolSize[3] {
            new(DescriptorType.SampledImage, n * 2), new(DescriptorType.UniformBuffer, n), new(DescriptorType.Sampler, n) };
        var info = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = n, PoolSizeCount = 3, PPoolSizes = sizes };
        Check(Api.CreateDescriptorPool(Device, in info, null, out _compositionPool), "create composite descriptors");
        foreach (var (source, backdrop) in pairs)
            _pairs.Add((source, backdrop), ImageSet(_compositionPool, _targets[source], backdrop < 0 ? null : _targets[backdrop]));
    }

    public PaintFrame Latest => _document.Scene.Scene.Edits.Current;
    public PaintFrame? LatestInserts => _inserts?.Scene.Scene.Edits.Current;
    public int Exposure => _playback.Index;
    public bool PrepareFrame(PaintFrame next, int index, PaintFrame? inserts = null)
    {
        bool changed = _document.Update(next);
        if (_inserts != null) changed |= _inserts.Update(inserts!);
        InputsReadyAt = Math.Max(_document.InputsReadyAt, _inserts?.InputsReadyAt ?? 0);
        var change = _commands[index].Update(next, inserts);
        if (change != ExposureChange.None) _resolved++;
        if (change == ExposureChange.Changed)
        {
            _changed++;
            if (_recorded.Length != 0) _recorded[index] = false;
        }
        if (changed) _encodedExtent = default; // A physical binding changed, not just plan contents.
        var prev = _playback.Plans[_index];
        _index = index;
        var current = _playback.Plans[_index];
        return prev.Output != current.Output;
    }
    private static (int, int) Inputs(PaintStep step) => (step.Source, step.InPlace ? -1 : step.Backdrop);
    public CanvasAttachment Output => _targets[_playback.Plans[_index].Output];
    public void RecordLayers(Cmd cmd, Extent2D visible) => RecordLayers(cmd, _commands[_index].Steps, visible, _role);

    // Shared prefix/suffix stop at existing pass boundaries. Editing one exposure never
    // resets another one's command buffer. Physical binding/extent changes invalidate all.
    private static (int, int) SharedPasses(PaintPlan[] plans)
    {
        if (plans.Length == 1) return default;
        var first = plans[0].Steps;
        int head = first.Length, tail = first.Length;
        foreach (var plan in plans.AsSpan(1))
        {
            var other = plan.Steps;
            head = Math.Min(head, first.AsSpan().CommonPrefixLength(other));
            int t = 0, max = Math.Min(tail, other.Length);
            while (t < max && other[^(t+1)] == first[^(t+1)]) t++;
            tail = t;
        }
        while (head > 0 && !plans.All(p => Boundary(p.Steps, head))) head--;
        tail = Math.Min(tail, plans.Min(p => p.Steps.Length) - head);
        while (tail > 0 && !plans.All(p => Boundary(p.Steps, p.Steps.Length-tail))) tail--;
        return (head, tail);
    }
    private static bool Boundary(PaintStep[] steps, int i) => i == 0 || i == steps.Length ||
        steps[i].Op is PaintOp.Clear or PaintOp.Composite || steps[i].Target != steps[i-1].Target;

    public ExposureCommands PrepareSubmission(Extent2D visible)
    {
        if (_encodedExtent.Width == visible.Width && _encodedExtent.Height == visible.Height && _recorded[_index]) return _exposures[_index];
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        var reference = _playback.Plans[0].Steps;
        bool firstVisit = _commandsPool.Handle == 0;
        if (firstVisit)
        {
            var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = _gpu.GraphicsQueueFamilyIndex,
                Flags = CommandPoolCreateFlags.ResetCommandBufferBit };
            Check(Api.CreateCommandPool(Device, &pool, null, out _commandsPool), "create exposure command pool");
            _exposures = new ExposureCommands[_commands.Length]; _recorded = new bool[_commands.Length];
            _buffers = new Cmd[_commands.Length + 2];
            var info = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = _commandsPool,
                Level = CommandBufferLevel.Primary, CommandBufferCount = (uint)_buffers.Length };
            fixed (Cmd* ptr = _buffers) Check(Api.AllocateCommandBuffers(Device, &info, ptr), "allocate exposure commands");
        }
        if (_encodedExtent.Width != visible.Width || _encodedExtent.Height != visible.Height)
        {
            Array.Clear(_recorded); _encodedExtent = visible;
            _background = Encode(_buffers[^2], reference.AsSpan(0, _head), "Background");
            _foreground = Encode(_buffers[^1], reference.AsSpan(reference.Length-_tail), "Foreground");
        }
        // Keep first playback smooth. Once edited, only rebuild a stale exposure when requested.
        if (firstVisit && _prewarm)
            for (int i = 0; i < _commands.Length; i++) RecordExposure(i);
        else RecordExposure(_index);
        _recordTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        return _exposures[_index];

        void RecordExposure(int i)
        {
            var steps = _commands[i].Steps;
            int h = steps.AsSpan(0,_head).SequenceEqual(reference.AsSpan(0,_head)) ? _head : 0;
            int t = steps.AsSpan(steps.Length-_tail).SequenceEqual(reference.AsSpan(reference.Length-_tail)) ? _tail : 0;
            var middle = Encode(_buffers[i], steps.AsSpan(h,steps.Length-h-t), _role == "Content" ? "Exposure" : _role);
            _exposures[i] = new(h != 0 ? _background : default, middle, t != 0 ? _foreground : default);
            _recorded[i] = true; _recordedCount++;
        }

        Cmd Encode(Cmd cmd, ReadOnlySpan<PaintStep> part, string pass)
        {
            if (part.IsEmpty) return default;
            var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo };
            Check(Api.BeginCommandBuffer(cmd, &begin), "begin exposure commands");
            RecordLayers(cmd, part, visible, pass);
            Check(Api.EndCommandBuffer(cmd), "end exposure commands");
            return cmd;
        }
    }

    private void RecordLayers(Cmd cmd, ReadOnlySpan<PaintStep> commands, Extent2D visible, string pass)
    {
        _gpu.Labels?.Begin(cmd, pass);
        var area = SetArea(cmd, visible);
        int active = -1;
        for (int i = 0; i < commands.Length; i++)
        {
            var s = commands[i];
            bool clear = s.Op is PaintOp.Clear or PaintOp.Composite;
            if (s.Op == PaintOp.Clear && i + 1 < commands.Length && commands[i + 1].Target == s.Target && Cached(commands[i + 1]))
                s = commands[++i]; // The secondary pass takes the clear load operation.
            bool cached = Cached(s);
            if (clear || s.Target != active || cached)
            {
                if (active >= 0) End(cmd, _targets[active], ImageLayout.ShaderReadOnlyOptimal);
                active = s.Target;
                Begin(cmd, _targets[active], clear ? AttachmentLoadOp.Clear : AttachmentLoadOp.Load, area, secondary: cached);
            }
            if (cached)
            {
                var draws = _document.Commands(s, visible);
                Api.CmdExecuteCommands(cmd, 1, &draws);
                End(cmd, _targets[active], ImageLayout.ShaderReadOnlyOptimal);
                SetArea(cmd, visible); // Secondary execution invalidates the primary's dynamic state.
                active = -1;
                continue;
            }
            if (s.Op == PaintOp.DrawRange)
            {
                (s.Source == 0 ? _document : _inserts!).Draw(cmd, s);
                continue;
            }
            if (s.Op == PaintOp.Clear || s.Bounds.IsEmpty) continue;
            var blend = new BlendConstants(s.Opacity, (uint)s.First, s.Bounds);
            Api.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipelines.CompositePipeline(s.Op));
            Bind(cmd, _pipelines.ImagesPipelineLayout, _pairs[Inputs(s)]);
            Api.CmdPushConstants(cmd, _pipelines.ImagesPipelineLayout, VulkanPaintPipelines.Both, 0, (uint)sizeof(BlendConstants), &blend);
            Api.CmdDraw(cmd, 4, 1, 0, 0);
        }
        if (active >= 0) End(cmd, _targets[active], ImageLayout.ShaderReadOnlyOptimal);
        _gpu.Labels?.End(cmd);
    }

    // Amortize a separate rendering scope only over substantial, resident batches.
    private static bool Cached(PaintStep s) => s.Op == PaintOp.DrawRange && s.Source == 0 && s.Count >= 64 && s.Edited == 0;

    private void ReleaseCommands()
    {
        Api.DestroyCommandPool(Device, _commandsPool, null); _commandsPool = default;
        _exposures = []; _recorded = []; _buffers = []; _encodedExtent = default;
    }
    public void Dispose()
    {
        _document.Dispose(); _inserts?.Dispose();
        ReleaseCommands();
        Api.DestroyDescriptorPool(Device, _compositionPool, null);
        foreach (var target in _targets) target?.Dispose();
    }
}

// Each input keeps its own page, material, texture and edit slots across playback changes.
internal sealed unsafe class VulkanPaintInput(VulkanGraphicsDevice gpu, Extent2D extent, CanvasBuffer view)
    : VulkanPaintEncoder(gpu, extent, view), IDisposable
{
    internal VulkanPaintScene Scene { get; private set; } = null!;
    internal DescriptorSet[] GeometrySets = [];
    private PaintFrame _frame = null!;
    private CanvasBuffer _materials = null!;
    private CanvasBuffer? _editedSegments, _editedBrushes, _imageData;
    internal CanvasBuffer? EditedTriangles, Ranges;
    internal DescriptorSet EditedGeometrySet;
    private ulong _imageStride;
    internal DescriptorSet[] ImageSets = [], BrushSets = [];

    internal void Bind(VulkanPaintScene scene)
    {
        ResetCommands();
        Api.DestroyDescriptorPool(Device, _pool, null);
        _pool = default;
        Scene = scene; InputsReadyAt = scene.BuffersReadyAt;
        _editedSegments?.Dispose(); _editedSegments = null; EditedGeometrySet = default;
        EditedTriangles?.Dispose(); EditedTriangles = null;
        _imageData?.Dispose(); _imageData = null; Ranges?.Dispose(); Ranges = null;
        _editedBrushes?.Dispose(); _editedBrushes = null;
        _frame = scene.Scene.Edits.Initial;
        _materials?.Dispose();
        _materials = new(_gpu, (ulong)_frame.Materials.Length * (uint)sizeof(MaterialUniform), BufferUsageFlags.StorageBufferBit);
        UploadMaterials(_frame);
        var sizes = stackalloc DescriptorPoolSize[4];
        int images = scene.Scene.Images.Length;
        int composites = images + scene.Scene.BrushTextures.Length;
        uint geometrySets = (uint)scene.Lines.Length + 1; // one additional set for edited geometry
        sizes[0] = new(DescriptorType.StorageBuffer, 4 * geometrySets);
        sizes[1] = new(DescriptorType.SampledImage, (uint)(composites + 1) * 2);
        sizes[2] = new(DescriptorType.UniformBuffer, (uint)(composites + images) + geometrySets);
        sizes[3] = new(DescriptorType.Sampler, (uint)composites + 1);
        var pi = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = (uint)composites + geometrySets, PoolSizeCount = 4, PPoolSizes = sizes };
        Check(Api.CreateDescriptorPool(Device, in pi, null, out _pool), "create paint descriptors");
        GeometrySets = Array.ConvertAll(scene.Lines, GeometrySet);
        BrushSets = Array.ConvertAll(scene.Scene.BrushTextures, p => ImageSet(_pool, scene.Textures[p.Stamp], scene.Textures[p.Mask], raw: true));
        ImageSets = new DescriptorSet[images];
        if (images != 0)
        {
            Api.GetPhysicalDeviceProperties(_gpu.Physical, out var props);
            ulong alignment = props.Limits.MinUniformBufferOffsetAlignment;
            _imageStride = ((ulong)sizeof(ImageDraw) + alignment - 1) & ~(alignment - 1);
            _imageData = new(_gpu, _imageStride * (uint)images, BufferUsageFlags.UniformBufferBit);
            foreach (var step in scene.Scene.Draws)
            {
                if (step.Op != PaintOp.Image) continue;
                int i = step.First; ulong offset = (uint)i * _imageStride;
                var set = ImageSets[i] = Set(_pipelines.ImageDrawSet);
                BindSamplerAndCamera(set); BindImage(set, 0, scene.Textures[step.Source]);
                var bi = new DescriptorBufferInfo(_imageData.Buffer, offset, (ulong)sizeof(ImageDraw));
                var write = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = 1,
                    DescriptorType = DescriptorType.UniformBuffer, DescriptorCount = 1, PBufferInfo = &bi };
                Api.UpdateDescriptorSets(Device, 1, &write, 0, null);
                *(ImageDraw*)((byte*)_imageData.Mapped + offset) = scene.Scene.Images[i].Draw;
            }
        }
    }

    private CommandPool _drawPool;
    private readonly Dictionary<(int First, int Count), Cmd> _recordings = [];
    private Extent2D _visible;
    internal int RecordedRanges { get; private set; }
    private void ResetCommands()
    {
        if (_drawPool.Handle == 0) return;
        Api.DestroyCommandPool(Device, _drawPool, null);
        _drawPool = default;
        _recordings.Clear();
    }

    // No framebuffer, attachment or composition state is baked into a layer's draw commands.
    internal Cmd Commands(PaintStep range, Extent2D visible)
    {
        if (_visible.Width != visible.Width || _visible.Height != visible.Height)
        {
            ResetCommands();
            _visible = visible;
        }
        var key = (range.First, range.Count);
        if (_recordings.TryGetValue(key, out var cmd)) return cmd;
        if (_drawPool.Handle == 0)
        {
            var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = _gpu.GraphicsQueueFamilyIndex };
            Check(Api.CreateCommandPool(Device, &pool, null, out _drawPool), "create layer command pool");
        }
        var info = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = _drawPool,
            Level = CommandBufferLevel.Secondary, CommandBufferCount = 1 };
        Check(Api.AllocateCommandBuffers(Device, &info, &cmd), "allocate layer commands");
        var format = VulkanPaintPipelines.WorkingFormat;
        var rendering = new CommandBufferInheritanceRenderingInfo { SType = StructureType.CommandBufferInheritanceRenderingInfo,
            ColorAttachmentCount = 1, PColorAttachmentFormats = &format, RasterizationSamples = SampleCountFlags.Count1Bit };
        var inheritance = new CommandBufferInheritanceInfo { SType = StructureType.CommandBufferInheritanceInfo, PNext = &rendering };
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, PInheritanceInfo = &inheritance,
            Flags = CommandBufferUsageFlags.RenderPassContinueBit | CommandBufferUsageFlags.SimultaneousUseBit };
        Check(Api.BeginCommandBuffer(cmd, &begin), "begin layer commands");
        SetArea(cmd, visible);
        Draw(cmd, range);
        Check(Api.EndCommandBuffer(cmd), "end layer commands");
        _recordings.Add(key, cmd);
        RecordedRanges++;
        return cmd;
    }

    internal void Draw(Cmd cmd, PaintStep range)
    {
        DescriptorSet boundGeometry = default, boundPair = default;
        ulong offset = 0; Silk.NET.Vulkan.Buffer triangles = default;
        var steps = range.Edited == 0 ? Scene.Scene.Draws : _frame.Steps;
        foreach (ref readonly var s in steps.AsSpan(range.First, range.Count))
        {
            switch (s.Op)
            {
                case PaintOp.Image:
                    Api.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, _pipelines.Image);
                    Bind(cmd, _pipelines.ImageDrawLayout, ImageSets[s.First]);
                    Api.CmdDraw(cmd, 4, 1, 0, 0);
                    boundGeometry = default; boundPair = default;
                    break;
                default:
                    if (s.Op != PaintOp.Fill && boundPair.Handle != BrushSets[s.Source].Handle)
                    {
                        var pair = BrushSets[s.Source];
                        Api.CmdBindDescriptorSets(cmd, PipelineBindPoint.Graphics, _pipelines.GeometryLayout, 1, 1, &pair, 0, null);
                        boundPair = pair;
                    }
                    if (s.Count == 0 && s.Edited == 0) break;
                    var set = s.Op == PaintOp.Fill ? GeometrySets[0] : s.Edited != 0 ? EditedGeometrySet : GeometrySets[s.Page];
                    if (boundGeometry.Handle != set.Handle) { Bind(cmd, _pipelines.GeometryLayout, set); boundGeometry = set; }
                    if (s.Op == PaintOp.Fill)
                    {
                        var buffer = (s.Edited != 0 ? EditedTriangles! : Scene.Fills[s.Page]).Buffer;
                        if (triangles.Handle != buffer.Handle) { triangles = buffer; Api.CmdBindVertexBuffers(cmd, 0, 1, &triangles, &offset); }
                    }
                    Api.CmdBindPipeline(cmd, PipelineBindPoint.Graphics, s.Op == PaintOp.Fill ? _pipelines.Fill : s.Op == PaintOp.Erase ? _pipelines.Erase : _pipelines.Stroke);
                    if (s.Edited != 0) Api.CmdDrawIndirect(cmd, Ranges!.Buffer, (ulong)(s.Edited-1) * (uint)sizeof(InstanceDraw), 1, (uint)sizeof(InstanceDraw));
                    else Api.CmdDraw(cmd, 4, (uint)s.Count, 0, (uint)s.First);
                    break;
            }
        }
    }

    private void UploadMaterials(PaintFrame frame) =>
        frame.Materials.CopyTo(new Span<MaterialUniform>(_materials.Mapped, frame.Materials.Length));

    private DescriptorSet GeometrySet(CanvasBuffer segments)
    {
        var set = Set(_pipelines.GeometrySet);
        BindBuffer(set, 0, _view); BindBuffer(set, 1, segments);
        BindBuffer(set, 2, _editedBrushes ?? Scene.Brushes); BindBuffer(set, 3, Scene.Curves);
        BindBuffer(set, 4, _materials);
        return set;
    }
    internal bool Update(PaintFrame next)
    {
        bool changed = false;
        var scene = Scene.Scene;
        if (!ReferenceEquals(next, _frame))
        {
            var edits = next.ChangesSince(_frame);
            if (edits.Lines || edits.Fills)
            {
                Ranges ??= new(_gpu, (ulong)scene.Draws.Length * (uint)sizeof(InstanceDraw), BufferUsageFlags.IndirectBufferBit);
                var ranges = new Span<InstanceDraw>(Ranges.Mapped, scene.Draws.Length);
                if (edits.Lines) next.Lines.WriteRanges(_frame.Lines, ranges);
                if (edits.Fills) next.Fills.WriteRanges(_frame.Fills, ranges);
            }
            if (UploadGeometry(next.Lines, _frame.Lines, ref _editedSegments, BufferUsageFlags.StorageBufferBit))
            {
                if (EditedGeometrySet.Handle == 0) EditedGeometrySet = GeometrySet(_editedSegments!);
                else BindBuffer(EditedGeometrySet, 1, _editedSegments!);
                changed = true;
            }
            changed |= UploadGeometry(next.Fills, _frame.Fills, ref EditedTriangles, BufferUsageFlags.VertexBufferBit);
            if (edits.Materials) UploadMaterials(next);
            if (edits.Styles)
            {
                bool reset = _editedBrushes == null;
                if (reset)
                {
                    _editedBrushes = new(_gpu, (ulong)scene.Brushes.Length * (uint)sizeof(BrushUniform), BufferUsageFlags.StorageBufferBit, CanvasBuffer.Storage.Editable);
                    foreach (var set in GeometrySets) BindBuffer(set, 2, _editedBrushes);
                    if (EditedGeometrySet.Handle != 0) BindBuffer(EditedGeometrySet, 2, _editedBrushes);
                    changed = true;
                }
                next.UploadStyles(scene, _frame, new(_editedBrushes!.Mapped, scene.Brushes.Length), reset);
                IncludeUpload(_editedBrushes.Publish(_gpu, (ulong)scene.Brushes.Length * (uint)sizeof(BrushUniform)));
            }
            if (edits.Images)
                foreach (var (i, image) in next.ImageChanges(_frame, scene))
                {
                    var before = _frame.Images.GetValueOrDefault(i, scene.Images[i]);
                    if (image == before) continue;
                    *(ImageDraw*)((byte*)_imageData!.Mapped + (uint)i * _imageStride) = image.Draw;
                    if (image.Texture != before.Texture)
                    {
                        BindImage(ImageSets[i], 0, _gpu.GetImage(image.Texture ?? ImagePrimitive.White));
                        changed = true;
                    }
                }
            _frame = next;
        }
        if (changed) ResetCommands();
        return changed;
    }
    private bool UploadGeometry<T>(GeometryFrame<T> next, GeometryFrame<T> previous, ref CanvasBuffer? buffer, BufferUsageFlags usage) where T : unmanaged
    {
        if (ReferenceEquals(next, previous) || next.Capacity == 0) return false;
        ulong bytes = (ulong)next.Capacity * (uint)sizeof(T);
        bool reset = buffer == null || buffer.Size < bytes;
        if (reset) { buffer?.Dispose(); buffer = new(_gpu, bytes, usage, CanvasBuffer.Storage.Editable); }
        var (first, count) = next.Upload(previous, new(buffer!.Mapped, next.Capacity), reset);
        IncludeUpload(buffer.Publish(_gpu, (ulong)count * (uint)sizeof(T), (ulong)first * (uint)sizeof(T)));
        return reset;
    }
    private void BindBuffer(DescriptorSet set, uint binding, CanvasBuffer buf)
    {
        var bi = new DescriptorBufferInfo(buf.Buffer, 0, buf.Size);
        var write = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = binding, DescriptorCount = 1, DescriptorType = binding == 0 ? DescriptorType.UniformBuffer : DescriptorType.StorageBuffer, PBufferInfo = &bi };
        Api.UpdateDescriptorSets(Device, 1, &write, 0, null);
    }
    public void Dispose()
    {
        ResetCommands();
        _editedSegments?.Dispose(); EditedTriangles?.Dispose(); _editedBrushes?.Dispose(); _imageData?.Dispose(); Ranges?.Dispose();
        _materials?.Dispose();
        Api.DestroyDescriptorPool(Device, _pool, null);
    }
}
