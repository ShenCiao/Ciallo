using Ciallo.Command;
using Ciallo.Editor;
using Ciallo.Imaging;
using Ciallo.Localization;
using Avalonia;
using Avalonia.Controls;
using Ciallo.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo.GuiControl;

public sealed partial class LayerPanel : UserControl
{
    private DocumentPanels _panels = null!;
    internal LayerActions Actions => _panels.Actions;
    private bool _sync;

    public LayerPanel()
    {
        InitializeComponent();
        PreviewDocument.Attach(this, doc => new DocumentPanels(doc, layerPanel: this), () => _panels is null);
        NewShape.Click += (_, _) => Actions.Add(Actions.Selection.PrimaryLayer);
        NewFolder.Click += (_, _) => Actions.Add(Actions.Selection.PrimaryLayer, folder: true);
        Import.Click += async (_, _) => await ImportImage();
        DeleteLayers.Click += (_, _) => Actions.Structure("Delete Layers", Actions.Selection.SelectedLayers.Value);
        ClippingMask.Click += (_, _) =>
            Actions.Edit(
                "Layer Clipping Mask",
                Actions.Selection.SelectedLayers.Value,
                s => s.ClippingMask,
                ClippingMask.IsChecked == true
            );
    }

    internal void Bind(DocumentPanels panels, CompositeDisposable bindings)
    {
        _panels = panels;
        Mark.PaletteDocument = panels.Actions.Document;
        Layers.Bind(panels);
        ExternalFileDrop.Attach(this, (files, e) =>
        {
            if (!files.Images || Layers.ImageSlotAt(e.GetPosition(Layers)) is not { } slot) return null;
            return () => panels.Actions.ImportImages((Window)TopLevel.GetTopLevel(this)!, files.Files, slot);
        }, active => { if (!active) Layers.ClearDropHint(); }).AddTo(bindings);
        Actions.Selection.IsPlayingOrScrubbing.Subscribe(_ => Import.IsEnabled = Actions.SelectedImageSlot().HasValue).AddTo(bindings);
        Actions.Selection.SelectedLayers.Subscribe(_ =>
        {
            OpacitySlider.CancelTextEdit();
            Mark.CloseEditor();
        }).AddTo(bindings);
        Blend.GetObservable(ComboBox.SelectedValueProperty).ToObservable().Skip(1).Subscribe(value =>
        {
            if (!_sync && value is LayerBlendMode mode)
                Actions.Edit("Layer Blend Mode", Actions.Selection.SelectedLayers.Value, s => s.BlendMode, mode);
        }).AddTo(bindings);
        OpacitySlider
            .GetObservable(NumberSlider.ValueProperty)
            .ToObservable()
            .Skip(1)
            .Subscribe(v =>
            {
                if (!_sync)
                    Actions.Edit(
                        "Layer Opacity",
                        Actions.Selection.SelectedLayers.Value,
                        s => s.Opacity,
                        (float)v,
                        CommitPolicy.Coalesce(OpacitySlider)
                    );
            })
            .AddTo(bindings);
        Mark.GetObservable(NullableColorPickerButton.ValueProperty).ToObservable().Skip(1).Subscribe(color =>
        {
            if (_sync) return;
            var selection = Actions.Selection;
            if (selection.PrimaryLayer.Get<CommonLayerSetting>().MarkColor.Value.HasValue != color.HasValue)
                Actions.SetMarkEnabled(color);
            else
                Actions.Edit("Layer Mark Color", selection.SelectedLayers.Value, s => s.MarkColor, color, CommitPolicy.Coalesce(Mark));
        }).AddTo(bindings);
    }

    internal void Unbind()
    {
        Layers.Unbind();
        _panels = null!;
    }

    private async Task ImportImage()
    {
        var actions = Actions;
        if (actions.SelectedImageSlot() is not { } slot) return;
        var owner = (Window)TopLevel.GetTopLevel(this)!;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = Localizer.Current["Import image layer"], FileTypeFilter = [ImportedImage.FileType], AllowMultiple = true,
        });
        try
        {
            if (files.Count != 0 && actions.Document == AppDocumentManager.WorkingDocument.CurrentValue)
                await actions.ImportImages(owner, files, slot);
        }
        finally { foreach (var file in files) file.Dispose(); }
    }

    internal void Refresh()
    {
        var primary = Actions.Selection.PrimaryLayer;
        _sync = true;
        Import.IsEnabled = Actions.SelectedImageSlot().HasValue;
        var hasLayer = !primary.IsNull;
        Properties.IsEnabled = ClippingMask.IsEnabled = hasLayer;
        var settings = hasLayer ? primary.Get<CommonLayerSetting>() : null;
        OpacitySlider.Value = settings?.Opacity.Value ?? 0;
        Mark.Value = settings?.MarkColor.Value;
        ClippingMask.IsChecked = settings?.ClippingMask.Value ?? false;
        var mode = settings?.BlendMode.Value;
        Blend.SelectedValue = Actions.Selection.SelectedLayers.Value.All(layer => layer.Get<CommonLayerSetting>().BlendMode.Value == mode)
            ? mode : null;
        _sync = false;
    }
}
