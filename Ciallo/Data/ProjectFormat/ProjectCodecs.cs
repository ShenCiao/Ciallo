using Ciallo.Geometry;
using System.Buffers;
using System.Collections;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using Frent;
using MessagePack;
using ObservableCollections;

namespace Ciallo.Data;

internal delegate void DecomposeValue<T>(T value, Span<float> leaves);

internal sealed class ProjectCodec<T>(
    string sqlType,
    Func<object?, ProjectReadContext, T> read,
    Action<DuckDbBatchAppenderRow, T, ProjectWriteContext> write,
    Func<T, ProjectWriteContext, object?>? scalar = null,
    Action<DuckDbBatchAppenderRow, ReadOnlySpan<T>>? writeList = null)
{
    public string SqlType { get; } = sqlType;
    public Func<object?, ProjectReadContext, T> Read { get; } = read;
    public Action<DuckDbBatchAppenderRow, T, ProjectWriteContext> Write { get; } = write;
    public Func<T, ProjectWriteContext, object?>? Scalar { get; } = scalar;
    public Action<DuckDbBatchAppenderRow, ReadOnlySpan<T>>? WriteList { get; } = writeList;
}

internal static class ProjectCodecs
{
    private static readonly ConditionalWeakTable<ImageTexture, byte[]> EncodedImages = new();

    public static readonly ProjectCodec<string> String = Scalar("VARCHAR", v => (string)v);
    public static readonly ProjectCodec<bool> Boolean = Scalar("BOOLEAN", Convert.ToBoolean);
    public static readonly ProjectCodec<int> Int32 = Scalar<int>("INTEGER", Convert.ToInt32,
        (row, values) => row.AppendPrimitiveList(values));
    public static readonly ProjectCodec<float> Float = new("FLOAT",
        (v, _) => Finite(Convert.ToSingle(Required(v))),
        (row, v, _) => row.AppendValue(Finite(v)), (v, _) => Finite(v), (row, values) =>
        {
            foreach (var value in values) Finite(value);
            row.AppendPrimitiveList(values);
        });
    public static readonly ProjectCodec<Guid> Guid = Scalar("UUID", v => (Guid)v);
    public static readonly ProjectCodec<Vector2> Vector2 = Struct(
        "STRUCT(x FLOAT, y FLOAT)", 2,
        d => ReadVector(d), (v, f) => { f[0] = v.X; f[1] = v.Y; });
    public static readonly ProjectCodec<Bounds2D> Bounds = Struct(
        "STRUCT(x0 FLOAT, y0 FLOAT, x1 FLOAT, y1 FLOAT)", 4,
        d => new Bounds2D(new(F(d, "x0"), F(d, "y0")), new(F(d, "x1"), F(d, "y1"))),
        (v, f) => { f[0] = v.Min.X; f[1] = v.Min.Y; f[2] = v.Max.X; f[3] = v.Max.Y; });
    public static readonly ProjectCodec<Vector4> Color = Struct(
        "STRUCT(r FLOAT, g FLOAT, b FLOAT, a FLOAT)", 4,
        d => new Vector4(F(d, "r"), F(d, "g"), F(d, "b"), F(d, "a")),
        (v, f) => { f[0] = v.X; f[1] = v.Y; f[2] = v.Z; f[3] = v.W; });
    public static readonly ProjectCodec<Matrix3x2> Transform = Struct(
        "STRUCT(x STRUCT(x FLOAT, y FLOAT), y STRUCT(x FLOAT, y FLOAT), origin STRUCT(x FLOAT, y FLOAT))", 6,
        d =>
        {
            var x = ReadVector(Dict(d["x"])); var y = ReadVector(Dict(d["y"])); var p = ReadVector(Dict(d["origin"]));
            return new Matrix3x2(x.X, x.Y, y.X, y.Y, p.X, p.Y);
        },
        (v, f) => { f[0] = v.M11; f[1] = v.M12; f[2] = v.M21; f[3] = v.M22; f[4] = v.M31; f[5] = v.M32; });

    public static readonly ProjectCodec<Entity> Entity = new("INTEGER",
        (v, c) => v is null ? Frent.Entity.Null : c.Resolve(v),
        (row, v, c) => row.AppendValue(v.IsNull ? null : (object)c.Resolve(v)),
        (v, c) => v.IsNull ? null : c.Resolve(v));

    public static readonly ProjectCodec<ImageTexture?> Image = new("BLOB", ReadImage,
        (row, v, _) => row.AppendValue(v is null ? null : EncodedImages.GetValue(v, static image => image.EncodePng())));

    public static readonly ProjectCodec<ObservableSortedList<int, Entity>?> Exposures = new(
        "MAP(INTEGER, INTEGER)",
        (v, c) =>
        {
            if (v is null) return null;
            var result = new ObservableSortedList<int, Entity>();
            foreach (DictionaryEntry entry in (IDictionary)v)
                result.Add(Convert.ToInt32(entry.Key), c.Resolve(Required(entry.Value)));
            return result;
        },
        (row, v, c) => row.AppendMap(v?.Keys.ToArray(), v?.Values.Select(c.Resolve).ToArray()));

    public static ProjectCodec<T?> Nullable<T>(ProjectCodec<T> codec) where T : struct => new(
        codec.SqlType, (v, c) => v is null ? null : codec.Read(v, c),
        (row, v, c) =>
        {
            if (v is { } value) codec.Write(row, value, c);
            else row.AppendValue((object?)null);
        });

    public static ProjectCodec<T> Enum<T>(Func<T, int> encode, Func<int, T> decode) where T : struct, Enum => new(
        "INTEGER", (v, _) => decode(Convert.ToInt32(Required(v))),
        (row, v, _) => row.AppendValue(encode(v)), (v, _) => encode(v));

    public static ProjectCodec<ImmutableArray<T>> ImmutableArray<T>(ProjectCodec<T> element) => new(
        element.SqlType + "[]", (v, c) => System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(ReadArray(v, element, c)),
        (row, v, c) => WriteArray(row, v.AsSpan(), element, c));

    public static ProjectCodec<List<T>> List<T>(ProjectCodec<T> element) => new(
        element.SqlType + "[]", (v, c) => [.. ReadArray(v, element, c)],
        (row, v, c) => WriteArray(row, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(v), element, c));

    public static ProjectCodec<ObservableList<T>> ObservableList<T>(ProjectCodec<T> element) => new(
        element.SqlType + "[]", (v, c) => new ObservableList<T>(ReadArray(v, element, c)),
        (row, v, c) => WriteArray(row, v.ToArray().AsSpan(), element, c));

    public static ProjectCodec<ObservableHashSet<T>> ObservableHashSet<T>(ProjectCodec<T> element) where T : notnull => new(
        element.SqlType + "[]", (v, c) =>
        {
            var result = new ObservableHashSet<T>();
            result.AddRange(ReadArray(v, element, c));
            return result;
        }, (row, v, c) => WriteArray(row, v.ToArray().AsSpan(), element, c));

    private static ProjectCodec<T> Scalar<T>(string type, Func<object, T> read,
        Action<DuckDbBatchAppenderRow, ReadOnlySpan<T>>? writeList = null) => new(
        type, (v, _) => read(Required(v)), (row, v, _) => row.AppendValue(v), (v, _) => v, writeList);

    private static ProjectCodec<T> Struct<T>(
        string type, int leaves, Func<IReadOnlyDictionary<string, object>, T> read, DecomposeValue<T> decompose) => new(
        type, (v, _) => read(Dict(Required(v))),
        (row, v, _) =>
        {
            var values = new float[leaves];
            decompose(v, values);
            foreach (float value in values) Finite(value);
            row.AppendStruct(values);
        }, writeList: (row, values) => row.AppendStructList(values, decompose));

    private static T[] ReadArray<T>(object? value, ProjectCodec<T> element, ProjectReadContext context)
    {
        var values = ((IEnumerable)Required(value)).Cast<object>().ToArray();
        if (context.Version == 1 && typeof(T) == typeof(Vector2) && values.Length > 0 &&
            Dict(values[0]).ContainsKey("p"))
            return (T[])(object)BezierMappingMigration.Convert(values).ToArray();
        var result = new T[values.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = element.Read(Required(values[i]), context);
            if (typeof(T) == typeof(Entity) && ((Entity)(object)result[i]!).IsNull)
                throw new InvalidDataException("An entity collection contains a null reference.");
        }
        return result;
    }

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

    private static ImageTexture? ReadImage(object? value, ProjectReadContext context)
    {
        if (value is null) return null;
        byte[] bytes;
        if (value is byte[] data) bytes = data;
        else
        {
            using var stream = (Stream)value;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            bytes = buffer.ToArray();
        }
        if (context.Version == 1)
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

    internal static object Required(object? value) => value ?? throw new InvalidDataException("Required project value is null.");
    internal static IReadOnlyDictionary<string, object> Dict(object value) => (IReadOnlyDictionary<string, object>)value;
    internal static Vector2 ReadVector(IReadOnlyDictionary<string, object> value) => new(F(value, "x"), F(value, "y"));
    private static float F(IReadOnlyDictionary<string, object> value, string name) => Finite(Convert.ToSingle(Required(value[name])));
    private static float Finite(float value) => float.IsFinite(value) ? value : throw new InvalidDataException("Non-finite project value.");
}
