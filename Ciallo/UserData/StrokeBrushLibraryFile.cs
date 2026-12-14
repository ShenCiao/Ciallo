using System.Text.Json;
using Ciallo.Data;

namespace Ciallo.UserData;

internal static class StrokeBrushLibraryFile
{
    private static string FilePath => Path.Combine(AppPaths.BrushDirectory, "library.json");

    internal static StrokeBrushSetting[]? Load() => File.Exists(FilePath) ? Decode(File.ReadAllBytes(FilePath)) : null;

    internal static void Save(IEnumerable<StrokeBrushSetting> brushes) => UserDataFiles.WriteAtomic(FilePath, Encode(brushes));

    internal static byte[] Encode(IEnumerable<StrokeBrushSetting> brushes) =>
        AppJson.Encode(writer =>
        {
            writer.WriteStartArray();
            foreach (var brush in brushes) brush.WriteSettings(writer);
            writer.WriteEndArray();
        });

    internal static StrokeBrushSetting[] Decode(ReadOnlySpan<byte> json)
    {
        var array = JsonElement.Parse(json);
        if (array.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Expected a brush list.");
        var brushes = new StrokeBrushSetting[array.GetArrayLength()];
        int index = 0;
        foreach (var item in array.EnumerateArray())
        {
            var brush = new StrokeBrushSetting();
            brush.ApplySettings(item);
            brushes[index++] = brush;
        }
        return brushes;
    }
}
