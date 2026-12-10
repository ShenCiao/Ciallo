using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Geometry;

/// <summary>Fits reading → pressure so that physical force → pressure is approximately linear.</summary>
public static class PressureRemapSolver
{
    /// <param name="deviceResponse">Measured (force in grams, normalized reading), ordered by force and reading.</param>
    /// <param name="maxReading">Raw reading mapped to full pressure; higher readings remain saturated.</param>
    public static ImmutableArray<Vector2>? Straighten(IReadOnlyList<Vector2> deviceResponse, float maxReading)
    {
        if (deviceResponse.Count < 2) return null;
        maxReading = Math.Min(maxReading, deviceResponse[^1].Y);
        if (maxReading <= deviceResponse[0].Y) return null;

        // The first attainment of the cutoff defines saturation, not the end of a plateau.
        int upperIndex = 1;
        while (deviceResponse[upperIndex].Y < maxReading) upperIndex++;
        var lower = deviceResponse[upperIndex - 1];
        var upper = deviceResponse[upperIndex];
        float maxForce = float.Lerp(lower.X, upper.X, (maxReading - lower.Y) / (upper.Y - lower.Y));
        float activationForce = deviceResponse[0].X;
        float forceSpan = maxForce - activationForce;
        if (forceSpan <= 0) return null;

        var targets = new List<Vector2> { new(deviceResponse[0].Y, 0) };
        for (int i = 1; i < upperIndex;)
        {
            float reading = deviceResponse[i].Y;
            double totalForce = 0;
            int start = i;
            do { totalForce += deviceResponse[i++].X; }
            while (i < upperIndex && deviceResponse[i].Y == reading);
            // A repeated initial reading must preserve the original activation point.
            if (reading == targets[0].X) continue;
            targets.Add(new(reading, (float)((totalForce / (i - start) - activationForce) / forceSpan)));
        }
        targets.Add(new(maxReading, 1));
        return MappingCurveFitter.Approximate(targets);
    }
}
