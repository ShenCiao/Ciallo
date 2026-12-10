using Ciallo.Diagnostics;
using System.Runtime.InteropServices;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Semaphore = Silk.NET.Vulkan.Semaphore;
using static Ciallo.Rendering.Vulkan.VulkanInstance;

namespace Ciallo.Rendering.Vulkan;

/// <summary>The main window owns one swapchain, including when no document is open.</summary>
internal sealed unsafe class VulkanCanvasSurface : IDisposable
{
    private readonly VulkanGraphicsDevice _gpu;
    private readonly KhrSurface _surfaces;
    private readonly KhrSwapchain _swapchains;
    private readonly SurfaceKHR _surface;
    private readonly Semaphore _acquired;
    private readonly SurfaceFormatKHR _format;
    private readonly PresentModeKHR _mode;
    private SwapchainKHR _swapchain;
    private long _submitted, _presented, _rebuildWindow;
    private int _rebuildCount;
    private VulkanPaintViewport? _viewport;
    private CanvasFrame[] _frames = [];
    private CanvasAttachment[] _images = [];
    private Semaphore[] _finished = [];
    private CanvasFrame? _last;
    private CanvasPresentation? _presentation;
    private VulkanEditorPass? _editor;
    private CanvasAttachment? _art;
    private bool[] _recorded = [];
    private Extent2D _windowRequest;
    private bool _outdated;

    public VulkanCanvasSurface(VulkanGraphicsDevice gpu, nint window)
    {
        _gpu = gpu;
        if (!gpu.Vk.TryGetInstanceExtension(gpu.VkInstance, out _surfaces!) || !gpu.Vk.TryGetDeviceExtension(gpu.VkInstance, gpu.Native, out _swapchains!))
            throw new NotSupportedException("Vulkan WSI is unavailable.");
        gpu.Vk.TryGetInstanceExtension<KhrWin32Surface>(gpu.VkInstance, out var win);
        using (win)
        {
            var info = new Win32SurfaceCreateInfoKHR { SType = StructureType.Win32SurfaceCreateInfoKhr, Hwnd = window, Hinstance = GetModuleHandleW(null) };
            Check(win.CreateWin32Surface(gpu.VkInstance, &info, null, out _surface), "create HWND surface");
        }
        try
        {
            Check(_surfaces.GetPhysicalDeviceSurfaceSupport(gpu.Physical, gpu.GraphicsQueueFamilyIndex, _surface, out var supported), "check canvas queue");
            if (!supported) throw new NotSupportedException("The graphics queue cannot present this window.");
            uint n = 0;
            Check(_surfaces.GetPhysicalDeviceSurfaceFormats(gpu.Physical, _surface, &n, null), "count canvas formats");
            var formats = new SurfaceFormatKHR[n];
            fixed (SurfaceFormatKHR* ptr = formats) Check(_surfaces.GetPhysicalDeviceSurfaceFormats(gpu.Physical, _surface, &n, ptr), "canvas formats");
            _format = formats.First(f => f.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr && f.Format is Format.B8G8R8A8Unorm or Format.R8G8B8A8Unorm);
            Check(_surfaces.GetPhysicalDeviceSurfacePresentModes(gpu.Physical, _surface, &n, null), "count present modes");
            var modes = new PresentModeKHR[n];
            fixed (PresentModeKHR* ptr = modes) Check(_surfaces.GetPhysicalDeviceSurfacePresentModes(gpu.Physical, _surface, &n, ptr), "canvas present modes");
            _mode = modes.Contains(PresentModeKHR.ImmediateKhr) ? PresentModeKHR.ImmediateKhr
                : modes.Contains(PresentModeKHR.MailboxKhr) ? PresentModeKHR.MailboxKhr : PresentModeKHR.FifoKhr;
            _acquired = NewSemaphore();
        }
        catch { Dispose(); throw; }
    }

    private Semaphore NewSemaphore()
    {
        var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
        Check(_gpu.Vk.CreateSemaphore(_gpu.Native, &info, null, out var semaphore), "create WSI semaphore");
        return semaphore;
    }

    private bool Rebuild(Extent2D requested)
    {
        DockResizeTrace.Mark(ResizePhase.RebuildBegin, (int)requested.Width, (int)requested.Height);
        var reason = _outdated ? "OutOfDate" : _editor == null ? "FirstSurface" : "Resize";
        ReleaseImages();
        Check(_surfaces.GetPhysicalDeviceSurfaceCapabilities(_gpu.Physical, _surface, out var caps), "canvas capabilities");
        Extent2D extent = caps.CurrentExtent.Width == uint.MaxValue ? new(
            Math.Clamp(requested.Width, caps.MinImageExtent.Width, caps.MaxImageExtent.Width),
            Math.Clamp(requested.Height, caps.MinImageExtent.Height, caps.MaxImageExtent.Height)) : caps.CurrentExtent;
        DockResizeTrace.Mark(ResizePhase.NativeExtent, (int)extent.Width, (int)extent.Height);
        if (extent.Width == 0 || extent.Height == 0) return false;
        uint count = Math.Max(3, caps.MinImageCount);
        if (caps.MaxImageCount > 0) count = Math.Min(count, caps.MaxImageCount);
        var info = new SwapchainCreateInfoKHR
        {
            SType = StructureType.SwapchainCreateInfoKhr,
            Surface = _surface,
            MinImageCount = count,
            ImageFormat = _format.Format,
            ImageColorSpace = _format.ColorSpace,
            ImageExtent = extent,
            ImageArrayLayers = 1,
            ImageUsage = ImageUsageFlags.ColorAttachmentBit,
            PreTransform = caps.CurrentTransform,
            CompositeAlpha = (CompositeAlphaFlagsKHR)((uint)caps.SupportedCompositeAlpha & (0u - (uint)caps.SupportedCompositeAlpha)),
            PresentMode = _mode,
            Clipped = true
        };
        Check(_swapchains.CreateSwapchain(_gpu.Native, &info, null, out _swapchain), "create canvas swapchain");
        DockResizeTrace.Mark(ResizePhase.SwapchainCreated);
        Check(_swapchains.GetSwapchainImages(_gpu.Native, _swapchain, &count, null), "count canvas images");
        var images = new Image[count];
        fixed (Image* ptr = images) Check(_swapchains.GetSwapchainImages(_gpu.Native, _swapchain, &count, ptr), "get canvas images");
        _editor = new(_gpu, extent, _format.Format);
        _windowRequest = requested;
        DockResizeTrace.Mark(ResizePhase.ViewportAllocated);
        _recorded = new bool[count];
        _frames = new CanvasFrame[count]; _images = new CanvasAttachment[count]; _finished = new Semaphore[count];
        for (int i = 0; i < count; i++)
        {
            _gpu.Labels?.Name(ObjectType.Image, images[i].Handle, $"Canvas swapchain image {i}");
            _images[i] = new(_gpu, extent, _format.Format, images[i]);
            _finished[i] = NewSemaphore();
            _frames[i] = new(_gpu);
        }

        var now = Environment.TickCount64;
        if (now - _rebuildWindow >= 2000) { _rebuildWindow = now; _rebuildCount = 0; }
        var log = Serilog.Log.Logger;
        if (++_rebuildCount == 16) log.Warning("FrequentSwapchainRebuilds {Count} in 2 seconds", _rebuildCount);
        log.Information("SwapchainRebuilt {Reason} {Width} {Height} {Format} {PresentMode} {ImageCount}",
            reason, extent.Width, extent.Height, _format.Format, _mode, count);
        _outdated = false;
        return true;
    }

    public void WaitForDraw() => _last?.Wait();

    public bool Present(CanvasPresentation? scene, CanvasView view, Func<CanvasView> latestView, VulkanEditorFrames.Slot ui)
    {
        var requested = view.Size;
        var window = new Extent2D((uint)ui.Size.Width, (uint)ui.Size.Height);
        if (_editor == null || _windowRequest.Width != window.Width || _windowRequest.Height != window.Height || _outdated)
            if (!Rebuild(window)) return false;
        if (scene != null && (_viewport == null || _viewport.Extent.Width != requested.Width || _viewport.Extent.Height != requested.Height))
        {
            Array.Clear(_recorded);
            _viewport?.Dispose(); _art?.Dispose();
            _viewport = new(_gpu, scene.Content.Vulkan, requested, _format.Format, ImageLayout.ShaderReadOnlyOptimal, scene.Content.Playback, scene.Overlay?.Vulkan, scene.Underlay?.Vulkan);
            _art = new(_gpu, requested, _format.Format);
            _gpu.Labels?.Name(ObjectType.Image, _art.Image.Handle, "Window canvas output");
        }
        else if (scene != null && scene != _presentation)
        {
            if (_viewport!.SetScene(scene.Content.Vulkan, scene.Content.Playback, scene.Overlay?.Vulkan, scene.Underlay?.Vulkan)) Array.Clear(_recorded);
        }
        else if (scene == null && _viewport != null)
        {
            _viewport.Dispose(); _viewport = null; _art!.Dispose(); _art = null;
        }
        _presentation = scene;
        uint index;
        DockResizeTrace.Mark(ResizePhase.AcquireBegin);
        var result = _swapchains.AcquireNextImage(_gpu.Native, _swapchain, 16_000_000, _acquired, default, &index);
        DockResizeTrace.Mark(ResizePhase.AcquireResult, (int)result);
        if (result is Result.NotReady or Result.Timeout) return false;
        if (result == Result.ErrorOutOfDateKhr) { _outdated = true; return false; }
        if (result != Result.SuboptimalKhr) Check(result, "acquire canvas image");
        // The submitted camera and viewport size can change during acquire. Use one snapshot for projection,
        // viewport and clipping. Finish this acquisition even if the window just hid.
        var latest = latestView();
        if (latest.Size.Width == requested.Width && latest.Size.Height == requested.Height) view = latest;
        var frame = _frames[index];
        var frames = scene?.Frames;
        if (scene != null)
        {
            if (_viewport!.PrepareFrame(frames!)) Array.Clear(_recorded);
            _viewport.SetCamera(view.Camera, requested, view.Seconds);
        }
        if (_editor!.Update(ui.Image!, _art, view)) Array.Clear(_recorded);
        if (!_recorded[index])
        {
            frame.Begin(reusable: true);
            _viewport?.RecordOutput(frame.Cmd, _art!, requested);
            _editor.Record(frame.Cmd, _images[index]);
            frame.End(); _recorded[index] = true;
            DockResizeTrace.Mark(ResizePhase.CommandsRecorded, (int)requested.Width, (int)requested.Height);
        }
        var layers = (_viewport?.PrepareSubmission(requested) ?? default).WithInput(_editor.InputsReadyAt);
        var done = _finished[index];
        var sw = _swapchain;
        var present = new PresentInfoKHR { SType = StructureType.PresentInfoKhr, WaitSemaphoreCount = 1, PWaitSemaphores = &done, SwapchainCount = 1, PSwapchains = &sw, PImageIndices = &index };
        DockResizeTrace.Mark(ResizePhase.SubmitBegin, (int)index);
        frame.Submit(_acquired, done, _gpu.CanvasQueue, layers: layers,
            published: ui.NeedsWait ? ui.Ready : default);
        ui.NeedsWait = false;
        _last = frame;
        scene?.Origin.TraceOnce("CanvasSubmitted", frames!, (int)requested.Width, (int)requested.Height, ref _submitted);
        DockResizeTrace.Mark(ResizePhase.PresentQueueLock);
        using (_gpu.LockCanvasQueue())
        {
            DockResizeTrace.Mark(ResizePhase.PresentBegin);
            result = _swapchains.QueuePresent(_gpu.CanvasQueue, &present);
        }
        DockResizeTrace.Mark(ResizePhase.PresentResult, (int)result, (int)index);
        _outdated = result is Result.ErrorOutOfDateKhr or Result.SuboptimalKhr;
        if (!_outdated) Check(result, "present canvas");
        if (scene != null && (result == Result.Success || result == Result.SuboptimalKhr))
        {
            scene.Origin.TraceOnce("CanvasPresented", frames!, (int)requested.Width, (int)requested.Height, ref _presented);
            DockResizeTrace.Mark(ResizePhase.PresentedSize, (int)requested.Width, (int)requested.Height);
        }
        return !_outdated;
    }

    private void ReleaseImages()
    {
        if (_swapchain.Handle == 0) return;
        DockResizeTrace.Mark(ResizePhase.RetireQueueLock);
        using (_gpu.LockCanvasQueue())
        {
            DockResizeTrace.Mark(ResizePhase.RetireQueueIdle);
            Check(_gpu.Vk.QueueWaitIdle(_gpu.CanvasQueue), "retire canvas images");
        }
        DockResizeTrace.Mark(ResizePhase.RetireQueueDone);
        foreach (var frame in _frames) frame?.Dispose();
        foreach (var image in _images) image?.Dispose();
        foreach (var sem in _finished) _gpu.Vk.DestroySemaphore(_gpu.Native, sem, null);
        _editor?.Dispose(); _editor = null; _art?.Dispose(); _art = null;
        _viewport?.Dispose(); _viewport = null; _last = null; _presentation = null;
        _swapchains.DestroySwapchain(_gpu.Native, _swapchain, null); _swapchain = default;
        DockResizeTrace.Mark(ResizePhase.Destroyed);
    }
    public void Dispose()
    {
        ReleaseImages();
        _gpu.Vk.DestroySemaphore(_gpu.Native, _acquired, null);
        _surfaces.DestroySurface(_gpu.VkInstance, _surface, null);
        _swapchains.Dispose(); _surfaces.Dispose();
    }
    [DllImport("kernel32")] private static extern nint GetModuleHandleW(char* name);
}
