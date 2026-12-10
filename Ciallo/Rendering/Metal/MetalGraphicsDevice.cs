using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Metal;

namespace Ciallo.Rendering.Metal;

[SupportedOSPlatform("macos")]
internal sealed class MetalGraphicsDevice : SharedGraphicsDevice
{
    private readonly IMetalDevice? _borrowed;
    private readonly object _queueLock = new();
    public MetalGraphicsDevice(IMetalDevice device) : this(device.Device, device.CommandQueue) => _borrowed = device;
    [DllImport(MetalPaint.Library)] private static extern nint paintExportDevice();
    [DllImport(MetalPaint.Library)] private static extern nint paintExportQueue(nint device);
    internal static MetalGraphicsDevice CreateStandaloneDevice()
    {
        var device = paintExportDevice();
        if (device == 0) throw new NotSupportedException("No Metal device available.");
        var queue = paintExportQueue(device);
        if (queue == 0) { MetalPaint.paintRelease(device); throw new InvalidOperationException("Cannot create Metal command queue."); }
        return new(device, queue);
    }
    private MetalGraphicsDevice(nint device, nint queue)
    {
        (DeviceHandle, QueueHandle) = (device, queue);
        _paintMaterials = new(() => MetalPaint.Materials(device));
        _images = new(image => image.Materialize(this, view => MetalCanvasTexture.Capture(this, view),
            () => MetalPaint.UploadImage(DeviceHandle, QueueHandle, image), handle => Read(handle, image.Width, image.Height)), MetalPaint.paintRelease);
        var name = Send(device, RegisterSelector("name"));
        AdapterName = Marshal.PtrToStringUTF8(Send(name, RegisterSelector("UTF8String")))!;
    }

    private readonly ImageTextureCache<nint> _images;
    private readonly DeviceResourceCache<Array,nint> _geometry = new(MetalPaint.paintRelease);
    internal unsafe nint GetPage<T>(T[] page) where T : unmanaged => _geometry.Get(page,Math.Max(64,(long)page.Length*sizeof(T)), a =>
    {
        fixed (T* data = (T[])a)
        {
            nint buffer = MetalPaint.paintPage(DeviceHandle,data,(nuint)page.Length*(nuint)sizeof(T));
            return buffer != 0 ? buffer : throw new OutOfMemoryException("Metal geometry page");
        }
    });
    internal nint GetImage(Data.ImageTexture texture)
    {
        using (AcquireQueue()) return _images.Get(texture);
    }
    internal override FrameReadback CreateReadback(int width, int height) => new MetalFrameReadback(this, width, height);
    internal override void Prepare(Data.ImageTexture texture) => GetImage(texture);
    private unsafe byte[] Read(nint texture, int width, int height)
    {
        var pixels = new byte[checked(width*height*4)];
        using (AcquireQueue()) fixed (byte* p = pixels)
            if (MetalPaint.paintReadPixels(texture, QueueHandle, p, out var error) == 0) throw MetalPaint.Failure("Metal texture readback", error);
        return pixels;
    }
    private readonly Lazy<nint[]> _paintMaterials;
    internal nint[] PaintMaterials => _paintMaterials.Value;

    public override GraphicsApi Api => GraphicsApi.Metal;
    public override string AdapterName { get; }
    public override nint DeviceHandle { get; }
    public override nint QueueHandle { get; }
    public override IDisposable AcquireQueue()
    {
        if (_borrowed != null) return _borrowed.EnsureCurrent();
        Monitor.Enter(_queueLock);
        return R3.Disposable.Create(() => Monitor.Exit(_queueLock));
    }
    public override void Dispose()
    {
        _geometry.Dispose(); _images.Dispose();
        if (_paintMaterials.IsValueCreated) foreach (var shader in _paintMaterials.Value.AsSpan(1)) MetalPaint.paintRelease(shader);
        if (_borrowed == null) { MetalPaint.paintRelease(QueueHandle); MetalPaint.paintRelease(DeviceHandle); }
    }

    // The Avalonia compositor owns both native objects. Do not release borrowed handles.
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_registerName")]
    private static extern nint RegisterSelector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);
}
