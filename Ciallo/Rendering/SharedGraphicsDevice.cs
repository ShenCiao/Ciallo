namespace Ciallo.Rendering;

internal enum GraphicsApi
{
    Vulkan,
    Metal,
    Direct3D11
}

// Process-lifetime device. A canvas borrows it; closing a canvas must not destroy it.
internal abstract class SharedGraphicsDevice : IDisposable
{
    public override string ToString() => $"{Api} / {AdapterName}";

    internal static SharedGraphicsDevice CreateStandalone()
    {
        Diagnostics.AppLog.DeviceStarting(OperatingSystem.IsMacOS() ? "Metal" : "Vulkan", "Standalone");
        SharedGraphicsDevice gpu = OperatingSystem.IsMacOS() ? Metal.MetalGraphicsDevice.CreateStandaloneDevice() : Vulkan.VulkanGraphicsDevice.Create();
        Diagnostics.AppLog.DeviceReady(gpu, "Standalone");
        return gpu;
    }
    public abstract void Dispose();
    internal abstract FrameReadback CreateReadback(int width, int height);
    internal abstract void Prepare(Ciallo.Data.ImageTexture texture);
    public abstract GraphicsApi Api { get; }
    public abstract string AdapterName { get; }
    public abstract nint DeviceHandle { get; }

    // Hold this lease during queue access/submission, not during CPU command recording.
    // Sharing a queue lock does not replace GPU image barriers or cross-queue synchronization.
    public abstract IDisposable AcquireQueue();
    public abstract nint QueueHandle { get; }
}

// A sequence owns one offscreen output. Each Read finishes its submission before the
// next frame can overwrite the target or retire a previous scene version.
internal abstract class FrameReadback(SharedGraphicsDevice device) : IDisposable
{
    private CanvasPresentation? _resident;
    public void Read(CanvasSubmission frame, Span<byte> rgba)
    {
        try { ReadFrame(frame, rgba); }
        catch (Exception error) { frame.Scene.Origin.Failed(error, "Export.Readback", frame.Scene.Frames, frame.Size); throw; }
    }
    private void ReadFrame(CanvasSubmission frame, Span<byte> rgba)
    {
        // DX11 command lists retain their own GPU resources; there is no device-wide scene residency.
        if (device is Dx11GraphicsDevice)
        {
            Render(frame, rgba);
            frame.Scene.Origin.Trace("ReadbackCompleted", frame.Scene.Frames, frame.Size.Width, frame.Size.Height);
            return;
        }
        var previous = _resident;
        frame.Scene.Retain(device, previous);
        _resident = frame.Scene;
        try
        {
            Render(frame, rgba);
            frame.Scene.Origin.Trace("ReadbackCompleted", frame.Scene.Frames, frame.Size.Width, frame.Size.Height);
        }
        finally { previous?.Release(frame.Scene); }
    }
    protected abstract void Render(CanvasSubmission frame, Span<byte> rgba);
    protected abstract void ReleaseOutput();
    public void Dispose() { ReleaseOutput(); _resident?.Release(); }
}
