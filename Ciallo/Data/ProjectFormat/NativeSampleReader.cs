using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using DuckDB.NET.Data;
using DuckDB.NET.Native;
using static DuckDB.NET.Native.NativeMethods;

namespace Ciallo.Data;

/// <summary>Reads the four pen-sample arrays without materializing a dictionary for every point.</summary>
internal static unsafe class NativeSampleReader
{
    private static readonly string[] Fields =
        [nameof(SampledPolyline.Positions), nameof(SampledPolyline.Radii), nameof(SampledPolyline.Pressures), nameof(SampledPolyline.Tilts)];

    public static bool TryRead(DuckDBConnection connection, string sql, string[] fields, ProjectReadContext context)
    {
        // The projection follows the component descriptor, not the physical table column order.
        if (!fields.AsSpan().SequenceEqual(Fields)) return false;
        var status = Query.DuckDBQuery(connection.NativeConnection, sql, out var result);
        try
        {
            if (!status.IsSuccess()) throw new InvalidDataException(Query.DuckDBResultError(ref result));
            using var idType = Query.DuckDBColumnLogicalType(ref result, 0);
            if (LogicalType.DuckDBGetTypeId(idType) != DuckDBType.Integer) return false;
            for (int i = 0; i < Fields.Length; i++)
            {
                using var type = Query.DuckDBColumnLogicalType(ref result, i + 1);
                if (!MatchesList(type, points: i is 0 or 3)) return false;
            }
            while (true)
            {
                using var chunk = Query.DuckDBFetchChunk(result);
                if (chunk.IsInvalid) break;
                ReadChunk(chunk, context);
            }
            return true;
        }
        finally { Query.DuckDBDestroyResult(ref result); }
    }

    private static bool MatchesList(DuckDBLogicalType type, bool points)
    {
        if (LogicalType.DuckDBGetTypeId(type) != DuckDBType.List) return false;
        using var child = LogicalType.DuckDBListTypeChildType(type);
        if (!points) return LogicalType.DuckDBGetTypeId(child) == DuckDBType.Float;
        if (LogicalType.DuckDBGetTypeId(child) != DuckDBType.Struct || LogicalType.DuckDBStructTypeChildCount(child) != 2) return false;
        for (int i = 0; i < 2; i++)
        {
            using var leaf = LogicalType.DuckDBStructTypeChildType(child, i);
            if (LogicalType.DuckDBGetTypeId(leaf) != DuckDBType.Float ||
                LogicalType.DuckDBStructTypeChildName(child, i) != (i == 0 ? "x" : "y")) return false;
        }
        return true;
    }

    private static void ReadChunk(DuckDBDataChunk chunk, ProjectReadContext context)
    {
        var ids = new Column<int>(DataChunks.DuckDBDataChunkGetVector(chunk, 0));
        var positions = new PointList(DataChunks.DuckDBDataChunkGetVector(chunk, 1));
        var radii = new FloatList(DataChunks.DuckDBDataChunkGetVector(chunk, 2));
        var pressures = new FloatList(DataChunks.DuckDBDataChunkGetVector(chunk, 3));
        var tilts = new PointList(DataChunks.DuckDBDataChunkGetVector(chunk, 4));
        var count = DataChunks.DuckDBDataChunkGetSize(chunk);
        for (ulong row = 0; row < count; row++)
        {
            var entity = context.Resolve(ids.At(row));
            if (entity.Has<SampledPolyline>()) throw new InvalidDataException("Duplicate SampledPolyline component.");
            var samples = new SampledPolyline();
            entity.Add(samples);
            samples.Positions.Value = positions.Read(row);
            samples.Radii.Value = radii.Read(row);
            samples.Pressures.Value = pressures.Read(row);
            samples.Tilts.Value = tilts.Read(row);
        }
    }

    private readonly struct Validity(nint vector)
    {
        private readonly ulong* _mask = Vectors.DuckDBVectorGetValidity(vector);
        public void Require(ulong i)
        {
            if (_mask != null && (_mask[i >> 6] & (1UL << (int)(i & 63))) == 0)
                throw new InvalidDataException("Required SampledPolyline value is null.");
        }
    }

    private readonly struct Column<T>(nint vector) where T : unmanaged
    {
        private readonly T* _data = (T*)Vectors.DuckDBVectorGetData(vector);
        private readonly Validity _validity = new(vector);
        public T At(ulong i) { _validity.Require(i); return _data[i]; }
    }

    private readonly struct FloatList(nint vector)
    {
        private readonly Column<DuckDBListEntry> _entries = new(vector);
        private readonly Column<float> _values = new(Vectors.DuckDBListVectorGetChild(vector));
        public ImmutableArray<float> Read(ulong row)
        {
            var entry = _entries.At(row);
            var values = new float[checked((int)entry.Length)];
            for (int i = 0; i < values.Length; i++) values[i] = _values.At(entry.Offset + (ulong)i);
            return ImmutableCollectionsMarshal.AsImmutableArray(values);
        }
    }

    private readonly struct PointList
    {
        private readonly Column<DuckDBListEntry> _entries;
        private readonly Validity _points;
        private readonly Column<float> _x, _y;
        public PointList(nint vector)
        {
            _entries = new(vector);
            var child = Vectors.DuckDBListVectorGetChild(vector);
            _points = new(child);
            _x = new(Vectors.DuckDBStructVectorGetChild(child, 0));
            _y = new(Vectors.DuckDBStructVectorGetChild(child, 1));
        }
        public ImmutableArray<Vector2> Read(ulong row)
        {
            var entry = _entries.At(row);
            var points = new Vector2[checked((int)entry.Length)];
            for (int i = 0; i < points.Length; i++)
            {
                ulong index = entry.Offset + (ulong)i;
                _points.Require(index);
                points[i] = new(_x.At(index), _y.At(index));
            }
            return ImmutableCollectionsMarshal.AsImmutableArray(points);
        }
    }
}
