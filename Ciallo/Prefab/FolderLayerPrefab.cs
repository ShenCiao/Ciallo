using Ciallo.Rendering;
using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

public sealed class FolderLayerPrefab(bool isCelFolder = false) : LayerPrefab(isCelFolder ? "CelFolder" : "Folder")
{
    private protected override LayerView CreateView(Entity target) => target.IsTrack() ? new CelFolderView(target) : new LayerView();

    protected override void AddLayerSetting(Entity target, Entity copyEntity)
    {
        if (copyEntity.IsNull)
        {
            target.Add(new FolderLayerSetting { IsCelFolder = isCelFolder });
            return;
        }

        var source = copyEntity.Get<FolderLayerSetting>();
        target.Add(new FolderLayerSetting
        {
            IsCelFolder = source.IsCelFolder,
            IsExpanded = { Value = source.IsExpanded.Value },
            PreferredNamesForCelSelection = { Value = source.PreferredNamesForCelSelection.Value },
        });
    }

    protected internal override void CreateRuntime(Entity target, Entity document)
    {
        base.CreateRuntime(target, document);
        if (target.IsTrack()) target.Add(new CelArchetypes(target));
    }

    /// <summary>Populate the new cel folder's empty exposure table after its children are attached.</summary>
    public static void CopyExposures(Entity target, Entity copyEntity, Func<Entity, Entity> remapReference)
    {
        var exposures = target.Get<FolderLayerSetting>().Exposures!;
        foreach (var (frame, cel) in copyEntity.Get<FolderLayerSetting>().Exposures!)
            exposures.Add(frame, cel == copyEntity ? target : remapReference(cel));
    }
}
