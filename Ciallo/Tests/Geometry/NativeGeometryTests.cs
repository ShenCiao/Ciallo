using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Tests;

// Exercise the application's actual managed/native boundary, not separately compiled copies.
public sealed class NativeGeometryTests
{
    [Fact]
    public void CrossingConstraintsCreateANonFrameVertex()
    {
        using var mesh = new CdtMesh2D([new(0,0), new(4,0), new(4,4), new(0,4)], [new(0,2), new(1,3)], [0,1,2,3]);
        Assert.Equal(4, mesh.TriangleCount);
        int center = mesh.Points.IndexOf(new MeshPoint(2, 2));
        Assert.InRange(center, 0, mesh.Points.Length - 1);
        Assert.False(mesh.IsFrameVertex(center));
        Assert.Equal(TriangleLocationKind.OnConstraint, mesh.Locate(new(2,2)).Kind);
    }

    [Fact]
    public void EvenOddRepairPreservesSelfCrossingsAndBridgedHoles()
    {
        Assert.Equal(8, Area(PolygonMesh.FromRing([new(0,0),new(4,4),new(0,4),new(4,0)])));
        Assert.Equal(48, Area(PolygonMesh.FromRing([new(0,0),new(8,0),new(8,8),new(0,8),new(0,0),
            new(2,2),new(2,6),new(6,6),new(6,2),new(2,2),new(0,0)])));
    }

    [Fact]
    public void FillAndTrimQueriesDistinguishBoundariesFromFaces()
    {
        using var map = new StrokeArrangement([
            new(10,[new(0,0),new(0,0),new(8,0),new(8,8)]), new(20,[new(8,8),new(0,8),new(0,0)]),
            new(30,[new(2,2),new(6,2),new(6,6),new(2,6),new(2,2)])]);
        var ring = map.Locate(new(1,1))!;
        var hole = map.Locate(new(3,4))!;
        Assert.Equal(48, Area(ring.Mesh));
        Assert.Equal(16, Area(hole.Mesh));
        Assert.Single(Assert.Single(ring.Regions).Holes);
        Assert.Equal([ring, map.Exterior, ring, null, hole], map.LocateMany([new(1,1),new(-2,0),new(1,1),new(0,0),new(3,4)]).ToArray());
        Assert.True(map.TraversedFaces([new(-1,4),new(7,4)]).ToHashSet().SetEquals([map.Exterior, ring, hole]));
        Assert.Empty(map.TraversedFaces([new(0,1),new(0,7)]));

        using var cross = new StrokeArrangement([new(5,[new(0,0),new(0,0),new(10,0)]),new(8,[new(6,-3),new(6,3)])]);
        var hit = Assert.Single(cross.Intersections([new(2,-2),new(2,-2),new(2,2)]));
        Assert.Equal((5L, 1.2f, 1.5f, new Vector2(2,0)), (hit.Source, hit.SourceT, hit.QueryT, hit.Position));
        Assert.Equal(new CurveInterval(5, 1.6f, 2), Assert.Single(cross.TrimIntervals([new(8,-2),new(8,2)])));
        Assert.Equal(2, cross.Intersections([new(1,0),new(4,0)]).Length);
    }

    [Fact]
    public void EditingAndRemovingCurvesAgreesWithRebuildingTheArrangement()
    {
        using var store = new StrokeArrangement.Store();
        Dictionary<long, BoundaryStroke> live = [];
        BoundaryStroke ring = new(1, [new(0,0),new(8,0),new(8,8),new(0,8),new(0,0)]);
        BoundaryStroke divider = new(2, [new(4,-2),new(4,10)]);
        BoundaryStroke overlap = new(3, [new(2,0),new(6,0)]);
        Check(ring, divider, overlap);
        Check(new BoundaryStroke(2, [new(6,0),new(6,4)]));
        Check(new BoundaryStroke(3, []));
        Check(new BoundaryStroke(2, [new(5,5),new(5,5)]));
        Check(divider, overlap);
        Check(new BoundaryStroke(1, []));
        Check(new BoundaryStroke(2, []), new BoundaryStroke(3, []));

        void Check(params BoundaryStroke[] changes)
        {
            foreach (var stroke in changes)
                if (stroke.Points.Distinct().Skip(1).Any()) live[stroke.Source] = stroke; else live.Remove(stroke.Source);
            using var edited = new StrokeArrangement(store, store.Apply(changes));
            using var fresh = new StrokeArrangement(live.Values.ToArray());
            Vector2[] sweep = [new(-1,-1),new(9,1),new(-1,6),new(9,8)];
            Assert.Equal(live.Keys.Order(), edited.SourceIds);
            Assert.Equal(fresh.BoundedFaces.Length, edited.BoundedFaces.Length);
            Assert.Equal(fresh.TrimIntervals(sweep).ToArray(), edited.TrimIntervals(sweep).ToArray());
            Assert.True(edited.Intersections(sweep).ToHashSet().SetEquals(fresh.Intersections(sweep)));
            Assert.Equal(fresh.IntersectingSources(sweep).ToArray(), edited.IntersectingSources(sweep).ToArray());
            foreach (var id in live.Keys) Assert.Equal(fresh.Endpoints(id), edited.Endpoints(id));
            foreach (var probe in new Vector2[] { new(1,1), new(5,1), new(6,0), new(-1,-1) })
            {
                var a = fresh.Locate(probe); var b = edited.Locate(probe);
                Assert.Equal(a?.IsExterior, b?.IsExterior);
                if (a != null) Assert.Equal(Area(a.Mesh), Area(b!.Mesh));
            }
        }
    }

    private static double Area(PolygonMesh mesh)
    {
        double sum = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var u = mesh.Vertices[mesh.Indices[i+1]] - a; var v = mesh.Vertices[mesh.Indices[i+2]] - a;
            sum += Math.Abs(u.X * v.Y - u.Y * v.X) / 2;
        }
        return sum;
    }
}
