using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Ciallo.GuiControl;
using Ciallo.Rendering;

namespace Ciallo.Tests;

public sealed class CanvasPresentationTests
{
    [AvaloniaFact]
    public async Task LayoutAndCallerShareAPauseWithoutRecreatingTheSurface()
    {
        using var scene = new CanvasScene();
        using var viewport = new CanvasViewport(scene) { Update = ViewportUpdate.Always };
        var host = new CanvasHost { Viewport = viewport, Width = 140, Height = 100 };
        var panel = new Canvas();
        panel.Children.Add(host);
        var window = new Window { Width = 320, Height = 200, Content = panel };
        try
        {
            window.Show();
            window.UpdateLayout();
            var surface = ElementComposition.GetElementChildVisual(host)!;
            Assert.True(surface.Visible);
            Assert.Equal(new PixelSize(140, 100), viewport.Size);

            Canvas.SetLeft(host, 20); // Only the origin changed.
            window.UpdateLayout();
            Assert.False(surface.Visible);
            using var caller = host.SuspendPresentation();
            host.Width = 180;
            window.UpdateLayout();
            host.Width = 200;
            window.UpdateLayout();
            Assert.Equal(140, viewport.Size.Width);
            // Enqueue the check after the layout's 100ms timer has been serviced.
            await Task.Delay(180);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(surface.Visible);
            caller.Dispose();
            Assert.True(surface.Visible);
            Assert.Equal(new PixelSize(200, 100), viewport.Size);
            Assert.Same(surface, ElementComposition.GetElementChildVisual(host));
        }
        finally { window.Close(); }
    }
}
