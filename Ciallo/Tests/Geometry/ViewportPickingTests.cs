using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Tests.Geometry;

public sealed class ViewportPickingTests
{
    [Fact]
    public void OverlapsKeepFrontOrderAcrossRegistrationsAndSupportPassingThrough()
    {
        float zoom = 1;
        var view = new ViewportPicking(() => zoom);
        var tool = new HitSource(100, "a-tool");
        var guide = new HitSource(100, "b-guide");
        var paper = new HitSource(0, "paper");
        var box = new Bounds2D(new(-20), new(20));
        using var g = view.Register(guide, HitChannel.Guides, t => t.GuideLine("guide", default, Vector2.UnitY));
        using var d = view.Register(paper, HitChannel.Document, t => { t.Box("upper", box); t.Box("lower", box); });
        IDisposable RegisterTool() => view.Register(tool, HitChannel.Controls, t => t.ScreenBox("handle", default, 4));
        var firstPlacement = RegisterTool();
        var at = HitQuery.At(Vector2.Zero);
        Assert.Equal(new object[] { "handle", "guide", "upper", "lower" }, view.Hits(at).Select(h => h.Target));
        firstPlacement.Dispose();
        Assert.Equal("guide", view.First(at)?.Target);
        using var recreated = RegisterTool();
        Assert.Equal("handle", view.First(at)?.Target);
        Assert.Equal("lower", view.First(at.From(paper), h => (string)h.Target != "upper")?.Target);
        zoom = 2;
        Assert.Null(view.First(HitQuery.At(new(3, 0), HitChannel.Controls)));
        var bounds = new Bounds2D(new(-3), new(3));
        Assert.Equal(4, view.Hits(HitQuery.Crossing(bounds, HitChannel.Pointer)).Length);
        Assert.Equal("handle", Assert.Single(view.Hits(HitQuery.Window(bounds, HitChannel.Pointer))).Target);
    }

    [Fact]
    public void SameCandidatesCanRankByFrontOrByDistanceAndReturnSnapCoordinates()
    {
        var view = new ViewportPicking(() => 2);
        var path = PickShape.Path([new(-10, 1), new(10, 1)], [2, 4]);
        using var source = view.Register(new(0, "geometry"), HitChannel.Snap, t =>
        {
            t.Point("point", new(0, 4));
            t.Shape("path", path);
            t.GuideLine("guide", new(1, 0), Vector2.UnitY);
        });
        var forgivingClick = HitQuery.At(Vector2.Zero, 8, HitChannel.Snap);
        Assert.Equal("point", view.First(forgivingClick)?.Target);
        var near = HitQuery.Near(Vector2.Zero, 8);
        var hits = view.Hits(near);
        Assert.Equal(new object[] { "path", "guide", "point" }, hits.Select(h => h.Target));
        Assert.Equal(hits[0], view.First(near));
        Assert.Equal(new Vector2(0, 1), hits[0].Position);
        Assert.Equal(2, hits[0].DistancePixels);
        Assert.Equal(3, hits[0].Parameter);
        Assert.Empty(view.Hits(HitQuery.Near(Vector2.Zero, 1.99f)));
    }

    [Fact]
    public void NearUsesActualTaperAndFillEdgesNotTheirBoundingBoxes()
    {
        var view = new ViewportPicking(() => 1);
        var taper = PickShape.Stroke([new(0, 0), new(10, 0)], [0, 6]);
        var fill = PickShape.FilledPolygon(new([new(20, 0), new(30, 0), new(20, 10)], [0, 1, 2]));
        using var placement = view.Register(new(0, "ink"), HitChannel.Document, t => { t.Shape("ink", taper); t.Shape("fill", fill); });
        // (4,3) is on the common tangent; (-.6,.8) is its outward unit normal.
        var tangent = view.First(HitQuery.Near(new(3.4f, 3.8f), 1.01f, HitChannel.Document))!.Value;
        Assert.InRange(Vector2.Distance(tangent.Position!.Value, new(4, 3)), 0, .00001f);
        var edge = view.First(HitQuery.Near(new(26, 6), 2, HitChannel.Document))!.Value;
        Assert.Equal(new Vector2(25, 5), edge.Position);
        Assert.Empty(view.Hits(HitQuery.Window(new(new(0, -2), new(10, 2)))));
    }
}
