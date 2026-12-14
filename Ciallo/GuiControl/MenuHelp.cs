using Ciallo.Data;
using Ciallo.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Ciallo.Editor;
using Ciallo.Localization;

namespace Ciallo.GuiControl;

internal static class MenuHelp
{
    internal static async Task CopyReport(Window window)
    {
        var report = $"""
            ## Ciallo
            - Build: {AppVersion.Build}
            - Avalonia: {typeof(Window).Assembly.GetName().Version}
            - Runtime: {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.ProcessArchitecture})
            - OS: {RuntimeInformation.OSDescription}
            - Session: {AppLog.Session}
            - Renderer: {AppLog.Graphics}
            - Document: {DocumentSummary()}
            - Language: {Localizer.Current.Culture.Name}

            ## Recent events (UTC)
            {AppLog.Summary()}
            """;
        var previous = await Task.Run(() => SessionReport.Previous(AppLog.DirectoryPath, AppLog.Session));
        await window.Clipboard!.SetTextAsync($"{report}\n\nPrevious session: {previous}");
    }

    private static string DocumentSummary()
    {
        var doc = AppDocumentManager.WorkingDocument.CurrentValue;
        if (doc.IsNull) return "None";
        var selection = doc.Get<SelectionManager>();
        var history = doc.Get<CommandManager>();
        return $"history {history.HistoryId}, version {history.Version}, modified {history.DocumentModified.CurrentValue}, frame {selection.CurrentFrame.Value}, selected layers {selection.SelectedLayers.Value.Length}, selected drawing objects {selection.SelectedShapes.Value.Length}";
    }
}
