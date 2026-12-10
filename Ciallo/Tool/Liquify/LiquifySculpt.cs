using System;
using Ciallo.Geometry;
using System.Numerics;

namespace Ciallo.Tool;

public readonly record struct LiquifyDab(
    Vector2 Center,
    Vector2 Delta,
    float Radius,
    float Strength,
    float Pressure,
    NaturalCubicSpline Falloff,
    bool Initial = false);

public static class LiquifySculpt
{
    // Per-dab scaling for Radial mode. With |influence| ≈ 1, peak per-dab
    // displacement is (1/5)^2 = 4%, so a drag accumulates smoothly instead of
    // snapping the geometry on a single dab.
    private const float RadialEffectScale = 1f / 5f;
    // Log-radius change per unit of brush influence and pointer travel. Applying
    // it in log space makes thickness changes proportional and reversible.
    private const float ScalarEffectScale = 1f / 10f;
    // A positive base lets recorded zero pressure rise without a discontinuous seed.
    private const float PressureBase = 0.01f;
    // Match the radius curve editor's minimum response. Built-in curves can reach zero;
    // keeping their relative response positive lets pressure leave zero without division by zero.
    private const float MinimumRadiusResponse = 0.01f;

    // This is intentionally endpoint-dab sculpting, not true segment integration.
    // Delta.Length() scales non-push effects to approximate path-length invariance,
    // while Influence still uses distance to the current dab center. At stable
    // 60-100 Hz input this keeps the algorithm simple and visually close enough.
    // A real segment integral would need capsule culling, closest-point falloff,
    // and radial centers taken from the segment instead of from dab.Center.

    public static Vector2 ApplyPosition(LiquifyMode mode, Vector2 position, LiquifyDab dab)
    {
        float influence = Influence(position, dab);
        if (influence == 0f)
            return position;

        return mode switch
        {
            LiquifyMode.Push => Push(position, dab, influence),
            LiquifyMode.Radial => Radial(position, dab.Center, influence, StepScale(dab)),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
        };
    }

    public static float ApplyThickness(Vector2 position, float radius, LiquifyDab dab)
    {
        float influence = Influence(position, dab);
        if (influence == 0f)
            return radius;

        return radius * MathF.Exp(influence * ScalarEffectScale * StepScale(dab));
    }

    public static float ApplyPressure(Vector2 position, float pressure, LiquifyDab dab)
    {
        float logScale = Influence(position, dab) * ScalarEffectScale * StepScale(dab);
        if (logScale == 0f)
            return pressure;

        float factor = MathF.Exp(logScale);
        return Math.Clamp((pressure + PressureBase) * factor - PressureBase, 0f, 1f);
    }

    public static float ApplyPressureToThickness(float radius, float pressure, float newPressure,
        NaturalCubicSpline pressureToRadiusCurve)
    {
        float oldResponse = Math.Max(MinimumRadiusResponse, pressureToRadiusCurve.Sample(pressure));
        float newResponse = Math.Max(MinimumRadiusResponse, pressureToRadiusCurve.Sample(newPressure));
        return radius * (newResponse / oldResponse);
    }

    public static float Influence(Vector2 position, LiquifyDab dab)
    {
        float distance = Vector2.Distance(position, dab.Center);
        if (distance > dab.Radius)
            return 0f;

        float falloff = dab.Falloff.Sample(distance / dab.Radius);
        return dab.Strength * (dab.Pressure <= 0 ? 1 : dab.Pressure) * falloff;
    }

    private static Vector2 Push(Vector2 position, LiquifyDab dab, float influence)
    {
        if (dab.Initial)
            return position;

        return position + dab.Delta * influence;
    }

    // Positive influence expands away from the brush center; negative influence pinches toward it.
    private static Vector2 Radial(Vector2 position, Vector2 brushCenter, float influence, float stepScale)
    {
        float scaled = influence * RadialEffectScale;
        float factor = MathF.Pow(1f + scaled * MathF.Abs(scaled), stepScale);
        return brushCenter + (position - brushCenter) * factor;
    }

    private static float StepScale(LiquifyDab dab) => dab.Initial ? 1f : dab.Delta.Length();

}
