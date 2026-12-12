using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Media;
using Ciallo.GuiControl;
using Ciallo.Tool;

namespace Ciallo.Data;

[JsonSourceGenerationOptions(
    WriteIndented = true,
    IncludeFields = true,
    UseStringEnumConverter = true,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    Converters = [typeof(PreferenceColorConverter)])]
[JsonSerializable(typeof(WorkspaceLayout))]
[JsonSerializable(typeof(ShortcutProfile))]
[JsonSerializable(typeof(PreferenceSnapshot))]
[JsonSerializable(typeof(BrushSnapshot[]))]
// Tool parameters are referenced directly by the interaction graph generator.
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(ImmutableArray<Vector2>))]
[JsonSerializable(typeof(Color?))]
[JsonSerializable(typeof(CreationStrategy))]
[JsonSerializable(typeof(FillMode))]
[JsonSerializable(typeof(FillOperation))]
[JsonSerializable(typeof(LiquifyMode))]
[JsonSerializable(typeof(SelectMode))]
[JsonSerializable(typeof(StrokeMode))]
internal sealed partial class AppJson : JsonSerializerContext;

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
