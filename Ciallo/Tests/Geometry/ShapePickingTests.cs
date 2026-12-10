using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Tests.Geometry;

public sealed class ShapePickingTests
{
    [Fact]
    public void SweptCoverageIncludesCommonTangentAndRoundCaps()
    {
        var taper = PickShape.Stroke([new(0, 0), new(10, 0)], [0, 6]);
        var mode = ShapePickMode.Coverage;
        Assert.True(taper.Contains(new(4, 3), mode)); // Not inside either endpoint disk or the radius at the perpendicular foot.
        Assert.False(taper.Contains(new(4, 3.01f), mode));
        Assert.True(taper.Intersects(new(new(3, 3), new(4, 4)), mode));
        Assert.False(taper.Intersects(new(new(3, 3.01f), new(4, 4)), mode));
        Assert.True(taper.Contains(new(16, 0), mode));
        Assert.False(taper.Contains(new(16, 1), mode));

        var nested = PickShape.Stroke([new(1, 0), new(1, 0), new(2, 0)], [0, 5, 1]);
        Assert.True(nested.Contains(new(1, -5), mode));
        Assert.False(nested.Contains(new(1, -5.01f), mode));
        var dot = PickShape.Stroke([new(2, 3)], [5]);
        Assert.True(dot.Intersects(new(new(5, 7), new(10, 10)), mode));
        Assert.False(dot.Contains(new(5, 7), ShapePickMode.Path(4, 1)));
    }

    [Fact]
    public void PolygonPathPicksOuterAndHoleEdgesButNotTheRetracedBridge()
    {
        var ring = PickShape.FilledPolygon(PolygonMesh.FromRing([
            new(-50,-50), new(50,-50), new(50,20), new(20,20), new(20,-20), new(-20,-20),
            new(-20,20), new(20,20), new(50,20), new(50,50), new(-50,50)]));
        var ink = ShapePickMode.Coverage;
        var path = ShapePickMode.Path(4, 2); // two document units on either side
        Assert.True(ring.Contains(new(35, 20), ink));
        Assert.False(ring.Contains(new(18, 0), ink));
        Assert.False(ring.Contains(new(52, 0), ink));
        Assert.False(ring.Intersects(new(new(34, 19), new(36, 21)), path));
        Assert.True(ring.Contains(new(18, 0), path));
        Assert.True(ring.Intersects(new(new(52, -1), new(58, 1)), path));
        Assert.False(ring.Contains(new(52, 52), path)); // rounded corner, not an inflated box

        var viewport = new ViewportPicking(() => 2);
        using var placement = viewport.Register(ShapePicker.Content, HitChannel.Document, t => t.Shape("ring", ring, path));
        Assert.Null(viewport.First(HitQuery.Window(new(new(-50), new(50)))));
        Assert.NotNull(viewport.First(HitQuery.Window(new(new(-52), new(52)))));
        var near = viewport.First(HitQuery.Near(new(1, 0), 34, HitChannel.Document));
        Assert.Equal(new Vector2(18, 0), near?.Position);
        Assert.Equal(34f, near?.DistancePixels);
    }
}
