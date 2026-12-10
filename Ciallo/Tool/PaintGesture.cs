using System.Numerics;
using Ciallo.Geometry;
using Ciallo.Rendering;
using R3;

namespace Ciallo.Tool;

// The mode owns input and anchors; the output owns the layer preview and the edit returned on release.
internal abstract class PathPaintTool : InteractionScope
{
    internal abstract PaintOutput BeginPaint(ToolCursor cursor, CompositeDisposable lifetime);
}

internal abstract class PaintOutput
{
    internal virtual Vector2 AnchorPosition(Vector2 p) => p;
    internal virtual float CurvePressure => 1;
    internal virtual bool CloseOnConfirm => false;
    internal abstract void Preview(PolylineSamples samples);
    internal abstract Action? Finish(PolylineSamples samples);
}

internal abstract class PaintGesture : CapturingInteraction
{
    protected readonly CompositeDisposable Lifetime = new();
    protected PaintOutput Output { get; private set; } = null!;
    protected abstract void BeginPath(ToolCursor cursor);
    protected abstract Action? FinishPath(ToolCursor cursor);
    internal abstract void RefreshPreview();
    protected virtual void ClearPath() { }

    public sealed override void Start(ToolCursor cursor)
    {
        Output = ((PathPaintTool)Parent!).BeginPaint(cursor, Lifetime);
        BeginPath(cursor);
        RefreshPreview();
    }
    public sealed override Action? End(ToolCursor cursor)
    {
        var edit = FinishPath(cursor);
        Cancel();
        return edit;
    }
    public sealed override Action? Cancel()
    {
        Lifetime.Clear();
        ClearPath();
        Output = null!;
        return null;
    }
}

internal abstract class FreehandPaint : PaintGesture, IMotionHistory
{
    private readonly PolylineInteractiveGenerator _generator = new();
    private ToolCursor _last;
    private static CursorButtonData Button(ToolCursor c) => new()
    {
        ScreenPosition = c.Pixel, WorldPosition = c.Position, Pressure = c.Pressure, Tilt = c.TiltDegrees,
    };
    protected override void BeginPath(ToolCursor cursor) => _generator.Start(Button(_last = cursor));
    public void Moving(ReadOnlySpan<ToolCursor> batch)
    {
        foreach (var c in batch)
        {
            var m = (CursorMotionData)Button(c);
            m.ScreenDelta = c.Pixel - _last.Pixel;
            m.WorldDelta = c.Position - _last.Position;
            m.TimeDelta = TimeSpan.FromMilliseconds((long)c.Timestamp - (long)_last.Timestamp);
            _generator.Update(m);
            _last = c;
        }
        RefreshPreview();
    }
    internal override void RefreshPreview() => Output.Preview(_generator.CurrentSamples);
    protected override Action? FinishPath(ToolCursor cursor)
    {
        _generator.End(Button(cursor));
        return Output.Finish(_generator.CurrentSamples);
    }
    protected override void ClearPath() => _generator.Clear();
}

internal abstract class CurvePaint : PaintGesture
{
    protected StrokeView Handles = null!;
    protected PointView Dots = null!;
    protected override void BeginPath(ToolCursor c)
    {
        Handles = new(StrokeMaterial.Wireframe);
        Scene.Add(Handles).AddTo(Lifetime);
        Handles.AddTo(Lifetime);
        Dots = new(StrokeMaterial.WireframeDots);
        Scene.Add(Dots).AddTo(Lifetime);
        Dots.AddTo(Lifetime);
    }
    protected override void ClearPath() { Handles = null!; Dots = null!; }
}
