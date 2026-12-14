using System.Text.Json;
using Avalonia.Platform.Storage;
using Ciallo.Input;
using Ciallo.Localization;

namespace Ciallo.UserData;

internal static class ShortcutProfileFile
{
    internal static async Task WriteAsync(IStorageFile file, ShortcutProfile profile)
    {
        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await JsonSerializer.SerializeAsync(stream, profile, AppJson.Default.ShortcutProfile);
    }

    internal static async Task<ShortcutProfile> ReadAsync(IStorageFile file)
    {
        await using var stream = await file.OpenReadAsync();
        try
        {
            return await JsonSerializer.DeserializeAsync(stream, AppJson.Default.ShortcutProfile)
                ?? throw new InvalidDataException(Localizer.Current["Invalid shortcut profile."]);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException(Localizer.Current["Invalid shortcut profile."], error);
        }
    }
}
