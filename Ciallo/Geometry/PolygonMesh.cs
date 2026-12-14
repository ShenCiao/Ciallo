using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Ciallo.Geometry;

public readonly partial record struct PolygonMesh(ImmutableArray<Vector2> Vertices, ImmutableArray<int> Indices)
{
    public static readonly PolygonMesh Empty = new([], []);

    // A shared triangle edge is inside the fill, not on its outline.
    internal (int A, int B)[] BoundaryEdges()
    {
        var vertices = Vertices.AsSpan();
        var indices = Indices.AsSpan();
        HashSet<(int, int)> edges = [];
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            if (PickIntersections.Turn(vertices[a], vertices[b], vertices[c]) == 0) continue;
            Toggle(a, b); Toggle(b, c); Toggle(c, a);
        }
        return [.. edges];

        void Toggle(int a, int b)
        {
            var edge = a < b ? (a, b) : (b, a);
            if (!edges.Add(edge)) edges.Remove(edge);
        }
    }

    /// <summary>Closes the ring and fills it by parity, including self-intersections and retraced hole bridges.</summary>
    public static PolygonMesh FromRing(ReadOnlySpan<Vector2> ring)
    {
        if (ring.Length < 3) return Empty;
        var edges = new ConstraintEdge[ring.Length];
        int count = 0;
        for (int i = 0, previous = ring.Length - 1; i < ring.Length; previous = i++)
            if (ring[previous] != ring[i]) edges[count++] = new(previous, i);
        if (count < 3) return Empty;

        using var mesh = new CdtMesh2D(ring, edges.AsSpan(0, count));
        var vertices = ImmutableArray.CreateBuilder<Vector2>(mesh.Points.Length);
        foreach (var p in mesh.Points) vertices.Add(new((float)p.X, (float)p.Y));
        var indices = ImmutableArray.CreateBuilder<int>();
        var visited = new bool[mesh.TriangleCount];
        var region = new List<int>();
        for (int first = 0; first < mesh.TriangleCount; first++)
        {
            if (visited[first]) continue;
            region.Clear();
            region.Add(first);
            visited[first] = true;
            bool exterior = false;
            for (int i = 0; i < region.Count; i++)
            {
                int start = 3 * region[i];
                for (int h = start; h < start + 3; h++)
                {
                    if (mesh.IsConstrained(h)) continue;
                    int opposite = mesh.Opposite(h);
                    if (opposite < 0) { exterior = true; continue; }
                    int next = opposite / 3;
                    if (visited[next]) continue;
                    visited[next] = true;
                    region.Add(next);
                }
            }
            if (exterior || !IsFilled(mesh, region, ring)) continue;
            foreach (int triangle in region)
            {
                int h = 3 * triangle;
                int a = mesh.Vertex(h), b = mesh.Vertex(h + 1), c = mesh.Vertex(h + 2);
                // Exact CDT faces are CCW. Subpixel slivers can collapse or fold on conversion to float.
                if (PickIntersections.Turn(vertices[a], vertices[b], vertices[c]) <= 0) continue;
                indices.Add(a); indices.Add(b); indices.Add(c);
            }
        }
        return indices.Count == 0 ? Empty : new(vertices.MoveToImmutable(), indices.DrainToImmutable());
    }

    // Every triangle connected across unconstrained edges has the same parity. Test the
    // largest triangle's centroid against the original ring: a retraced edge counts twice,
    // even though the CDT represents it as a single constraint.
    private static bool IsFilled(CdtMesh2D mesh, List<int> region, ReadOnlySpan<Vector2> ring)
    {
        double largest = 0, x = 0, y = 0;
        foreach (int triangle in region)
        {
            int h = 3 * triangle;
            var a = mesh.Points[mesh.Vertex(h)];
            var b = mesh.Points[mesh.Vertex(h + 1)];
            var c = mesh.Points[mesh.Vertex(h + 2)];
            double area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            if (area <= largest) continue;
            largest = area;
            x = (a.X + b.X + c.X) / 3;
            y = (a.Y + b.Y + c.Y) / 3;
        }

        bool inside = false;
        var previous = ring[^1];
        foreach (var p in ring)
        {
            if ((p.Y > y) != (previous.Y > y) &&
                x < p.X + (y - p.Y) * ((double)previous.X - p.X) / ((double)previous.Y - p.Y))
                inside = !inside;
            previous = p;
        }
        return inside;
    }

    internal static PolygonMesh FromRings(ImmutableArray<Vector2>[] rings)
    {
        if (rings.Length == 0) return Empty;
        if (rings.Length == 1) return FromRing(rings[0].AsSpan());
        var vertices = ImmutableArray.CreateBuilder<Vector2>(); var indices = ImmutableArray.CreateBuilder<int>();
        foreach (var ring in rings)
        {
            var mesh = FromRing(ring.AsSpan()); int offset = vertices.Count;
            vertices.AddRange(mesh.Vertices); foreach (int i in mesh.Indices) indices.Add(offset + i);
        }
        return new(vertices.DrainToImmutable(), indices.DrainToImmutable());
    }

    internal static unsafe PolygonMesh Take(nint ownedMesh)
    {
        try
        {
            Read(ownedMesh, out var t);
            return new(ImmutableArray.Create(new ReadOnlySpan<Vector2>(t.Vertices, t.VertexCount)),
                ImmutableArray.Create(new ReadOnlySpan<int>(t.Indices, t.IndexCount)));
        }
        finally { Free(ownedMesh); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Triangles { internal Vector2* Vertices; internal int* Indices; internal int VertexCount, IndexCount; }
    [LibraryImport("CialloGeometry", EntryPoint = "ciallo_mesh_read")]
    private static partial void Read(nint mesh, out Triangles triangles);
    [LibraryImport("CialloGeometry", EntryPoint = "ciallo_mesh_free")]
    private static partial void Free(nint mesh);
}
