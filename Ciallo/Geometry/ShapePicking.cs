using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Geometry;

/// <summary>Pick painted coverage or a screen-sized band around stroke centerlines and polygon boundaries.</summary>
public readonly struct ShapePickMode
{
    internal float? PathRadius { get; }
    private ShapePickMode(float radius) => PathRadius = radius;
    public static ShapePickMode Coverage => default;
    /// <param name="radiusPixels">Distance on either side of the line, in physical viewport pixels.</param>
    /// <param name="zoom">Physical viewport pixels per document unit.</param>
    public static ShapePickMode Path(float radiusPixels, float zoom) => new(radiusPixels / zoom);
}

/// <summary>Immutable pick geometry in document units. Reuse across queries, modes and viewports.</summary>
public abstract class PickShape
{
    private protected PickShape() { }
    internal abstract Bounds2D? Bounds(ShapePickMode mode);
    internal abstract (Vector2 Point, float? Parameter) Closest(Vector2 p, ShapePickMode mode);
    internal virtual bool Parameterized => false;
    public static PickShape Disk(Vector2 center, float radius) => Stroke([center], [radius]);
    public static PickShape Path(ImmutableArray<Vector2> points, ImmutableArray<float> parameters = default) =>
        new StrokeShape(points, [], parameters, path: true);
    public static PickShape Stroke(ImmutableArray<Vector2> positions, ImmutableArray<float> radii) =>
        new StrokeShape(positions, radii);
    public static PickShape Rectangle(Bounds2D local, Matrix3x2 transform)
    {
        Vector2 Map(float x, float y) => Vector2.Transform(new Vector2(x, y), transform);
        return FilledPolygon(new([Map(local.Min.X, local.Min.Y), Map(local.Min.X, local.Max.Y),
            Map(local.Max.X, local.Max.Y), Map(local.Max.X, local.Min.Y)], [0, 1, 2, 0, 2, 3]));
    }
    public static PickShape FilledPolygon(PolygonMesh mesh) => new FillShape(mesh);

    public bool Contains(Vector2 point, ShapePickMode mode) => Intersects(new Bounds2D(point, point), mode);
    public abstract bool Intersects(Bounds2D area, ShapePickMode mode);

    private sealed class StrokeShape(ImmutableArray<Vector2> positions, ImmutableArray<float> radii, ImmutableArray<float> parameters = default, bool path = false) : PickShape
    {
        private readonly Bounds2D _path = positions.IsEmpty ? default : positions.GetBoundingBox();
        private readonly Bounds2D _ink = positions.IsEmpty ? default : positions.GetBoundingBox(radii.IsEmpty ? null : radii);
        internal override bool Parameterized => path;
        internal override Bounds2D? Bounds(ShapePickMode mode) => positions.IsEmpty ? null : mode.PathRadius is { } r
            ? _path.Expanded(r) : _ink;
        private float Width(int i, ShapePickMode mode) => mode.PathRadius ?? (radii.IsEmpty ? 0 : radii[i]);

        internal override (Vector2 Point, float? Parameter) Closest(Vector2 p, ShapePickMode mode)
        {
            // A tapered segment is the union of interpolated disks. Minimize distance to center minus radius,
            // not distance to the centerline; with a constant radius this is normal segment projection.
            double best = double.PositiveInfinity;
            Vector2 result = default;
            float parameter = 0;
            for (int i = 0; i < Math.Max(1, positions.Length - 1); i++)
            {
                int j = Math.Min(i + 1, positions.Length - 1);
                Vector2 a = positions[i], b = positions[j];
                double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y;
                double x = (double)p.X - a.X, y = (double)p.Y - a.Y, len2 = dx * dx + dy * dy;
                double ra = Width(i, mode), dr = Width(j, mode) - ra;
                double t = len2 <= dr * dr ? (dr > 0 ? 1 : 0) : Math.Clamp(
                    (x * dx + y * dy + (dr == 0 ? 0 : Math.Abs(x * dy - y * dx) * dr / Math.Sqrt(len2 - dr * dr))) / len2, 0, 1);
                double vx = x - dx * t, vy = y - dy * t, length = Math.Sqrt(vx * vx + vy * vy);
                double distance = length - (ra + t * dr);
                if (distance >= best) continue;
                best = distance;
                result = distance <= 0 ? p : new((float)(p.X - vx / length * distance), (float)(p.Y - vy / length * distance));
                parameter = parameters.IsDefaultOrEmpty ? i + (float)t : float.Lerp(parameters[i], parameters[j], (float)t);
            }
            return (result, path ? parameter : null);
        }

        public override bool Intersects(Bounds2D area, ShapePickMode mode)
        {
            if (positions.IsEmpty) return false;
            float? radius = mode.PathRadius;
            var bounds = radius is { } r ? _path.Expanded(r) : _ink;
            if (!bounds.Intersects(area)) return false;
            var points = positions.AsSpan();
            if (area.Contains(points[0])) return true;
            bool point = area.Min == area.Max;
            if (points.Length == 1) return PickIntersections.Disk(area, points[0], Width(0, mode));
            for (int i = 1; i < points.Length; i++)
            {
                var a = points[i - 1]; var b = points[i];
                float ra = Width(i - 1, mode), rb = Width(i, mode);
                if (point ? PickIntersections.SweptDisk(area.Min, a, b, ra, rb)
                          : PickIntersections.SweptDisk(area, a, b, ra, rb)) return true;
            }
            return false;
        }
    }

    private sealed class FillShape(PolygonMesh mesh) : PickShape
    {
        private readonly Bounds2D? _bounds = FilledBounds(mesh);
        private (int A, int B)[]? _boundary;
        private (int A, int B)[] Boundary => _boundary ??= mesh.BoundaryEdges();
        internal override Bounds2D? Bounds(ShapePickMode mode) =>
            mode.PathRadius is { } r ? _bounds?.Expanded(r) : _bounds;
        // Only referenced, nondegenerate triangles contribute to the filled area (also for Window and Near).
        private static Bounds2D? FilledBounds(PolygonMesh mesh)
        {
            var indices = mesh.Indices.AsSpan(); var v = mesh.Vertices.AsSpan();
            Vector2 lo = new(float.PositiveInfinity), hi = new(float.NegativeInfinity);
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = v[indices[i]]; var b = v[indices[i + 1]]; var c = v[indices[i + 2]];
                if (PickIntersections.Turn(a, b, c) == 0) continue;
                lo = Vector2.Min(lo, Vector2.Min(a, Vector2.Min(b, c)));
                hi = Vector2.Max(hi, Vector2.Max(a, Vector2.Max(b, c)));
            }
            return lo.X <= hi.X ? new(lo, hi) : null;
        }
        internal override (Vector2 Point, float? Parameter) Closest(Vector2 p, ShapePickMode mode)
        {
            if (mode.PathRadius == null && Contains(p, ShapePickMode.Coverage)) return (p, null);

            var vertices = mesh.Vertices.AsSpan();
            float radius = mode.PathRadius ?? 0;
            float best = float.PositiveInfinity;
            Vector2 nearest = default;
            foreach (var (a, b) in Boundary)
            {
                var start = vertices[a];
                var ab = vertices[b] - start;
                var q = start + ab * Math.Clamp(Vector2.Dot(p - start, ab) / ab.LengthSquared(), 0, 1);
                float d = Vector2.DistanceSquared(p, q);
                if (d <= radius * radius) return (p, null);
                if (d < best) { best = d; nearest = q; }
            }
            return (radius == 0 ? nearest : nearest + (p - nearest) * (radius / MathF.Sqrt(best)), null);
        }

        public override bool Intersects(Bounds2D area, ShapePickMode mode)
        {
            if (Bounds(mode) is not { } bounds || !bounds.Intersects(area)) return false;
            if (mode.PathRadius is { } r)
            {
                var points = mesh.Vertices.AsSpan();
                bool point = area.Min == area.Max;
                foreach (var (a, b) in Boundary)
                    if (point ? PickIntersections.SweptDisk(area.Min, points[a], points[b], r, r)
                              : PickIntersections.SweptDisk(area, points[a], points[b], r, r)) return true;
                return false;
            }
            var vertices = mesh.Vertices.AsSpan(); var indices = mesh.Indices.AsSpan();
            for (int i = 0; i < indices.Length; i += 3)
                if (PickIntersections.Triangle(area, vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]))
                    return true;
            return false;
        }
    }
}
