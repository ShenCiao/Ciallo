using System.Numerics;
using Ciallo.Data;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;
using SkiaSharp;

namespace Ciallo.Tests.Rendering;

public sealed class ImageTextureTests
{
    public static bool RunGpu => CanvasViewportTests.RunGpu;

    [Fact(Skip = "Requires Vulkan", SkipUnless = nameof(RunGpu))]
    public void PreviewCanFinishWithCanvasQueueUnavailableAndLaterBePaintedOnThatQueue()
    {
        using var gpu = VulkanGraphicsDevice.Create();
        Assert.SkipWhen(!gpu.HasIndependentCanvasQueue, "Requires separate editor and canvas queues");
        using var paper = new ColorRectView { Min = new(-8), Max = new(8), Color = new(1, 0, 0, 1) };
        using var scene = new CanvasScene(); scene.Add(paper);
        using var viewport = new CanvasViewport(scene, gpu) { Size = new(32, 32) };
        var image = viewport.Render();
        using var marker = new MarkerSwatch(new() { MarkerTexture = { Value = image }, MarkerColor = { Value = Vector4.One } });
        var plan = PaintScene.FromViews([marker], _ => { });
        // Hold only the consumer queue. The independent producer must not try to submit an empty wait to it.
        using var held = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        bool releasedInTime = false;
        var busy = new Thread(() =>
        {
            using var lease = gpu.LockCanvasQueue(); held.Set();
            releasedInTime = release.Wait(TimeSpan.FromSeconds(10));
        }) { IsBackground = true };
        busy.Start(); held.Wait(TestContext.Current.CancellationToken);
        try { CheckPixels(null); }
        finally { release.Set(); busy.Join(); }
        Assert.True(releasedInTime, "Producing the preview waited for the presentation queue");

        CheckPixels(gpu.CanvasQueue);

        void CheckPixels(Silk.NET.Vulkan.Queue? queue)
        {
            using var geometry = new VulkanPaintScene(gpu, plan);
            using var target = new CanvasViewportTests.Target(gpu, geometry, 32);
            target.SetCamera(new(Vector2.Zero, 1));
            target.Submit(queue: queue); target.Frame.Wait();
            var pixels = target.ReadPixels();
            Assert.Equal(new byte[] { 255, 0, 0, 255 }, pixels.AsSpan((16 * 32 + 16) * 4, 4).ToArray());
            Assert.Equal(0, pixels[3]);
        }
    }

    [Fact(Skip = "Requires Vulkan", SkipUnless = nameof(RunGpu))]
    public void RebindingAnImageImportsItsNewPreviewButNotALaterUnrelatedUpload()
    {
        using var gpu = VulkanGraphicsDevice.Create();
        Assert.SkipWhen(!gpu.HasIndependentCanvasQueue, "Requires separate editor and canvas queues");
        var brush = new FillBrushSetting { MarkerTexture = { Value = ImagePrimitive.White }, MarkerColor = { Value = Vector4.One } };
        using var marker = new MarkerSwatch(brush);
        using var scene = new CanvasScene(); scene.Add(marker);
        var version = scene.Read().Content;
        using var geometry = new VulkanPaintScene(gpu, version.Scene);
        using var target = new CanvasViewportTests.Target(gpu, geometry, 32);
        target.SetCamera(new(Vector2.Zero, 1));
        target.Submit(queue: gpu.CanvasQueue); target.Frame.Wait();

        using var paper = new ColorRectView { Min = new(-8), Max = new(8), Color = new(0, 1, 0, 1) };
        using var source = new CanvasScene(); source.Add(paper);
        using var preview = new CanvasViewport(source, gpu) { Size = new(32, 32) };
        var green = preview.Render();
        ulong required = gpu.GetImage(green).ReadyAt;
        Assert.True(required > gpu.CanvasUploadSeen);
        Assert.True(gpu.GetImage(new ImageTexture(1, 1, [255, 0, 0, 255])).ReadyAt > required);

        brush.MarkerTexture.Value = green;
        Assert.Same(version, scene.Read().Content); // Reuse the existing pass, not an initial scene upload.
        target.Submit(queue: gpu.CanvasQueue); target.Frame.Wait();
        Assert.Equal(required, gpu.CanvasUploadSeen);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, target.ReadPixels().AsSpan((16 * 32 + 16) * 4, 4).ToArray());
    }

    [Fact(Skip = "Requires Vulkan and Skia on the same GPU", SkipUnless = nameof(RunGpu))]
    public void RenderingANewVersionDoesNotOverwriteAnImageStillHeldByTheGui()
    {
        using var gpu = VulkanGraphicsDevice.Create();
        using var queue = gpu.AcquireQueue();
        GRVkGetProcedureAddressDelegate proc = (name, instance, device) =>
            device != 0
                ? gpu.Vk.GetDeviceProcAddr(new(device), name)
                : gpu.Vk.GetInstanceProcAddr(new(instance), name);
        using var extensions = GRVkExtensions.Create(
            proc,
            gpu.VkInstance.Handle,
            gpu.PhysicalDeviceHandle,
            [.. gpu.Instance.EnabledExtensions],
            [.. gpu.EnabledExtensions]
        );
        using var vk = new GRVkBackendContext
        {
            VkInstance = gpu.VkInstance.Handle,
            VkPhysicalDevice = gpu.PhysicalDeviceHandle,
            VkDevice = gpu.DeviceHandle,
            VkQueue = gpu.QueueHandle,
            GraphicsQueueIndex = gpu.GraphicsQueueFamilyIndex,
            Extensions = extensions,
            GetProcedureAddress = proc,
            MaxAPIVersion = VulkanInstance.RequiredApiVersion,
        };
        using var skia = GRContext.CreateVulkan(vk);
        var asset = new ImageTexture(1, 1, [17, 39, 71, 255]);
        using var assetImage = DrawTexture.Open(asset, gpu, skia);
        using var pixels = SKBitmap.FromImage(assetImage);
        Assert.Equal(new SKColor(17, 39, 71, 255), pixels.GetPixel(0, 0));
        using var material = new FillMaterial(
            new FillBrushSetting
            {
                ActiveBrushFlags =
                {
                    Value = FillBrushFlags.UseShapeRgb | FillBrushFlags.UseShapeAlpha,
                },
            }
        );
        using var square = new PolygonFillView(material) { ShapeColor = new(1, 0, 0, .5f) };
        square.SetGeometry([new(-8, -8), new(8, -8), new(8, 8), new(-8, 8)]);
        using var scene = new CanvasScene();
        scene.Add(square);
        using var viewport = new CanvasViewport(scene, gpu) { Size = new(32,32) };
        var red = viewport.Render();
        square.ShapeColor = new(0, 1, 0, 1);
        var green = viewport.Render();

        // Consume the old snapshot after publication. First as a paint input, then through Skia.
        using var marker = new MarkerSwatch(new() { MarkerTexture = { Value = red }, MarkerColor = { Value = Vector4.One } });
        var nested = RenderItem(marker);
        using var image = DrawTexture.Open(nested, gpu, skia);
        using var painted = SKBitmap.FromImage(image);
        var tint = painted.GetPixel(16,16);
        Assert.InRange(tint.Red, (byte)248, (byte)255);
        Assert.InRange(tint.Alpha, (byte)123, (byte)132);
        Assert.Equal((byte)0, painted.GetPixel(0,0).Alpha);
        Assert.True(StampCenterAlpha(red) > 200);
        Assert.Equal(0, StampCenterAlpha(green)); // A stamp samples raw red, not image alpha.
        using var encoded = SKBitmap.Decode(green.EncodePng());
        Assert.InRange(encoded.GetPixel(16,16).Green, (byte)248, (byte)255);

        ImageTexture RenderItem(CanvasItemView item)
        {
            using var nestedScene = new CanvasScene(); nestedScene.Add(item);
            using var child = new CanvasViewport(nestedScene, gpu) { Size = viewport.Size };
            return child.Render();
        }

        byte StampCenterAlpha(ImageTexture texture)
        {
            using var ink = new StrokeMaterial(new StrokeBrushSetting
            {
                ActiveStampFlags = { Value = StampFlags.StampTexture }, StampTexture = { Value = texture },
                StampInterval = { Value = 4 },
            });
            using var stroke = new StrokeView(ink);
            stroke.SetGeometry([new(0,0), new(12,0)], 8);
            var stamped = RenderItem(stroke);
            return stamped.Pixels[(16 * 32 + 16) * 4 + 3];
        }
    }
}
