using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Ciallo.Geometry;

public readonly partial record struct PolygonMesh(ImmutableArray<Vector2> Vertices, ImmutableArray<int> Indices)
{
    public static readonly PolygonMesh Empty = new([], []);

    // A shared triangle edge is inside the repaired fill, not on its outline.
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

    /// <summary>Closes the ring and applies even-odd repair, including self-intersections and retraced hole bridges.</summary>
    public static unsafe PolygonMesh FromRing(ReadOnlySpan<Vector2> ring)
    {
        if (ring.Length < 3) return Empty;
        fixed (Vector2* p = ring) return Take(Fill(p, ring.Length));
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
    [LibraryImport("CialloGeometry", EntryPoint = "ciallo_polygon_fill")]
    private static unsafe partial nint Fill(Vector2* ring, int count);
    [LibraryImport("CialloGeometry", EntryPoint = "ciallo_mesh_read")]
    private static partial void Read(nint mesh, out Triangles triangles);
    [LibraryImport("CialloGeometry", EntryPoint = "ciallo_mesh_free")]
    private static partial void Free(nint mesh);
}
