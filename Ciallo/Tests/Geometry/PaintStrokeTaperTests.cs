using System.Numerics;
using Ciallo.Geometry;
using Ciallo.Tool;

namespace Ciallo.Tests;

public class PaintStrokeTaperTests
{
    [Fact]
    public void SparseShortStrokeRetainsAsymmetricPeakAndInputPressure()
    {
        var input = new PolylineSamples([new(0, 0), new(30, 0)], [0.2f, 0.8f], [Vector2.Zero, Vector2.One]);
        var geometry = new PaintStrokeGeometryBuilder().Build(input, new(40, 20), p => 0.1f + p * p);
        int peak = geometry.Positions.ToList().IndexOf(new(20, 0));
        Assert.InRange(peak, 1, geometry.Positions.Count - 2);
        Near(geometry.Pressures[peak], 0.6f);
        Near(geometry.Radii[peak], 0.46f);
        Near(geometry.Tilts[peak].X, 2f / 3);
        Near(geometry.Pressures[0], 0);
        Near(geometry.Pressures[^1], 0);
        Assert.Equal([0.2f, 0.8f], input.Pressures);
    }

    [Fact]
    public void RoundedTaperShouldersPreserveEndpointsAndPeak()
    {
        var input = PolylineSamples.Uniform([new(100_000_000, 0), new(100_000_032, 0)]);
        var geometry = new PaintStrokeGeometryBuilder().Build(input, new(15, 15), p => 0.2f + p);
        Near(geometry.Pressures[0], 0);
        Near(geometry.Pressures[^1], 0);
        Near(geometry.Pressures.Max(), 1);
        int peak = geometry.Positions.ToList().IndexOf(new(100_000_016, 0));
        Assert.True(peak > 0);
        Near(geometry.Pressures[peak], 1);
    }

    private static void Near(float actual, float expected) => Assert.InRange(MathF.Abs(actual - expected), 0, 0.0001f);
}
