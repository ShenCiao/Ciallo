using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using Ciallo.Rendering.Metal;
using Ciallo.Rendering.Vulkan;
using SkiaSharp;

namespace Ciallo.Rendering;

// The viewport publishes the latest view. The compositor samples it once per visible frame.
internal sealed class CanvasVisual : CompositionCustomVisualHandler
{
    internal static readonly object Start = new(), Close = new();
    private CanvasSubmission? _requested;
    private CanvasPresentation? _resident;
    private bool _closed;
    private long _composited;
    private CanvasTexture? _texture;

    public void Update(CanvasSubmission? viewport) => Volatile.Write(ref _requested, viewport);
    public override void OnMessage(object message)
    {
        if (message == Close)
        {
            _closed = true;
            _texture?.Dispose(); _texture = null;
            _resident?.Release(); _resident = null;
        }
        else if (message == Start)
            Invalidate();
    }
    public override void OnAnimationFrameUpdate() => Invalidate();
    public override void OnRender(ImmediateDrawingContext context)
    {
        if (_closed) return;
        var view = Volatile.Read(ref _requested);
        if (view is null || view.Size.Width <= 0 || view.Size.Height <= 0) return;
        try { Draw(context, view); }
        catch (Exception error) { view.Scene.Origin.Failed(error, "Compositor.Draw", view.Scene.Frames, view.Size); throw; }
    }
    private void Draw(ImmediateDrawingContext context, CanvasSubmission view)
    {
        var scene = view.Scene;
        using var lease = ((ISkiaSharpApiLeaseFeature)context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature))!).Lease();
        // Bitmap-only inspection contexts have no underlying native graphics queue.
        if (lease.GrContext is not { } skia) return;
        var previous = _resident;
        if (previous != scene)
        {
            scene.Retain(GraphicsBackend.Device.GetAwaiter().GetResult(), previous);
            _resident = scene;
        }
        if (_texture == null || _texture.Width != view.Size.Width || _texture.Height != view.Size.Height)
        {
            _texture?.Dispose();
            var gpu = GraphicsBackend.Device.GetAwaiter().GetResult();
            _texture = CanvasTexture.Create(gpu, view.Size.Width, view.Size.Height, scene);
        }
        using var image = _texture.Render(skia, view, out var frames);
        if (previous != scene) previous?.Release(scene);
        lease.SkCanvas.DrawImage(image, new SKRect(0, 0, (float)EffectiveSize.X, (float)EffectiveSize.Y), SKSamplingOptions.Default);
        scene.Origin.TraceOnce("Composited", frames, view.Size.Width, view.Size.Height, ref _composited);
        RegisterForNextAnimationFrameUpdate();
    }
}

internal abstract class CanvasTexture(int width, int height) : IDisposable
{
    internal int Width { get; } = width;
    internal int Height { get; } = height;
    internal abstract SKImage Render(GRContext skia, CanvasSubmission view, out CanvasFrames frames);
    public abstract void Dispose();

    internal static CanvasTexture Create(SharedGraphicsDevice gpu, int width, int height, CanvasPresentation scene) =>
        OperatingSystem.IsMacOS() ? new MetalCanvasTexture((MetalGraphicsDevice)gpu, width, height)
            : new VulkanCanvasTexture((VulkanGraphicsDevice)gpu, width, height, scene);

}

// Immutable sample for one GPU submission. Passes stay separate but cannot consume different edits.
internal sealed record CanvasFrames(PaintFrame Content, PaintFrame? Overlay, int Exposure, PaintFrame? Underlay = null, PaintFrame? Inserts = null)
{
    private static long _sequence;
    internal long Publication { get; } = Interlocked.Increment(ref _sequence);
}

internal sealed class CanvasPresentation(CanvasSceneVersion content, CanvasSceneVersion? overlay = null, CanvasSceneVersion? underlay = null)
{
    internal Diagnostics.RenderOrigin Origin { get; init; }
    public CanvasSceneVersion Content { get; } = content;
    public CanvasSceneVersion? Overlay { get; } = overlay;
    public CanvasSceneVersion? Underlay { get; } = underlay;
    private CanvasFrames _frames = new(content.Scene.Edits.Current, overlay?.Scene.Edits.Current, content.Playback.Index, underlay?.Scene.Edits.Current, content.Inserts?.Scene.Edits.Current);
    public CanvasFrames Frames => Volatile.Read(ref _frames);
    internal CanvasPresentation Freeze(bool standalone, Dictionary<CanvasSceneVersion, CanvasSceneVersion>? copies = null)
    {
        CanvasSceneVersion Copy(CanvasSceneVersion source)
        {
            if (!standalone) return source;
            if (copies == null) return source.ForAnotherDevice();
            if (!copies.TryGetValue(source, out var copy)) copies[source] = copy = source.ForAnotherDevice();
            return copy;
        }
        return new(Copy(Content), Overlay == null ? null : Copy(Overlay), Underlay == null ? null : Copy(Underlay)) { _frames = Frames, Origin = Origin };
    }

    internal void Publish(int frame, PaintFrame paint, PaintFrame? guides, PaintFrame? back, PaintFrame? inserts = null)
    {
        int exposure = Content.Playback.ExposureAt(frame);
        if (ReferenceEquals(_frames.Content, paint) && ReferenceEquals(_frames.Overlay, guides) && ReferenceEquals(_frames.Underlay, back) && ReferenceEquals(_frames.Inserts, inserts) && _frames.Exposure == exposure) return;
        Volatile.Write(ref _frames, new(paint, guides, exposure, back, inserts));
    }
    public void Retain(SharedGraphicsDevice device, CanvasPresentation? previous)
    {
        if (Underlay?.Resources != previous?.Underlay?.Resources) Underlay?.Resources.Retain(device);
        if (Content.Inserts != previous?.Content.Inserts) Content.Inserts?.Retain(device);
        if (Content.Resources != previous?.Content.Resources) Content.Resources.Retain(device);
        if (Overlay?.Resources != previous?.Overlay?.Resources) Overlay?.Resources.Retain(device);
    }
    public void Release(CanvasPresentation? next = null)
    {
        if (Underlay?.Resources != next?.Underlay?.Resources) Underlay?.Resources.Release();
        if (Overlay?.Resources != next?.Overlay?.Resources) Overlay?.Resources.Release();
        if (Content.Inserts != next?.Content.Inserts) Content.Inserts?.Release();
        if (Content.Resources != next?.Content.Resources) Content.Resources.Release();
    }
}

// A presentation pins its compiled plan. Different plans can use the same device resources.
internal sealed class CanvasSceneVersion(CanvasSceneResources resources, PaintPlayback playback, CanvasSceneResources? inserts = null)
{
    internal readonly CanvasSceneResources Resources = resources;
    internal readonly PaintPlayback Playback = playback;
    internal readonly CanvasSceneResources? Inserts = inserts;
    internal PaintScene Scene => Resources.Scene;
    internal VulkanDrawing Vulkan => new(Resources.Vulkan, Playback, Inserts?.Vulkan);
    internal nint Metal => Resources.Metal;

    internal CanvasSceneVersion(PaintScene scene, int frame = 0, bool documentOwned = false)
        : this(new CanvasSceneResources(scene, documentOwned), new PaintPlayback(scene, null, frame)) { }

    internal CanvasSceneVersion ForView(OnionSkin? onion, int frame) =>
        new(Resources, new PaintPlayback(Scene, onion, frame, Playback.Root, Inserts?.Scene), Inserts);

    // A standalone job must not borrow native buffers resident on the desktop device.
    internal CanvasSceneVersion ForAnotherDevice() => new(new CanvasSceneResources(Scene), Playback, Inserts == null ? null : new(Inserts.Scene));
}

// Retained until both the document and the last GPU submission let go of the drawing.
internal sealed class CanvasSceneResources(PaintScene scene, bool documentOwned = false)
{
    internal readonly PaintScene Scene = scene;
    private readonly object _lifetime = new();
    private int _views;
    private bool _documentOwned = documentOwned;
    private VulkanPaintScene _vulkan = null!;
    internal VulkanPaintScene Vulkan => _vulkan;
    private nint _metal;
    internal nint Metal => _metal;
    internal void Retain(SharedGraphicsDevice device)
    {
        // Skia can enter with its queue already locked; take the same order during initial uploads.
        using var queue = device.AcquireQueue();
        lock (_lifetime)
        {
            _views++;
            if (_vulkan != null || _metal != 0) return;
            if (OperatingSystem.IsMacOS()) _metal = MetalPaint.Upload((MetalGraphicsDevice)device, Scene);
            else _vulkan = new VulkanPaintScene((VulkanGraphicsDevice)device, Scene);
        }
    }
    internal void Release()
    {
        lock (_lifetime)
        {
            --_views;
            ReleaseUnused();
        }
    }
    internal void ReleaseDocument()
    {
        lock (_lifetime) { _documentOwned = false; ReleaseUnused(); }
    }
    private void ReleaseUnused()
    {
        if (_views != 0 || _documentOwned) return;
        if (OperatingSystem.IsMacOS() && _metal != 0) { MetalPaint.paintRelease(_metal); _metal = 0; }
        _vulkan?.Dispose(); _vulkan = null!;
    }
}
