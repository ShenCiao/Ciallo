using Ciallo.Data;
using Ciallo.Prefab;
using Frent;

namespace Ciallo.Editor;

public static partial class AppDocumentManager
{
    /// <summary>Rebuild a working document from a loaded DataWorld. The caller retains ownership of the source.</summary>
    public static Entity CopyDataWorld(DataWorld source) => BuildWorkingDocument(target => Rebuild(source.Document, target));

    private static void Rebuild(Entity source, Entity target)
    {
        var map = new Dictionary<Entity, Entity> { [source] = target };
        Func<Entity, Entity> remap = e => e.IsNull ? Entity.Null : map[e];
        target.Get<DocumentSetting>().CopyFrom(source.Get<DocumentSetting>());
        target.Get<TimelineSetting>().CopyFrom(source.Get<TimelineSetting>());
        var colors = source.Get<ColorManager>();
        var newColors = target.Get<ColorManager>();
        newColors.CurrentColor.Value = colors.CurrentColor.Value;
        newColors.Swatches.Value = colors.Swatches.Value;
        var rootFolder = source.Get<FolderLayerSetting>();
        var newRootFolder = target.Get<FolderLayerSetting>();
        newRootFolder.IsExpanded.Value = rootFolder.IsExpanded.Value;
        newRootFolder.PreferredNamesForCelSelection.Value = rootFolder.PreferredNamesForCelSelection.Value;

        var brushes = source.Get<BrushManager>();
        target.Get<BrushManager>().CurrentStrokeRadius.Value = brushes.CurrentStrokeRadius.Value;
        foreach (var brush in brushes.StrokeBrushes)
            RestoreBrush(brush, new StrokeBrushPrefab());
        foreach (var brush in brushes.FillBrushes)
            RestoreBrush(brush, new FillBrushPrefab());

        void RestoreBrush(Entity brush, BrushPrefab prefab)
        {
            var restored = AddObject(target, prefab, copyEntity: brush);
            restored.Get<CommonBrushSetting>().IsVisible.Value = brush.Get<CommonBrushSetting>().IsVisible.Value;
            map.Add(brush, restored);
        }

        // Preorder preserves sibling order and prepares each parent before its children.
        foreach (var node in source.OwnedSubtree().Skip(1))
        {
            var parent = remap(node.ParentLayer());
            map.Add(node, AddObject(target, EntityPrefab.ForNode(node), parent, node, remap));
        }

        // Some references point forward or across branches; all their targets now exist.
        foreach (var (from, to) in map)
        {
            if (from.Has<CommonLayerSetting>() && !from.Mask().IsNull)
                to.Get<CommonLayerSetting>().Mask.Value = remap(from.Mask());
            if (from.Has<FolderLayerSetting>() && from.Get<FolderLayerSetting>().IsCelFolder)
                FolderLayerPrefab.CopyExposures(to, from, remap);
            if (from.Has<VectorFillLayerSetting>()) VectorFillLayerPrefab.CopyReferenceLayers(to, from, remap);
        }

        var selection = source.Get<SelectionManager>();
        var newSelection = target.Get<SelectionManager>();
        newSelection.SelectedLayers.Value = [.. selection.SelectedLayers.Value.Select(remap)];
        var activeTrack = newSelection.PrimaryLayer.Track();
        if (!activeTrack.IsNull)
            activeTrack.Get<FolderLayerSetting>().CelSelection.Value = activeTrack.CelPicks(newSelection.SelectedLayers.Value);
        newSelection.WorkingStrokeBrush.Value = remap(selection.WorkingStrokeBrush.Value);
        newSelection.WorkingFillBrush.Value = remap(selection.WorkingFillBrush.Value);
        newSelection.CurrentFrame.Value = selection.CurrentFrame.Value;
    }
}
