using Avalonia;
using Avalonia.Metal;
using Avalonia.Platform;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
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

    // Called by the compositor when it first targets each editor HWND.
    internal static Dx11GraphicsDevice BindDx11(nint device)
    {
        if (Ready.Task.IsCompleted)
        {
            Debug.Assert(Ready.Task.Result.DeviceHandle == device);
            return (Dx11GraphicsDevice)Ready.Task.Result;
        }
        var submission = (Dx11SubmissionThread)AvaloniaLocator.Current.GetRequiredService<IRenderTimer>();
        Debug.Assert(submission.CheckAccess());
        var gpu = new Dx11GraphicsDevice(device, submission);
        Diagnostics.Dx11Validation.Current?.AttachDevice(gpu.Native);
        using var dxgi = gpu.Native.QueryInterface<Vortice.DXGI.IDXGIDevice>();
        using var adapter = dxgi.GetAdapter();
        if (adapter.CheckInterfaceSupport<Vortice.DXGI.IDXGIDevice>(out long driver))
            Serilog.Log.Information("Dx11Driver {DriverVersion}", new Version((ushort)(driver >> 48),
                (ushort)(driver >> 32), (ushort)(driver >> 16), (ushort)driver).ToString());
        Ready.SetResult(gpu);
        Diagnostics.AppLog.DeviceReady(gpu, "Shared");
        return gpu;
    }

    public static AppBuilder UseCialloGraphics(this AppBuilder builder)
    {
        builder.With(new SkiaOptions { MaxGpuResourceSizeBytes = 256L * 1024 * 1024 })
            .With(new CompositionOptions { UseRegionDirtyRectClipping = true });

        if (OperatingSystem.IsWindows())
            return UseDx11(builder);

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
                    Diagnostics.AppLog.Failed(error, "Graphics.Context");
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
    private static AppBuilder UseDx11(AppBuilder builder)
    {
        UseWindowsDx11 = true;
        Diagnostics.AppLog.DeviceStarting("D3D11 (Skia/ANGLE)", "Ciallo");
        var skia = builder.RenderingSubsystemInitializer!;
        return builder.UseRenderingSubsystem(() =>
        {
            skia();
            AvaloniaLocator.CurrentMutable.Bind<IRenderTimer>().ToConstant(new Dx11SubmissionThread());
            AvaloniaGraphicsBridge.Install(_ => { }, e => Diagnostics.AppLog.Failed(e, "Graphics.Context"));
        }, builder.RenderingSubsystemName!).With(new Win32PlatformOptions
        {
            RenderingMode = [Win32RenderingMode.AngleEgl],
            CompositionMode = [Win32CompositionMode.LowLatencyDxgiSwapChain],
            GraphicsAdapterSelectionCallback = SelectWindowsAdapter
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
