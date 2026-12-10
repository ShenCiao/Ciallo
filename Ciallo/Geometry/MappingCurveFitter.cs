using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Geometry;

public static class MappingCurveFitter
{
    private const int MaxInteriorNodes = 4;
    private const double AdditionalNodePenalty = 0.01;
    private const double PreferredRelativeNodeSpacing = 0.08;
    private const double CloseNodePenalty = 0.01;
    // Numerical separation only; the soft penalty below determines whether nodes are too crowded.
    private const float MinimumRelativeNodeSpacing = 0.001f;

    private sealed record Fit(ImmutableArray<Vector2> Nodes, double Score);

    /// <summary>
    /// Fits a natural cubic regression spline with fixed endpoints and one to four interior nodes.
    /// Solves node heights by bounded least squares and searches positions using RMS error,
    /// node-count penalty and a soft spacing penalty, including gaps to the endpoints.
    /// Input samples must have strictly increasing X and normalized Y.
    /// </summary>
    public static ImmutableArray<Vector2> Approximate(IReadOnlyList<Vector2> samples)
    {
        // Keep an editable middle node even when the straight line is the best fit.
        ImmutableArray<Vector2> line = [samples[0], Vector2.Lerp(samples[0], samples[^1], 0.5f), samples[^1]];
        var best = Evaluate(line, samples);
        int maxCount = Math.Min(MaxInteriorNodes, samples.Count - 2);

        for (int count = 1; count <= maxCount; count++)
        {
            // Independent starts avoid making every larger model inherit one bad knot placement.
            for (int start = 0; start < 2; start++)
            {
                var candidate = OptimizePositions(samples, InitialPositions(samples, count, start == 1));
                if (candidate.Score < best.Score) best = candidate;
            }
        }
        return best.Nodes;
    }

    private static float[] InitialPositions(IReadOnlyList<Vector2> samples, int count, bool sampleQuantiles)
    {
        var xs = new float[count + 2];
        xs[0] = samples[0].X;
        xs[^1] = samples[^1].X;
        float spacing = (xs[^1] - xs[0]) * MinimumRelativeNodeSpacing;
        for (int i = 1; i <= count; i++)
        {
            float fraction = (float)i / (count + 1);
            float x = float.Lerp(xs[0], xs[^1], fraction);
            if (sampleQuantiles)
            {
                float index = fraction * (samples.Count - 1);
                int left = (int)index;
                x = float.Lerp(samples[left].X, samples[left + 1].X, index - left);
            }
            xs[i] = Math.Clamp(x, xs[i - 1] + spacing, xs[^1] - (count + 1 - i) * spacing);
        }
        return xs;
    }

    private static Fit OptimizePositions(IReadOnlyList<Vector2> samples, float[] xs)
    {
        var best = FitHeights(samples, xs);
        float span = xs[^1] - xs[0];
        float spacing = span * MinimumRelativeNodeSpacing;
        for (float step = span / 4; step >= span / 4096; step /= 2)
        {
            for (int sweep = 0; sweep < 4; sweep++)
            {
                bool improved = false;
                for (int i = 1; i < xs.Length - 1; i++)
                {
                    float lower = xs[i - 1] + spacing, upper = xs[i + 1] - spacing;
                    // Adjacent knots at minimum spacing leave no room to move this knot.
                    if (lower >= upper) continue;
                    float original = xs[i];
                    for (int direction = -1; direction <= 1; direction += 2)
                    {
                        xs[i] = Math.Clamp(original + direction * step, lower, upper);
                        if (xs[i] == original) continue;
                        var candidate = FitHeights(samples, xs);
                        if (candidate.Score < best.Score)
                        {
                            best = candidate;
                            improved = true;
                        }
                    }
                    xs[i] = best.Nodes[i].X;
                }
                if (!improved) break;
            }
        }
        return best;
    }

    private static Fit FitHeights(IReadOnlyList<Vector2> samples, float[] xs)
    {
        int count = xs.Length - 2;
        var nodes = xs.Select(x => new Vector2(x, 0)).ToArray();
        nodes[0] = samples[0];
        nodes[^1] = samples[^1];
        var fixedEnds = new NaturalCubicSpline([.. nodes]);
        var basis = new NaturalCubicSpline[count];
        for (int j = 0; j < count; j++)
        {
            var unit = xs.Select(x => new Vector2(x, 0)).ToArray();
            unit[j + 1].Y = 1;
            basis[j] = new NaturalCubicSpline([.. unit]);
        }

        // A natural spline is linear in node heights when its X positions are fixed.
        var matrix = new double[count, count];
        var rhs = new double[count];
        var row = new double[count];
        foreach (var sample in samples)
        {
            double target = sample.Y - fixedEnds.SampleUnclamped(sample.X);
            for (int j = 0; j < count; j++) row[j] = basis[j].SampleUnclamped(sample.X);
            for (int j = 0; j < count; j++)
            {
                rhs[j] += row[j] * target;
                for (int k = 0; k < count; k++) matrix[j, k] += row[j] * row[k];
            }
        }

        // Sparse samples can leave some heights undetermined. A tiny ridge chooses the straight
        // line in those directions and keeps the small normal system positive definite.
        double scale = 0;
        for (int j = 0; j < count; j++) scale = Math.Max(scale, matrix[j, j]);
        double ridge = Math.Max(1, scale) * 1e-10;
        for (int j = 0; j < count; j++)
        {
            double fraction = ((double)xs[j + 1] - xs[0]) / (xs[^1] - xs[0]);
            matrix[j, j] += ridge;
            rhs[j] += ridge * (samples[0].Y + fraction * (samples[^1].Y - samples[0].Y));
        }

        var heights = SolveBounded(matrix, rhs);
        for (int j = 0; j < count; j++) nodes[j + 1].Y = (float)heights[j];
        ImmutableArray<Vector2> fitted = [.. nodes];
        return Evaluate(fitted, samples);
    }

    private static double[] SolveBounded(double[,] matrix, double[] rhs)
    {
        // At most four unknowns: enumerate the 3^n free/lower/upper active sets to solve the
        // box-constrained least-squares problem, rather than clipping an unconstrained solution.
        int count = rhs.Length;
        int combinations = 1;
        for (int i = 0; i < count; i++) combinations *= 3;
        var best = new double[count];
        double bestObjective = double.PositiveInfinity;
        var values = new double[count];
        var free = new int[count];
        var factor = new double[count, count];
        var reduced = new double[count];
        for (int combination = 0; combination < combinations; combination++)
        {
            int state = combination, freeCount = 0;
            for (int j = 0; j < count; j++, state /= 3)
            {
                int bound = state % 3;
                values[j] = bound == 2 ? 1 : 0;
                if (bound == 0) free[freeCount++] = j;
            }

            // Cholesky factorization of the free variables' positive-definite normal matrix.
            for (int j = 0; j < freeCount; j++)
            {
                reduced[j] = rhs[free[j]];
                for (int k = 0; k < count; k++) reduced[j] -= matrix[free[j], k] * values[k];
                for (int k = 0; k <= j; k++)
                {
                    double value = matrix[free[j], free[k]];
                    for (int l = 0; l < k; l++) value -= factor[j, l] * factor[k, l];
                    factor[j, k] = j == k ? Math.Sqrt(value) : value / factor[k, k];
                }
                for (int k = 0; k < j; k++) reduced[j] -= factor[j, k] * reduced[k];
                reduced[j] /= factor[j, j];
            }
            for (int j = freeCount - 1; j >= 0; j--)
            {
                double value = reduced[j];
                for (int k = j + 1; k < freeCount; k++) value -= factor[k, j] * values[free[k]];
                values[free[j]] = value / factor[j, j];
            }
            if (values.Any(value => value is < 0 or > 1)) continue;
            if (combination == 0) return values;

            double objective = 0;
            for (int j = 0; j < count; j++)
            {
                objective -= 2 * rhs[j] * values[j];
                for (int k = 0; k < count; k++) objective += values[j] * matrix[j, k] * values[k];
            }
            if (objective < bestObjective)
            {
                bestObjective = objective;
                values.CopyTo(best, 0);
            }
        }
        return best;
    }

    private static Fit Evaluate(ImmutableArray<Vector2> nodes, IReadOnlyList<Vector2> samples)
    {
        var curve = new NaturalCubicSpline(nodes);
        double squaredError = 0;
        foreach (var sample in samples)
        {
            double error = curve.SampleUnclamped(sample.X) - sample.Y;
            squaredError += error * error;
        }
        // Use the same objective during position search and final model selection.
        double score = Math.Sqrt(squaredError / samples.Count) + AdditionalNodePenalty * (nodes.Length - 3);
        double preferredSpacing = ((double)nodes[^1].X - nodes[0].X) * PreferredRelativeNodeSpacing;
        for (int i = 1; i < nodes.Length; i++)
        {
            double shortfall = Math.Max(0, 1 - ((double)nodes[i].X - nodes[i - 1].X) / preferredSpacing);
            score += CloseNodePenalty * shortfall * shortfall;
        }
        return new Fit(nodes, score);
    }
}
