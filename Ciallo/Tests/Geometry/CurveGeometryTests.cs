using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Tests;

public class CurveGeometryTests
{
    [Fact]
    public void InsertingAnchorPreservesLoopingCubicShape()
    {
        BezierPoint[] curve =
        [
            new(new(10, 20), Vector2.Zero, new(100, -80)),
            new(new(10, 20), new(-60, -80), Vector2.Zero)
        ];
        const float split = 0.37f;
        BezierPoint[] inserted = curve.Insert(split);

        for (int i = 0; i <= 100; i++)
        {
            float t = i / 100f;
            Vector2 actual = t <= split
                ? inserted.Sample(0, t / split)
                : inserted.Sample(1, (t - split) / (1 - split));
            Assert.InRange(Vector2.Distance(curve.Sample(0, t), actual), 0, 0.0001f);
        }
    }

    [Fact]
    public void BoundsIncludeCurveExtremaAndStrokeRadius()
    {
        BezierPoint[] curve =
        [
            new(Vector2.Zero, Vector2.Zero, new(0, 100)),
            new(new(100, 0), new(0, 100), Vector2.Zero)
        ];
        Assert.Equal(new Bounds2D(Vector2.Zero, new(100, 75)), curve.GetBoundingBox());

        Vector2[] line = [new(10, 20), new(40, 60)];
        Assert.Equal(new Bounds2D(new(8, 18), new(45, 65)), line.GetBoundingBox([2, 5]));
    }

    [Fact]
    public void CollapsedHandlesRemainFiniteDuringHandleEditing()
    {
        var point = new BezierPoint(new(10, 20), new(-5, 0), Vector2.Zero);
        Assert.Equal(Vector2.Zero, point.WithHandleMode(HandleControlMode.Linear).In);

        BezierPoint[] curve = [point];
        var editedIn = curve.WithPointInLinearly(0, new(-3, -4));
        Assert.Equal(Vector2.Zero, editedIn[0].Out);
        Assert.Equal(new Vector2(-3, -4), editedIn[0].In);

        curve = [point with { In = Vector2.Zero, Out = new(5, 0) }];
        var editedOut = curve.WithPointOutLinearly(0, new(3, 4));
        Assert.Equal(Vector2.Zero, editedOut[0].In);
        Assert.Equal(new Vector2(3, 4), editedOut[0].Out);
    }

    [Fact]
    public void SamplingClosedCubicRetainsTheLoop()
    {
        List<Vector2> samples = [Vector2.Zero];
        CubicBezierSampler.AppendTo(samples, Vector2.Zero, new(80, 100), new(-80, 100), Vector2.Zero,
            maxSpacing: 8, maxDeviation: 0.25f, maxTurnAngle: 0.2f);

        Assert.True(samples.Count > 3);
        Assert.Equal(Vector2.Zero, samples[^1]);
        Assert.True(samples.Max(p => p.Y) > 70);
        Assert.All(samples.Zip(samples.Skip(1)), pair =>
            Assert.InRange(Vector2.Distance(pair.First, pair.Second), 0, 8.001f));
    }

    [Fact]
    public void DeformationKeepsInteriorAndEndpointConstraintsExact()
    {
        Vector2[] positions = [new(0, 0), new(2, 3), new(4, 1), new(6, 5), new(8, 2), new(10, 0)];
        Dictionary<int, Vector2> fixedDisplacements = new()
        {
            [0] = Vector2.Zero,
            [2] = Vector2.Zero,
            [5] = new(0, 4)
        };
        var result = PolylineExtension.SolveDisplacementLaplacian(positions, fixedDisplacements, [5], 0.08);

        foreach (var (index, displacement) in fixedDisplacements)
            Assert.Equal(positions[index] + displacement, result[index]);
        Assert.All(result, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y)));
        Assert.True(result[4].Y > positions[4].Y);
    }
}
