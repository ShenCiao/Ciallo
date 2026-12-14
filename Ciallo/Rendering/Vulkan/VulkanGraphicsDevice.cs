using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Vulkan;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Queue = Silk.NET.Vulkan.Queue;

namespace Ciallo.Rendering.Vulkan;

internal sealed unsafe class VulkanGraphicsDevice : SharedGraphicsDevice, IVulkanDevice
{
    private readonly object _queueLock = new();
    private readonly object _canvasQueueLock;
    private readonly VulkanInstance _instance;
    private readonly Device _device;
    private readonly ImageTextureCache<CanvasAttachment> _images;
    internal readonly DeviceResourceCache<Array,CanvasBuffer> GeometryPages = new(buffer => buffer.Dispose());
    internal CanvasAttachment GetImage(Data.ImageTexture image)
    {
        using (LockQueue()) return _images.Get(image);
    }
    internal override FrameReadback CreateReadback(int width, int height) => new VulkanFrameReadback(this, width, height);
    internal override void Prepare(Data.ImageTexture texture) => GetImage(texture);
    // Issued under the editor queue lock; Seen and AfterReadback under the canvas queue lock.
    internal readonly Silk.NET.Vulkan.Semaphore UploadTimeline;
    internal ulong EditorUploadIssued, CanvasUploadSeen, AfterReadback;
    internal readonly CaptureRetirement Captures = new();
    private readonly Queue _queue;
    internal Queue CanvasQueue { get; }
    internal bool HasIndependentCanvasQueue => CanvasQueue.Handle != _queue.Handle;

    private VulkanGraphicsDevice(VulkanInstance instance, VulkanAdapter adapter, Device device,
        Queue queue, Queue canvasQueue, string[] enabledExtensions, QueueGlobalPriority globalPriority, string priorityReason)
    {
        _instance = instance;
        _device = device;
        _queue = queue;
        CanvasQueue = canvasQueue;
        _canvasQueueLock = HasIndependentCanvasQueue ? new() : _queueLock;
        if (HasIndependentCanvasQueue)
        {
            _instance.SynchronizeExternalIdle(this);
            var type = new SemaphoreTypeCreateInfo { SType = StructureType.SemaphoreTypeCreateInfo, SemaphoreType = SemaphoreType.Timeline };
            var info = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo, PNext = &type };
            VulkanInstance.Check(Vk.CreateSemaphore(device, in info, null, out UploadTimeline), "create editor upload timeline");
        }
        AdapterName = adapter.Name;
        PhysicalDeviceHandle = adapter.PhysicalDevice.Handle;
        GraphicsQueueFamilyIndex = adapter.QueueFamilyIndex;
        EnabledExtensions = enabledExtensions;
        GlobalPriority = globalPriority;
        PriorityReason = priorityReason;
        if (instance.DebugUtils is { } utils) Labels = new(utils, device);
        PaintPipelines = new(() => new VulkanPaintPipelines(this));
        Allocator = CanvasMemory.CreateAllocator(this);
        _images = new(image => image.Materialize(this, view => VulkanCanvasTexture.Capture(this, view, image),
            () => CanvasAttachment.Upload(this, image), handle => handle.ReadPixels(image.Width, image.Height)), texture => texture.Dispose());
    }

    internal VulkanCaptureLabels? Labels { get; }
    internal Lazy<VulkanPaintPipelines> PaintPipelines { get; }
    internal Vortice.Vulkan.VmaAllocator Allocator { get; }
    internal Vk Vk => _instance.Api;
    internal Instance VkInstance => _instance.Native;
    internal Device Native => _device;
    internal PhysicalDevice Physical => new(PhysicalDeviceHandle);

    public override GraphicsApi Api => GraphicsApi.Vulkan;
    public override string AdapterName { get; }
    public override nint DeviceHandle => _device.Handle;
    public nint Handle => DeviceHandle;
    public nint PhysicalDeviceHandle { get; }
    public uint GraphicsQueueFamilyIndex { get; }
    public IVulkanInstance Instance => _instance;
    public IEnumerable<string> EnabledExtensions { get; }
    public QueueGlobalPriority GlobalPriority { get; }
    public string PriorityReason { get; }
    public bool IsLost => false;
    public nint MainQueueHandle => QueueHandle;
    public override nint QueueHandle
    {
        get
        {
            Debug.Assert(Monitor.IsEntered(_queueLock));
            return _queue.Handle;
        }
    }

    internal QueueLease LockQueue() => new(_queueLock);
    internal QueueLease LockCanvasQueue() => new(_canvasQueueLock);
    public override IDisposable AcquireQueue() => LockQueue();
    public IDisposable Lock() => LockQueue();
    public object? TryGetFeature(Type featureType) => null;

    // Avalonia and future canvases borrow this process-lifetime device. Avalonia has no
    // public compositor shutdown barrier; never destroy it while Skia can still reference it.
    private bool _shared;
    public override void Dispose()
    {
        if (_shared) return;
        Captures.Join();
        GeometryPages.Dispose(); _images.Dispose();
        Vk.DestroySemaphore(_device, UploadTimeline, null);
        if (PaintPipelines.IsValueCreated) PaintPipelines.Value.Dispose();
        Vortice.Vulkan.Vma.vmaDestroyAllocator(Allocator);
        Vk.DestroyDevice(_device, null);
        _instance.Dispose();
    }

    public static VulkanGraphicsDevice Create(bool shared = false)
    {
        var instance = VulkanInstance.Create();
        try
        {
            using var presentation = new VulkanPresentation(instance);
            var compatible = FindCompatibleAdapters(instance, presentation);
            var adapter = OperatingSystem.IsWindows()
                ? VulkanAdapter.SelectByPreference(compatible, WindowsGpuPreference.GetAdapterLuids())
                : VulkanAdapter.SelectLinux(compatible, LinuxGpuPreference.UseDriverOrder());
            var device = CreateDevice(instance, adapter);
            device._shared = shared;
            return device;
        }
        catch
        {
            instance.Dispose();
            throw;
        }
    }

    private static List<VulkanAdapter> FindCompatibleAdapters(VulkanInstance instance,
        VulkanPresentation presentation)
    {
        var compatible = new List<VulkanAdapter>();
        foreach (var physical in instance.Api.GetPhysicalDevices(instance.Native))
        {
            var identity = new PhysicalDeviceIDProperties { SType = StructureType.PhysicalDeviceIDProperties };
            var properties = new PhysicalDeviceProperties2
            {
                SType = StructureType.PhysicalDeviceProperties2,
                PNext = &identity
            };
            instance.Api.GetPhysicalDeviceProperties2(physical, &properties);
            if (Diagnostics.AppLog.Tracing)
                Diagnostics.AppLog.Render.Information("VulkanAdapterProbed {Adapter} {DeviceType} {ApiVersionRaw}",
                    Marshal.PtrToStringUTF8((nint)properties.Properties.DeviceName), properties.Properties.DeviceType, properties.Properties.ApiVersion);
            if (properties.Properties.ApiVersion < VulkanInstance.RequiredApiVersion ||
                properties.Properties.DeviceType == PhysicalDeviceType.Cpu)
                continue;

            instance.Api.GetPhysicalDeviceFeatures(physical, out var features);
            if (!features.DrawIndirectFirstInstance)
                continue;

            uint extensionCount = 0;
            VulkanInstance.Check(instance.Api.EnumerateDeviceExtensionProperties(physical, (byte*)null,
                ref extensionCount, null), "vkEnumerateDeviceExtensionProperties");
            var extensionProperties = new ExtensionProperties[extensionCount];
            fixed (ExtensionProperties* pointer = extensionProperties)
                VulkanInstance.Check(instance.Api.EnumerateDeviceExtensionProperties(physical, (byte*)null,
                    ref extensionCount, pointer), "vkEnumerateDeviceExtensionProperties");
            var extensions = extensionProperties
                .Select(property => Marshal.PtrToStringUTF8((nint)property.ExtensionName)!).ToArray();
            if (!extensions.Contains("VK_KHR_swapchain"))
                continue;

            uint familyCount = 0;
            instance.Api.GetPhysicalDeviceQueueFamilyProperties(physical, ref familyCount, null);
            var families = new QueueFamilyProperties[familyCount];
            fixed (QueueFamilyProperties* pointer = families)
                instance.Api.GetPhysicalDeviceQueueFamilyProperties(physical, ref familyCount, pointer);
            for (uint index = 0; index < families.Length; index++)
            {
                const QueueFlags required = QueueFlags.GraphicsBit | QueueFlags.ComputeBit;
                if (families[index].QueueCount == 0 || (families[index].QueueFlags & required) != required ||
                    !presentation.Supports(physical, index))
                    continue;

                ulong? luid = identity.DeviceLuidvalid
                    ? BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(identity.DeviceLuid, 8))
                    : null;
                compatible.Add(new VulkanAdapter(physical,
                    Marshal.PtrToStringUTF8((nint)properties.Properties.DeviceName)!,
                    properties.Properties.DeviceType, luid, index, families[index].QueueCount, extensions));
                break;
            }
        }
        return compatible;
    }

    private static VulkanGraphicsDevice CreateDevice(VulkanInstance instance, VulkanAdapter adapter)
    {
        string[] optional = ["VK_KHR_external_memory", "VK_KHR_external_semaphore",
            "VK_KHR_dedicated_allocation", "VK_KHR_get_memory_requirements2",
            OperatingSystem.IsWindows() ? "VK_KHR_external_memory_win32" : "VK_KHR_external_memory_fd",
            OperatingSystem.IsWindows() ? "VK_KHR_external_semaphore_win32" : "VK_KHR_external_semaphore_fd"];
        var priorityPlan = VulkanQueuePriority.Query(instance, adapter);
        var extensions = new[] { "VK_KHR_swapchain" }.Concat(optional.Where(adapter.Extensions.Contains))
            .ToArray();
        var names = SilkMarshal.StringArrayToPtr(extensions);
        try
        {
            // The continuous presenter and the retained UI producer can submit independently.
            uint count = OperatingSystem.IsWindows() ? Math.Min(2u, adapter.QueueCount) : 1;
            var priorities = stackalloc float[] { 1f, 1f };
            var globalPriority = new DeviceQueueGlobalPriorityCreateInfo
            {
                SType = StructureType.DeviceQueueGlobalPriorityCreateInfo,
                GlobalPriority = priorityPlan.Requested
            };
            var uploads = new PhysicalDeviceVulkan12Features { SType = StructureType.PhysicalDeviceVulkan12Features,
                TimelineSemaphore = count > 1 };
            var drawing = new PhysicalDeviceVulkan13Features
            {
                SType = StructureType.PhysicalDeviceVulkan13Features,
                PNext = &uploads,
                DynamicRendering = true,
                Synchronization2 = true
            };
            var deviceFeatures = new PhysicalDeviceVulkan14Features
            {
                SType = StructureType.PhysicalDeviceVulkan14Features,
                PNext = &drawing,
                Maintenance5 = true,
                GlobalPriorityQuery = true
            };
            var queueInfo = new DeviceQueueCreateInfo
            {
                SType = StructureType.DeviceQueueCreateInfo,
                PNext = priorityPlan.Requested == QueueGlobalPriority.High ? &globalPriority : null,
                QueueFamilyIndex = adapter.QueueFamilyIndex,
                QueueCount = count,
                PQueuePriorities = priorities
            };
            // Edited paint batches use firstInstance to address their slice of the geometry buffer.
            var coreFeatures = new PhysicalDeviceFeatures { DrawIndirectFirstInstance = true };
            var createInfo = new DeviceCreateInfo
            {
                SType = StructureType.DeviceCreateInfo,
                PNext = &deviceFeatures,
                PEnabledFeatures = &coreFeatures,
                QueueCreateInfoCount = 1,
                PQueueCreateInfos = &queueInfo,
                EnabledExtensionCount = (uint)extensions.Length,
                PpEnabledExtensionNames = (byte**)names
            };
            var result = instance.Api.CreateDevice(adapter.PhysicalDevice, in createInfo, null, out var device);
            var reason = priorityPlan.Reason;
            // OS/driver policy can reject High even when the queue family advertises it.
            // Retry only the documented priority-denial/allocation errors, on the same GPU.
            if (globalPriority.GlobalPriority == QueueGlobalPriority.High &&
                result is Result.ErrorNotPermitted or Result.ErrorInitializationFailed)
            {
                reason = $"High rejected ({result}); using default Medium";
                globalPriority.GlobalPriority = QueueGlobalPriority.Medium;
                queueInfo.PNext = null;
                result = instance.Api.CreateDevice(adapter.PhysicalDevice, in createInfo, null, out device);
            }
            VulkanInstance.Check(result, "vkCreateDevice");
            instance.Api.GetDeviceQueue(device, adapter.QueueFamilyIndex, 0, out var canvasQueue);
            instance.Api.GetPhysicalDeviceProperties(adapter.PhysicalDevice, out var props);
            Serilog.Log.Information("VulkanAdapterSelected {Adapter} {ApiVersion} {DriverVersionRaw} {QueueFamily} {QueueCount} {Priority} {PriorityReason}",
                adapter.Name, $"{props.ApiVersion >> 22}.{(props.ApiVersion >> 12) & 1023}.{props.ApiVersion & 4095}", props.DriverVersion, adapter.QueueFamilyIndex, count, globalPriority.GlobalPriority, reason);
            instance.Api.GetDeviceQueue(device, adapter.QueueFamilyIndex, count - 1, out var editorQueue);
            try
            {
                return new VulkanGraphicsDevice(instance, adapter, device, editorQueue, canvasQueue, extensions,
                    globalPriority.GlobalPriority, reason);
            }
            catch
            {
                instance.Api.DestroyDevice(device, null);
                throw;
            }
        }
        finally
        {
            SilkMarshal.Free(names);
        }
    }

    internal readonly struct QueueLease : IDisposable
    {
        private readonly object _syncRoot;
        public QueueLease(object syncRoot)
        {
            _syncRoot = syncRoot;
            Monitor.Enter(syncRoot);
        }
        public void Dispose()
        {
            Monitor.Exit(_syncRoot);
        }
    }
}
