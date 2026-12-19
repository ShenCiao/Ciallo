using System.Numerics;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Imaging;
using Frent;

namespace Ciallo.GuiControl;

internal sealed partial class LayerActions
{
    // Keep a sibling, not an integer index, while files are being decoded.
    internal readonly record struct ImageSlot(Entity Parent, Entity Sibling, bool After);

    internal ImageSlot? SelectedImageSlot()
    {
        var target = Selection.PrimaryLayer.OwnerOrSelf();
        return target.IsNull || target.Has<FolderLayerSetting>()
            ? ImagePosition(target.IsNull ? Document : target, LayerDropZone.Inside, append: true)
            : ImagePosition(target, LayerDropZone.Above);
    }

    internal ImageSlot? ImagePosition(Entity target, LayerDropZone zone, bool append = false)
    {
        if (Selection.IsPlayingOrScrubbing.Value) return null;
        if (zone != LayerDropZone.Inside)
        {
            var parent = target.ParentLayer();
            return parent.IsTrack() ? null : new(parent, target, zone == LayerDropZone.Above);
        }
        if (target.IsTrack())
        {
            var cel = target.Exposed(Frame);
            if (cel.IsNull || cel == target || !cel.Has<FolderLayerSetting>()) return null;
            target = cel;
        }
        return new(target, default, append);
    }

    internal async Task ImportImages(Window owner, IReadOnlyList<IStorageFile> files, ImageSlot slot, Vector2 center = default)
    {
        var images = new List<ImportedImage>(files.Count);
        try
        {
            foreach (var file in files) images.Add(await ImportedImage.Read(file));
        }
        catch (InvalidDataException ex)
        {
            if (owner.IsVisible) await ShortcutDialogs.Message(owner, ex.Message);
            return;
        }
        if (AppDocumentManager.WorkingDocument.CurrentValue != Document || Selection.IsPlayingOrScrubbing.Value) return;
        if (slot.Parent != Document && !(slot.Parent.IsAlive && slot.Parent.Tagged<ToSerializeTag>())) return;
        if (!slot.Sibling.IsNull && !(slot.Sibling.IsAlive && slot.Sibling.ParentLayer() == slot.Parent)) return;
        InsertImages(images, slot, center);
    }

    private void InsertImages(IReadOnlyList<ImportedImage> images, ImageSlot slot, Vector2 center)
    {
        using var cmd = Begin("Import image layer");
        var layers = new Entity[images.Count];
        for (int i = 0; i < layers.Length; i++)
        {
            var image = images[i];
            cmd.CreateImageLayer(out var layer, image.Texture)
                .Set(layer.Get<CommonLayerSetting>().Name, image.Name)
                .Set(layer.Get<ImageLayerSetting>().ImageTransform, Matrix3x2.CreateTranslation(center));
            layers[i] = layer;
        }
        if (slot.Sibling.IsNull) cmd.PlaceAt(slot.Parent, layers, slot.After ? -1 : 0);
        else if (slot.After) cmd.PlaceAfter(slot.Sibling, layers);
        else cmd.PlaceBefore(slot.Sibling, layers);
        cmd.SelectLayers([layers[^1]], true).Commit();
    }
}
