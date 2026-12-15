using Ciallo.Localization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ciallo.Command;
using Ciallo.Data;
using Avalonia.LogicalTree;
using Frent;

namespace Ciallo.GuiControl;

internal partial class DocumentBrushEditor : ContentControl
{
    public bool Stroke { get; set; }

    public DocumentBrushEditor()
    {
        InitializeComponent();
        if (Design.IsDesignMode)
        {
            PreviewDocument.Attach(this, doc =>
            {
                Content = new DocumentBrushOptions(doc, Stroke);
                return R3.Disposable.Create(() => { Options.Dispose(); Content = null; });
            });
            return;
        }
        AttachedToLogicalTree += (_, _) =>
        {
            if (this.GetLogicalAncestors().OfType<ToolPropertyPanel>().FirstOrDefault() is { } panel)
                Content = Stroke ? panel.Editors.StrokeBrush : panel.Editors.FillBrush;
        };
    }

    private void PaletteInitialized(object? sender, EventArgs e)
    {
        var list = (BrushGridList)sender!;
        BrushTransfer.Attach(
            list,
            source => source == list,
            (drag, slot, _) =>
            {
                var doc = Options.Document;
                var palette = doc.Get<BrushManager>();
                var brushes = Stroke ? palette.StrokeBrushes : palette.FillBrushes;
                int from = brushes.IndexOf(drag.Choice.Brush);
                int to = slot > from ? slot - 1 : slot;
                if (from != to)
                    CommandBuffer.Begin(doc, "Move brush").Move(brushes, from, to).Commit();
            }
        );
    }

    private DocumentBrushOptions Options => (DocumentBrushOptions)Content!;

    private void NewFillBrush(object? sender, RoutedEventArgs e) => AddFillBrush(default);

    private void CopyBrush(object? sender, RoutedEventArgs e)
    {
        var source = Options.Selected!.Brush;
        if (Stroke)
            BrushEdits.AddDocumentStrokeBrush(Options.Document, source.Get<StrokeBrushSetting>());
        else
            AddFillBrush(source);
    }

    private void AddFillBrush(Entity source)
    {
        var doc = Options.Document;
        using var cmd = CommandBuffer.Begin(doc, "Add fill brush");
        cmd.AddFillBrush(out var brush, Localizer.Current["Fill"], copy: source);
        var name = brush.Get<FillBrushSetting>().Name;
        cmd.Set(name, BrushEdits.UniqueName(name.Value, Options.Choices.Select(b => b.Name.Value)))
            .Set(doc.Get<SelectionManager>().WorkingFillBrush, brush).Commit();
    }

    private void DeleteBrush(object? sender, RoutedEventArgs e) =>
        CommandBuffer
            .Begin(Options.Document, "Delete brush")
            .Delete(Options.Selected!.Brush)
            .Commit();

    private async void OpenLibrary(object? sender, RoutedEventArgs e) =>
        await App.Running.BrushLibrary.Open((Window)TopLevel.GetTopLevel(this)!, Options.Document);

    private async void EditBrush(object? sender, RoutedEventArgs e) =>
        await BrushEditorDialog.Edit(
            (Window)TopLevel.GetTopLevel(this)!,
            Options.Selected!,
            Options.Document.Get<CommandManager>()
        );

}
