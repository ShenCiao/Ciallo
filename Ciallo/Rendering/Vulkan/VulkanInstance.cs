using System.Runtime.InteropServices;
using Avalonia.Vulkan;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.EXT;

namespace Ciallo.Rendering.Vulkan;

internal sealed unsafe class VulkanInstance : IVulkanInstance, IDisposable
{
    internal static readonly uint RequiredApiVersion = Vk.MakeVersion(1, 4, 0);
    public Vk Api { get; } = Vk.GetApi();
    public Instance Native { get; private set; }
    public nint Handle => Native.Handle;
    public IEnumerable<string> EnabledExtensions { get; private set; } = [];

    public static VulkanInstance Create()
    {
        var instance = new VulkanInstance();
        try
        {
            instance.Initialize();
            return instance;
        }
        catch
        {
            instance.Dispose();
            throw;
        }
    }

    internal ExtDebugUtils? DebugUtils { get; private set; }
    private DebugUtilsMessengerEXT _messenger;
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static Silk.NET.Core.Bool32 OnValidation(DebugUtilsMessageSeverityFlagsEXT severity, DebugUtilsMessageTypeFlagsEXT type,
        DebugUtilsMessengerCallbackDataEXT* data, void* user)
    {
        var level = severity == DebugUtilsMessageSeverityFlagsEXT.ErrorBitExt ? Serilog.Events.LogEventLevel.Error : Serilog.Events.LogEventLevel.Warning;
        Diagnostics.AppLog.Render.Write(level, "VulkanValidation {MessageType} {MessageId} {Message}", type,
            Marshal.PtrToStringUTF8((nint)data->PMessageIdName), Marshal.PtrToStringUTF8((nint)data->PMessage));
        return false;
    }

    private void Initialize()
    {
        if (Api.GetInstanceProcAddr(default, "vkEnumerateInstanceVersion") == 0)
            throw new NotSupportedException("Ciallo requires a Vulkan 1.4 loader.");
        uint loaderVersion;
        Check(Api.EnumerateInstanceVersion(&loaderVersion), "vkEnumerateInstanceVersion");
        if (loaderVersion < RequiredApiVersion)
            throw new NotSupportedException("Ciallo requires a Vulkan 1.4 loader.");

        uint count = 0;
        Check(Api.EnumerateInstanceExtensionProperties((byte*)null, ref count, null),
            "vkEnumerateInstanceExtensionProperties");
        var properties = new ExtensionProperties[count];
        fixed (ExtensionProperties* pointer = properties)
            Check(Api.EnumerateInstanceExtensionProperties((byte*)null, ref count, pointer),
                "vkEnumerateInstanceExtensionProperties");
        var extensions = properties
            .Select(property => Marshal.PtrToStringUTF8((nint)property.ExtensionName)!)
            .ToHashSet(StringComparer.Ordinal);
        string[] required = ["VK_KHR_surface", OperatingSystem.IsWindows()
            ? "VK_KHR_win32_surface" : "VK_KHR_xlib_surface"];
        if (!required.All(extensions.Contains))
            throw new NotSupportedException("The Vulkan driver does not support the required desktop surfaces.");

        string[] optional = ["VK_KHR_get_physical_device_properties2",
            "VK_KHR_external_memory_capabilities", "VK_KHR_external_semaphore_capabilities"];
        var enabled = required.Concat(optional.Where(extensions.Contains)).ToArray();
        bool validate = Diagnostics.AppLog.Validation;
        if (validate || extensions.Contains(ExtDebugUtils.ExtensionName)) enabled = [..enabled, ExtDebugUtils.ExtensionName];
        var messenger = new DebugUtilsMessengerCreateInfoEXT {
            SType = StructureType.DebugUtilsMessengerCreateInfoExt,
            MessageSeverity = DebugUtilsMessageSeverityFlagsEXT.WarningBitExt | DebugUtilsMessageSeverityFlagsEXT.ErrorBitExt,
            MessageType = DebugUtilsMessageTypeFlagsEXT.GeneralBitExt | DebugUtilsMessageTypeFlagsEXT.ValidationBitExt | DebugUtilsMessageTypeFlagsEXT.PerformanceBitExt,
            PfnUserCallback = new(&OnValidation)
        };
        var layer = validate ? SilkMarshal.StringToPtr("VK_LAYER_KHRONOS_validation") : 0;
        var names = SilkMarshal.StringArrayToPtr(enabled);
        var applicationName = SilkMarshal.StringToPtr("Ciallo");
        try
        {
            var application = new ApplicationInfo
            {
                SType = StructureType.ApplicationInfo,
                PApplicationName = (byte*)applicationName,
                ApiVersion = RequiredApiVersion
            };
            var createInfo = new InstanceCreateInfo
            {
                SType = StructureType.InstanceCreateInfo,
                PApplicationInfo = &application,
                PNext = validate ? &messenger : null,
                EnabledLayerCount = validate ? 1u : 0u,
                PpEnabledLayerNames = validate ? (byte**)&layer : null,
                EnabledExtensionCount = (uint)enabled.Length,
                PpEnabledExtensionNames = (byte**)names
            };
            Check(Api.CreateInstance(in createInfo, null, out var native), "vkCreateInstance");
            Native = native;
            EnabledExtensions = enabled;
            if (enabled.Contains(ExtDebugUtils.ExtensionName))
            {
                if (!Api.TryGetInstanceExtension<ExtDebugUtils>(native, out var utils))
                    throw new NotSupportedException("Could not load the enabled Vulkan debug utilities.");
                DebugUtils = utils;
            }
            if (validate)
            {
                Check(DebugUtils!.CreateDebugUtilsMessenger(native, in messenger, null, out _messenger), "vkCreateDebugUtilsMessengerEXT");
                Serilog.Log.Information("VulkanValidationEnabled");
            }
        }
        finally
        {
            if (validate) SilkMarshal.Free(layer);
            SilkMarshal.Free(applicationName);
            SilkMarshal.Free(names);
        }
    }

    // Skia and Avalonia obtain their entry points here. Vulkan requires device-wide idle to
    // exclude submissions to *both* queues, even when it originates in a native library.
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] private delegate int DeviceIdle(nint device);
    private DeviceIdle? _externalIdle;
    private nint _externalIdleAddress;
    internal void SynchronizeExternalIdle(VulkanGraphicsDevice device)
    {
        _externalIdle = handle =>
        {
            using var editor = device.LockQueue();
            using var canvas = device.LockCanvasQueue();
            return (int)Api.DeviceWaitIdle(new Device(handle));
        };
        _externalIdleAddress = Marshal.GetFunctionPointerForDelegate(_externalIdle);
    }
    public nint GetInstanceProcAddress(nint instance, string name) =>
        name == "vkDeviceWaitIdle" && _externalIdleAddress != 0 ? _externalIdleAddress : Api.GetInstanceProcAddr(new Instance(instance), name);

    public nint GetDeviceProcAddress(nint device, string name) =>
        name == "vkDeviceWaitIdle" && _externalIdleAddress != 0 ? _externalIdleAddress : Api.GetDeviceProcAddr(new Device(device), name);

    public void Dispose()
    {
        if (Native.Handle != 0)
        {
            if (_messenger.Handle != 0)
                DebugUtils!.DestroyDebugUtilsMessenger(Native, _messenger, null);
            DebugUtils?.Dispose();
            Api.DestroyInstance(Native, null);
            Native = default;
        }
        Api.Dispose();
    }

    internal static void Check(Result result, string operation)
    {
        if (result != Result.Success)
            throw new InvalidOperationException($"{operation} failed: {result}.")
                { Data = { ["GpuOperation"] = operation, ["VkResult"] = result.ToString() } };
    }
}
