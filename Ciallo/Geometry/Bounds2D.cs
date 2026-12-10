using System.Numerics;

namespace Ciallo.Geometry;

/// <summary>Axis-aligned document bounds, including both extrema. Min must not exceed Max.</summary>
public readonly record struct Bounds2D(Vector2 Min, Vector2 Max)
{
    public static Bounds2D Centered(Vector2 size) => new(-size / 2, size / 2);
    public Vector2 Center => Min + Size / 2;
    public Vector2 Size => Max - Min;
    internal Bounds2D Expanded(float radius) => new(Min - new Vector2(radius), Max + new Vector2(radius));
    public bool Contains(Vector2 point) => Min.X <= point.X && point.X <= Max.X && Min.Y <= point.Y && point.Y <= Max.Y;
    public bool Intersects(Bounds2D other) => Min.X <= other.Max.X && Max.X >= other.Min.X && Min.Y <= other.Max.Y && Max.Y >= other.Min.Y;
}
