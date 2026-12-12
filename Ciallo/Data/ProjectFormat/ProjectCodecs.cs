using System.Buffers;
using System.Collections;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ciallo.Geometry;
using Frent;
using MessagePack;
using ObservableCollections;

namespace Ciallo.Data;

internal delegate void DecomposeValue<T>(T value, Span<float> leaves);

// Bind once per chunk. The resulting reader closes over the relevant child vectors, not boxed rows.
internal delegate Func<ulong, T> BindColumn<T>(ProjectVector vector, ProjectReadContext context);

internal sealed class ProjectCodec<T>(
    string sqlType,
    BindColumn<T> bind,
    Action<DuckDbBatchAppenderRow, T, ProjectWriteContext> write,
    Func<T, ProjectWriteContext, object?>? scalar = null,
    Action<DuckDbBatchAppenderRow, ReadOnlySpan<T>>? writeList = null)
{
    public string SqlType { get; } = sqlType;
    public BindColumn<T> Bind { get; } = bind;
    public Action<DuckDbBatchAppenderRow, T, ProjectWriteContext> Write { get; } = write;
    public Func<T, ProjectWriteContext, object?>? Scalar { get; } = scalar;
    public Action<DuckDbBatchAppenderRow, ReadOnlySpan<T>>? WriteList { get; } = writeList;
}

internal static class ProjectCodecs
{
    private static readonly ConditionalWeakTable<ImageTexture, byte[]> EncodedImages = new();

    public static readonly ProjectCodec<string> String = Scalar<string>("VARCHAR", (v, _) => v.String);
    public static readonly ProjectCodec<bool> Boolean = Scalar<bool>("BOOLEAN", (v, _) => v.Boolean);
    public static readonly ProjectCodec<int> Int32 = Scalar<int>("INTEGER", (v, _) => v.Int32,
        (row, values) => row.AppendPrimitiveList(values));
    public static readonly ProjectCodec<float> Float = new("FLOAT", (v, _) => v.Float,
        (row, v, _) => row.AppendValue(Finite(v)), (v, _) => Finite(v), (row, values) =>
        {
            foreach (var value in values) Finite(value);
            row.AppendPrimitiveList(values);
        });
    public static readonly ProjectCodec<Guid> Guid = Scalar<Guid>("UUID", (v, _) => v.Guid);

    public static readonly ProjectCodec<Vector2> Vector2 = Struct<Vector2>(
        "STRUCT(x FLOAT, y FLOAT)", 2, BindPoint, (v, f) => { f[0] = v.X; f[1] = v.Y; });

    public static readonly ProjectCodec<Bounds2D> Bounds = Struct<Bounds2D>(
        "STRUCT(x0 FLOAT, y0 FLOAT, x1 FLOAT, y1 FLOAT)", 4,
        v =>
        {
            var x0 = v.Field("x0");
            var y0 = v.Field("y0");
            var x1 = v.Field("x1");
            var y1 = v.Field("y1");
            return i =>
            {
                v.Require(i);
                return new Bounds2D(new(x0.Float(i), y0.Float(i)), new(x1.Float(i), y1.Float(i)));
            };
        },
        (v, f) => { f[0] = v.Min.X; f[1] = v.Min.Y; f[2] = v.Max.X; f[3] = v.Max.Y; });

    public static readonly ProjectCodec<Vector4> Color = Struct<Vector4>(
        "STRUCT(r FLOAT, g FLOAT, b FLOAT, a FLOAT)", 4,
        v =>
        {
            var r = v.Field("r");
            var g = v.Field("g");
            var b = v.Field("b");
            var a = v.Field("a");
            return i =>
            {
                v.Require(i);
                return new Vector4(r.Float(i), g.Float(i), b.Float(i), a.Float(i));
            };
        },
        (v, f) => { f[0] = v.X; f[1] = v.Y; f[2] = v.Z; f[3] = v.W; });

    public static readonly ProjectCodec<Matrix3x2> Transform = Struct<Matrix3x2>(
        "STRUCT(x STRUCT(x FLOAT, y FLOAT), y STRUCT(x FLOAT, y FLOAT), origin STRUCT(x FLOAT, y FLOAT))", 6,
        v =>
        {
            var x = BindPoint(v.Field("x"));
            var y = BindPoint(v.Field("y"));
            var origin = BindPoint(v.Field("origin"));
            return i =>
            {
                v.Require(i);
                var a = x(i);
                var b = y(i);
                var p = origin(i);
                return new Matrix3x2(a.X, a.Y, b.X, b.Y, p.X, p.Y);
            };
        },
        (v, f) => { f[0] = v.M11; f[1] = v.M12; f[2] = v.M21; f[3] = v.M22; f[4] = v.M31; f[5] = v.M32; });

    public static readonly ProjectCodec<Entity> Entity = new("INTEGER",
        (v, c) => i => v.IsNull(i) ? Frent.Entity.Null : c.Resolve(v.Int32(i)),
        (row, v, c) => row.AppendValue(v.IsNull ? null : (object)c.Resolve(v)),
        (v, c) => v.IsNull ? null : c.Resolve(v));

    public static readonly ProjectCodec<ImageTexture?> Image = new("BLOB",
        (v, c) => i => v.IsNull(i) ? null : ReadImage(v.Blob(i), c.Version),
        (row, v, _) => row.AppendValue(v is null ? null : EncodedImages.GetValue(v, static image => image.EncodePng())));

    public static readonly ProjectCodec<ObservableSortedList<int, Entity>?> Exposures = new(
        "MAP(INTEGER, INTEGER)",
        (v, c) =>
        {
            var entries = v.MapEntries();
            var keys = entries.Field("key");
            var ids = entries.Field("value");
            return row =>
            {
                if (v.IsNull(row)) return null;
                var result = new ObservableSortedList<int, Entity>();
                var (offset, length) = v.Range(row);
                for (int i = 0; i < length; i++)
                {
                    ulong index = offset + (ulong)i;
                    entries.Require(index);
                    result.Add(keys.Int32(index), c.Resolve(ids.Int32(index)));
                }
                return result;
            };
        },
        (row, v, c) => row.AppendMap(v?.Keys.ToArray(), v?.Values.Select(c.Resolve).ToArray()));

    public static ProjectCodec<T?> Nullable<T>(ProjectCodec<T> codec) where T : struct => new(
        codec.SqlType, (v, c) =>
        {
            var read = codec.Bind(v, c);
            return row => v.IsNull(row) ? null : read(row);
        },
        (row, v, c) =>
        {
            if (v is { } value) codec.Write(row, value, c);
            else row.AppendValue((object?)null);
        });

    public static ProjectCodec<T> Enum<T>(Func<T, int> encode, Func<int, T> decode) where T : struct, Enum => new(
        "INTEGER", (v, _) => i => decode(v.Int32(i)),
        (row, v, _) => row.AppendValue(encode(v)), (v, _) => encode(v));

    public static ProjectCodec<ImmutableArray<T>> ImmutableArray<T>(ProjectCodec<T> element) => new(
        element.SqlType + "[]", ArrayReader<T, ImmutableArray<T>>(element, ImmutableCollectionsMarshal.AsImmutableArray),
        (row, v, c) => WriteArray(row, v.AsSpan(), element, c));

    public static ProjectCodec<List<T>> List<T>(ProjectCodec<T> element) => new(
        element.SqlType + "[]", ArrayReader<T, List<T>>(element, values => [.. values]),
        (row, v, c) => WriteArray(row, CollectionsMarshal.AsSpan(v), element, c));

    public static ProjectCodec<ObservableList<T>> ObservableList<T>(ProjectCodec<T> element) => new(
        element.SqlType + "[]", ArrayReader<T, ObservableList<T>>(element, values => new(values)),
        (row, v, c) => WriteArray(row, v.ToArray().AsSpan(), element, c));

    public static ProjectCodec<ObservableHashSet<T>> ObservableHashSet<T>(ProjectCodec<T> element) where T : notnull => new(
        element.SqlType + "[]", ArrayReader<T, ObservableHashSet<T>>(element, values =>
        {
            var result = new ObservableHashSet<T>();
            result.AddRange(values);
            return result;
        }), (row, v, c) => WriteArray(row, v.ToArray().AsSpan(), element, c));

    private static ProjectCodec<T> Scalar<T>(string type, BindColumn<T> bind,
        Action<DuckDbBatchAppenderRow, ReadOnlySpan<T>>? writeList = null) => new(
        type, bind, (row, v, _) => row.AppendValue(v), (v, _) => v, writeList);

    private static Func<ulong, Vector2> BindPoint(ProjectVector v)
    {
        var x = v.Field("x");
        var y = v.Field("y");
        return i =>
        {
            v.Require(i);
            return new Vector2(x.Float(i), y.Float(i));
        };
    }

    private static ProjectCodec<T> Struct<T>(string type, int leaves,
        Func<ProjectVector, Func<ulong, T>> bind, DecomposeValue<T> decompose) => new(
        type, (v, _) => bind(v),
        (row, v, _) =>
        {
            var values = new float[leaves];
            decompose(v, values);
            foreach (float value in values) Finite(value);
            row.AppendStruct(values);
        }, writeList: (row, values) => row.AppendStructList(values, decompose));

    private static BindColumn<TCollection> ArrayReader<T, TCollection>(ProjectCodec<T> element, Func<T[], TCollection> create) =>
        (vector, context) =>
        {
            var items = vector.ListItems();
            if (context.Version == 1 && typeof(T) == typeof(Vector2) && items.FindField("p") is { } position)
            {
                var migrate = BezierMappingMigration.Bind(vector, items, position, context);
                return row => create((T[])(object)migrate(row));
            }

            var read = element.Bind(items, context);
            return row =>
            {
                var (offset, length) = vector.Range(row);
                var values = new T[length];
                for (int i = 0; i < length; i++)
                {
                    ulong index = offset + (ulong)i;
                    // A standalone entity may be null, but a collection may not contain null references.
                    if (typeof(T) == typeof(Entity)) items.Require(index);
                    values[i] = read(index);
                }
                return create(values);
            };
        };

    private static void WriteArray<T>(DuckDbBatchAppenderRow row, ReadOnlySpan<T> values,
        ProjectCodec<T> element, ProjectWriteContext context)
    {
        if (element.WriteList is { } writeList)
            writeList(row, values);
        else
        {
            var converted = new object?[values.Length];
            for (int i = 0; i < values.Length; i++)
                converted[i] = element.Scalar!(values[i], context)
                    ?? throw new InvalidDataException("An array contains a null value.");
            row.AppendValue((IList)converted);
        }
    }

    private static ImageTexture? ReadImage(byte[] bytes, int version)
    {
        if (version == 1)
        {
            var reader = new MessagePackReader(bytes);
            var png = reader.ReadBytes();
            if (png is null) return null;
            if (!reader.End) throw new InvalidDataException("Unexpected data after the image payload.");
            bytes = png.Value.ToArray();
        }
        using var input = new MemoryStream(bytes, writable: false);
        return ImageTexture.Load(input);
    }

    internal static float Finite(float value) => float.IsFinite(value) ? value : throw new InvalidDataException("Non-finite project value.");
}
