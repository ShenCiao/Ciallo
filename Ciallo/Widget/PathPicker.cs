using Ciallo.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Ciallo.Widget;

public enum PathPickerMode { OpenFile, OpenFolder, SaveFile }

public class PathPicker : TemplatedControl
{
    public static readonly StyledProperty<string> PathProperty = AvaloniaProperty.Register<PathPicker, string>(nameof(Path), "", defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<string?> ErrorMessageProperty = AvaloniaProperty.Register<PathPicker, string?>(nameof(ErrorMessage));
    private Button? _browse;
    public string Path { get => GetValue(PathProperty); set => SetValue(PathProperty, value); }
    public string? ErrorMessage { get => GetValue(ErrorMessageProperty); private set => SetValue(ErrorMessageProperty, value); }
    public PathPickerMode FileMode { get; set; }
    public IReadOnlyList<FilePickerFileType>? FileTypes { get; set; }
    public string? DefaultPath { get; set; }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_browse is not null) _browse.Click -= Browse;
        base.OnApplyTemplate(e);
        _browse = e.NameScope.Get<Button>("PART_Browse");
        _browse.Click += Browse;
    }

    private async void Browse(object? sender, RoutedEventArgs e)
    {
        _browse!.IsEnabled = false;
        ErrorMessage = null;
        var storage = TopLevel.GetTopLevel(this)!.StorageProvider;
        try
        {
            var startPath = string.IsNullOrWhiteSpace(Path) ? DefaultPath : Path;
            IStorageFolder? start = null;
            if (!string.IsNullOrWhiteSpace(startPath))
            {
                var directory = System.IO.Directory.Exists(startPath) ? startPath : System.IO.Path.GetDirectoryName(startPath);
                if (!string.IsNullOrWhiteSpace(directory)) start = await storage.TryGetFolderFromPathAsync(directory);
            }
            start ??= await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Desktop);
            using var startLocation = start;
            IStorageItem? selected;
            switch (FileMode)
            {
                case PathPickerMode.OpenFolder:
                    selected = (await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Localizer.Current["Select a folder"], SuggestedStartLocation = start })).FirstOrDefault();
                    break;
                case PathPickerMode.SaveFile:
                    selected = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Localizer.Current["Save file"], SuggestedStartLocation = start, SuggestedFileName = System.IO.Path.GetFileName(Path), FileTypeChoices = FileTypes });
                    break;
                default:
                    selected = (await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Localizer.Current["Select a file"], SuggestedStartLocation = start, FileTypeFilter = FileTypes })).FirstOrDefault();
                    break;
            }
            if (selected is not null)
            {
                using (selected)
                {
                    var localPath = selected.TryGetLocalPath();
                    if (localPath is null) ErrorMessage = Localizer.Current["Select a file or folder on the local filesystem."];
                    else SetCurrentValue(PathProperty, localPath);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            Diagnostics.AppLog.Failed(ex, "Path.Pick");
            ErrorMessage = string.Format(Localizer.Current["Cannot select path: {0}"], ex.Message);
        }
        finally { _browse!.IsEnabled = true; }
    }
}



