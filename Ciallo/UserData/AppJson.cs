using System.Buffers;
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Avalonia.Controls;
using Avalonia.Media;
using Ciallo.Data;
using Ciallo.Input;
using Ciallo.Tool;

namespace Ciallo.UserData;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    IncludeFields = true,
    UseStringEnumConverter = true,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    Converters = [typeof(PreferenceColorConverter)])]
[JsonSerializable(typeof(WorkspaceLayoutSnapshot))]
[JsonSerializable(typeof(ShortcutProfile))]
// The generated settings methods reference these value codecs directly.
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(float?))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(TimeSpan))]
[JsonSerializable(typeof(ShortcutSettingsData))]
[JsonSerializable(typeof(SavedWindowBounds))]
[JsonSerializable(typeof(WindowState))]
[JsonSerializable(typeof(ToolId))]
[JsonSerializable(typeof(RepairChoice))]
[JsonSerializable(typeof(BucketOutput))]
[JsonSerializable(typeof(PickerShape))]
[JsonSerializable(typeof(ChannelMode))]
[JsonSerializable(typeof(ImmutableArray<Vector2>))]
[JsonSerializable(typeof(Vector4))]
[JsonSerializable(typeof(BrushLabel[]))]
[JsonSerializable(typeof(BrushFlags))]
[JsonSerializable(typeof(BlendMode))]
[JsonSerializable(typeof(BrushRenderingType))]
[JsonSerializable(typeof(StampFlags))]
[JsonSerializable(typeof(Color?))]
[JsonSerializable(typeof(CreationStrategy))]
[JsonSerializable(typeof(FillMode))]
[JsonSerializable(typeof(FillOperation))]
[JsonSerializable(typeof(LiquifyMode))]
[JsonSerializable(typeof(SelectMode))]
[JsonSerializable(typeof(SimplifyScope))]
[JsonSerializable(typeof(StrokeMode))]
internal sealed partial class AppJson : JsonSerializerContext
{
    // Textures are PNG values, not objects with serializable pixel spans.
    internal JsonTypeInfo<ImageTexture> ImageTexture =>
        field ??= JsonMetadataServices.CreateValueInfo<ImageTexture>(Options, new ImageTextureJsonConverter());

    internal static byte[] Encode(Action<Utf8JsonWriter> write)
    {
        var bytes = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(bytes, new() { Indented = Default.Options.WriteIndented }))
            write(writer);
        return bytes.WrittenSpan.ToArray();
    }
}

internal sealed class PreferenceColorConverter : JsonConverter<Color>
{
    public override Color Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && Color.TryParse(reader.GetString(), out var color)
            ? color : throw new JsonException("Invalid color.");

    public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

internal sealed class ImageTextureJsonConverter : JsonConverter<ImageTexture>
{
    public override ImageTexture Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var stream = new MemoryStream(reader.GetBytesFromBase64());
        return ImageTexture.Load(stream);
    }

    public override void Write(Utf8JsonWriter writer, ImageTexture value, JsonSerializerOptions options) =>
        writer.WriteBase64StringValue(value.EncodePng());
}
