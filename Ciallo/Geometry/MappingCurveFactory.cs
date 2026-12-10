using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Geometry;

public static class MappingCurveFactory
{
    public static ImmutableArray<Vector2> Linear() => [new(0, 0), new(1, 1)];
    public static ImmutableArray<Vector2> Soft() => [new(0, 0), new(0.5f, 0.75f), new(1, 1)];
    public static ImmutableArray<Vector2> Firm() => [new(0, 0), new(0.5f, 0.25f), new(1, 1)];
    public static ImmutableArray<Vector2> EaseInOut() =>
        [new(0, 0), new(0.25f, 0.1f), new(0.75f, 0.9f), new(1, 1)];
}
