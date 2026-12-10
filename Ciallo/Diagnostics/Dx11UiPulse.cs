using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;

namespace Ciallo.Diagnostics;

// UI-only experiment: a moving mark requests real compositor frames, including with no document.
// This is not a replacement canvas and does not create a GPU device or a swapchain.
internal sealed class Dx11UiPulse : CompositionCustomVisualHandler
{
    private bool _running;

    public static void Attach(Window window, Control host)
    {
        var compositor = ElementComposition.GetElementVisual(host)!.Compositor;
        var visual = compositor.CreateCustomVisual(new Dx11UiPulse());
        void Resize() => visual.Size = new((float)host.Bounds.Width, 2);
        Resize();
        ElementComposition.SetElementChildVisual(host, visual);
        host.SizeChanged += (_, _) => Resize();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty)
                visual.SendHandlerMessage(window.IsVisible && window.WindowState != WindowState.Minimized);
        };
        window.Closed += (_, _) => ElementComposition.SetElementChildVisual(host, null);
        visual.SendHandlerMessage(true);
    }

    public override void OnMessage(object message)
    {
        _running = (bool)message;
        if (_running) Invalidate();
    }

    public override void OnAnimationFrameUpdate() { if (_running) Invalidate(); }

    public override void OnRender(ImmediateDrawingContext context)
    {
        if (!_running) return;
        var size = EffectiveSize;
        var x = (size.X - size.X / 12) * (1 - Math.Cos(CompositionNow.TotalSeconds * 3)) / 2;
        context.DrawRectangle(Brushes.DodgerBlue, null, new Rect(x, 0, size.X / 12, size.Y));
        RegisterForNextAnimationFrameUpdate();
    }
}
