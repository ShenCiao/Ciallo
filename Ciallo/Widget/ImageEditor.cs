using Ciallo.Imaging;
using Ciallo.Localization;
using Ciallo.GuiControl;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ciallo.Data;

namespace Ciallo.Widget;

public class ImageEditor : TemplatedControl
{
    public static readonly StyledProperty<ImageTexture?> ValueProperty = AvaloniaProperty.Register<ImageEditor, ImageTexture?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<string?> ErrorMessageProperty = AvaloniaProperty.Register<ImageEditor, string?>(nameof(ErrorMessage));
    private Button? _empty, _load, _clear, _rotate, _invert;
    private Image? _preview;
    public ImageTexture? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string? ErrorMessage { get => GetValue(ErrorMessageProperty); private set => SetValue(ErrorMessageProperty, value); }
    public bool LoadAsBrushMask { get; set; }

    private bool _loading;

    public ImageEditor() => ExternalFileDrop.Attach(this, (files, _) =>
        !_loading && files.Images && files.Files is [var file] ? () => LoadFile(file) : null,
        over => PseudoClasses.Set(":filedrop", over));

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_load is not null)
        {
            _empty!.Click -= Load;
            _load.Click -= Load;
            _clear!.Click -= Clear;
            _rotate!.Click -= Rotate;
            _invert!.Click -= Invert;
        }
        base.OnApplyTemplate(e);
        _load = e.NameScope.Get<Button>("PART_Load");
        _clear = e.NameScope.Get<Button>("PART_Clear");
        _rotate = e.NameScope.Get<Button>("PART_Rotate");
        _invert = e.NameScope.Get<Button>("PART_Invert");
        _preview = e.NameScope.Get<Image>("PART_Preview");
        _empty = e.NameScope.Get<Button>("PART_Empty");
        _empty.Click += Load;
        _load.Click += Load;
        _clear.Click += Clear;
        _rotate.Click += Rotate;
        _invert.Click += Invert;
        RefreshPreview();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty) RefreshPreview();
    }

    private void RefreshPreview()
    {
        if (_preview is null) return;
        _clear!.IsEnabled = _rotate!.IsEnabled = _invert!.IsEnabled = Value is not null;
        _preview.Source = Value;
    }

    private void Clear(object? sender, RoutedEventArgs e) { ErrorMessage = null; SetCurrentValue(ValueProperty, null); }
    private void Rotate(object? sender, RoutedEventArgs e) => SetCurrentValue(ValueProperty, Value!.RotateClockwise());
    private void Invert(object? sender, RoutedEventArgs e) => SetCurrentValue(ValueProperty, Value!.InvertRgb());

    private async void Load(object? sender, RoutedEventArgs e)
    {
        var storage = TopLevel.GetTopLevel(this)!.StorageProvider;
        IReadOnlyList<IStorageFile> files;
        try
        {
            files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Localizer.Current["Load image"], FileTypeFilter = [ImportedImage.FileType],
            });
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            Diagnostics.AppLog.Failed(ex, "Image.PickFile");
            ErrorMessage = string.Format(Localizer.Current["Cannot load image: {0}"], ex.Message);
            return;
        }
        if (files.Count == 0) return;
        using var file = files[0];
        await LoadFile(file);
    }

    private async Task LoadFile(IStorageFile file)
    {
        var target = DataContext;
        _loading = true;
        _load!.IsEnabled = _empty!.IsEnabled = false;
        ErrorMessage = null;
        try
        {
            var image = await ImportedImage.Read(file, LoadAsBrushMask);
            if (this.IsAttachedToVisualTree() && ReferenceEquals(target, DataContext)) SetCurrentValue(ValueProperty, image.Texture);
        }
        catch (InvalidDataException ex) { if (ReferenceEquals(target, DataContext)) ErrorMessage = ex.Message; }
        finally { _loading = false; _load.IsEnabled = _empty.IsEnabled = true; }
    }
}
