using Avalonia.Controls;
using Avalonia.Interactivity;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Localization;
using Frent;
using ObservableCollections;

namespace Ciallo.GuiControl;

internal sealed partial class BrushLibraryView : UserControl
{
    private readonly Entity _document;
    private readonly CommandManager _history = null!;
    private readonly BrushChoices<Entity> _palette = null!;
    private readonly BrushChoices<StrokeBrushSetting> _library = null!;
    private ObservableList<StrokeBrushSetting> Library => _library.Source;
    private BrushChoice SelectedDocument => (BrushChoice)DocumentList.SelectedItem!;
    private BrushChoice SelectedLibrary => (BrushChoice)LibraryList.SelectedItem!;

    public BrushLibraryView() => InitializeComponent();

    internal BrushLibraryView(Entity document, CommandManager history, BrushChoices<StrokeBrushSetting> library,
        BrushChoices<Entity>? palette) : this()
    {
        _document = document;
        _history = history;
        _library = library;
        BindList(LibraryList, library, AddLibrary);

        DocumentPane.IsVisible = palette != null;
        if (palette == null) return;
        _palette = palette;
        BindList(DocumentList, palette, AddDocument);
        DocumentList.SelectedIndex = palette.Source.IndexOf(document.Get<SelectionManager>().WorkingStrokeBrush.Value);
    }

    private static StrokeBrushSetting Settings(BrushChoice brush) => brush.Library ?? brush.Brush.Get<StrokeBrushSetting>();
    private static StrokeBrushSetting NewBrush() => new() { Name = { Value = Localizer.Current["Brush"] } };
    private Task Edit(BrushChoice brush) => BrushEditorDialog.Edit((Window)TopLevel.GetTopLevel(this)!, brush, _history);

    private void NewDocumentBrush(object? sender, RoutedEventArgs e) => AddDocument(NewBrush());
    private void NewLibraryBrush(object? sender, RoutedEventArgs e) => AddLibrary(NewBrush());
    private async void EditDocumentBrush(object? sender, RoutedEventArgs e) => await Edit(SelectedDocument);
    private async void EditLibraryBrush(object? sender, RoutedEventArgs e) => await Edit(SelectedLibrary);
    private void DuplicateDocumentBrush(object? sender, RoutedEventArgs e) => AddDocument(Settings(SelectedDocument));
    private void DuplicateLibraryBrush(object? sender, RoutedEventArgs e) => AddLibrary(Settings(SelectedLibrary));
    private void CopyToDocument(object? sender, RoutedEventArgs e) => AddDocument(Settings(SelectedLibrary));
    private void CopyToLibrary(object? sender, RoutedEventArgs e) => AddLibrary(Settings(SelectedDocument));
    private void ReplaceDocumentSelection(object? sender, RoutedEventArgs e) => Replace(SelectedDocument, Settings(SelectedLibrary));
    private void ReplaceLibrarySelection(object? sender, RoutedEventArgs e) => Replace(SelectedLibrary, Settings(SelectedDocument));
    private void DeleteDocumentBrush(object? sender, RoutedEventArgs e) =>
        CommandBuffer.Begin(_history, "Delete brush").Delete(SelectedDocument.Brush).Commit();
    private void DeleteLibraryBrush(object? sender, RoutedEventArgs e) =>
        CommandBuffer.Begin(_history, "Delete library brush").RemoveAt(Library, LibraryList.SelectedIndex).Commit();
    private void MoveDocumentUp(object? sender, RoutedEventArgs e) => _palette.MoveBy(_history, SelectedDocument, -1);
    private void MoveDocumentDown(object? sender, RoutedEventArgs e) => _palette.MoveBy(_history, SelectedDocument, 1);
    private void MoveLibraryUp(object? sender, RoutedEventArgs e) => _library.MoveBy(_history, SelectedLibrary, -1);
    private void MoveLibraryDown(object? sender, RoutedEventArgs e) => _library.MoveBy(_history, SelectedLibrary, 1);

    private void BindList<T>(BrushGridList list, BrushChoices<T> choices, Action<StrokeBrushSetting, int> insert)
    {
        list.ItemsSource = choices.Items;
        BrushTransfer.Attach(list, source => source == DocumentList || source == LibraryList, (drag, slot, replace) =>
        {
            if (drag.Source == list)
                choices.MoveToSlot(_history, drag.Choice, slot);
            else if (replace)
            {
                Replace(choices.Items[slot], Settings(drag.Choice));
                list.SelectedIndex = slot;
            }
            else insert(Settings(drag.Choice), slot);
        });
    }

    private void Replace(BrushChoice target, StrokeBrushSetting source)
    {
        using var cmd = CommandBuffer.Begin(_history, "Replace brush");
        BrushEdits.Replace(cmd, Settings(target), source);
        cmd.Commit();
    }

    private void AddDocument(StrokeBrushSetting source, int at = -1)
    {
        var brush = BrushEdits.AddDocumentStrokeBrush(_document, source, at);
        DocumentList.SelectedIndex = _palette.Source.IndexOf(brush);
    }

    private void AddLibrary(StrokeBrushSetting source, int at = -1)
    {
        var copy = source.CopySettings();
        copy.Labels.Clear();
        copy.Name.Value = BrushEdits.UniqueName(source.Name.Value, Library.Select(b => b.Name.Value));
        CommandBuffer.Begin(_history, "Add library brush").Insert(Library, at < 0 ? Library.Count : at, copy).Commit();
        LibraryList.SelectedIndex = Library.IndexOf(copy);
    }

    private void RestoreBuiltIns(object? sender, RoutedEventArgs e)
    {
        using var cmd = CommandBuffer.Begin(_history, "Restore built-in brushes");
        for (int i = Library.Count - 1; i >= 0; i--)
            if (Library[i].Labels.Contains(BrushLabel.BuiltIn))
                cmd.RemoveAt(Library, i);
        int at = 0;
        foreach (var b in AppStrokeBrushLibrary.BuiltIns())
            cmd.Insert(Library, at++, b);
        cmd.Commit();
    }

}
