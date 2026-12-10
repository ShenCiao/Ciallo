using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using Ciallo.Rendering;

namespace Ciallo.Tool;

internal enum CurvePart
{
    None,
    Line,
    Anchor,
    In,
    Out,
}

internal readonly record struct CurveHit(CurvePart Part, int Index = 0, float T = 0);

// Handles are tool state, not recoverable from the document's sampled polylines.
internal sealed record DeformHandles(BezierPoint[] Points, ImmutableArray<Entity> Shapes, ImmutableArray<Vector2>[] Samples)
{
    public static DeformHandles FromDocument(BezierPoint[] points, ImmutableArray<Entity> shapes) =>
        new(points, shapes, [.. shapes.Select(e => e.Get<SampledPolyline>().Positions.Value)]);

    public bool Matches(ImmutableArray<Entity> shapes)
    {
        if (!shapes.AsSpan().SequenceEqual(Shapes.AsSpan())) return false;
        for (int i = 0; i < shapes.Length; ++i)
        {
            var positions = shapes[i].Get<SampledPolyline>().Positions.Value;
            if (positions != Samples[i] && !positions.AsSpan().SequenceEqual(Samples[i].AsSpan())) return false;
        }
        return true;
    }
}

internal sealed class DeformCurve : IDisposable
{
    public BezierPoint[] Points { get; private set; }
    private readonly SelectionGuides _guides;
    internal static readonly HitSource Handles = new(100, "selection.bezier");
    private PickShape _centerline = null!;
    private (CurveHit Target, Vector2 Position)[] _controls = [];

    public DeformCurve(BezierPoint[] points, CanvasScene scene)
    {
        _guides = new(scene);
        Points = points;
        Update(points);
    }

    public void Update(BezierPoint[] points)
    {
        Points = points;
        var (samples, times) = points.TessellateWithCache();
        ImmutableArray<Vector2> path = [.. samples];
        _centerline = PickShape.Path(path, [.. times]);
        // Each arm is a separate open path. Connecting different anchors' arms would draw a chord across the curve.
        List<ImmutableArray<Vector2>> lines =
        [
            path,
        ];
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            lines.Add([i > 0 ? p.PIn : p.P, p.P, i + 1 < points.Length ? p.POut : p.P]);
        }
        _controls = [.. Enumerable.Range(0, points.Length).Reverse().SelectMany(i =>
            Controls(points[i], i).Select(c => (new CurveHit(c.Part, i), c.Position)))];
        _guides.Curve(lines, [.. _controls.Select(c => c.Position)]);
    }

    private IEnumerable<(CurvePart Part, Vector2 Position)> Controls(BezierPoint p, int i)
    {
        yield return (CurvePart.Anchor, p.P);
        if (i > 0 && p.In != default)
            yield return (CurvePart.In, p.PIn);
        if (i + 1 < Points.Length && p.Out != default)
            yield return (CurvePart.Out, p.POut);
    }

    public void Submit(HitTest test)
    {
        foreach (var (target, position) in _controls)
        {
            test.ScreenBox(target, position, AppPreference.StrokeDotRadius);
            if (test.Done) return;
        }
        test.Shape(new CurveHit(CurvePart.Line), _centerline, ShapePickMode.Path(10 * AppPreference.StrokeWireframeRadius, test.Zoom));
    }

    public static BezierPoint[] Drag(
        BezierPoint[] start,
        CurveHit target,
        Vector2 delta,
        bool independent
    )
    {
        int i = target.Index;
        var p = start[i];
        if (target.Part == CurvePart.Anchor)
            return start.WithPointPosition(i, p.P + delta);
        if (target.Part == CurvePart.In)
            return independent
                ? start.WithPointIn(i, p.In + delta)
                : start.WithPointInLinearly(i, p.In + delta);
        if (target.Part == CurvePart.Out)
            return independent
                ? start.WithPointOut(i, p.Out + delta)
                : start.WithPointOutLinearly(i, p.Out + delta);
        int seg = Math.Min((int)target.T, start.Length - 2);
        float t = target.T - seg,
            denom = 3 * t * (1 - t);
        if (denom <= 1e-6f)
            return start;
        var result = (BezierPoint[])start.Clone();
        result[seg] = result[seg].WithOut(result[seg].Out + delta / denom);
        result[seg + 1] = result[seg + 1].WithIn(result[seg + 1].In + delta / denom);
        return result;
    }

    public void Dispose()
    {
        _guides.Dispose();
    }
}
