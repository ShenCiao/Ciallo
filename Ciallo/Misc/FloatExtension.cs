using System;
using System.Diagnostics.Contracts;

namespace Ciallo.Geometry;

public static class FloatExtension
{
    private const float ComparisonEpsilon = 1e-5f;

    // Keep the relative tolerance and absolute floor used by the migrated curves.
    [Pure] public static bool IsEqualApprox(this float value, float other)
    {
        if (value == other) return true;
        float tolerance = MathF.Max(ComparisonEpsilon, ComparisonEpsilon * MathF.Abs(value));
        return MathF.Abs(value - other) < tolerance;
    }

    [Pure] public static bool IsZeroApprox(this float value) => MathF.Abs(value) < ComparisonEpsilon;

    // Deliberately allows extrapolation; the caller owns clamping and degenerate ranges.
    [Pure] public static float InverseLerp(this float value, float from, float to) =>
        (value - from) / (to - from);

    [Pure] public static float Remap(this float value, float fromMin, float fromMax, float toMin, float toMax)
    {
        return float.Lerp(toMin, toMax, value.InverseLerp(fromMin, fromMax));
    }

    [Pure] public static float SmoothRemap(this float value, float fromMin, float fromMax, float toMin, float toMax)
    {
        float t = value.InverseLerp(fromMin, fromMax);
        t = t * t * (3f - 2f * t); // Smoothstep
        return float.Lerp(toMin, toMax, t);
    }

    [Pure] public static (int i, float f) Modf(this float v)
    {
        int i = (int)Math.Floor(v);
        float frac = v - i;
        return (i, frac);
    }
}
