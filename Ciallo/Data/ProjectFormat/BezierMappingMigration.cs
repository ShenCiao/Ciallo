using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Data;

internal static class BezierMappingMigration
{
    public static ImmutableArray<Vector2> Convert(object[] rows)
    {
        var points = rows.Select(row =>
        {
            var d = ProjectCodecs.Dict(row);
            return new BezierPoint(
                ProjectCodecs.ReadVector(ProjectCodecs.Dict(d["p"])),
                ProjectCodecs.ReadVector(ProjectCodecs.Dict(d["in"])),
                ProjectCodecs.ReadVector(ProjectCodecs.Dict(d["out"])));
        }).ToArray();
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
