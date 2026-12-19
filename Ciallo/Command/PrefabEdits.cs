using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Prefab;
using Frent;
using R3;

namespace Ciallo.Command;

public static class PrefabEdits
{
    public static CommandBuffer AddStrokeBrush(this CommandBuffer buffer, string name = "", int at = -1, Entity copy = default) =>
        buffer.AddStrokeBrush(out _, name, at, copy);

    public static CommandBuffer AddStrokeBrush(this CommandBuffer buffer, out Entity entity, string name = "", int at = -1, Entity copy = default, StrokeBrushSetting? source = null)
    {
        buffer.CreateEntity(out entity, new StrokeBrushPrefab(name, source), copy);
        var brush = entity;
        return buffer.Record(recording => recording.Activate(brush)).InDocument(document =>
            CommandBuffer.Group().Insert(document.Get<BrushManager>().StrokeBrushes, at, brush));
    }

    public static CommandBuffer AddFillBrush(this CommandBuffer buffer, string name = "", int at = -1, Entity copy = default) =>
        buffer.AddFillBrush(out _, name, at, copy);

    public static CommandBuffer AddFillBrush(this CommandBuffer buffer, out Entity entity, string name = "", int at = -1, Entity copy = default)
    {
        buffer.CreateEntity(out entity, new FillBrushPrefab(name), copy);
        var brush = entity;
        return buffer.Record(recording => recording.Activate(brush)).InDocument(document =>
            CommandBuffer.Group().Insert(document.Get<BrushManager>().FillBrushes, at, brush));
    }

    public static CommandBuffer CreateFolderLayer(this CommandBuffer buffer, out Entity layer, bool isCelFolder = false, Entity copy = default) =>
        buffer.CreateEntity(out layer, new FolderLayerPrefab(isCelFolder), copy);

    public static CommandBuffer AddFolderLayer(this CommandBuffer buffer, Entity parent = default, bool isCelFolder = false, int at = -1, Entity copy = default) =>
        buffer.AddFolderLayer(out _, parent, isCelFolder, at, copy);

    public static CommandBuffer AddFolderLayer(this CommandBuffer buffer, out Entity layer, Entity parent = default, bool isCelFolder = false, int at = -1, Entity copy = default) =>
        buffer.CreateFolderLayer(out layer, isCelFolder, copy).PlaceAt(parent, layer, at);

    public static CommandBuffer AddLayerMask(this CommandBuffer buffer, out Entity mask, Entity owner, Entity copy = default)
    {
        buffer.CreateEntity(out mask, new LayerMaskPrefab(), copy);
        var created = mask;
        return buffer.Record(recording => recording.Activate(created)).Set(owner.Get<CommonLayerSetting>().Mask, created);
    }

    public static CommandBuffer MoveLayerMask(this CommandBuffer buffer, Entity source, Entity destination) =>
        buffer.Set(source.Get<CommonLayerSetting>().Mask, Entity.Null)
            .Set(destination.Get<CommonLayerSetting>().Mask, source.Mask());

    internal static Entity DuplicateLayer(this CommandBuffer buffer, Entity source, Entity destination)
    {
        var copies = new Dictionary<Entity, Entity>();
        foreach (var node in source.OwnedSubtree())
        {
            Entity copy;
            if (node.IsMask())
                buffer.AddLayerMask(out copy, node == source ? destination : copies[node.OwnerOrSelf()], node);
            else
            {
                buffer.CreateEntity(out copy, EntityPrefab.ForNode(node), node);
                buffer.Place(node == source ? destination : copies[node.ParentLayer()], copy);
            }
            copies.Add(node, copy);
        }

        foreach (var (node, copy) in copies)
        {
            if (node.Has<VectorFillLayerSetting>())
                foreach (var reference in node.Get<VectorFillLayerSetting>().ReferenceLayers)
                    buffer.Include(copy.Get<VectorFillLayerSetting>().ReferenceLayers, copies.GetValueOrDefault(reference, reference));
            if (node.IsTrack())
                foreach (var (key, cel) in node.Get<FolderLayerSetting>().Exposures!)
                    buffer.Put(copy.Get<FolderLayerSetting>().Exposures!, key, copies[cel]);
        }
        return copies[source];
    }

    public static CommandBuffer CreateShapeLayer(this CommandBuffer buffer, out Entity layer, Entity copy = default) =>
        buffer.CreateEntity(out layer, new ShapeLayerPrefab(), copy);

    public static CommandBuffer AddShapeLayer(this CommandBuffer buffer, Entity parent = default, int at = -1, Entity copy = default) =>
        buffer.AddShapeLayer(out _, parent, at, copy);

    public static CommandBuffer AddShapeLayer(this CommandBuffer buffer, out Entity layer, Entity parent = default, int at = -1, Entity copy = default) =>
        buffer.CreateShapeLayer(out layer, copy).PlaceAt(parent, layer, at);

    public static CommandBuffer CreateImageLayer(this CommandBuffer buffer, out Entity layer, ImageTexture? image = null, Entity copy = default) =>
        buffer.CreateEntity(out layer, new ImageLayerPrefab(image), copy);

    public static CommandBuffer AddImageLayer(this CommandBuffer buffer, Entity parent = default, ImageTexture? image = null, int at = -1, Entity copy = default) =>
        buffer.AddImageLayer(out _, parent, image, at, copy);

    public static CommandBuffer AddImageLayer(this CommandBuffer buffer, out Entity layer, Entity parent = default, ImageTexture? image = null, int at = -1, Entity copy = default) =>
        buffer.CreateImageLayer(out layer, image, copy).PlaceAt(parent, layer, at);

    public static CommandBuffer CreateVectorFillLayer(this CommandBuffer buffer, out Entity layer, Entity copy = default) =>
        buffer.CreateEntity(out layer, new VectorFillLayerPrefab(), copy);

    public static CommandBuffer AddVectorFillLayer(this CommandBuffer buffer, Entity parent = default, int at = -1, Entity copy = default) =>
        buffer.AddVectorFillLayer(out _, parent, at, copy);

    public static CommandBuffer AddVectorFillLayer(this CommandBuffer buffer, out Entity layer, Entity parent = default, int at = -1, Entity copy = default) =>
        buffer.CreateVectorFillLayer(out layer, copy).PlaceAt(parent, layer, at);

    public static CommandBuffer CreateStroke(this CommandBuffer buffer, out Entity shape, Entity brush = default, Vector4? color = null,
        Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.CreateEntity(out shape, new StrokePrefab(brush, color), copy, remapReference);

    public static CommandBuffer AddStroke(this CommandBuffer buffer, Entity parent, Entity brush = default, Vector4? color = null,
        int at = -1, Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.AddStroke(out _, parent, brush, color, at, copy, remapReference);

    public static CommandBuffer AddStroke(this CommandBuffer buffer, out Entity shape, Entity parent, Entity brush = default, Vector4? color = null,
        int at = -1, Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.CreateStroke(out shape, brush, color, copy, remapReference).PlaceAt(parent, shape, at);

    public static CommandBuffer CreateFilledPolygon(this CommandBuffer buffer, out Entity shape, Entity brush = default, Vector4? color = null,
        Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.CreateEntity(out shape, new FilledPolygonPrefab(brush, color), copy, remapReference);

    public static CommandBuffer AddFilledPolygon(this CommandBuffer buffer, Entity parent, Entity brush = default, Vector4? color = null,
        int at = -1, Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.AddFilledPolygon(out _, parent, brush, color, at, copy, remapReference);

    public static CommandBuffer AddFilledPolygon(this CommandBuffer buffer, out Entity shape, Entity parent, Entity brush = default, Vector4? color = null,
        int at = -1, Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.CreateFilledPolygon(out shape, brush, color, copy, remapReference).PlaceAt(parent, shape, at);

    public static CommandBuffer CreateVectorFillMarker(this CommandBuffer buffer, out Entity shape, Entity brush = default, Vector4? color = null,
        Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.CreateEntity(out shape, new VectorFillMarkerPrefab(brush, color), copy, remapReference);

    public static CommandBuffer AddVectorFillMarker(this CommandBuffer buffer, Entity parent, Entity brush = default, Vector4? color = null,
        int at = -1, Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.AddVectorFillMarker(out _, parent, brush, color, at, copy, remapReference);

    public static CommandBuffer AddVectorFillMarker(this CommandBuffer buffer, out Entity shape, Entity parent, Entity brush = default, Vector4? color = null,
        int at = -1, Entity copy = default, Func<Entity, Entity>? remapReference = null) =>
        buffer.CreateVectorFillMarker(out shape, brush, color, copy, remapReference).PlaceAt(parent, shape, at);

    public static CommandBuffer Delete(this CommandBuffer buffer, IEnumerable<Entity> targets) => buffer.Delete(targets.ToImmutableArray());

    public static CommandBuffer Delete(this CommandBuffer buffer, params ImmutableArray<Entity> targets) => buffer.InDocument(document =>
    {
        var steps = CommandBuffer.Group();
        var nodes = new List<Entity>();
        var brushes = CommandBuffer.Group();
        foreach (var entity in targets.Distinct())
        {
            entity.RequireSameDocument(document);
            if (entity == document) throw new InvalidOperationException("Cannot delete the document root.");
            if (entity.Has<LayerTreeNode>()) nodes.Add(entity);
            else if (entity.Has<StrokeBrushSetting>()) brushes.Then(() => DeleteStrokeBrush(document, entity));
            else if (entity.Has<FillBrushSetting>()) brushes.Then(() => DeleteFillBrush(document, entity));
            else throw new InvalidOperationException($"No document prefab for entity {entity}.");
        }
        LayerEdits.DeleteNodes(steps, document, nodes);
        return steps.Then(brushes);
    });

    private static CommandBuffer DeleteStrokeBrush(Entity document, Entity brush)
    {
        var steps = CommandBuffer.Group();
        var palette = document.Get<BrushManager>().StrokeBrushes;
        int index = palette.IndexOf(brush);
        SelectNeighborIfWorking(steps, palette, index, document.Get<SelectionManager>().WorkingStrokeBrush);
        ClearBrushReferences<StrokeSetting>(steps, brush, s => s.Brush);
        return steps.RemoveAt(palette, index).Decommission(brush);
    }

    private static CommandBuffer DeleteFillBrush(Entity document, Entity brush)
    {
        var steps = CommandBuffer.Group();
        var palette = document.Get<BrushManager>().FillBrushes;
        int index = palette.IndexOf(brush);
        SelectNeighborIfWorking(steps, palette, index, document.Get<SelectionManager>().WorkingFillBrush);
        ClearBrushReferences<FilledPolygonSetting>(steps, brush, s => s.BrushE);
        ClearBrushReferences<VectorFillMarkerSetting>(steps, brush, s => s.BrushE);
        return steps.RemoveAt(palette, index).Decommission(brush);
    }

    private static void SelectNeighborIfWorking(CommandBuffer steps, IList<Entity> palette, int index, ReactiveProperty<Entity> working)
    {
        if (working.Value != palette[index]) return;
        var next = Entity.Null;
        if (index + 1 < palette.Count) next = palette[index + 1];
        else if (index > 0) next = palette[index - 1];
        steps.Set(working, next);
    }

    private static void ClearBrushReferences<T>(CommandBuffer steps, Entity brush, Func<T, ReactiveProperty<Entity>> get) where T : class
    {
        foreach (var entity in brush.World.CreateQuery().With<T>().Tagged<ToSerializeTag>().Build().EnumerateWithEntities())
        {
            var property = get(entity.Get<T>());
            if (property.Value == brush) steps.Set(property, Entity.Null);
        }
    }

    internal static void RequireSameDocument(this Entity entity, Entity document)
    {
        if (entity.World != document.World) throw new InvalidOperationException("The target belongs to a different document.");
    }

    internal static CommandBuffer Decommission(this CommandBuffer buffer, Entity entity) =>
        buffer.RecordAtom(() => new Reversible(() => entity.Untag<ToSerializeTag>(), () => entity.Tag<ToSerializeTag>(),
            applied => { if (applied) entity.Delete(); }));
}
