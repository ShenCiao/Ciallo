using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;

namespace Ciallo.Command;

public static class LayerEdits
{
    private static CommandBuffer Detach(this CommandBuffer buffer, Entity child) => buffer.RecordAtom(() =>
    {
        var parent = child.Get<LayerTreeNode>().ParentValue.Get<LayerTreeNode>();
        int slot = parent.Children.IndexOf(child);
        return new Reversible(() => parent.RemoveChild(slot), () => parent.InsertChild(slot, child));
    });

    public static CommandBuffer Place(this CommandBuffer buffer, Entity parent, Entity child) =>
        buffer.Place(parent, [child]);

    public static CommandBuffer Place(this CommandBuffer buffer, Entity parent, IEnumerable<Entity> children) =>
        buffer.PlaceAt(parent, children, -1);

    public static CommandBuffer PlaceAt(this CommandBuffer buffer, Entity parent, Entity child, int remainingIndex) =>
        buffer.PlaceAt(parent, [child], remainingIndex);

    /// <summary>The slot is relative to the destination children left after removing the moving roots.</summary>
    public static CommandBuffer PlaceAt(this CommandBuffer buffer, Entity parent, IEnumerable<Entity> children, int remainingIndex) =>
        RecordPlacement(buffer, children, parent, Placement.At, remainingIndex);

    public static CommandBuffer PlaceBefore(this CommandBuffer buffer, Entity sibling, Entity child) =>
        buffer.PlaceBefore(sibling, [child]);

    public static CommandBuffer PlaceBefore(this CommandBuffer buffer, Entity sibling, IEnumerable<Entity> children) =>
        RecordPlacement(buffer, children, sibling, Placement.Before);

    public static CommandBuffer PlaceAfter(this CommandBuffer buffer, Entity sibling, Entity child) =>
        buffer.PlaceAfter(sibling, [child]);

    public static CommandBuffer PlaceAfter(this CommandBuffer buffer, Entity sibling, IEnumerable<Entity> children) =>
        RecordPlacement(buffer, children, sibling, Placement.After);

    private enum Placement { At, Before, After }

    private static CommandBuffer RecordPlacement(CommandBuffer buffer, IEnumerable<Entity> children,
        Entity target, Placement placement, int remainingIndex = 0)
    {
        var targets = children.Distinct().ToArray();
        return buffer.InDocument(document =>
        {
            var steps = CommandBuffer.Group();
            if (targets.Length == 0) return steps;
            var reference = target.IsNull ? document : target;
            reference.RequireSameDocument(document);
            var parent = reference;
            var roots = Outermost(targets);
            if (placement != Placement.At)
            {
                parent = reference.Get<LayerTreeNode>().ParentValue;
                if (parent.IsNull || !reference.Tagged<ToSerializeTag>() || roots.Contains(reference))
                    throw new InvalidOperationException("Place relative to an attached sibling outside the moving subtrees.");
            }
            foreach (var child in roots)
            {
                child.RequireSameDocument(document);
                RequirePlacement(child, parent);
            }
            var destination = parent.Get<LayerTreeNode>();
            var siblings = destination.Children;
            // All moves insert before the same surviving sibling, in input order.
            int boundary = placement switch
            {
                Placement.Before => siblings.IndexOf(target),
                Placement.After => AfterSibling(siblings, target, roots),
                _ => AtRemainingIndex(siblings, roots, remainingIndex, parent),
            };
            if (boundary >= roots.Length && siblings[boundary - 1] == roots[^1] &&
                siblings.Skip(boundary - roots.Length).Take(roots.Length).SequenceEqual(roots)) return steps;
            var anchor = boundary == siblings.Count ? Entity.Null : siblings[boundary];
            foreach (var child in roots) steps.Then(() => PlaceChildBefore(destination, child, anchor));
            return steps;
        });
    }

    private static int AfterSibling(IReadOnlyList<Entity> siblings, Entity target, Entity[] roots)
    {
        int boundary = siblings.IndexOf(target) + 1;
        if (boundary == siblings.Count) return boundary;
        var moving = roots.ToHashSet();
        while (boundary < siblings.Count && moving.Contains(siblings[boundary])) ++boundary;
        return boundary;
    }

    private static int AtRemainingIndex(IReadOnlyList<Entity> siblings, Entity[] roots, int remainingIndex, Entity parent)
    {
        if (remainingIndex == -1) return siblings.Count;
        int alreadyHere = roots.Count(child => child.Get<LayerTreeNode>().ParentValue == parent);
        int remaining = siblings.Count - alreadyHere;
        int slot = remainingIndex < 0 ? remaining + remainingIndex + 1 : remainingIndex;
        ArgumentOutOfRangeException.ThrowIfNegative(slot, nameof(remainingIndex));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, remaining, nameof(remainingIndex));
        if (alreadyHere == 0) return slot;
        var moving = roots.ToHashSet();
        for (int index = 0; index < siblings.Count; ++index)
        {
            if (moving.Contains(siblings[index])) continue;
            if (slot == 0) return index;
            --slot;
        }
        return siblings.Count;
    }

    private static CommandBuffer PlaceChildBefore(LayerTreeNode destination, Entity child, Entity anchor)
    {
        var steps = CommandBuffer.Group();
        int to = anchor.IsNull ? destination.Children.Count : destination.Children.IndexOf(anchor);
        var oldParent = child.Get<LayerTreeNode>().ParentValue;
        if (oldParent.IsNull)
            return steps.Record(recording => recording.Activate(child)).RecordAtom(() => new Reversible(
                () => destination.InsertChild(to, child), () => destination.RemoveChild(to)));

        var source = oldParent.Get<LayerTreeNode>();
        int from = source.Children.IndexOf(child);
        if (source == destination)
        {
            if (from < to) --to;
            if (from == to) return steps;
        }
        else if (oldParent.TryGet<FolderLayerSetting>(out var folder) && folder.Value.Exposures is { } exposures)
        {
            foreach (var (frame, cel) in exposures)
            {
                if (cel != child) continue;
                steps.RemoveKey(exposures, frame);
                if (destination.Self.TryGet<FolderLayerSetting>(out var track) && track.Value.Exposures is { } other && !other.ContainsKey(frame))
                    steps.Put(other, frame, child);
            }
        }
        return steps.RecordAtom(() => new Reversible(
            () => source.MoveChildTo(from, destination, to),
            () => destination.MoveChildTo(to, source, from)));
    }

    private static Entity[] Outermost(IReadOnlyList<Entity> nodes)
    {
        if (nodes.Count == 1) return [nodes[0]];
        var selected = nodes.ToHashSet();
        return nodes.Where(e => !e.Get<LayerTreeNode>().EnumerateAncestors().Any(selected.Contains)).ToArray();
    }

    // Selection commands
    public static CommandBuffer SelectShapes(this CommandBuffer buffer, params ImmutableArray<Entity> shapes) => buffer.InDocument(document =>
    {
        var steps = CommandBuffer.Group();
        var selection = document.Get<SelectionManager>().SelectedShapes;
        return selection.Value.SequenceEqual(shapes) ? steps : steps.Set(selection, shapes);
    });

    public static CommandBuffer SelectLayers(this CommandBuffer buffer, ImmutableArray<Entity> layers,
        bool rememberCelNames = false) => buffer.InDocument(document =>
    {
        var steps = CommandBuffer.Group();
        var selection = document.Get<SelectionManager>();
        if (rememberCelNames && !layers.IsEmpty)
        {
            var owner = layers[0].OwnerOrSelf();
            var track = owner.Track();
            if (!track.IsNull)
            {
                var setting = track.Get<FolderLayerSetting>();
                var picks = track.CelPicks(layers);
                if (!setting.CelSelection.Value.SequenceEqual(picks)) steps.Set(setting.CelSelection, picks);
                var names = picks.Where(p => p.Kind is CelPickKind.Mask or CelPickKind.Layer).Select(p => p.Name).Distinct().ToImmutableArray();
                if (names.Length != 0 && !setting.PreferredNamesForCelSelection.Value.SequenceEqual(names))
                    steps.Set(setting.PreferredNamesForCelSelection, names);
            }
        }
        if (!selection.SelectedLayers.Value.SequenceEqual(layers)) steps.Set(selection.SelectedLayers, layers);
        return steps;
    });

    internal static void DeleteNodes(CommandBuffer steps, Entity document, IReadOnlyList<Entity> targets)
    {
        var firstLayer = targets.FirstOrDefault(e => e.Has<CommonLayerSetting>() || e.IsMask());
        if (firstLayer.IsNull)
        {
            foreach (var shape in targets) steps.Detach(shape).Decommission(shape);
            return;
        }

        // A layer and its separately selected mask still own only one copy of each shape.
        var selected = targets.ToHashSet();
        var roots = targets.Where(node =>
        {
            for (var p = node.IsMask() ? node.OwnerOrSelf() : node.ParentLayer(); !p.IsNull;
                 p = p.IsMask() ? p.OwnerOrSelf() : p.ParentLayer())
                if (selected.Contains(p)) return false;
            return true;
        }).ToArray();
        var nodes = roots.SelectMany(LayerOwnership.OwnedSubtree).ToArray();
        RemoveLayerReferences(steps, document, firstLayer, nodes.ToHashSet());
        foreach (var root in roots)
        {
            if (root.IsMask())
            {
                steps.Set(root.OwnerOrSelf().Get<CommonLayerSetting>().Mask, Entity.Null);
                continue;
            }
            var parent = root.Get<LayerTreeNode>().ParentValue;
            if (parent.TryGet<FolderLayerSetting>(out var folder) && folder.Value.Exposures is { } exposures)
                foreach (var (frame, cel) in exposures)
                    if (cel == root) steps.RemoveKey(exposures, frame);
            steps.Detach(root);
        }
        // Children stay attached inside the detached subtree. Only its roots need tree edits.
        foreach (var node in nodes.Reverse()) steps.Decommission(node);
    }

    private static void RemoveLayerReferences(CommandBuffer steps, Entity document, Entity firstLayer, HashSet<Entity> deleted)
    {
        var selection = document.Get<SelectionManager>();
        var survivors = selection.SelectedLayers.Value.Where(e => !deleted.Contains(e)).ToImmutableArray();
        if (survivors.IsEmpty && firstLayer.IsMask() && !deleted.Contains(firstLayer.OwnerOrSelf()))
            survivors = [firstLayer.OwnerOrSelf()];
        if (survivors.IsEmpty && !firstLayer.IsMask())
        {
            var parent = firstLayer.Get<LayerTreeNode>().ParentValue;
            if (parent != document && !deleted.Contains(parent))
            {
                var siblings = parent.Get<LayerTreeNode>().Children;
                int index = siblings.IndexOf(firstLayer);
                var next = siblings.Skip(index + 1).Concat(siblings.Take(index).Reverse()).FirstOrDefault(e => !deleted.Contains(e));
                survivors = [next.IsNull ? parent : next];
            }
        }
        steps.SelectLayers(survivors, rememberCelNames: firstLayer.IsMask());
        foreach (var layer in document.World.CreateQuery().With<VectorFillLayerSetting>().Tagged<ToSerializeTag>().Build().EnumerateWithEntities())
            if (!deleted.Contains(layer))
            {
                var refs = layer.Get<VectorFillLayerSetting>().ReferenceLayers;
                foreach (var reference in refs.Where(deleted.Contains)) steps.Exclude(refs, reference);
            }
    }

    // Other layer operations
    public static CommandBuffer RenameLayers(IReadOnlyList<Entity> layers, string prefix)
    {
        var buffer = CommandBuffer.Group("Rename layers");
        for (int i = 0; i < layers.Count; i++)
            buffer.Set(layers[i].Get<CommonLayerSetting>().Name, $"{prefix} {i + 1}");
        return buffer;
    }

    internal static CommandBuffer SetSamples(this CommandBuffer buffer, Entity shape, PolylineSnapshot samples) =>
        buffer.SetSamples(shape, samples.Positions, samples.Radii, samples.Pressures, samples.Tilts);

    public static CommandBuffer SetSamples(this CommandBuffer buffer, Entity shape,
        ImmutableArray<Vector2>? positions = null, ImmutableArray<float>? radii = null,
        ImmutableArray<float>? pressures = null, ImmutableArray<Vector2>? tilts = null) => buffer.InDocument(document =>
    {
        shape.RequireSameDocument(document);
        return CommandBuffer.Group().SetSamples(shape.Get<SampledPolyline>(), positions, radii, pressures, tilts);
    });

    public static CommandBuffer SetSamples(this CommandBuffer buffer, SampledPolyline samples,
        ImmutableArray<Vector2>? positions = null, ImmutableArray<float>? radii = null,
        ImmutableArray<float>? pressures = null, ImmutableArray<Vector2>? tilts = null)
    {
        if (positions is { } p) buffer.Set(samples.Positions, p);
        if (radii is { } r) buffer.Set(samples.Radii, r);
        if (pressures is { } pressure) buffer.Set(samples.Pressures, pressure);
        if (tilts is { } tilt) buffer.Set(samples.Tilts, tilt);
        return buffer;
    }

    // Internal helpers
    private static void RequirePlacement(Entity child, Entity parent)
    {
        if (child.Has<DocumentSetting>() || child == parent || parent.Get<LayerTreeNode>().EnumerateAncestors().Contains(child))
            throw new InvalidOperationException("Invalid destination for this document node.");
        bool allowed = parent.Has<FolderLayerSetting>() ? child.Has<CommonLayerSetting>() :
            parent.Has<ShapeLayerSetting>() ? child.Has<StrokeSetting>() || child.Has<FilledPolygonSetting>() :
            parent.Has<VectorFillLayerSetting>() && child.Has<VectorFillMarkerSetting>();
        if (!allowed) throw new InvalidOperationException("The parent does not accept this node type.");
        if (child.Has<FolderLayerSetting>() && (IsCelFolder(parent) || parent.Get<LayerTreeNode>().EnumerateAncestors().Any(IsCelFolder))
            && child.LayerOrder().Prepend(child).Any(IsCelFolder)) throw new InvalidOperationException("Cel folders cannot be nested.");
    }

    private static bool IsCelFolder(Entity node) => node.TryGet<FolderLayerSetting>(out var folder) && folder.Value.IsCelFolder;
}
