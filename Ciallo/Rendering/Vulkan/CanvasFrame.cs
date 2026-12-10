using Silk.NET.Vulkan;
using Cmd = Silk.NET.Vulkan.CommandBuffer;
using static Ciallo.Rendering.Vulkan.VulkanInstance;

namespace Ciallo.Rendering.Vulkan;

// A shared background, the selected exposure and a shared foreground, in paint order.
internal readonly record struct ExposureCommands(Cmd Background, Cmd Exposure, Cmd Foreground);
internal readonly record struct CanvasCommands(ExposureCommands Content, Cmd Overlay, Cmd Underlay, ulong ReadyAt = 0)
{
    public CanvasCommands WithInput(ulong readyAt) => this with { ReadyAt = Math.Max(ReadyAt, readyAt) };
}

internal sealed unsafe class CanvasFrame : IDisposable
{
    private readonly VulkanGraphicsDevice _gpu;
    public readonly CommandPool Pool;
    private readonly Fence _fence;
    private bool _pending;
    public readonly Cmd Cmd;
    public CanvasFrame(VulkanGraphicsDevice gpu)
    {
        _gpu = gpu;
        var pool = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = gpu.GraphicsQueueFamilyIndex };
        Check(gpu.Vk.CreateCommandPool(gpu.Native, &pool, null, out Pool), "create canvas command pool");
        var allocate = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = Pool, Level = CommandBufferLevel.Primary, CommandBufferCount = 1 };
        Check(gpu.Vk.AllocateCommandBuffers(gpu.Native, in allocate, out Cmd), "allocate canvas commands");
        var fi = new FenceCreateInfo { SType = StructureType.FenceCreateInfo };
        Check(gpu.Vk.CreateFence(gpu.Native, &fi, null, out _fence), "create canvas fence");
    }
    public bool IsComplete => !_pending || _gpu.Vk.GetFenceStatus(_gpu.Native, _fence) switch
    {
        Result.Success => true, Result.NotReady => false, var r => throw new InvalidOperationException($"editor fence: {r}")
    };
    public void Wait()
    {
        if (!_pending) return;
        Check(_gpu.Vk.WaitForFences(_gpu.Native, 1, in _fence, true, ulong.MaxValue), "wait canvas frame");
        _pending = false;
    }
    public void Begin(bool reusable = false)
    {
        Check(_gpu.Vk.ResetCommandPool(_gpu.Native, Pool, 0), "reset canvas commands");
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = reusable ? 0 : CommandBufferUsageFlags.OneTimeSubmitBit };
        Check(_gpu.Vk.BeginCommandBuffer(Cmd, &begin), "begin canvas commands");
    }
    public void End() => Check(_gpu.Vk.EndCommandBuffer(Cmd), "end canvas commands");
    public ulong Submit(Silk.NET.Vulkan.Semaphore acquired = default, Silk.NET.Vulkan.Semaphore finished = default, Silk.NET.Vulkan.Queue? queue = null, PipelineStageFlags waitStage = PipelineStageFlags.ColorAttachmentOutputBit, CanvasCommands layers = default, string operation = "submit canvas frame", Silk.NET.Vulkan.Semaphore published = default, bool publishUpload = false)
    {
        Cmd* commands = stackalloc Cmd[6];
        uint count = 0;
        if (layers.Underlay.Handle != 0) commands[count++] = layers.Underlay;
        if (layers.Content.Background.Handle != 0) commands[count++] = layers.Content.Background;
        if (layers.Content.Exposure.Handle != 0) commands[count++] = layers.Content.Exposure;
        if (layers.Content.Foreground.Handle != 0) commands[count++] = layers.Content.Foreground;
        if (layers.Overlay.Handle != 0) commands[count++] = layers.Overlay;
        commands[count++] = Cmd;
        var waits = stackalloc Silk.NET.Vulkan.Semaphore[3] { acquired, published, default };
        var stages = stackalloc PipelineStageFlags[3] { waitStage, PipelineStageFlags.FragmentShaderBit, default };
        var submit = new SubmitInfo
        {
            SType = StructureType.SubmitInfo, CommandBufferCount = count, PCommandBuffers = commands,
            WaitSemaphoreCount = published.Handle != 0 ? 2u : acquired.Handle == 0 ? 0u : 1u, PWaitSemaphores = waits, PWaitDstStageMask = stages,
            SignalSemaphoreCount = finished.Handle == 0 ? 0u : 1u, PSignalSemaphores = &finished
        };
        Check(_gpu.Vk.ResetFences(_gpu.Native, 1, in _fence), "reset canvas fence");
        ulong signal = 0;
        using (queue.HasValue ? _gpu.LockCanvasQueue() : _gpu.LockQueue())
        {
            // The timeline belongs to the editor queue. A native draw imports its inputs once;
            // neither an editor-only read nor a subsequent draw has to rendezvous with another queue.
            ulong need = queue.HasValue ? Math.Max(layers.ReadyAt, _gpu.AfterReadback) : 0;
            ulong* values = stackalloc ulong[3] { 0, 0, 0 };
            var timeline = new TimelineSemaphoreSubmitInfo { SType = StructureType.TimelineSemaphoreSubmitInfo };
            if (queue.HasValue && need > _gpu.CanvasUploadSeen)
            {
                uint i = submit.WaitSemaphoreCount++;
                waits[i] = _gpu.UploadTimeline; stages[i] = PipelineStageFlags.AllCommandsBit; values[i] = need;
                timeline.WaitSemaphoreValueCount = submit.WaitSemaphoreCount; timeline.PWaitSemaphoreValues = values;
                // Binary semaphore values are ignored but their array entries are required.
                timeline.SignalSemaphoreValueCount = submit.SignalSemaphoreCount; timeline.PSignalSemaphoreValues = &signal;
                submit.PNext = &timeline;
            }
            if (publishUpload && _gpu.HasIndependentCanvasQueue)
            {
                finished = _gpu.UploadTimeline; signal = ++_gpu.EditorUploadIssued;
                submit.SignalSemaphoreCount = 1; timeline.SignalSemaphoreValueCount = 1; timeline.PSignalSemaphoreValues = &signal;
                submit.PNext = &timeline;
            }
            Check(_gpu.Vk.QueueSubmit(queue ?? new(_gpu.QueueHandle), 1, &submit, _fence), operation);
            if (queue.HasValue) _gpu.CanvasUploadSeen = Math.Max(_gpu.CanvasUploadSeen, need);
        }
        _pending = true; // Only an accepted submission can signal the fence.
        return signal;
    }
    public ulong FinishBufferUpload()
    {
        var barrier = new MemoryBarrier2 { SType = StructureType.MemoryBarrier2, SrcStageMask = PipelineStageFlags2.CopyBit,
            SrcAccessMask = AccessFlags2.TransferWriteBit, DstStageMask = PipelineStageFlags2.AllGraphicsBit | PipelineStageFlags2.DrawIndirectBit,
            DstAccessMask = AccessFlags2.ShaderReadBit | AccessFlags2.VertexAttributeReadBit | AccessFlags2.IndirectCommandReadBit };
        var dependency = new DependencyInfo { SType = StructureType.DependencyInfo, MemoryBarrierCount = 1, PMemoryBarriers = &barrier };
        _gpu.Vk.CmdPipelineBarrier2(Cmd, &dependency);
        End(); return FinishUpload();
    }
    // The staging allocation is caller-owned. Its fence is local to the producer, not a canvas fence.
    public ulong FinishUpload()
    {
        ulong ready = Submit(operation: "submit graphics upload", publishUpload: true);
        Wait();
        return ready;
    }
    public void Dispose() { Wait(); _gpu.Vk.DestroyFence(_gpu.Native, _fence, null); _gpu.Vk.DestroyCommandPool(_gpu.Native, Pool, null); }
}
