using System.Collections.Immutable;
using Frent;

namespace Ciallo.Data;

internal static class CelLayers
{
    public static LayerTreeNode Node(this Entity e) => e.Get<LayerTreeNode>();

    public static Entity ParentLayer(this Entity e) => e.Node().ParentValue;

    public static int LayerIndex(this Entity e) => e.ParentLayer().Node().Children.IndexOf(e);

    public static string LayerName(this Entity e) => e.Get<CommonLayerSetting>().Name.Value;

    public static bool IsTrack(this Entity e) =>
        !e.IsNull && e.TryGet<FolderLayerSetting>(out var f) && f.Value.IsCelFolder;

    public static Entity Track(this Entity layer)
    {
        for (var e = layer; !e.IsNull; e = e.ParentLayer())
            if (e.IsTrack())
                return e;
        return Entity.Null;
    }

    public static Entity ContainingCel(this Entity layer)
    {
        for (var e = layer; !e.IsNull; e = e.ParentLayer())
            if (e.ParentLayer().IsTrack())
                return e;
        return Entity.Null;
    }

    public static IEnumerable<Entity> LayerOrder(this Entity parent)
    {
        if (!parent.Has<FolderLayerSetting>())
            yield break;
        foreach (var child in parent.Node().Children)
        {
            yield return child;
            foreach (var nested in child.LayerOrder())
                yield return nested;
        }
    }

    public static Entity[] OperationRoots(this Entity document, IEnumerable<Entity> selection)
    {
        var set = selection.ToHashSet();
        return
        [
            .. document
                .LayerOrder()
                .Where(e => set.Contains(e) && !e.Node().EnumerateAncestors().Any(set.Contains)),
        ];
    }

    public static IReadOnlyDictionary<string, HashSet<Entity>> Archetypes(this Entity folder) =>
        folder.Get<CelArchetypes>().Members;

    public static Entity Exposed(this Entity folder, int frame)
    {
        var map = folder.Get<FolderLayerSetting>().Exposures!;
        int index = map.FloorIndex(frame);
        return index < 0 ? Entity.Null : map.GetValueAtIndex(index);
    }

    public static bool IsExposedAt(this Entity layer, int frame)
    {
        for (var parent = layer.ParentLayer(); !parent.IsNull; layer = parent, parent = layer.ParentLayer())
            if (parent.IsTrack() && parent.Exposed(frame) != layer)
                return false;
        return true;
    }

    public static ImmutableArray<Entity> Matches(this Entity cel, ImmutableArray<string> names) =>
        cel.IsNull || cel.IsTrack() || !cel.Has<FolderLayerSetting>()
            ? []
            :
            [
                .. names
                    .Distinct()
                    .SelectMany(name => cel.Node().Children.Where(e => e.LayerName() == name)),
            ];

    public static ImmutableArray<Entity> SelectionAt(this Entity folder, int frame)
    {
        var cel = folder.Exposed(frame);
        if (!cel.IsNull && !cel.Has<FolderLayerSetting>())
            return [cel];
        var layers = cel.Matches(
            folder.Get<FolderLayerSetting>().PreferredNamesForCelSelection.Value
        );
        return layers.IsEmpty ? [folder] : layers;
    }

    public static int FrameForLayer(this Entity layer, int frame)
    {
        var cel = layer.ContainingCel();
        if (cel.IsNull)
            return frame;
        var folder = cel.ParentLayer();
        var map = folder.Get<FolderLayerSetting>().Exposures!;
        int i = map.FloorIndex(frame);
        if (i >= 0 && map.GetValueAtIndex(i) == cel)
            return map.GetKeyAtIndex(i);
        return map.Where(p => p.Value == cel)
            .OrderBy(p => Math.Abs((long)p.Key - frame))
            .Select(p => p.Key)
            .FirstOrDefault(frame);
    }
}
