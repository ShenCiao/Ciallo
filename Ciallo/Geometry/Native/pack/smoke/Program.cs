using Ciallo.Geometry;

using var mesh = new CdtMesh2D([new(0,0), new(4,0), new(4,4), new(0,4)], [new(0,2), new(1,3)], [0,1,2,3]);
if (mesh.TriangleCount != 4 || mesh.Points.Length != 5 || mesh.Locate(new(2,2)).Kind != TriangleLocationKind.OnConstraint ||
    mesh.Locate(new(-1,0)).Kind != TriangleLocationKind.Outside || mesh.Locate(new(1,2)).Triangle is null)
    throw new InvalidOperationException("Crossing constraints or point location failed.");
for (int h = 0; h < mesh.TriangleCount * 3; ++h)
{
    int other = mesh.Opposite(h);
    if (other < 0) continue;
    if (mesh.Opposite(other) != h || !mesh.IsConstrained(h) || mesh.Vertex(h) != mesh.Vertex(CdtMesh2D.Next(other)))
        throw new InvalidOperationException("Halfedge adjacency is inconsistent.");
}
int center = mesh.Points.IndexOf(new MeshPoint(2,2));
if (center < 0 || mesh.IsFrameVertex(center) || Enumerable.Range(0,5).Count(mesh.IsFrameVertex) != 4)
    throw new InvalidOperationException("Intersection or frame vertex was lost.");

var bow = PolygonMesh.FromRing([new(0,0),new(4,4),new(0,4),new(4,0)]);
var bridgedHole = PolygonMesh.FromRing([new(0,0),new(8,0),new(8,8),new(0,8),new(0,0),
    new(2,2),new(2,6),new(6,6),new(6,2),new(2,2),new(0,0)]);
if (Area(bow) != 8 || Area(bridgedHole) != 48)
    throw new InvalidOperationException("Even-odd repair lost a self-intersection or a bridged hole.");
using var topology = new StrokeArrangement([
    new(10, [new(0,0),new(0,0),new(8,0),new(8,8)]), new(20,[new(8,8),new(0,8),new(0,0)]),
    new(30,[new(2,2),new(6,2),new(6,6),new(2,6),new(2,2)]), new(40,[new(3,3),new(4,4)])]);
if (topology.BoundedFaces.Length != 2 || topology.Locate(new(0,0)) != null || topology.Locate(new(0,4)) != null ||
    topology.Locate(new(-1,2)) != topology.Exterior || Area(topology.Locate(new(1,1))!.Mesh) != 48 ||
    Area(topology.Locate(new(3,4))!.Mesh) != 16 || Area(topology.Exterior.Mesh) != 64)
    throw new InvalidOperationException("Stroke topology lost a face, boundary, or hole.");
if (!topology.IntersectingSources([new(-1,4),new(1,4)]).SequenceEqual([20L]) ||
    !topology.IntersectingSources([new(2.5f,2.5f),new(4.5f,2.5f),new(4.5f,4.5f),new(2.5f,4.5f),new(2.5f,2.5f)]).IsEmpty)
    throw new InvalidOperationException("Crossing queries must test the boundary, not its interior.");

var annulus = topology.Locate(new(1,1))!;
var inner = topology.Locate(new(3,4))!;
if (!topology.LocateMany([new(1,1),new(-2,0),new(1,1),new(0,0),new(3,4)]).SequenceEqual([annulus,topology.Exterior,annulus,null,inner]) ||
    !topology.TraversedFaces([new(-1,4),new(7,4)]).ToHashSet().SetEquals([topology.Exterior,annulus,inner]) ||
    !topology.TraversedFaces([new(0,1),new(0,7)]).IsEmpty ||
    !topology.TraversedFaces([new(1,1),new(1,1)]).SequenceEqual([annulus]))
    throw new InvalidOperationException("Batched or path face queries lost boundaries, order, or duplicates.");

static double Area(PolygonMesh mesh)
{
    double area = 0;
    for (int i = 0; i < mesh.Indices.Length; i += 3)
    {
        var a = mesh.Vertices[mesh.Indices[i]];
        var u = mesh.Vertices[mesh.Indices[i+1]] - a;
        var v = mesh.Vertices[mesh.Indices[i+2]] - a;
        area += Math.Abs(u.X * v.Y - u.Y * v.X) / 2;
    }
    return area;
}

var outerFace = topology.Locate(new(1,1))!.Regions.Single();
if (outerFace.Outer.Length != 4 || outerFace.Holes.Single().Length != 4)
    throw new InvalidOperationException("Face contour query lost the hole's owning polygon.");
using var cross = new StrokeArrangement([new(5,[new(0,0),new(0,0),new(10,0)]),new(8,[new(6,-3),new(6,3)])]);
var hit = cross.Intersections([new(2,-2),new(2,-2),new(2,2)]).Single();
var trim = cross.TrimIntervals([new(8,-2),new(8,2)]).Single();
var ends = cross.Endpoints(5)!.Value;
if (hit.Source != 5 || hit.SourceT != 1.2f || hit.QueryT != 1.5f || hit.Position != new System.Numerics.Vector2(2,0) ||
    trim != new CurveInterval(5,1.6f,2f) || !ends.Start.IsDangling || !ends.End.IsDangling ||
    Math.Abs(ends.Start.LengthToJunction-6) > 1e-10 || Math.Abs(ends.End.LengthToJunction-4) > 1e-10)
    throw new InvalidOperationException($"Unexpected query: {hit}; trim: {trim}; endpoints: {ends}.");
if (cross.Intersections([new(1,0),new(4,0)]).Length != 2)
    throw new InvalidOperationException("A segment overlap must return both ends.");

// Warm the surviving curves' query caches, then compare each live revision against a fresh build.
// Crossings (including a T), overlaps and a disappearing face exercise removal with curve history.
using var store = new StrokeArrangement.Store();
var live = new Dictionary<long, BoundaryStroke>();
BoundaryStroke ring = new(1, [new(0,0),new(8,0),new(8,8),new(0,8),new(0,0)]);
BoundaryStroke divider = new(2, [new(4,-2),new(4,10)]);
BoundaryStroke overlap = new(3, [new(2,0),new(6,0)]);
CheckRevision(ring, divider, overlap);
CheckRevision(new BoundaryStroke(2, [new(6,0),new(6,4)]));
CheckRevision(new BoundaryStroke(3, []));
CheckRevision(new BoundaryStroke(2, [new(5,5),new(5,5)]));
CheckRevision(divider, overlap);
CheckRevision(new BoundaryStroke(1, []));
CheckRevision(new BoundaryStroke(2, []), new BoundaryStroke(3, []));
void CheckRevision(params BoundaryStroke[] changes)
{
    foreach (var stroke in changes)
        if (stroke.Points.Distinct().Take(2).Count() == 2) live[stroke.Source] = stroke; else live.Remove(stroke.Source);
    using var edited = new StrokeArrangement(store, store.Apply(changes));
    using var fresh = new StrokeArrangement(live.Values.ToArray());
    System.Numerics.Vector2[] sweep = [new(-1,-1),new(9,1),new(-1,6),new(9,8)];
    if (edited.SourceCount != live.Count || !edited.SourceIds.SequenceEqual(live.Keys.Order()) ||
        edited.BoundedFaces.Length != fresh.BoundedFaces.Length ||
        !edited.TrimIntervals(sweep).SequenceEqual(fresh.TrimIntervals(sweep)) ||
        !edited.Intersections(sweep).ToHashSet().SetEquals(fresh.Intersections(sweep)) ||
        !edited.IntersectingSources(sweep).SequenceEqual(fresh.IntersectingSources(sweep)) ||
        live.Keys.Any(id => edited.Endpoints(id) != fresh.Endpoints(id)))
        throw new InvalidOperationException("Incremental queries diverged from a fresh arrangement.");
    foreach (System.Numerics.Vector2 probe in new System.Numerics.Vector2[] { new(1,1), new(5,1), new(6,0), new(-1,-1) })
    {
        var a = edited.Locate(probe); var b = fresh.Locate(probe);
        if (a?.IsExterior != b?.IsExterior || (a != null && Area(a.Mesh) != Area(b!.Mesh)))
            throw new InvalidOperationException($"Incremental face mismatch at {probe}.");
    }
}
