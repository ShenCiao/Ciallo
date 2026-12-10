using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Geometry;

/// <summary>
/// Natural cubic spline for normalized mappings, with zero second derivatives at the outer nodes.
/// Samples saturate to 0..1 and extend constantly beyond the outer nodes. One node defines a constant.
/// </summary>
public sealed class NaturalCubicSpline
{
    public ImmutableArray<Vector2> Nodes { get; }
    private readonly double[] _secondDerivatives;

    // Nodes are finite and strictly ordered by X. Validate at input boundaries, not on each sample.
    public NaturalCubicSpline(ImmutableArray<Vector2> nodes)
    {
        Nodes = nodes;
        _secondDerivatives = new double[nodes.Length];
        if (nodes.Length <= 2) return;

        // Solve the tridiagonal system for C2 continuity. The natural boundary values stay zero.
        var upper = new double[nodes.Length];
        for (int i = 1; i < nodes.Length - 1; i++)
        {
            double leftWidth = (double)nodes[i].X - nodes[i - 1].X;
            double rightWidth = (double)nodes[i + 1].X - nodes[i].X;
            double leftSlope = ((double)nodes[i].Y - nodes[i - 1].Y) / leftWidth;
            double rightSlope = ((double)nodes[i + 1].Y - nodes[i].Y) / rightWidth;
            double diagonal = 2 * (leftWidth + rightWidth) - leftWidth * upper[i - 1];
            upper[i] = rightWidth / diagonal;
            _secondDerivatives[i] = (6 * (rightSlope - leftSlope) - leftWidth * _secondDerivatives[i - 1]) / diagonal;
        }

        for (int i = nodes.Length - 2; i > 0; i--)
            _secondDerivatives[i] -= upper[i] * _secondDerivatives[i + 1];
    }

    public float Sample(float x) => (float)Math.Clamp(SampleUnclamped(x), 0, 1);

    // Regression needs the linear spline values; clipping would hide overshoot and break linearity.
    internal double SampleUnclamped(float x)
    {
        if (x <= Nodes[0].X) return Nodes[0].Y;
        if (x >= Nodes[^1].X) return Nodes[^1].Y;
        int left = 0, right = Nodes.Length - 1;
        while (right - left > 1)
        {
            int middle = (left + right) / 2;
            if (x < Nodes[middle].X) right = middle;
            else left = middle;
        }

        double h = (double)Nodes[right].X - Nodes[left].X;
        double a = ((double)Nodes[right].X - x) / h;
        double b = ((double)x - Nodes[left].X) / h;
        double y = a * Nodes[left].Y + b * Nodes[right].Y + h * h / 6 *
            ((a * a * a - a) * _secondDerivatives[left] + (b * b * b - b) * _secondDerivatives[right]);
        return y;
    }

    public static bool IsValidMapping(ImmutableArray<Vector2> nodes)
    {
        if (nodes.IsDefaultOrEmpty) return false;
        for (int i = 0; i < nodes.Length; i++)
        {
            var p = nodes[i];
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || p.X is < 0 or > 1 || p.Y is < 0 or > 1 ||
                (i > 0 && p.X <= nodes[i - 1].X)) return false;
        }
        return true;
    }
}
