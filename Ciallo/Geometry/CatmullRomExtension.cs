using System.Numerics;
using System.Diagnostics;

namespace Ciallo.Geometry;

public static class CatmullRomExtension
{
    // Centripetal Catmull–Rom spline interpolation
    public static Vector2 CatmullRomInterpolation(this Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        if (t.IsZeroApprox()) return p1;
        if (t.IsEqualApprox(1.0f)) return p2;

        bool isLinear = p1.IsEqualApprox(p2) || (p0.IsEqualApprox(p1) && p2.IsEqualApprox(p3));
        if (isLinear) return Vector2.Lerp(p1, p2, t);

        // Ensure p0, p1, p2, p3 form an isosceles trapezoid when one endpoint coincides with its neighbor.
        // Bases: p12 and p03; legs: p01 and p23.
        var tangent = Vector2.Normalize(p2 - p1);
        var normal = new Vector2(-tangent.Y, tangent.X);

        if (p0.IsEqualApprox(p1) && !p2.IsEqualApprox(p3))
        {
            // Compute p0 so that p03 is parallel to p12 and |p01| == |p23|
            var d = p3 - p2;
            var s = -Vector2.Dot(d, tangent);
            var h = Vector2.Dot(d, normal);
            p0 = p1 + h * normal + s * tangent;
        }
        else if (p2.IsEqualApprox(p3) && !p0.IsEqualApprox(p1))
        {
            var d = p0 - p1;
            var s = Vector2.Dot(d, tangent);
            var h = Vector2.Dot(d, normal);
            p3 = p2 + h * normal - s * tangent;
        }

        const float alpha = 0.5f;
        var t0 = 0f;
        var t1 = t0 + MathF.Pow(Vector2.Distance(p0, p1), alpha);
        var t2 = t1 + MathF.Pow(Vector2.Distance(p1, p2), alpha);
        var t3 = t2 + MathF.Pow(Vector2.Distance(p2, p3), alpha);

        var tt = t1 + (t2 - t1) * t;

        var a1 = ((t1 - tt) / (t1 - t0)) * p0 + ((tt - t0) / (t1 - t0)) * p1;
        var a2 = ((t2 - tt) / (t2 - t1)) * p1 + ((tt - t1) / (t2 - t1)) * p2;
        var a3 = ((t3 - tt) / (t3 - t2)) * p2 + ((tt - t2) / (t3 - t2)) * p3;

        var b1 = ((t2 - tt) / (t2 - t0)) * a1 + ((tt - t0) / (t2 - t0)) * a2;
        var b2 = ((t3 - tt) / (t3 - t1)) * a2 + ((tt - t1) / (t3 - t1)) * a3;

        var c = ((t2 - tt) / (t2 - t1)) * b1 + ((tt - t1) / (t2 - t1)) * b2;
        if (float.IsNaN(c.X) || float.IsNaN(c.Y))
        {
            Trace.TraceError($"CatmullRomInterpolation produced NaN result. Inputs: p0={p0}, p1={p1}, p2={p2}, p3={p3}, t={t}");
            c = Vector2.Lerp(p1, p2, t);
        }
        return c;
    }

    // Centripetal Catmull–Rom spline interpolation (scalar overload)
    public static float CatmullRomInterpolation(this float p0, float p1, float p2, float p3, float t)
    {
        if (t.IsZeroApprox()) return p1;
        if (t.IsEqualApprox(1.0f)) return p2;

        bool isLinear = p1.IsEqualApprox(p2) || (p0.IsEqualApprox(p1) && p2.IsEqualApprox(p3));
        if (isLinear) return float.Lerp(p1, p2, t);

        // Assume acceleration is constant
        if (p0.IsEqualApprox(p1)) p0 = p1 - (p3 - p2);
        if (p2.IsEqualApprox(p3)) p3 = p2 + (p1 - p0);

        const float alpha = 0.5f;
        var t0 = 0f;
        var t1 = t0 + MathF.Pow(MathF.Abs(p0 - p1), alpha);
        var t2 = t1 + MathF.Pow(MathF.Abs(p1 - p2), alpha);
        var t3 = t2 + MathF.Pow(MathF.Abs(p2 - p3), alpha);

        var tt = t1 + (t2 - t1) * t;

        var a1 = ((t1 - tt) / (t1 - t0)) * p0 + ((tt - t0) / (t1 - t0)) * p1;
        var a2 = ((t2 - tt) / (t2 - t1)) * p1 + ((tt - t1) / (t2 - t1)) * p2;
        var a3 = ((t3 - tt) / (t3 - t2)) * p2 + ((tt - t2) / (t3 - t2)) * p3;

        var b1 = ((t2 - tt) / (t2 - t0)) * a1 + ((tt - t0) / (t2 - t0)) * a2;
        var b2 = ((t3 - tt) / (t3 - t1)) * a2 + ((tt - t1) / (t3 - t1)) * a3;

        var c = ((t2 - tt) / (t2 - t1)) * b1 + ((tt - t1) / (t2 - t1)) * b2;
        if (float.IsNaN(c))
        {
            Trace.TraceError($"CatmullRomInterpolation produced NaN result. Inputs: p0={p0}, p1={p1}, p2={p2}, p3={p3}, t={t}");
            c = float.Lerp(p1, p2, t);
        }
        return c;
    }
}