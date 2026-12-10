using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Ciallo.Geometry;

public static partial class PolylineExtension
{
    private const float SimplificationPressureTolerance = 0.2f;

    /// <summary>
    /// Simplifies an open polyline with the Ramer-Douglas-Peucker algorithm.
    /// Points are removed when their distance to the current range's endpoint
    /// segment and optional radius interpolation error are within
    /// <paramref name="tolerance"/>, optional pressure interpolation error is
    /// within 0.2, and the optional source segment length constraint allows removal.
    /// </summary>
    /// <param name="polyline">Input polyline points.</param>
    /// <param name="tolerance">Position and radius error threshold in the same units as <paramref name="polyline"/>.</param>
    /// <param name="originalIndex">Indices of kept points in the original polyline.</param>
    /// <param name="maxSegmentLength">Maximum original polyline path length allowed between two kept points. Values less than or equal to zero disable this constraint.</param>
    /// <param name="radii">Optional point radii in the same units as the positions, checked against the same tolerance.</param>
    /// <param name="pressures">Optional point pressures, checked against a fixed tolerance of 0.2 independently of the spatial tolerance.</param>
    /// <returns>Simplified polyline.</returns>
    public static List<Vector2> SimplifyRdp(
        this IReadOnlyList<Vector2> polyline,
        float tolerance,
        out List<int> originalIndex,
        float maxSegmentLength = 0f,
        IReadOnlyList<float>? radii = null,
        IReadOnlyList<float>? pressures = null)
    {
        int count = polyline.Count;
        if (count <= 2 || tolerance <= 0f)
        {
            originalIndex = Enumerable.Range(0, count).ToList();
            return polyline.ToList();
        }

        bool hasMaxSegmentLength = maxSegmentLength > 0f;
        float[] cumulativeLengths = [];
        if (hasMaxSegmentLength)
        {
            cumulativeLengths = new float[count];
            for (int i = 1; i < count; i++)
                cumulativeLengths[i] = cumulativeLengths[i - 1] + Vector2.Distance(polyline[i - 1], polyline[i]);
        }

        var deleted = new bool[count];
        var stack = new Stack<(int First, int Last)>();
        stack.Push((0, count - 1));

        while (stack.Count > 0)
        {
            var (first, last) = stack.Pop();
            if (last - first < 2)
                continue;

            float maxError = -1f;
            int maxIndex = -1;

            for (int i = first + 1; i < last; i++)
            {
                float error = SimplificationError(polyline, radii, pressures, tolerance, first, last, i);
                if (error > maxError)
                {
                    maxError = error;
                    maxIndex = i;
                }
            }

            if (maxError > 1f)
            {
                stack.Push((first, maxIndex));
                stack.Push((maxIndex, last));
            }
            else if (hasMaxSegmentLength && cumulativeLengths[last] - cumulativeLengths[first] > maxSegmentLength)
            {
                int middle = FindSegmentMiddle(cumulativeLengths, first, last);
                stack.Push((first, middle));
                stack.Push((middle, last));
            }
            else
            {
                for (int i = first + 1; i < last; i++)
                    deleted[i] = true;
            }
        }

        var result = new List<Vector2>(count);
        originalIndex = [];
        for (int i = 0; i < count; i++)
        {
            if (deleted[i])
                continue;

            result.Add(polyline[i]);
            originalIndex.Add(i);
        }

        return result;
    }

    private static int FindSegmentMiddle(IReadOnlyList<float> cumulativeLengths, int first, int last)
    {
        float target = (cumulativeLengths[first] + cumulativeLengths[last]) * 0.5f;
        int middle = first + 1;
        while (middle < last - 1 && cumulativeLengths[middle] < target)
            middle++;

        return middle;
    }

    private static float SimplificationError(
        IReadOnlyList<Vector2> polyline, IReadOnlyList<float>? radii, IReadOnlyList<float>? pressures,
        float tolerance, int first, int last, int index)
    {
        var from = polyline[first];
        var to = polyline[last];
        var value = polyline[index];
        var ray = to - from;

        float lambda = 0f;
        float rayLengthSquared = ray.LengthSquared();
        if (rayLengthSquared > 0f)
            lambda = Math.Clamp(Vector2.Dot(ray, value - from) / rayLengthSquared, 0f, 1f);

        var interpolated = Vector2.Lerp(from, to, lambda);
        float distance = Vector2.Distance(value, interpolated);
        if (radii is not null)
            distance = MathF.Max(distance, MathF.Abs(radii[index] - float.Lerp(radii[first], radii[last], lambda)));

        float error = distance / tolerance;
        if (pressures is not null)
        {
            float pressureError = MathF.Abs(pressures[index] - float.Lerp(pressures[first], pressures[last], lambda));
            error = MathF.Max(error, pressureError / SimplificationPressureTolerance);
        }
        return error;
    }

}
