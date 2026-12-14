using Avalonia.Platform.Storage;
using Ciallo.Data;
using Ciallo.Localization;

namespace Ciallo.Imaging;

internal sealed record ImportedImage(string Name, ImageTexture Texture)
{
    private static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico"];
    internal static FilePickerFileType FileType => new(Localizer.Current["Images"]) { Patterns = [.. Extensions.Select(ext => "*" + ext)] };
    internal static bool SupportsFile(IStorageFile file) => Extensions.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase);

    internal static async Task<ImportedImage> Read(IStorageFile file, bool brushMask = false, int maxDimension = int.MaxValue)
    {
        using var log = new Diagnostics.AppLog.OperationLog("Image.Import", Serilog.Log.ForContext("BrushMask", brushMask));
        try
        {
            using var stream = await file.OpenReadAsync();
            var texture = await Task.Run(() => ImageTexture.Load(stream, maxDimension, brushMask));
            var stem = Path.GetFileNameWithoutExtension(file.Name);
            log.Complete();
            return new(string.IsNullOrWhiteSpace(stem) ? file.Name : stem, texture);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            log.Fail(ex);
            throw new InvalidDataException(string.Format(Localizer.Current["Cannot load image: {0}"], $"{file.Name}: {ex.Message}"), ex);
        }
    }
}
