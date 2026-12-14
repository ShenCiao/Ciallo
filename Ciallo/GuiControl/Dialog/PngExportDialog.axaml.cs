using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ciallo.Data;
using Ciallo.Imaging;
using Ciallo.Localization;
using Ciallo.Widget;
using Frent;

namespace Ciallo.GuiControl;

internal sealed partial class PngExportDialog : EditorDialog
{
    private readonly Entity _document;
    private readonly bool _sequence;
    private bool _exporting;

    public PngExportDialog()
    {
        InitializeComponent();
        var export = new Button { Content = Localizer.Current["Export…"] };
        export.Click += Export;
        ShortcutDialogs.AddActions(this, Actions, export);
    }

    private PngExportDialog(Entity document, bool sequence) : this()
    {
        _document = document;
        _sequence = sequence;
        if (sequence) Title = Localizer.Current["Export frame sequence…"];
        SequenceFields.IsVisible = sequence;
        BackgroundColor.Picker.PaletteDocument = document;
        Scale.ValueChanged += (_, _) => Refresh();
        Advanced.Expanded += (_, _) => Refresh();
        BackgroundColor.PropertyChanged += (_, e) => { if (e.Property == OptionalColorRow.ValueProperty) Refresh(); };
        Closing += (_, e) => { if (_exporting) e.Cancel = true; };
        Refresh();
    }

    internal static Task Open(Window owner, Entity document, bool sequence) =>
        new PngExportDialog(document, sequence).ShowFor(owner, sequence ? DialogKind.ExportSequence : DialogKind.ExportImage);

    private PixelSize? ScaledSize(Vector2 size)
    {
        if (Scale.Value is not { } scale || scale <= 0) return null;
        double w = Math.Round(size.X * (double)scale), h = Math.Round(size.Y * (double)scale);
        return w is >= 1 and <= int.MaxValue && h is >= 1 and <= int.MaxValue ? new((int)w, (int)h) : null;
    }

    private void Refresh()
    {
        var t = Localizer.Current;
        if (ScaledSize(_document.Get<DocumentSetting>().ArtboardBounds.Value.Size) is not { } size)
        {
            OutputSize.Text = t["Invalid export settings."];
            Advanced.IsVisible = false;
            return;
        }
        Advanced.IsVisible = true;
        OutputSize.Text = string.Format(t["{0:N0} × {1:N0} px"], size.Width, size.Height);
        if (!Advanced.IsExpanded) return;
        var job = PngExport.For(_document, "", size.Width, size.Height, _sequence) with { Background = BackgroundColor.Value };
        using var scene = new Rendering.CanvasScene();
        using var viewport = job.SetUp(_document, scene);
        var plan = PngTilePlan.For(size, viewport.Presentation);
        TileDetails.Text = string.Format(t["Tiles per frame: {0:N0} columns × {1:N0} rows, {2:N0} × {3:N0} px each."],
            plan.Columns, plan.Bands, plan.Tile.Width, plan.Tile.Height);
        BandDetails.Text = string.Format(t["Rendered one tile at a time in horizontal bands. CPU stitching buffer: {0:N1} MiB."],
            plan.BandBytes / 1048576d);
        MemoryDetails.Text = string.Format(t["Estimated GPU working memory: {0:N1} MiB ({1} layer targets, output and readback)."],
            plan.EstimatedGpuBytes / 1048576d, plan.WorkingTargets);
    }

    private async void Export(object? sender, RoutedEventArgs e)
    {
        var t = Localizer.Current;
        var settings = _document.Get<DocumentSetting>();
        if (ScaledSize(settings.ArtboardBounds.Value.Size) is not { } size || (_sequence && (StartNumber.Value is null ||
            ((Prefix.Text ?? "") + Suffix.Text).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)))
        {
            Status.Text = t["Invalid export settings."];
            Status.IsVisible = true;
            return;
        }

        string path;
        if (_sequence)
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new());
            if (folders.Count == 0) return;
            path = folders[0].Path.LocalPath;
        }
        else
        {
            if (await ExportFiles.PickFile(this, settings.Name.Value, "png", false) is not { } file) return;
            path = file;
        }

        var job = PngExport.For(_document, path, size.Width, size.Height, _sequence) with {
            Background = BackgroundColor.Value, Prefix = Prefix.Text ?? "", Suffix = Suffix.Text ?? "",
            StartNumber = (int)StartNumber.Value!.Value };
        _exporting = true;
        Settings.IsEnabled = Actions.IsEnabled = false;
        Status.Text = t["Exporting…"];
        Status.IsVisible = true;
        ExportProgress.Value = 0;
        ExportProgress.IsVisible = true;
        var progress = new Progress<double>(v => ExportProgress.Value = Math.Floor(v * 100));
        try { await job.SaveAsync(_document, progress); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = ex.Message; return; }
        finally
        {
            _exporting = false;
            Settings.IsEnabled = Actions.IsEnabled = true;
            ExportProgress.IsVisible = false;
        }
        Close();
    }
}
