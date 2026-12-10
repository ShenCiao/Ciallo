using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Ciallo.Geometry;

public readonly record struct PolygonRegion(ImmutableArray<Vector2> Outer, ImmutableArray<ImmutableArray<Vector2>> Holes);
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CurveIntersection(long Source, float QueryT, float SourceT, Vector2 Position);
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CurveInterval(long Source, float FromT, float ToT);
public readonly record struct CurveEndpoint(bool IsDangling, double LengthToJunction);
public readonly record struct CurveEndpoints(CurveEndpoint Start, CurveEndpoint End);

public sealed partial class StrokeArrangement
{
    /// <summary>One result per input in the same order, including duplicates. Null on edges or vertices.</summary>
    public unsafe ImmutableArray<Face?> LocateMany(ReadOnlySpan<Vector2> seeds)
    {
        if (seeds.IsEmpty) return [];
        var ids = new int[seeds.Length];
        fixed (Vector2* p = seeds) fixed (int* result = ids) LocateMany(_handle, p, ids.Length, result);
        return ids.Select(id => id < 0 ? null : GetFace(id)).ToImmutableArray();
    }

    /// <summary>Distinct face interiors visited by the path, including the exterior. Following an edge does not enter either neighbour.</summary>
    public unsafe ImmutableArray<Face> TraversedFaces(ReadOnlySpan<Vector2> path)
    {
        if (path.IsEmpty) return [];
        fixed (Vector2* p = path) return TakeHits<int>(PathFaces(_handle, p, path.Length), ReadFaceIds).Select(GetFace).ToImmutableArray();
    }

    [LibraryImport(Library, EntryPoint = "ciallo_arr_locate_many")]
    private static unsafe partial void LocateMany(ArrangementHandle map, Vector2* seeds, int count, int* ids);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_path_faces")]
    private static unsafe partial nint PathFaces(ArrangementHandle map, Vector2* path, int count);
    [LibraryImport(Library, EntryPoint = "ciallo_hits_faces")]
    private static unsafe partial int* ReadFaceIds(nint hits, out int count);

    /// <summary>Parameters use the original sample index plus in-segment fraction. Overlapping segments report their endpoints.</summary>
    public unsafe ImmutableArray<CurveIntersection> Intersections(ReadOnlySpan<Vector2> path)
    {
        if (path.Length < 2) return [];
        fixed (Vector2* p = path) return TakeHits<CurveIntersection>(Intersections(_handle,p,path.Length), ReadIntersections);
    }
    /// <summary>Whole intervals between trim stops touched by the gesture; the same interval is only returned once.</summary>
    public unsafe ImmutableArray<CurveInterval> TrimIntervals(ReadOnlySpan<Vector2> path)
    {
        if (path.Length < 2) return [];
        fixed (Vector2* p = path) return TakeHits<CurveInterval>(Intervals(_handle,p,path.Length), ReadIntervals);
    }
    /// <summary>A stroke with no nonzero segment has no endpoints in the arrangement.</summary>
    public CurveEndpoints? Endpoints(long source) => GetEndpoints(_handle,source,out var e) == 0 ? null :
        new(new(e.StartDangling != 0,e.StartLength),new(e.EndDangling != 0,e.EndLength));

    private unsafe delegate T* ReadHits<T>(nint hits, out int count) where T : unmanaged;
    private static unsafe ImmutableArray<T> TakeHits<T>(nint hits, ReadHits<T> read) where T : unmanaged
    {
        try
        {
            T* values = read(hits, out int count);
            return ImmutableArray.Create(new ReadOnlySpan<T>(values, count));
        }
        finally { FreeHits(hits); }
    }
    private unsafe ImmutableArray<PolygonRegion> ReadRegions(int face)
    {
        nint contours = Contours(_handle,face);
        try
        {
            ReadContours(contours,out var c);
            var regions = ImmutableArray.CreateBuilder<PolygonRegion>(c.PolygonCount);
            for (int i = 0; i < c.PolygonCount; ++i)
            {
                int ringCount = c.PolygonSizes[i];
                var outer = NextRing(ref c);
                var holes = ImmutableArray.CreateBuilder<ImmutableArray<Vector2>>(ringCount-1);
                for (int j = 1; j < ringCount; ++j) holes.Add(NextRing(ref c));
                regions.Add(new(outer,holes.MoveToImmutable()));
            }
            return regions.MoveToImmutable();
        }
        finally { FreeContours(contours); }

        static ImmutableArray<Vector2> NextRing(ref ContourView c)
        {
            int length = *c.RingSizes++;
            var ring = ImmutableArray.Create(new ReadOnlySpan<Vector2>(c.Points,length));
            c.Points += length;
            return ring;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ContourView { internal Vector2* Points; internal int* RingSizes, PolygonSizes; internal int PolygonCount; }
    [StructLayout(LayoutKind.Sequential)]
    private struct EndpointInfo { internal double StartLength, EndLength; internal int StartDangling, EndDangling; }
    [LibraryImport(Library, EntryPoint = "ciallo_arr_endpoints")]
    private static partial int GetEndpoints(ArrangementHandle map, long source, out EndpointInfo info);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_intersections")]
    private static unsafe partial nint Intersections(ArrangementHandle map, Vector2* path, int count);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_intervals")]
    private static unsafe partial nint Intervals(ArrangementHandle map, Vector2* path, int count);
    [LibraryImport(Library, EntryPoint = "ciallo_hits_intersections")]
    private static unsafe partial CurveIntersection* ReadIntersections(nint hits, out int count);
    [LibraryImport(Library, EntryPoint = "ciallo_hits_intervals")]
    private static unsafe partial CurveInterval* ReadIntervals(nint hits, out int count);
    [LibraryImport(Library, EntryPoint = "ciallo_arr_contours")]
    private static partial nint Contours(ArrangementHandle map, int face);
    [LibraryImport(Library, EntryPoint = "ciallo_contours_read")]
    private static partial void ReadContours(nint contours, out ContourView view);
    [LibraryImport(Library, EntryPoint = "ciallo_contours_free")]
    private static partial void FreeContours(nint contours);
}
