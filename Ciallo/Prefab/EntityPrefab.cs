using Ciallo.Data;
using Frent;

namespace Ciallo.Prefab;

/// <summary>Constructs one object on a caller-allocated entity. Tree placement belongs to the caller.</summary>
public abstract class EntityPrefab
{
    /// <summary>Create detached data. Copied brush references are retained unless remapped; null stays null.
    /// Folder exposures and fill-layer references are populated separately once the destination layers are ready.</summary>
    public abstract void CreateData(Entity target, Entity copyEntity = default, Func<Entity, Entity>? remapReference = null);

    /// <summary>Run once on a fresh target, before its first EnterDocument.</summary>
    public void Instantiate(Entity target, Entity document, Entity copyEntity = default, Func<Entity, Entity>? remapReference = null)
    {
        CreateData(target, copyEntity, remapReference);
        CreateRuntime(target, document);
    }

    protected internal virtual void CreateRuntime(Entity target, Entity document) { }

    // A validated file already has its tree and brush lists. Bind it in place for standalone export.
    internal static void RestoreForExport(Entity document)
    {
        var brushes = document.Get<BrushManager>();
        foreach (var brush in brushes.StrokeBrushes) new StrokeBrushPrefab().CreateRuntime(brush, document);
        foreach (var brush in brushes.FillBrushes) new FillBrushPrefab().CreateRuntime(brush, document);
        foreach (var child in document.Node().Children) Restore(child);

        document.Add(new Rendering.DocumentView(document));

        void Restore(Entity entity)
        {
            ForNode(entity).CreateRuntime(entity, document);
            if (entity.Has<CommonLayerSetting>() && !entity.Mask().IsNull) Restore(entity.Mask());
            var children = entity.Node().Children;
            if (children.Count != 0 && entity.Has<VectorFillLayerSetting>())
                entity.Get<Ciallo.Geometry.LayerStrokeTopology>().PrepareSnapshot();
            foreach (var child in children) Restore(child);
        }
    }

    // Enter/leave are paired. Re-entering after undo keeps the entity and its components.
    public virtual void EnterDocument(Entity target, Entity document) => target.Tag<ToSerializeTag>();
    public virtual void LeaveDocument(Entity target, Entity document) => target.Untag<ToSerializeTag>();

    internal static EntityPrefab ForNode(Entity node)
    {
        if (node.Has<StrokeSetting>()) return new StrokePrefab();
        if (node.Has<FolderLayerSetting>()) return new FolderLayerPrefab();
        if (node.IsMask()) return new LayerMaskPrefab();
        if (node.Has<ShapeLayerSetting>()) return new ShapeLayerPrefab();
        if (node.Has<ImageLayerSetting>()) return new ImageLayerPrefab();
        if (node.Has<VectorFillLayerSetting>()) return new VectorFillLayerPrefab();
        if (node.Has<FilledPolygonSetting>()) return new FilledPolygonPrefab();
        if (node.Has<VectorFillMarkerSetting>()) return new VectorFillMarkerPrefab();
        throw new InvalidOperationException($"No document prefab for tree node {node}.");
    }
}
