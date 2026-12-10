using System.Diagnostics.Contracts;
using System.Numerics;

namespace Ciallo.Geometry;

public static class Vector2Extension
{
    [Pure] public static float Angle(this Vector2 value) => MathF.Atan2(value.Y, value.X);

    [Pure] public static Vector2 Rotated(this Vector2 value, float radians)
    {
        var (sin, cos) = MathF.SinCos(radians);
        return new(value.X * cos - value.Y * sin, value.X * sin + value.Y * cos);
    }

    [Pure] public static bool IsEqualApprox(this Vector2 value, Vector2 other) =>
        value.X.IsEqualApprox(other.X) && value.Y.IsEqualApprox(other.Y);

    [Pure] public static bool IsZeroApprox(this Vector2 value) =>
        value.X.IsZeroApprox() && value.Y.IsZeroApprox();

    [Pure] public static Vector2 BezierInterpolate(
        this Vector2 start, Vector2 control1, Vector2 control2, Vector2 end, float t)
    {
        float u = 1f - t;
        return u * u * u * start + 3f * u * u * t * control1
            + 3f * u * t * t * control2 + t * t * t * end;
    }
}
