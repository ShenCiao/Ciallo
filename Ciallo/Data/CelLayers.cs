using System.Collections.Immutable;
using Frent;

namespace Ciallo.Data;

internal enum CelPickKind { Layer, Mask, CelMask, TrackMask }
internal readonly record struct CelPick(string Name, CelPickKind Kind);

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
        for (var e = layer.OwnerOrSelf(); !e.IsNull; e = e.ParentLayer())
            if (e.IsTrack())
                return e;
        return Entity.Null;
    }

    public static Entity ContainingCel(this Entity layer)
    {
        for (var e = layer.OwnerOrSelf(); !e.IsNull; e = e.ParentLayer())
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
        layer = layer.OwnerOrSelf();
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

    public static ImmutableArray<CelPick> CelPicks(this Entity track, ImmutableArray<Entity> layers)
    {
        var cel = layers[0].ContainingCel();
        var picks = ImmutableArray.CreateBuilder<CelPick>();
        foreach (var layer in layers)
        {
            var host = layer.OwnerOrSelf();
            if (host == track && layer.IsMask()) picks.Add(new("", CelPickKind.TrackMask));
            else if (host == cel && layer.IsMask()) picks.Add(new("", CelPickKind.CelMask));
            else if (!cel.IsNull && host.ParentLayer() == cel)
                picks.Add(new(host.LayerName(), layer.IsMask() ? CelPickKind.Mask : CelPickKind.Layer));
        }
        return picks.ToImmutable();
    }

    public static ImmutableArray<Entity> SelectionAt(this Entity folder, int frame)
    {
        var cel = folder.Exposed(frame);
        var setting = folder.Get<FolderLayerSetting>();
        if (!setting.CelSelection.Value.IsEmpty)
        {
            var selected = new List<Entity>();
            foreach (var pick in setting.CelSelection.Value)
            {
                if (pick.Kind == CelPickKind.TrackMask) AddMask(folder);
                else if (!cel.IsNull && cel != folder)
                {
                    if (pick.Kind == CelPickKind.CelMask) AddMask(cel);
                    else if (cel.Has<FolderLayerSetting>())
                    {
                        foreach (var layer in cel.Node().Children.Where(e => e.LayerName() == pick.Name))
                        {
                            if (pick.Kind == CelPickKind.Mask) AddMask(layer);
                            else selected.Add(layer);
                        }
                    }
                    else if (pick.Kind == CelPickKind.Layer) selected.Add(cel);
                }
            }
            return selected.Count == 0 ? [folder] : [.. selected.Distinct()];
            void AddMask(Entity owner) { if (!owner.Mask().IsNull) selected.Add(owner.Mask()); }
        }
        if (!cel.IsNull && !cel.Has<FolderLayerSetting>()) return [cel];
        var layers = cel.Matches(setting.PreferredNamesForCelSelection.Value);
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
