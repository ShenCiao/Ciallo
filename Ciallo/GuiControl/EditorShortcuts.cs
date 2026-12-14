using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Input;
using Frent;

namespace Ciallo.GuiControl;

internal static class EditorShortcuts
{
    internal static readonly Hotkey[] Actions = [AppHotkeys.Edit.Undo, AppHotkeys.Edit.Redo, AppHotkeys.File.New, AppHotkeys.File.Open, AppHotkeys.File.Save, AppHotkeys.File.SaveAs];
    internal static readonly FilePickerFileType Project = new("Ciallo") { Patterns = ["*.ciallo"] };

    public static void Attach(Window window, MainWindow main)
    {
        // Bubble after the focused control, including local drag cancellation. Never install these as window KeyBindings.
        window.KeyDown += Route;
        window.KeyUp += Route;
        void Route(object? sender, KeyEventArgs e)
        {
            if (e.Handled || e.Source is not Visual source) return;
            var path = source.GetSelfAndVisualAncestors().ToArray();
            if (path.Any(v => v is TextBox or Menu or MenuItem)) return;
            var canvas = ToolRouting.CurrentCanvas;
            var document = path.OfType<LayerPanel>().FirstOrDefault()?.Actions.Document
                ?? path.OfType<TimelinePanel>().FirstOrDefault()?.A.Document ?? AppDocumentManager.WorkingDocument.CurrentValue;
            if (!document.IsNull && document.Get<SelectionManager>().IsPlayingOrScrubbing.Value) return;
            // The canvas already tried its tool on the way up. Other dock surfaces use the active canvas.
            if (canvas != null && document == canvas.Document && !path.OfType<DocumentCanvas>().Any())
                canvas.HandleToolShortcut(e);
            if (e.Handled) return;
            foreach (var action in Actions)
            {
                var command = main.EditorCommands[action];
                if (!action.IsPressedBy(e, allowEcho: true) || !command.CanExecute()) continue;
                e.Handled = true;
                if (action.IsPressedBy(e)) command.Execute(window);
                return;
            }
        }
    }

    internal static async void Run(Hotkey action, Entity document, MainWindow main, Window owner)
    {
        if (action == AppHotkeys.Edit.Undo) { document.Get<CommandManager>().Undo(); return; }
        if (action == AppHotkeys.Edit.Redo) { document.Get<CommandManager>().Redo(); return; }
        if (action == AppHotkeys.File.New)
        {
            var settings = await NewDocumentDialog.Prompt(owner);
            if (settings != null && await CanReplace(owner, document))
            {
                AppDocumentManager.Create(settings.Name, settings.Size, settings.Background);
                main.DockHost.Tool("Timeline").IsOpen = settings.Animation;
            }
            return;
        }
        if (action == AppHotkeys.File.Open)
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [Project] });
            if (files.Count != 0)
            {
                using var file = files[0];
                if (file.TryGetLocalPath() is { } path) await main.RequestOpenDocument(path, owner);
                else await ShortcutDialogs.Message(owner, Localization.Localizer.Current["Select a local project file."]);
            }
            return;
        }
        await SaveDocument(owner, document, action == AppHotkeys.File.SaveAs);
    }

    internal static async Task<bool> CanReplace(Window owner, Entity document)
    {
        if (document.IsNull || !document.Get<CommandManager>().DocumentModified.CurrentValue) return true;
        return await ShortcutDialogs.Unsaved(owner) switch
        {
            ShortcutDialogs.CloseChoice.Save => await SaveDocument(owner, document, saveAs: false),
            ShortcutDialogs.CloseChoice.Discard => true,
            _ => false
        };
    }

    private static async Task<bool> SaveDocument(Window owner, Entity document, bool saveAs)
    {
        try
        {
            if (!saveAs && document.Get<DocumentSetting>().FilePath.Length != 0) AppDocumentManager.Save();
            else
            {
                using var file = await owner.StorageProvider.SaveFilePickerAsync(new() { DefaultExtension = "ciallo", FileTypeChoices = [Project],
                    SuggestedFileName = document.Get<DocumentSetting>().Name.Value });
                if (file == null) return false;
                AppDocumentManager.SaveAs(file.Path.LocalPath);
                AppPreference.RememberProject(document.Get<DocumentSetting>().FilePath);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { await ShortcutDialogs.Message(owner, ex.Message); return false; }
    }
}
