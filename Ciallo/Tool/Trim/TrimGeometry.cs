using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Tool;

internal static class TrimGeometry
{
    // Leave 0.1 document units at junctions for visual continuity, but never retain a tiny
    // island at a junction between two adjacent intervals that the user swept away together.
    public static IEnumerable<(float From, float To)> KeptRanges(IEnumerable<CurveInterval> hits, ImmutableArray<Vector2> points)
    {
        const float undercut = .1f;
        float end = points.Length - 1, cursor = 0;
        var merged = new List<(float From, float To)>();
        foreach (var hit in hits.OrderBy(h => h.FromT))
        {
            if (merged.Count > 0 && hit.FromT <= merged[^1].To)
                merged[^1] = (merged[^1].From, Math.Max(merged[^1].To, hit.ToT));
            else merged.Add((hit.FromT, hit.ToT));
        }
        foreach (var interval in merged)
        {
            var (from, to) = interval;
            if (points.GetLength(from, to) > 2 * undercut)
            {
                if (from > 0) from = points.MoveTByDistance(from, undercut, forward: true);
                if (to < end) to = points.MoveTByDistance(to, undercut, forward: false);
            }
            if (from > cursor) yield return (cursor, from);
            cursor = to;
        }
        if (cursor < end) yield return (cursor, end);
    }
}
