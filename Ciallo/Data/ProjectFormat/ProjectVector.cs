using System.Buffers.Binary;
using System.Text;
using DuckDB.NET.Native;
using static DuckDB.NET.Native.NativeMethods;

namespace Ciallo.Data;

// A vector and its child buffers are borrowed only for the current chunk callback.
// Check the file's logical type before interpreting any data or following child pointers.
internal sealed unsafe class ProjectVector(nint vector)
{
    private readonly ulong* _validity = Vectors.DuckDBVectorGetValidity(vector);
    private readonly void* _data = Vectors.DuckDBVectorGetData(vector);
    private readonly DuckDBType _type = TypeOf(vector);

    private static DuckDBType TypeOf(nint vector)
    {
        using var type = Vectors.DuckDBVectorGetColumnType(vector);
        return LogicalType.DuckDBGetTypeId(type);
    }

    public bool IsNull(ulong row) => _validity != null && (_validity[row >> 6] & (1UL << (int)(row & 63))) == 0;

    public void Require(ulong row)
    {
        if (IsNull(row)) throw new InvalidDataException("Required project value is null.");
    }

    private void Expect(DuckDBType type)
    {
        if (_type != type) throw new InvalidDataException($"Expected {type}, found {_type}.");
    }

    private ref readonly T At<T>(DuckDBType type, ulong row) where T : unmanaged
    {
        Expect(type);
        Require(row);
        return ref ((T*)_data)[row];
    }

    public int Int32(ulong row) => At<int>(DuckDBType.Integer, row);
    public bool Boolean(ulong row) => At<bool>(DuckDBType.Boolean, row);
    public float Float(ulong row) => ProjectCodecs.Finite(At<float>(DuckDBType.Float, row));
    public string String(ulong row) => Encoding.UTF8.GetString(Bytes(DuckDBType.Varchar, row));
    public byte[] Blob(ulong row) => Bytes(DuckDBType.Blob, row).ToArray();

    private ReadOnlySpan<byte> Bytes(DuckDBType type, ulong row)
    {
        // Short strings live inside the vector entry itself, not behind a heap pointer.
        ref readonly var value = ref At<DuckDBString>(type, row);
        return new ReadOnlySpan<byte>(value.Data, value.Length);
    }

    public Guid Guid(ulong row)
    {
        var id = At<DuckDBHugeInt>(DuckDBType.Uuid, row);
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteInt64BigEndian(bytes, id.Upper ^ long.MinValue);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], id.Lower);
        return new Guid(bytes, bigEndian: true);
    }

    public ProjectVector Field(string name) => FindField(name) ?? throw new InvalidDataException($"Missing field {name}.");

    public ProjectVector? FindField(string name)
    {
        Expect(DuckDBType.Struct);
        using var type = Vectors.DuckDBVectorGetColumnType(vector);
        long count = LogicalType.DuckDBStructTypeChildCount(type);
        for (int i = 0; i < count; i++)
            if (LogicalType.DuckDBStructTypeChildName(type, i) == name)
                return new ProjectVector(Vectors.DuckDBStructVectorGetChild(vector, i));
        return null;
    }

    public ProjectVector ListItems() => Items(DuckDBType.List);
    public ProjectVector MapEntries() => Items(DuckDBType.Map);

    private ProjectVector Items(DuckDBType type)
    {
        Expect(type);
        return new ProjectVector(Vectors.DuckDBListVectorGetChild(vector));
    }

    public (ulong Offset, int Length) Range(ulong row)
    {
        if (_type is not (DuckDBType.List or DuckDBType.Map)) throw new InvalidDataException("Expected a list or map.");
        Require(row);
        var entry = ((DuckDBListEntry*)_data)[row];
        var size = (ulong)Vectors.DuckDBListVectorGetSize(vector);
        if (entry.Offset > size || entry.Length > size - entry.Offset) throw new InvalidDataException("Invalid project list range.");
        return (entry.Offset, checked((int)entry.Length));
    }
}
