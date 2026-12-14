using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Data;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Input;
using Ciallo.Localization;
using Frent;
using R3;
using DockTool = Dock.Model.Avalonia.Controls.Tool;

namespace Ciallo.GuiControl;

public partial class MainWindow
{
    private static Entity Document => AppDocumentManager.WorkingDocument.CurrentValue;

    internal Dictionary<Hotkey, ReactiveCommand<Window>> EditorCommands { get; } = [];
    public BindableReactiveProperty<bool> CanEditDocument { get; } = new(false);

    private void BindEditorMenu()
    {
        var shortcuts = EditorShortcuts.Actions.Select(key => ((NativeMenuItem)Resources[key.Id]!, key)).ToArray();
        foreach (var (item, key) in shortcuts)
        {
            var command = new ReactiveCommand<Window>(owner => EditorShortcuts.Run(key, Document, this, owner));
            EditorCommands.Add(key, command);
            item.CommandParameter = this;
            item.Command = command;
        }
        void RefreshGestures()
        {
            // In the fallback this is only a hint. An exported Gesture registers a second
            // shortcut handler ahead of the focused textbox/tool; keep those keys in EditorShortcuts.
            bool exported = NativeMenu.GetIsNativeMenuExported(this);
            foreach (var (item, key) in shortcuts)
            {
                var gesture = key.Gestures.FirstOrDefault();
                item.Gesture = exported ? null : gesture;
                item.Header = exported && gesture != null ? $"{key.Label}    {gesture.ToString("p", null)}" : key.Label;
            }
        }
        void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => RefreshGestures();
        void OnExportChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == NativeMenu.IsNativeMenuExportedProperty) RefreshGestures();
        }
        Localizer.Current.PropertyChanged += OnLanguageChanged;
        PropertyChanged += OnExportChanged;
        RefreshGestures();
        AppPreference.InputMap.Changed += RefreshGestures;
        var current = new SerialDisposable();
        var documents = AppDocumentManager.WorkingDocument.Subscribe(doc =>
        {
            var listeners = new CompositeDisposable();
            current.Disposable = listeners;
            void Refresh()
            {
                bool editable = !doc.IsNull && !doc.Get<SelectionManager>().IsPlayingOrScrubbing.Value;
                EditorCommands[AppHotkeys.File.New].ChangeCanExecute(doc.IsNull || editable);
                EditorCommands[AppHotkeys.File.Open].ChangeCanExecute(doc.IsNull || editable);
                EditorCommands[AppHotkeys.File.Save].ChangeCanExecute(editable);
                EditorCommands[AppHotkeys.File.SaveAs].ChangeCanExecute(editable);
                EditorCommands[AppHotkeys.Edit.Undo].ChangeCanExecute(editable && doc.Get<CommandManager>().HasUndo);
                EditorCommands[AppHotkeys.Edit.Redo].ChangeCanExecute(editable && doc.Get<CommandManager>().HasRedo);
                CanEditDocument.Value = editable;
            }
            if (!doc.IsNull)
            {
                doc.Get<CommandManager>().VersionChanged.Subscribe(_ => Refresh()).AddTo(listeners);
                doc.Get<SelectionManager>().IsPlayingOrScrubbing.Subscribe(_ => Refresh()).AddTo(listeners);
            }
            else Refresh();
        });
        Closed += (_, _) =>
        {
            documents.Dispose(); current.Dispose(); CanEditDocument.Dispose();
            foreach (var command in EditorCommands.Values) command.Dispose();
            AppPreference.InputMap.Changed -= RefreshGestures;
            Localizer.Current.PropertyChanged -= OnLanguageChanged;
            PropertyChanged -= OnExportChanged;
        };
        BuildPanelMenu();
        if (OperatingSystem.IsMacOS()) MacHelpMenu.Attach(this);
    }

    private void ActivateTool(object? sender, EventArgs e) =>
        ToolRouting.Selection.Select((ToolButton)((NativeMenuItem)sender!).CommandParameter!);
    private async void CloseDocument(object? sender, EventArgs e)
    {
        if (await EditorShortcuts.CanReplace(this, Document)) AppDocumentManager.Close();
    }
    private async void ExportImage(object? sender, EventArgs e) => await PngExportDialog.Open(this, Document, sequence: false);
    private async void ExportSequence(object? sender, EventArgs e) => await PngExportDialog.Open(this, Document, sequence: true);
    private async void ExportWeb(object? sender, EventArgs e) => await ExportFiles.ExportWeb(this, Document);
    private async void OpenBrushLibrary(object? sender, EventArgs e) => await App.Running.BrushLibrary.Open(this, Document);
    private async void OpenPenPressure(object? sender, EventArgs e)
    {
        using var panel = new PenPressurePanel();
        var dialog = new EditorDialog
        {
            Title = Localizer.Current["Global pen pressure…"], SizeToContent = SizeToContent.Width,
            Height = 660, MinWidth = 320, MinHeight = 360, Content = new ScrollViewer { Content = panel }
        };
        using var layout = panel.HasBrand.Skip(1).Subscribe(selected => dialog.ResizeContentWidth(selected ? 980 : null));
        await dialog.ShowFor(this, DialogKind.PenPressure);
    }
    private async void OpenShortcutSettings(object? sender, EventArgs e) => await new ShortcutSettingsWindow().ShowFor(this, DialogKind.Shortcuts);
    private async void OpenManual(object? sender, EventArgs e) => await Launcher.LaunchUriAsync(new("https://www.patreon.com/posts/143863276"));
    private async void ShowAbout(object? sender, EventArgs e) => await ShortcutDialogs.Message(this, $"Ciallo v{AppVersion.Release}\n\n{Localizer.Current["AboutDescription"]}");
    private async void CopyBugReport(object? sender, EventArgs e) => await MenuHelp.CopyReport(this);
    private async void OpenLogFolder(object? sender, EventArgs e) => await Launcher.LaunchDirectoryInfoAsync(new(Diagnostics.AppLog.DirectoryPath));
    private void ToggleFigureEight(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        ToolRouting.CurrentCanvas!.SetFigureEight(FigureEight.IsChecked == true);
    private void TraceRendering(object? sender, EventArgs e)
    {
        var viewport = ToolRouting.CurrentCanvas?.Viewport;
        Diagnostics.AppLog.TraceForOneMinute(viewport?.Origin.ViewportId ?? 0);
        viewport?.TraceCurrentPublication();
    }
    private async void ReportBug(object? sender, EventArgs e)
    {
        await MenuHelp.CopyReport(this);
        await Launcher.LaunchUriAsync(new("https://github.com/ShenCiao/Ciallo/issues/new"));
    }
    private void ResetPanelLayout(object? sender, EventArgs e) => ResetLayout();

    private void BuildPanelMenu()
    {
        var items = ((NativeMenu)Resources["PanelsMenu"]!).Items;
        foreach (var previous in items.OfType<NativeMenuItem>().Where(item => item.CommandParameter is DockTool).ToArray())
            items.Remove(previous);
        int index = 0;
        foreach (var tool in DockHost.MenuTools)
        {
            var item = new NativeMenuItem { ToggleType = MenuItemToggleType.CheckBox, CommandParameter = tool };
            item.Bind(NativeMenuItem.HeaderProperty, CompiledBinding.Create((DockTool t) => t.Title, source: tool));
            item.Bind(NativeMenuItem.IsCheckedProperty, CompiledBinding.Create((DockTool t) => t.IsOpen, source: tool, mode: BindingMode.OneWay));
            item.Click += (_, _) => tool.IsOpen = !tool.IsOpen;
            items.Insert(index++, item);
        }
    }
}
