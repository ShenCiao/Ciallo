using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Ciallo.Geometry;

public readonly record struct BoundaryStroke(long Source, ImmutableArray<Vector2> Points);

/// <summary>A query lease for one settled revision. The layer invalidates borrowed leases before any native writes.</summary>
public sealed partial class StrokeArrangement : IDisposable
{
    private readonly Store _store;
    private readonly bool _owned;
    private bool _invalid;
    private readonly Dictionary<int, Face> _faces = [];
    private Face[]? _bounded;
    private ArrangementHandle _handle
    {
        get { ObjectDisposedException.ThrowIf(_invalid, this); return _store.Handle; }
    }
    public int SourceCount { get; }
    private ImmutableArray<long> _sourceIds;
    public unsafe ImmutableArray<long> SourceIds => _sourceIds.IsDefault
        ? _sourceIds = TakeHits<long>(AllSources(_handle), Sources) : _sourceIds;

    public StrokeArrangement(ReadOnlySpan<BoundaryStroke> strokes)
    {
        _store = new();
        _owned = true;
        SourceCount = _store.Apply(strokes);
    }
    internal StrokeArrangement(Store store, int sources) => (_store, SourceCount) = (store, sources);

    internal sealed class Store : IDisposable
    {
        internal ArrangementHandle Handle { get; } = new(Create());
        // The caller owns this store exclusively for the entire batch. Empty input points remove an ID.
        internal unsafe int Apply(ReadOnlySpan<BoundaryStroke> strokes)
        {
            int count = 0;
            foreach (var stroke in strokes) count = checked(count + stroke.Points.AsSpan().Length);
            var points = new Vector2[count];
            var paths = new Path[strokes.Length];
            fixed (Vector2* p = points)
            fixed (Path* s = paths)
            {
                int offset = 0;
                for (int i = 0; i < strokes.Length; ++i)
                {
                    var samples = strokes[i].Points.AsSpan();
                    samples.CopyTo(points.AsSpan(offset));
                    paths[i] = new Path { Points = p + offset, Count = samples.Length, Source = strokes[i].Source };
                    offset += samples.Length;
                }
                return ApplyBatch(Handle,s,paths.Length);
            }
        }
        public void Dispose() => Handle.Dispose();
    }

    private Face GetFace(int id) => _faces.TryGetValue(id, out var face) ? face : _faces[id] = new(this,id);
    public sealed class Face
    {
        private readonly StrokeArrangement _map;
        private readonly int _id;
        private PolygonMesh? _mesh;
        internal Face(StrokeArrangement map, int id) => (_map, _id) = (map, id);
        public bool IsExterior => _id == 0;
        /// <summary>On the exterior face this returns the finite outlines, not an infinite fill.</summary>
        public PolygonMesh Mesh => _mesh ??= PolygonMesh.Take(FaceMesh(_map._handle, _id));
        private ImmutableArray<PolygonRegion> _regions;
        public ImmutableArray<PolygonRegion> Regions => _regions.IsDefault ? _regions = _map.ReadRegions(_id) : _regions;
    }
    public ReadOnlySpan<Face> BoundedFaces => _bounded ??= Enumerable.Range(1, IndexFaces(_handle)-1).Select(GetFace).ToArray();
    public Face Exterior => GetFace(0);
    /// <summary>Returns null on a stroke or junction. Empty space outside all strokes belongs to Exterior.</summary>
    public Face? Locate(Vector2 seed)
    {
        int id = Locate(_handle, seed.X, seed.Y);
        return id < 0 ? null : GetFace(id);
    }
    /// <summary>Distinct sources touching the path, including overlaps. A closed path queries its boundary, not its interior.</summary>
    public unsafe ImmutableArray<long> IntersectingSources(ReadOnlySpan<Vector2> path)
    {
        if (path.Length < 2) return [];
        fixed (Vector2* p = path) return TakeHits<long>(Crossings(_handle,p,path.Length), Sources);
    }
    public void Dispose()
    {
        _invalid = true;
        if (_owned) _store.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Path { internal Vector2* Points; internal int Count; internal long Source; }
    internal sealed class ArrangementHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal ArrangementHandle(nint ptr) : base(true) => SetHandle(ptr);
        protected override bool ReleaseHandle() { Free(handle); return true; }
    }
    private const string Library = "CialloGeometry";
    [LibraryImport(Library, EntryPoint = "ciallo_arr_create")]
    private static partial nint Create();
    [LibraryImport(Library, EntryPoint = "ciallo_arr_apply")]
    private static unsafe partial int ApplyBatch(ArrangementHandle map, Path* changes, int count);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_free")]
    private static partial void Free(nint map);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_index_faces")]
    private static partial int IndexFaces(ArrangementHandle map);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_locate")]
    private static partial int Locate(ArrangementHandle map, float x, float y);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_face_mesh")]
    private static partial nint FaceMesh(ArrangementHandle map, int face);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_sources")]
    private static partial nint AllSources(ArrangementHandle map);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_crossings")]
    private static unsafe partial nint Crossings(ArrangementHandle map, Vector2* path, int count);
    [LibraryImport(Library, EntryPoint = "ciallo_hits_sources")]
    private static unsafe partial long* Sources(nint hits, out int count);
    [LibraryImport(Library, EntryPoint = "ciallo_hits_free")]
    private static partial void FreeHits(nint hits);
}
