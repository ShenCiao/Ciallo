using System.Diagnostics;
using System.Numerics;

namespace Ciallo.Rendering;

/// <summary>Viewport-local camera. Screen coordinates use physical pixels and rotation uses radians.</summary>
internal readonly record struct CanvasCamera(Vector2 Center, float Zoom, float Rotation = 0, bool MirrorX = false, bool MirrorY = false)
{
    internal const float MinZoom = 1f / 1024;
    public static CanvasCamera Fit(Vector2 documentSize, Vector2 viewport) =>
        new(Vector2.Zero, MathF.Min(viewport.X / documentSize.X, viewport.Y / documentSize.Y));

    // Rows of the orthogonal document-to-screen basis; the inverse is its transpose.
    internal (Vector2 Right, Vector2 Down) Basis
    {
        get
        {
            var (sin, cos) = MathF.SinCos(Rotation);
            var signs = new Vector2(MirrorX ? -1 : 1, MirrorY ? -1 : 1);
            return (new Vector2(cos, -sin) * signs, new Vector2(sin, cos) * signs);
        }
    }
    private Vector2 DocumentDelta(Vector2 pixels)
    {
        var (right, down) = Basis;
        return (right * pixels.X + down * pixels.Y) / Zoom;
    }
    public Vector2 ToPixel(Vector2 point, Vector2 viewport)
    {
        var (right, down) = Basis;
        var delta = point - Center;
        return viewport * .5f + new Vector2(Vector2.Dot(delta, right), Vector2.Dot(delta, down)) * Zoom;
    }
    public Vector2 ToDocument(Vector2 pixel, Vector2 viewport) => Center + DocumentDelta(pixel - viewport * .5f);
    public CanvasCamera Pan(Vector2 pixels) => this with { Center = Center - DocumentDelta(pixels) };
    public CanvasCamera WithViewAt(Vector2 pixel, Vector2 viewport, float zoom, float rotation)
    {
        var next = this with { Zoom = zoom, Rotation = rotation };
        return next with { Center = ToDocument(pixel, viewport) - next.DocumentDelta(pixel - viewport * .5f) };
    }
}

// Each wheel step publishes a new curve. The recorder never reads controls or a mutable UI camera.
internal sealed class CameraTransition(CanvasCamera start, CanvasCamera target, Vector2 anchor, Vector2 viewport,
    long started, TimeSpan duration)
{
    public CanvasCamera Target => target;
    public Vector2 Anchor => anchor;

    public CanvasCamera Sample(long now)
    {
        var elapsed = Stopwatch.GetElapsedTime(started, now);
        if (elapsed >= duration) return target;
        var remaining = 1 - (float)(elapsed / duration);
        var t = 1 - remaining * remaining;
        return start.WithViewAt(anchor, viewport, start.Zoom * MathF.Pow(target.Zoom / start.Zoom, t),
            float.Lerp(start.Rotation, target.Rotation, t));
    }

    // Send just the sample time back to the UI. An interrupted gesture must pick up the drawn
    // position even if its frame callback is still queued, never a partially written camera.
    private long _lastDraw;
    public CanvasCamera SampleAtDraw(long now)
    {
        var camera = Sample(now);
        Volatile.Write(ref _lastDraw, now);
        return camera;
    }

    public CanvasCamera? LastDrawn
    {
        get
        {
            var time = Volatile.Read(ref _lastDraw);
            return time == 0 ? null : Sample(time);
        }
    }
}
