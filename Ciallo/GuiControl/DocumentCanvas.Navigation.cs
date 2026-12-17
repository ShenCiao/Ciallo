using System.Diagnostics;
using System.Numerics;
using Ciallo.Rendering;

namespace Ciallo.GuiControl;

internal sealed partial class DocumentCanvas
{
    internal TimeSpan NavigationTransitionDuration = TimeSpan.FromMilliseconds(100);

    // The UI owns one frame request across successive wheel steps. Each published curve is
    // independent, so an in-flight draw cannot read half of a retargeted transition.
    private sealed class CameraMotion(DocumentCanvas canvas, CameraTransition transition)
    {
        public CameraTransition Transition = transition;
        private Action? _advance;
        public void RequestFrame() => canvas.RequestCanvasFrame(_advance ??= Advance);

        private void Advance()
        {
            if (canvas._motion != this) return;
            var sample = canvas.UsesRecorderClock ? Transition.LastDrawn : Transition.Sample(Stopwatch.GetTimestamp());
            // A callback from the previous step can arrive before the new curve's first draw.
            if (sample != Transition.Target) RequestFrame();
            else canvas._motion = null;
            if (sample is not { } view) return;
            using var batch = CanvasUpdates.DeferScenePublication();
            if (view != canvas.Camera) canvas.ApplyCamera(view);
            else if (canvas._motion == null) canvas.Present();
        }
    }

    private CameraMotion? _motion;
    protected override CameraTransition? ActiveTransition => _motion?.Transition;
    private CanvasCamera VisibleCamera => UsesRecorderClock ? ActiveTransition?.LastDrawn ?? Camera : Camera;

    internal void StopCameraTransition()
    {
        if (_motion == null) return;
        var visible = VisibleCamera;
        _motion = null;
        if (visible != Camera) ApplyCamera(visible);
        else Present(); // Remove the curve even when the UI has already caught up.
    }

    internal void StepCamera(Vector2 anchor, float zoomFactor = 1, float radians = 0)
    {
        var now = Stopwatch.GetTimestamp();
        var current = ActiveTransition;
        var start = current?.Sample(now) ?? Camera;
        if (current != null && anchor != current.Anchor)
            start = VisibleCamera.WithViewAt(anchor, ViewSize, start.Zoom, start.Rotation);
        var previous = current?.Target ?? start;
        var zoom = zoomFactor == 1 ? previous.Zoom : MathF.Max(previous.Zoom * zoomFactor, CanvasCamera.MinZoom);
        var target = start.WithViewAt(anchor, ViewSize, zoom, previous.Rotation + radians);
        if (NavigationTransitionDuration <= TimeSpan.Zero || _toolPointer != null || _panPointer != null || target == start)
        {
            SetCamera(target);
            return;
        }

        var transition = new CameraTransition(start, target, anchor, ViewSize, now, NavigationTransitionDuration);
        if (_motion == null)
        {
            _motion = new(this, transition);
            _motion.RequestFrame();
        }
        else _motion.Transition = transition;
        Present(); // The first draw and every retarget must not wait for a UI frame callback.
    }
}
