using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Data;

internal static class BezierMappingMigration
{
    public static Func<ulong, Vector2[]> Bind(ProjectVector curves, ProjectVector points, ProjectVector positions,
        ProjectReadContext context)
    {
        var position = ProjectCodecs.Vector2.Bind(positions, context);
        var incoming = ProjectCodecs.Vector2.Bind(points.Field("in"), context);
        var outgoing = ProjectCodecs.Vector2.Bind(points.Field("out"), context);
        return row =>
        {
            var (offset, length) = curves.Range(row);
            if (length == 0) return [];
            var curve = new BezierPoint[length];
            for (int i = 0; i < length; i++)
            {
                ulong index = offset + (ulong)i;
                points.Require(index);
                curve[i] = new(position(index), incoming(index), outgoing(index));
            }
            return Convert(curve).ToArray();
        };
    }

    private static ImmutableArray<Vector2> Convert(BezierPoint[] points)
    {
        if (points.Length < 2 || points[0].P.X < 0 || points[^1].P.X > 1 ||
            points[0].P.X >= points[^1].P.X)
            throw new InvalidDataException("Invalid Bezier mapping domain.");
        var (polyline, _) = points.Tessellate(64);
        for (int i = 1; i < polyline.Length; i++)
            if (polyline[i].X < polyline[i - 1].X)
                throw new InvalidDataException("A mapping curve must be single-valued in X.");
        // Uniform X sampling avoids weighting the fit by tessellation density.
        var samples = Enumerable.Range(0, 129).Select(i =>
        {
            float x = float.Lerp(points[0].P.X, points[^1].P.X, i / 128f);
            return new Vector2(x, Math.Clamp(polyline.SampleX(x), 0, 1));
        }).ToArray();
        return MappingCurveFitter.Approximate(samples);
    }
}
