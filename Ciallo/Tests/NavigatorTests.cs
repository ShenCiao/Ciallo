using Ciallo.Editor;
using Ciallo.Geometry;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public class NavigatorTests
{
    [Fact]
    public void OutputFollowsPhysicalPanelSizeAndCapsExtremeRequestsWithoutChangingAspect()
    {
        Assert.Equal(new PixelSize(400, 225), NavigatorThumbnail.FitPixels(new(16000, 9000), new(400, 300)));
        Assert.Equal(new PixelSize(2304, 4096), NavigatorThumbnail.FitPixels(new(9000, 16000), new(double.MaxValue, double.MaxValue)));
        Assert.Equal(new PixelSize(1, 4096), NavigatorThumbnail.FitPixels(new(1, 16384), new(100, 9000)));
    }

    [AvaloniaFact]
    public void NavigationChangesOnlyTheMainCameraAndDocumentEditsReplaceTheThumbnail()
    {
        var doc = AppDocumentManager.Create("Navigator");
        var window = new MainWindow { Width = 1200, Height = 800 };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            NavigatorPanel MountedNavigator() => Assert.Single(window.GetVisualDescendants().OfType<NavigatorPanel>());
            var nav = MountedNavigator();
            var canvas = ToolRouting.CurrentCanvas!; var history = doc.Get<CommandManager>();
            void PaintPanel() { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
            PaintPanel(); var first = nav.Preview.Image; Assert.NotNull(first);
            nav.Zoom.Value = 204_800; nav.Rotation.Value = 35; nav.FlipX.IsChecked = true; nav.FlipY.IsChecked = true;
            Assert.Equal(2048, canvas.Camera.Zoom); Assert.Equal(35, float.RadiansToDegrees(canvas.Camera.Rotation), 4);
            Assert.True(canvas.Camera.MirrorX && canvas.Camera.MirrorY);
            canvas.SetCamera(canvas.Camera with { Zoom = .625f, Center = new(40, 12), MirrorY = false });
            PaintPanel(); Assert.Equal(62.5, nav.Zoom.Value); Assert.False(nav.FlipY.IsChecked);
            // The displayed guide must agree with picking even when mirrored and rotated.
            var outline = Assert.Single(nav.Preview.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>());
            var panelSize = new Vector2((float)nav.Preview.Bounds.Width, (float)nav.Preview.Bounds.Height);
            var overview = CanvasCamera.Fit(doc.Get<DocumentSetting>().ArtboardBounds.Value.Size, panelSize);
            foreach (var unit in new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY, Vector2.One })
            {
                var expected = overview.ToPixel(canvas.Camera.ToDocument(unit * canvas.ViewSize, canvas.ViewSize), panelSize);
                var actual = outline.TranslatePoint(new(outline.Bounds.Width * unit.X, outline.Bounds.Height * unit.Y), nav.Preview)!.Value;
                Assert.InRange(Vector2.Distance(new((float)actual.X, (float)actual.Y), expected), 0, 2);
            }
            nav.Fit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var fit = canvas.Camera; var size = canvas.ViewSize; var half = doc.Get<DocumentSetting>().ArtboardBounds.Value.Size * .5f;
            Assert.Equal(Vector2.Zero, fit.Center);
            Assert.Equal(35, float.RadiansToDegrees(fit.Rotation), 4); Assert.True(fit.MirrorX); Assert.False(fit.MirrorY);
            Assert.True(size.X > 0 && size.Y > 0);
            var extent = Vector2.Zero;
            foreach (var corner in new[] { half, -half, new Vector2(half.X, -half.Y), new Vector2(-half.X, half.Y) })
                extent = Vector2.Max(extent, Vector2.Abs(fit.ToPixel(corner, size) - size / 2) * 2 / size);
            Assert.InRange(MathF.Max(extent.X, extent.Y), .9999f, 1.0001f);
            PaintPanel(); Assert.Same(first, nav.Preview.Image); Assert.False(history.HasUndo);
            nav.Paper.SetCurrentValue(Widget.ColorPickerButton.ColorProperty, new Vector4(1, 0, 0, 1));
            var changed = nav.Preview.Image; Assert.NotSame(first, changed); Assert.True(history.HasUndo);
            history.Undo(); Assert.NotSame(changed, nav.Preview.Image); Assert.Equal(Vector4.One, nav.Paper.Color);
            window.DockHost.Factory!.FloatDockable(window.DockHost.Tool("Navigator"));
            Dispatcher.UIThread.RunJobs();
            var floating = Assert.IsAssignableFrom<Window>(TopLevel.GetTopLevel(nav)); Assert.NotSame(window, floating);
            window.ResetLayout(); Dispatcher.UIThread.RunJobs();
            Assert.Same(nav, MountedNavigator()); Assert.Same(window, TopLevel.GetTopLevel(nav));
            Assert.False(floating.IsVisible); Assert.True(nav.FlipX.IsChecked);
        }
        finally { AppDocumentManager.Close(); window.Close(); }
    }

    [AvaloniaFact]
    public void HiddenNavigatorCatchesUpWithTheDocumentAndCameraWhenShown()
    {
        var doc = AppDocumentManager.Create("Hidden navigator");
        var window = new MainWindow { Width = 1200, Height = 800 };
        static void Layout() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs(); }
        try
        {
            window.Show(); Layout();
            var nav = Assert.Single(window.GetVisualDescendants().OfType<NavigatorPanel>());
            var canvas = ToolRouting.CurrentCanvas!;
            var settings = doc.Get<DocumentSetting>();
            var first = nav.Preview.Image; Assert.NotNull(first);
            nav.IsVisible = false; Layout();
            CommandBuffer.Begin(doc, "Resize").Set(settings.ArtboardBounds, Bounds2D.Centered(new(50, 200))).Commit();
            CommandBuffer.Begin(doc, "Paper").Set(settings.BackgroundColor, Vector4.Zero).Commit();
            canvas.SetCamera(canvas.Camera with { Center = new(15, 25), Zoom = 2, MirrorX = true }); Layout();
            Assert.Same(first, nav.Preview.Image);
            nav.IsVisible = true; Layout();
            var changed = nav.Preview.Image!;
            Assert.NotSame(first, changed); Assert.InRange(Math.Abs(changed.Width * 4 - changed.Height), 0, 2);
            Assert.Equal(200, nav.Zoom.Value); Assert.True(nav.FlipX.IsChecked);
        }
        finally { AppDocumentManager.Close(); window.Close(); }
    }

    [Fact(Skip = "Requires Vulkan", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public void MirroredAndRotatedGpuPixelsAgreeWithPickingForEachAxis()
    {
        using var gpu = VulkanGraphicsDevice.Create();
        using var scene = new CanvasScene();
        using var material = new StrokeMaterial(new() { RenderingType = { Value = BrushRenderingType.Vanilla }, Color = { Value = new(1, 0, 0, 1) } });
        using var stroke = new StrokeView(material); var center = new Vector2(13, -8);
        stroke.SetGeometry([center], 3); scene.Add(stroke);
        using var view = new CanvasViewport(scene, gpu) { Size = new(96, 96) };
        foreach (var (horizontal, vertical) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var camera = new CanvasCamera(new(-3, 2), 1.75f, .52f, horizontal, vertical);
            view.Camera = camera;
            var image = view.Render(); var pixels = image.Pixels; int interior = 0;
            for (int y = 0; y < 96; y++) for (int x = 0; x < 96; x++)
            {
                var doc = camera.ToDocument(new(x + .5f, y + .5f), new(96)); var distance = Vector2.Distance(center, doc);
                if (distance < 1.8f) { Assert.True(pixels[(y * 96 + x) * 4 + 3] > 200); interior++; }
                else if (distance > 4.5f) Assert.Equal(0, pixels[(y * 96 + x) * 4 + 3]);
            }
            Assert.True(interior > 15);
        }
    }
}
