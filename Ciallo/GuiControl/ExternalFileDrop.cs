using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using R3;
using Ciallo.Imaging;

namespace Ciallo.GuiControl;

// A target describes what a drop would do; only Drop invokes it. File objects are borrowed
// from Avalonia, not disposed by each control the drag passes over.
internal sealed class ExternalFileDrop
{
    private static readonly ConditionalWeakTable<IDataTransfer, ExternalFileDrop> Payloads = new();
    internal IStorageFile[] Files { get; }
    internal bool Images { get; }
    internal string? ProjectPath { get; }

    private ExternalFileDrop(IDataTransfer data)
    {
        var items = data.TryGetFiles();
        Files = items is { Length: > 0 } && items.All(i => i is IStorageFile) ? items.Cast<IStorageFile>().ToArray() : [];
        Images = Files.Length > 0 && Files.All(ImportedImage.SupportsFile);
        if (Files is [var file] && Path.GetExtension(file.Name).Equals(".ciallo", StringComparison.OrdinalIgnoreCase))
            ProjectPath = file.TryGetLocalPath();
    }

    internal static IDisposable Attach(Control target, Func<ExternalFileDrop, DragEventArgs, Func<Task>?> offer,
        Action<bool>? highlight = null)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragEnterEvent, Route);
        target.AddHandler(DragDrop.DragOverEvent, Route);
        target.AddHandler(DragDrop.DropEvent, Route);
        if (highlight != null) target.AddHandler(DragDrop.DragLeaveEvent, Leave);
        return Disposable.Create(() =>
        {
            target.RemoveHandler(DragDrop.DragEnterEvent, Route);
            target.RemoveHandler(DragDrop.DragOverEvent, Route);
            target.RemoveHandler(DragDrop.DropEvent, Route);
            if (highlight != null) target.RemoveHandler(DragDrop.DragLeaveEvent, Leave);
            target.ClearValue(DragDrop.AllowDropProperty);
        });

        void Leave(object? sender, DragEventArgs e) => highlight!(false);

        async void Route(object? sender, DragEventArgs e)
        {
            var action = e.DragEffects.HasFlag(DragDropEffects.Copy) && e.DataTransfer.Contains(DataFormat.File)
                ? offer(Payloads.GetValue(e.DataTransfer, static data => new(data)), e) : null;
            var drop = e.RoutedEvent == DragDrop.DropEvent;
            highlight?.Invoke(action != null && !drop);
            if (action == null)
            {
                // Leave the offered effects intact for a parent target (e.g. a project over the layer panel).
                if (target is Window || target.GetVisualParent() is not InputElement parent || !DragDrop.GetAllowDrop(parent))
                    e.DragEffects = DragDropEffects.None;
                return;
            }
            e.Handled = true;
            e.DragEffects = DragDropEffects.Copy;
            if (drop) await action();
        }
    }
}
