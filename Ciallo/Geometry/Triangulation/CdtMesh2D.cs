using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ciallo.Geometry;

[StructLayout(LayoutKind.Sequential)]
public readonly record struct ConstraintEdge(int From, int To);

[StructLayout(LayoutKind.Sequential)]
public readonly record struct MeshPoint(double X, double Y);

public enum TriangleLocationKind { Outside, OnConstraint, InTriangle }

public readonly struct TriangleLocation
{
    private readonly int _index;
    internal TriangleLocation(int index) => _index = index;
    public TriangleLocationKind Kind => _index switch
    {
        -1 => TriangleLocationKind.Outside,
        -2 => TriangleLocationKind.OnConstraint,
        _ => TriangleLocationKind.InTriangle
    };
    public int? Triangle => _index >= 0 ? _index : null;
}

/// <summary>An immutable constrained triangulation. Input edge and frame indices address the input points;
/// mesh indices address the deduplicated vertices, including intersections introduced by CGAL.</summary>
public sealed partial class CdtMesh2D : IDisposable
{
    private readonly MeshHandle _mesh;
    private readonly MeshPoint[] _points;
    private readonly int[] _vertices, _opposites;
    private readonly byte[] _constrained, _frame;
    public int TriangleCount => _vertices.Length / 3;
    public ReadOnlySpan<MeshPoint> Points => _points;
    public int Vertex(int halfedge) => _vertices[halfedge];
    public int Opposite(int halfedge) => _opposites[halfedge]; // -1 at the hull
    public bool IsConstrained(int halfedge) => _constrained[halfedge] != 0;
    public bool IsFrameVertex(int vertex) => _frame[vertex] != 0;
    public static int Next(int halfedge) => halfedge % 3 == 2 ? halfedge - 2 : halfedge + 1;

    public unsafe CdtMesh2D(ReadOnlySpan<Vector2> points, ReadOnlySpan<ConstraintEdge> edges,
        ReadOnlySpan<int> frameVertices = default)
    {
        fixed (Vector2* p = points)
        fixed (ConstraintEdge* e = edges)
        fixed (int* f = frameVertices)
            _mesh = new(Build(p, points.Length, e, edges.Length, f, frameVertices.Length));
        GetGraph(_mesh, out var g);
        _points = new ReadOnlySpan<MeshPoint>(g.XY, g.VertexCount).ToArray();
        _vertices = new ReadOnlySpan<int>(g.Vertices, g.HalfedgeCount).ToArray();
        _opposites = new ReadOnlySpan<int>(g.Opposites, g.HalfedgeCount).ToArray();
        _constrained = new ReadOnlySpan<byte>(g.Constrained, g.HalfedgeCount).ToArray();
        _frame = new ReadOnlySpan<byte>(g.Frame, g.VertexCount).ToArray();
        GC.KeepAlive(_mesh);
    }

    public TriangleLocation Locate(Vector2 point) => new(Locate(_mesh, point.X, point.Y));
    public void Dispose() => _mesh.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Graph
    {
        internal double* XY;
        internal int* Vertices, Opposites;
        internal byte* Constrained, Frame;
        internal int VertexCount, HalfedgeCount;
    }
    private sealed class MeshHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal MeshHandle(nint ptr) : base(true) => SetHandle(ptr);
        protected override bool ReleaseHandle() { Free(handle); return true; }
    }
    private const string Library = "CialloGeometry";
    [LibraryImport(Library, EntryPoint = "ciallo_cdt_build")]
    private static unsafe partial nint Build(Vector2* points, int pointCount, ConstraintEdge* edges,
        int edgeCount, int* frame, int frameCount);
    [LibraryImport(Library, EntryPoint = "ciallo_cdt_graph")]
    private static partial void GetGraph(MeshHandle mesh, out Graph graph);
    [LibraryImport(Library, EntryPoint = "ciallo_cdt_locate")]
    private static partial int Locate(MeshHandle mesh, float x, float y);
    [LibraryImport(Library, EntryPoint = "ciallo_cdt_free")]
    private static partial void Free(nint mesh);
}
