using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Tests;

public class PolylineSimplificationTests
{
    [Fact]
    public void UnevenSamplesKeepRadiusAndPressureFeaturesWithIndependentTolerances()
    {
        Vector2[] positions = [new(0, 0), new(2, 0), new(6, 0), new(7, 0), new(10, 0), new(11, 0)];
        float[] radii = [0, 1, 3, 2.5f, 1, 0];
        float[] pressures = [0, 0.8f, 6f / 11f, 7f / 11f, 10f / 11f, 1];

        positions.SimplifyRdp(0.1f, out var indices, radii: radii, pressures: pressures);
        Assert.Contains(1, indices); // Pressure spike on a straight centerline.
        Assert.Contains(2, indices); // Peak radius.
        Assert.Contains(4, indices); // Change in slope on the narrowing side.

        // A loose spatial tolerance must not relax the pressure constraint.
        positions.SimplifyRdp(10f, out indices, radii: radii, pressures: pressures);
        Assert.Contains(1, indices);
    }

    [Fact]
    public void CollinearOvershootCannotDisappearThroughAttributeExtrapolation()
    {
        Vector2[] positions = [new(0, 0), new(10, 0), new(1, 0)];
        float[] radii = [1, 2, 1.1f];
        float[] pressures = [0, 1, 0.1f];

        positions.SimplifyRdp(0.1f, out var indices, radii: radii, pressures: pressures);

        Assert.Equal([0, 1, 2], indices);
    }
}
