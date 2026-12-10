using Ciallo.Data;
using Silk.NET.Vulkan;
using SkiaSharp;

namespace Ciallo.Rendering.Vulkan;

internal sealed class VulkanCanvasTexture : CanvasTexture
{
    private readonly CanvasFrame _frame;
    private readonly VulkanPaintViewport _viewport;
    private readonly OutputPool<CanvasAttachment> _outputs;
    private CanvasAttachment? _recordedTarget;
    private readonly uint _family;
    private CanvasPresentation _scene;
    private bool _recorded;
    private const Format Format = Silk.NET.Vulkan.Format.R8G8B8A8Unorm;

    public VulkanCanvasTexture(
        VulkanGraphicsDevice gpu,
        int width,
        int height,
        CanvasPresentation scene
    )
        : base(width, height)
    {
        var extent = new Extent2D((uint)width, (uint)height);
        _family = gpu.GraphicsQueueFamilyIndex;
        _scene = scene;
        _viewport = new(
            gpu,
            scene.Content.Vulkan,
            extent,
            Format,
            ImageLayout.ShaderReadOnlyOptimal,
            scene.Content.Playback,
            scene.Overlay?.Vulkan, scene.Underlay?.Vulkan
        );
        _outputs = new(() => new CanvasAttachment(gpu, extent, Format), t => t.Dispose());
        _frame = new(gpu);
    }

    internal static SKImage BorrowTexture(
        GRContext skia,
        CanvasAttachment target,
        uint family,
        int width,
        int height,
        uint levels,
        SKAlphaType alpha,
        SKImageTextureReleaseDelegate release,
        object owner
    )
    {
        var info = new GRVkImageInfo
        {
            Image = target.Image.Handle,
            ImageTiling = (uint)ImageTiling.Optimal,
            ImageLayout = (uint)ImageLayout.ShaderReadOnlyOptimal,
            Format = (uint)Format,
            LevelCount = levels,
            SampleCount = 1,
            ImageUsageFlags = (uint)CanvasAttachment.Usage,
            CurrentQueueFamily = family,
        };
        using var backend = new GRBackendTexture(width, height, info);
        return SKImage.FromTexture(
            skia,
            backend,
            GRSurfaceOrigin.TopLeft,
            SKColorType.Rgba8888,
            alpha,
            null,
            release,
            owner
        )
            ?? throw new NotSupportedException(
                "Skia cannot sample the shared Vulkan canvas texture."
            );
    }

    internal override SKImage Render(GRContext skia, CanvasSubmission view, out CanvasFrames frames)
    {
        var target = _outputs.Rent();
        frames = RenderTo(target, view);
        return BorrowTexture(
            skia,
            target,
            _family,
            Width,
            Height,
            1,
            SKAlphaType.Unpremul,
            _outputs.ReturnBorrowed,
            target
        );
    }

    internal static CanvasAttachment Capture(VulkanGraphicsDevice gpu, CanvasSubmission view, ImageTexture image)
    {
        try
        {
            view.Scene.Retain(gpu, null);
            int width = image.Width, height = image.Height;
            var renderer = new VulkanCanvasTexture(gpu, width, height, view.Scene);
            var output = new CanvasAttachment(gpu, new((uint)width, (uint)height), Format, textureLevels: image.Levels, renderableTexture: true);
            renderer.RenderTo(output, view, image.Levels);
            gpu.Captures.Retire(renderer, view.Scene, image);
            return output;
        }
        catch (Exception error) { view.Scene.Origin.Failed(error, "Texture.Capture", view.Scene.Frames, view.Size); throw; }
    }

    private long _submitted;
    private CanvasFrames RenderTo(CanvasAttachment target, CanvasSubmission view, uint captureLevels = 0)
    {
        var scene = view.Scene;
        _frame.Wait();
        if (_scene != scene)
        {
            if (
                _viewport.SetScene(
                    scene.Content.Vulkan,
                    scene.Content.Playback,
                    scene.Overlay?.Vulkan, scene.Underlay?.Vulkan
                )
            )
                _recorded = false;
            _scene = scene;
        }
        var frames = scene.Frames;
        if (_viewport.PrepareFrame(frames))
            _recorded = false;
        if (!_recorded || _recordedTarget != target)
        {
            _frame.Begin(reusable: true);
            _viewport.RecordOutput(
                _frame.Cmd,
                target,
                _viewport.Extent
            );
            if (captureLevels != 0) target.RecordRenderedMips(_frame, Width, Height, captureLevels);
            _frame.End();
            _recorded = true;
            _recordedTarget = target;
        }
        _viewport.SetCamera(view.Camera, _viewport.Extent, view.Seconds);
        target.ReadyAt = _frame.Submit(layers: _viewport.PrepareSubmission(_viewport.Extent), operation: "submit canvas texture",
            publishUpload: captureLevels != 0);
        scene.Origin.TraceOnce("TextureSubmitted", frames, Width, Height, ref _submitted);
        return frames;
    }

    public override void Dispose()
    {
        _frame.Dispose();
        _viewport.Dispose();
        _outputs.Dispose();
    }
}
