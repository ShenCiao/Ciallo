using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Ciallo.Data;
using Ciallo.Localization;
using Ciallo.Rendering;
using Frent;

namespace Ciallo.GuiControl;

internal static class ExportFiles
{
    internal static async Task<string?> PickFile(Window owner, string name, string extension, bool overwrite)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new() { DefaultExtension = extension,
            SuggestedFileName = $"{name}.{extension}", ShowOverwritePrompt = overwrite,
            FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = [$"*.{extension}"] }] });
        if (file == null) return null;
        var path = file.Path.LocalPath;
        if (string.Equals(Path.GetExtension(path), "." + extension, StringComparison.OrdinalIgnoreCase)) return path;
        await ShortcutDialogs.Message(owner, $"{Localizer.Current["Expected file extension"]}: .{extension}");
        return null;
    }

    internal static async Task ExportWeb(Window owner, Entity doc)
    {
        var path = await PickFile(owner, doc.Get<DocumentSetting>().Name.Value, "glb2dim", true);
        if (path == null) return;
        try { RenderExchangeExporter.Save(doc, path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        { await ShortcutDialogs.Message(owner, e.Message); }
    }
}
