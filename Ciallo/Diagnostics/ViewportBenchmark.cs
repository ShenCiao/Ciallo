using System.Diagnostics;
using System.Runtime.Versioning;
using Ciallo.Rendering;
using Ciallo.Rendering.Metal;
using Ciallo.Rendering.Vulkan;
using Silk.NET.Vulkan;
using static Ciallo.Rendering.Vulkan.VulkanInstance;

namespace Ciallo.Diagnostics;

// Measures repeated GPU submissions, not image encoding, readback or scene preparation.
internal static class ViewportBenchmark
{
    internal static void Measure(CanvasViewport viewport, SharedGraphicsDevice device, int samples)
    {
        var view = viewport.Snapshot();
        view.Scene.Retain(device, null);
        try
        {
            if (OperatingSystem.IsMacOS()) MeasureMetal(view, (MetalGraphicsDevice)device, samples);
            else MeasureVulkan(view, (VulkanGraphicsDevice)device, samples);
        }
        finally { view.Scene.Release(); }
    }
    [SupportedOSPlatform("macos")]
    private static void MeasureMetal(CanvasSubmission view, MetalGraphicsDevice gpu, int samples)
    {
        using var renderer = new MetalCanvasTexture(gpu, view.Size.Width, view.Size.Height);
        var surface = MetalPaint.paintSurface(gpu.DeviceHandle, view.Size.Width, view.Size.Height);
        if (surface == 0) throw new OutOfMemoryException("Metal benchmark surface");
        try
        {
            var times = new double[samples];
            for (int i = -12; i < samples; i++)
            {
                renderer.RenderTo(surface, view);
                var ms = MetalPaint.paintWaitTime(surface, out var error);
                if (ms < 0) throw MetalPaint.Failure("Metal benchmark wait", error);
                if (i >= 0) times[i] = ms;
            }
            Array.Sort(times);
            Serilog.Log.Information("ViewportBenchmark {Samples} {GpuP50Ms} {GpuP95Ms}", samples, times[samples/2], times[(samples-1)*95/100]);
            Console.WriteLine($"{gpu.AdapterName} | {view.Size} | GPU p50={times[samples/2]:F3} ms");
        }
        finally { MetalPaint.paintRelease(surface); }
    }
    private static unsafe void MeasureVulkan(CanvasSubmission view, VulkanGraphicsDevice gpu, int samples)
    {
        var p = view.Scene;
        Extent2D extent = new((uint)view.Size.Width, (uint)view.Size.Height);
        using var vp = new VulkanPaintViewport(gpu, p.Content.Vulkan, extent, Format.R8G8B8A8Unorm, ImageLayout.ShaderReadOnlyOptimal,
            p.Content.Playback, p.Overlay?.Vulkan, p.Underlay?.Vulkan);
        using var output = new CanvasAttachment(gpu, extent, Format.R8G8B8A8Unorm);
        using var frame = new CanvasFrame(gpu);
        vp.PrepareFrame(p.Frames);
        var qi = new QueryPoolCreateInfo { SType = StructureType.QueryPoolCreateInfo, QueryType = QueryType.Timestamp, QueryCount = 2 };
        Check(gpu.Vk.CreateQueryPool(gpu.Native, &qi, null, out var queries), "create viewport timer");
        try
        {
            gpu.Vk.GetPhysicalDeviceProperties(gpu.Physical, out var props);
            frame.Begin(reusable: true);
            gpu.Vk.CmdResetQueryPool(frame.Cmd, queries, 0, 2);
            gpu.Vk.CmdWriteTimestamp(frame.Cmd, PipelineStageFlags.TopOfPipeBit, queries, 0);
            vp.Record(frame.Cmd, output);
            gpu.Vk.CmdWriteTimestamp(frame.Cmd, PipelineStageFlags.BottomOfPipeBit, queries, 1);
            frame.End();
            var times = new double[samples]; var cpu = new double[samples];
            ulong* ticks = stackalloc ulong[2]; long allocations = 0;
            for (int i = -12; i < samples; i++)
            {
                if (i == 0) allocations = GC.GetAllocatedBytesForCurrentThread();
                var start = Stopwatch.GetTimestamp(); vp.SetCamera(view.Camera, extent, view.Seconds); frame.Submit();
                if (i >= 0) cpu[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                frame.Wait();
                Check(gpu.Vk.GetQueryPoolResults(gpu.Native, queries, 0, 2, 16, ticks, 8, QueryResultFlags.Result64Bit), "read viewport timer");
                if (i >= 0) times[i] = (ticks[1] - ticks[0]) * (double)props.Limits.TimestampPeriod / 1e6;
            }
            allocations = GC.GetAllocatedBytesForCurrentThread() - allocations;
            Vortice.Vulkan.Vma.vmaCalculateStatistics(gpu.Allocator, out var memory);
            var usage = memory.total.statistics;
            Console.WriteLine($"VMA: {usage.allocationCount} allocations ({usage.allocationBytes / 1048576d:F1} MiB), {usage.blockCount} blocks ({usage.blockBytes / 1048576d:F1} MiB)");
            Array.Sort(times); Array.Sort(cpu);
            Serilog.Log.Information("ViewportBenchmark {Samples} {GpuP50Ms} {GpuP95Ms} {CpuP50Us} {BytesPerFrame} {AllocatedBytes}",
                samples, times[samples/2], times[(samples-1)*95/100], cpu[samples/2], allocations / (double)samples, usage.allocationBytes);
            Console.WriteLine($"{gpu.AdapterName} | {view.Size} | frames={samples} | GPU p50={times[samples/2]:F3} ms p95={times[(samples-1)*95/100]:F3} ms | CPU camera-to-submit p50={cpu[samples/2]:F1} us p95={cpu[(samples-1)*95/100]:F1} us | {allocations / (double)samples:F1} B/frame | steps={p.Content.Playback.Plans[p.Frames.Exposure].Steps.Length} targets={p.Content.Playback.TargetCount} segments={p.Content.Scene.LinePages.Sum(page => page.Length)} fillPatches={p.Content.Scene.FillPages.Sum(page => page.Length)}");
        }
        finally { gpu.Vk.DestroyQueryPool(gpu.Native, queries, null); }
    }
}
