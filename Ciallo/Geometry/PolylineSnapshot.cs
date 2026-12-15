using System.Collections.Immutable;
using System.Numerics;

namespace Ciallo.Geometry;

// Immutable document samples, including the radii already produced by the brush.
internal readonly record struct PolylineSnapshot(
    ImmutableArray<Vector2> Positions, ImmutableArray<float> Radii,
    ImmutableArray<float> Pressures, ImmutableArray<Vector2> Tilts)
{
    internal PolylineSnapshot Simplify(float tolerance)
    {
        var points = Positions.SimplifyRdp(tolerance, out var keep,
            radii: Radii.IsEmpty ? null : Radii, pressures: Pressures.IsEmpty ? null : Pressures);
        if (keep.Count == Positions.Length) return this;
        return new([.. points], Keep(Radii), Keep(Pressures), Keep(Tilts));

        ImmutableArray<T> Keep<T>(ImmutableArray<T> samples) =>
            samples.IsEmpty ? [] : [.. keep.Select(i => samples[i])];
    }
}
