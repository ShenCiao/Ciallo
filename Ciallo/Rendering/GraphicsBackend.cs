using Avalonia;
using Avalonia.Metal;
using Avalonia.Platform;
using Avalonia.Vulkan;
using Ciallo.Rendering.Metal;
using Ciallo.Rendering.Vulkan;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Ciallo.Data;

namespace Ciallo.Rendering;

internal static class GraphicsBackend
{
    private static readonly Lazy<VulkanGraphicsDevice> VulkanDevice = new(() => VulkanGraphicsDevice.Create(shared: true));
    private static readonly TaskCompletionSource<SharedGraphicsDevice> Ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static readonly Channel<ImageTexture> ImageUploads = Channel.CreateUnbounded<ImageTexture>(new UnboundedChannelOptions { SingleReader = true });

    internal static bool UseWindowsDx11 { get; private set; }
    internal static string WindowsAdapter { get; private set; } = "";

    // Completes only after Skia has successfully created its context on this device.
    public static Task<SharedGraphicsDevice> Device => Ready.Task;
    internal static void BindDx11(nint device)
    {
        var gpu = new Dx11GraphicsDevice(device);
        if (Ready.TrySetResult(gpu))
        {
            Diagnostics.Dx11Validation.Current?.AttachDevice(gpu.Native);
            Diagnostics.AppLog.DeviceReady(gpu, "Shared");
        }
        else
        {
            gpu.Dispose();
            Debug.Assert(Ready.Task.Result.DeviceHandle == device);
        }
    }

    public static AppBuilder UseCialloGraphics(this AppBuilder builder)
    {
        if (OperatingSystem.IsWindows())
        {
            UseWindowsDx11 = true;
            Diagnostics.AppLog.DeviceStarting("D3D11 (Skia/ANGLE)", "Ciallo");
            var skia = builder.RenderingSubsystemInitializer!;
            return builder.UseRenderingSubsystem(() => { skia(); AvaloniaGraphicsBridge.Install(_ => { }, e => Diagnostics.AppLog.Failed(e, Serilog.Log.Logger, "Graphics.Context")); }, builder.RenderingSubsystemName!).With(new Win32PlatformOptions
            {
                RenderingMode = [Win32RenderingMode.AngleEgl],
                CompositionMode = [Win32CompositionMode.LowLatencyDxgiSwapChain],
                GraphicsAdapterSelectionCallback = SelectWindowsAdapter
            });
        }
        Diagnostics.AppLog.DeviceStarting(OperatingSystem.IsMacOS() ? "Metal" : "Vulkan", "Shared");
        if (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
            throw new PlatformNotSupportedException("Ciallo requires a native ARM64 process on an Apple Silicon Mac.");

        ImageTexture.QueueUpload = image => ImageUploads.Writer.TryWrite(image);
        var initializeSkia = builder.RenderingSubsystemInitializer!;
        return builder
            .UseRenderingSubsystem(() =>
            {
                initializeSkia();
                AvaloniaGraphicsBridge.Install(OnContextCreated, error =>
                {
                    Diagnostics.AppLog.Failed(error, Serilog.Log.Logger, "Graphics.Context");
                    Ready.TrySetException(error);
                });
            }, builder.RenderingSubsystemName!)
            .With(() => new VulkanOptions
            {
                CustomSharedDevice = VulkanDevice.Value
            })
            .With(new X11PlatformOptions
            {
                RenderingMode = [X11RenderingMode.Vulkan]
            })
            .With(new AvaloniaNativePlatformOptions
            {
                RenderingMode = [AvaloniaNativeRenderingMode.Metal]
            });
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int SelectWindowsAdapter(IReadOnlyList<PlatformGraphicsDeviceAdapterDescription> adapters)
    {
        var preferred = WindowsGpuPreference.GetAdapterLuids().First();
        var index = Enumerable.Range(0, adapters.Count).First(i => BitConverter.ToUInt64(adapters[i].DeviceLuid!) == preferred);
        WindowsAdapter = adapters[index].Description!;
        Serilog.Log.Information("Dx11EditorDevice {Adapter} {Luid}", WindowsAdapter, preferred);
        return index;
    }

    // One process-lifetime consumer. Upload failures propagate just like a render-thread failure.
    private static async void UploadImages(SharedGraphicsDevice device)
    {
        await foreach (var image in ImageUploads.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try { device.Prepare(image); }
            catch (Exception error)
            {
                Diagnostics.AppLog.Failed(error, Serilog.Log.ForContext("Backend", device.Api).ForContext("Width", image.Width).ForContext("Height", image.Height), "Image.Upload");
                throw;
            }
        }
    }

    private static void OnContextCreated(IPlatformGraphicsContext context)
    {
        SharedGraphicsDevice device;
        if (OperatingSystem.IsMacOS())
            device = new MetalGraphicsDevice((IMetalDevice)context);
        else
            device = (VulkanGraphicsDevice)((IVulkanPlatformGraphicsContext)context).Device;

        if (Ready.TrySetResult(device))
        {
            ThreadPool.UnsafeQueueUserWorkItem(UploadImages, device, preferLocal: false);
            Diagnostics.AppLog.DeviceReady(device, "Shared");
        }
        else
        {
            Debug.Assert(Ready.Task.Result.DeviceHandle == device.DeviceHandle);
        }
    }
}
