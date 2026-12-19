using Ciallo.Geometry;
using Frent;

namespace Ciallo.Data;

internal static class DocumentDataValidation
{
    public static (int Layers, int Strokes, int Fills, int Markers) Validate(DataWorld data)
    {
        var root = data.Document;
        var entities = new HashSet<Entity>();
        foreach (var entity in data.World.CreateQuery().Tagged<ToSerializeTag>().Build().EnumerateWithEntities())
            entities.Add(entity);
        Require(entities.Contains(root), "The document must be persisted.");
        Require(root.Has<DocumentSetting>() && root.Has<LayerTreeNode>() && root.Has<FolderLayerSetting>() &&
            root.Has<SelectionManager>() && root.Has<BrushManager>() && root.Has<ColorManager>() && root.Has<TimelineSetting>(),
            "Missing document components.");
        var settings = root.Get<DocumentSetting>();
        var size = settings.ArtboardBounds.Value.Size;
        Require(settings.DocumentId.Value != Guid.Empty && float.IsFinite(size.X) && size.X > 0 && float.IsFinite(size.Y) && size.Y > 0, "Invalid document identity or reference size.");
        Require(root.Get<LayerTreeNode>().ParentValue.IsNull && !root.Get<FolderLayerSetting>().IsCelFolder,
            "Invalid document tree root.");
        var timeline = root.Get<TimelineSetting>();
        Require(float.IsFinite(timeline.FrameRate.Value) && timeline.FrameRate.Value > 0 &&
            timeline.PlaybackStart.Value < timeline.PlaybackEnd.Value, "Invalid playback settings.");
        var brushes = root.Get<BrushManager>();
        Require(float.IsFinite(brushes.CurrentStrokeRadius.Value) && brushes.CurrentStrokeRadius.Value > 0, "Invalid working radius.");
        var brushEntities = new HashSet<Entity>();
        foreach (var e in brushes.StrokeBrushes) { Reference<StrokeBrushSetting>(e); Require(brushEntities.Add(e), "Duplicate brush."); }
        foreach (var e in brushes.FillBrushes) { Reference<FillBrushSetting>(e); Require(brushEntities.Add(e), "Duplicate brush."); }

        int layerCount = 0, strokes = 0, fills = 0, markers = 0;
        var visited = new HashSet<Entity>();
        var pending = new Stack<(Entity Entity, bool InCelFolder)>();
        pending.Push((root, false));
        while (pending.TryPop(out var entry))
        {
            var entity = entry.Entity;
            Require(entities.Contains(entity) && entity.Has<LayerTreeNode>() && visited.Add(entity),
                "The layer tree has a missing node, cycle or repeated child.");
            var node = entity.Get<LayerTreeNode>();
            bool isFolder = entity.Has<FolderLayerSetting>();
            bool isShapeLayer = entity.Has<ShapeLayerSetting>();
            bool isFillLayer = entity.Has<VectorFillLayerSetting>();
            bool isImageLayer = entity.Has<ImageLayerSetting>();
            int layers = Count(isFolder, isShapeLayer, isFillLayer, isImageLayer);
            int shapes = Count(entity.Has<StrokeSetting>(), entity.Has<FilledPolygonSetting>(), entity.Has<VectorFillMarkerSetting>());
            bool isMask = entity.IsMask();
            Require(entity.Has<CommonLayerSetting>() == (entity != root && layers == 1 && !isMask),
                "Only ordinary layers have common layer settings.");
            if (isMask)
                Require(isShapeLayer && !entity.Has<CommonLayerSetting>() && node.ParentValue.IsNull, "Invalid layer mask.");
            if (entity.Has<CommonLayerSetting>() && !entity.Mask().IsNull)
            {
                Reference<LayerMaskSetting>(entity.Mask());
                pending.Push((entity.Mask(), entry.InCelFolder));
            }
            Require((layers == 1 && shapes == 0) ||
                (layers == 0 && shapes == 1 && entity.Has<ShapeSetting>() && entity.Has<SampledPolyline>()),
                "A layer, stroke, fill, or fill marker has missing or conflicting data.");
            bool isCelFolder = isFolder && entity.Get<FolderLayerSetting>().IsCelFolder;
            Require(!isCelFolder || !entry.InCelFolder, "Cel folders cannot be nested.");
            if (isFolder)
            {
                var exposures = entity.Get<FolderLayerSetting>().Exposures;
                if (exposures is not null)
                    foreach (var exposed in exposures.Values)
                        Require(exposed == entity || node.Children.Contains(exposed), "An exposure must reference a direct cel or its own blank.");
            }
            if (isFillLayer)
                foreach (var reference in entity.Get<VectorFillLayerSetting>().ReferenceLayers)
                {
                    Reference<ShapeLayerSetting>(reference);
                    Require(!reference.IsMask(), "A vector fill cannot reference a mask.");
                }
            if (entity.Has<StrokeSetting>()) { ++strokes; OptionalBrush<StrokeBrushSetting>(entity.Get<StrokeSetting>().Brush.Value); }
            if (entity.Has<FilledPolygonSetting>()) { ++fills; OptionalBrush<FillBrushSetting>(entity.Get<FilledPolygonSetting>().BrushE.Value); }
            if (entity.Has<VectorFillMarkerSetting>()) { ++markers; OptionalBrush<FillBrushSetting>(entity.Get<VectorFillMarkerSetting>().BrushE.Value); }
            if (layers == 1 && entity != root) ++layerCount;
            foreach (var child in node.Children.Reverse())
            {
                Reference<LayerTreeNode>(child);
                Require(child.Get<LayerTreeNode>().ParentValue == entity, "Inconsistent parent and children.");
                Require(isFolder ? child.Has<CommonLayerSetting>() :
                    isShapeLayer ? child.Has<StrokeSetting>() || child.Has<FilledPolygonSetting>() :
                    isFillLayer && child.Has<VectorFillMarkerSetting>(), "Invalid child for this layer type.");
                pending.Push((child, entry.InCelFolder || isCelFolder));
            }
        }
        foreach (var entity in entities)
        {
            if (entity.Has<SampledPolyline>()) ValidateSamples(entity);
            Require(visited.Contains(entity) != brushEntities.Contains(entity), "Persisted entity is orphaned or is both a brush and a tree node.");
            Require(brushEntities.Contains(entity)
                ? entity.Has<CommonBrushSetting>() && Count(entity.Has<StrokeBrushSetting>(), entity.Has<FillBrushSetting>()) == 1 &&
                    !entity.Has<LayerTreeNode>() && !entity.Has<LayerMaskSetting>() && !entity.Has<CommonLayerSetting>() && !entity.Has<ShapeSetting>() &&
                    !entity.Has<StrokeSetting>() && !entity.Has<FilledPolygonSetting>() && !entity.Has<VectorFillMarkerSetting>()
                : !entity.Has<CommonBrushSetting>() && !entity.Has<StrokeBrushSetting>() && !entity.Has<FillBrushSetting>(), "Invalid brush component combination.");
            Require(entity == root || !(entity.Has<DocumentSetting>() || entity.Has<SelectionManager>() ||
                entity.Has<BrushManager>() || entity.Has<ColorManager>() || entity.Has<TimelineSetting>()), "Duplicate document singleton.");
            if (entity.Has<StrokeBrushSetting>())
            {
                var brush = entity.Get<StrokeBrushSetting>();
                Require(NaturalCubicSpline.IsValidMapping(brush.Pressure2RadiusCurve.Value) &&
                    NaturalCubicSpline.IsValidMapping(brush.Pressure2FlowCurve.Value) &&
                    NaturalCubicSpline.IsValidMapping(brush.DiskOpacityCurve.Value) &&
                    NaturalCubicSpline.IsValidMapping(brush.FalloffCurve.Value), "Invalid brush mapping curve.");
                Require(brush.IndependentRadius.Value is null or > 0, "Invalid independent brush radius.");
            }
        }
        var selection = root.Get<SelectionManager>();
        var selected = new HashSet<Entity>();
        foreach (var layer in selection.SelectedLayers.Value)
        {
            Reference<LayerTreeNode>(layer);
            Require(layer.Has<CommonLayerSetting>() || layer.IsMask(), "Invalid selected layer.");
            Require(visited.Contains(layer) && selected.Add(layer), "Invalid or repeated selected layer.");
        }
        OptionalBrush<StrokeBrushSetting>(selection.WorkingStrokeBrush.Value);
        OptionalBrush<FillBrushSetting>(selection.WorkingFillBrush.Value);

        return (layerCount, strokes, fills, markers);

        void Reference<T>(Entity entity)
        {
            Require(entities.Contains(entity) && entity.Has<T>(), "Missing or incorrectly typed document reference.");
        }
        void OptionalBrush<T>(Entity entity)
        {
            if (entity.IsNull) return;
            Reference<T>(entity);
            Require(brushEntities.Contains(entity), "Referenced brush is absent from the document brush list.");
        }
    }

    private static void ValidateSamples(Entity entity)
    {
        var samples = entity.Get<SampledPolyline>();
        int count = samples.Count;
        Require(samples.Radii.Value.Length is 0 || samples.Radii.Value.Length == count, "Mismatched radii.");
        Require(samples.Pressures.Value.Length is 0 || samples.Pressures.Value.Length == count, "Mismatched pressures.");
        Require(samples.Tilts.Value.Length is 0 || samples.Tilts.Value.Length == count, "Mismatched tilts.");
        if (entity.Has<StrokeSetting>()) Require(samples.Radii.Value.Length == count, "Stroke radii are missing.");
        Require(samples.Radii.Value.All(r => float.IsFinite(r) && r >= 0) &&
            samples.Pressures.Value.All(p => float.IsFinite(p) && p is >= 0 and <= 1) &&
            samples.Positions.Value.All(p => float.IsFinite(p.X) && float.IsFinite(p.Y)) &&
            samples.Tilts.Value.All(p => float.IsFinite(p.X) && float.IsFinite(p.Y)), "Invalid geometry samples.");
    }

    private static int Count(params bool[] values) => values.Count(v => v);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
