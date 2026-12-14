using System.Diagnostics;
using System.Numerics;
using Ciallo.Rendering;

namespace Ciallo.GuiControl;

internal sealed partial class DocumentCanvas
{
    internal TimeSpan NavigationTransitionDuration = TimeSpan.FromMilliseconds(100);

    private sealed class CameraMotion(DocumentCanvas canvas)
    {
        public CanvasCamera Start, Target;
        public Vector2 Anchor;
        public long Started;
        private Action? _advance;

        public CanvasCamera Sample(long now)
        {
            var elapsed = Stopwatch.GetElapsedTime(Started, now);
            if (elapsed >= canvas.NavigationTransitionDuration) return Target;
            var remaining = 1 - (float)(elapsed / canvas.NavigationTransitionDuration);
            var t = 1 - remaining * remaining;
            return Start.WithViewAt(Anchor, canvas.ViewSize, Start.Zoom * MathF.Pow(Target.Zoom / Start.Zoom, t),
                float.Lerp(Start.Rotation, Target.Rotation, t));
        }

        public void RequestFrame() => canvas.RequestCanvasFrame(_advance ??= Advance);

        private void Advance()
        {
            if (canvas._motion != this) return; // Input may have interrupted this frame request.
            using var batch = CanvasUpdates.DeferScenePublication();
            var view = Sample(Stopwatch.GetTimestamp());
            if (view == Target) canvas.StopCameraTransition();
            else RequestFrame();
            canvas.ApplyCamera(view);
        }
    }

    private CameraMotion? _motion;
    internal void StopCameraTransition() => _motion = null;

    internal void StepCamera(Vector2 anchor, float zoomFactor = 1, float radians = 0)
    {
        var now = Stopwatch.GetTimestamp();
        var start = _motion?.Sample(now) ?? Camera;
        if (_motion != null && anchor != _motion.Anchor)
            start = Camera.WithViewAt(anchor, ViewSize, start.Zoom, start.Rotation);
        var previous = _motion?.Target ?? start;
        var zoom = zoomFactor == 1 ? previous.Zoom : MathF.Max(previous.Zoom * zoomFactor, CanvasCamera.MinZoom);
        var target = start.WithViewAt(anchor, ViewSize, zoom, previous.Rotation + radians);
        if (NavigationTransitionDuration <= TimeSpan.Zero || _toolPointer != null || _panPointer != null || target == start)
        {
            SetCamera(target);
            return;
        }

        if (_motion == null)
        {
            _motion = new(this);
            _motion.RequestFrame();
        }
        (_motion.Start, _motion.Target, _motion.Anchor, _motion.Started) = (start, target, anchor, now);
    }
}
