using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Avalonia.Controls;
using Avalonia.Data;
using Ciallo.GuiBinding;
using Ciallo.Localization;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal enum LayerDropZone { Above, Below, Inside }

internal sealed partial class LayerActions(Entity document)
{
    internal Entity Document => document;
    internal SelectionManager Selection => document.Get<SelectionManager>();
    internal CommandManager History => document.Get<CommandManager>();

    internal CommandBuffer Begin(string name) => CommandBuffer.Begin(document, name);

    internal int Frame => Selection.CurrentFrame.Value;
    internal Entity ActiveTrack => Selection.PrimaryLayer.Track();
    private static int _layerNumber = 1;

    internal ImmutableArray<Entity> Context(Entity layer) =>
        Selection.SelectedLayers.Value.Contains(layer) ? Selection.SelectedLayers.Value : [layer];

    internal void Select(Entity layer, bool toggle)
    {
        var selected = Selection.SelectedLayers.Value;
        if (toggle && !selected.IsEmpty)
        {
            Begin("Select Layers")
                .SelectLayers(
                    selected.Contains(layer) ? selected.Remove(layer) : selected.Add(layer),
                    true
                )
                .Commit(CommitPolicy.Latest);
        }
        else
            Begin("Select Layer")
                .Set(Selection.CurrentFrame, layer.FrameForLayer(Frame))
                .SelectLayers([layer], true)
                .Commit(CommitPolicy.Latest);
    }

    internal void AddMask(Entity layer)
    {
        using var cmd = Begin("Add Layer Mask");
        cmd.AddLayerMask(out var mask, layer).SelectLayers([mask], true).Commit();
    }

    internal void ClearMasks(IEnumerable<Entity> masks)
    {
        var targets = masks.ToHashSet();
        var remaining = Selection.SelectedShapes.Value.RemoveAll(shape => targets.Contains(shape.ParentLayer()));
        Begin("Clear Layer Mask").SelectShapes(remaining)
            .Delete(targets.SelectMany(mask => mask.Node().Children)).Commit();
    }

    internal void CopyMaskHere(Entity destination)
    {
        using var cmd = Begin("Copy Layer Mask");
        var copy = cmd.DuplicateLayer(Selection.PrimaryLayer, destination);
        cmd.Set(Selection.CurrentFrame, destination.FrameForLayer(Frame)).SelectLayers([copy], true).Commit();
    }

    internal void MoveMaskHere(Entity destination) =>
        Begin("Move Layer Mask")
            .MoveLayerMask(Selection.PrimaryLayer.OwnerOrSelf(), destination)
            .Set(Selection.CurrentFrame, destination.FrameForLayer(Frame))
            .Commit();

    internal void SetMask(bool invert, bool value) => SetMask(Selection.SelectedLayers.Value, invert, value);

    internal void SetMask(ImmutableArray<Entity> layers, bool invert, bool value)
    {
        using var cmd = Begin(invert ? "Invert Layer Mask" : "Enable Layer Mask");
        foreach (var layer in layers.Where(LayerOwnership.IsMask))
        {
            var mask = layer.Get<LayerMaskSetting>();
            cmd.Set(invert ? mask.Invert : mask.Enabled, value);
        }
        cmd.Commit();
    }

    internal void Solo(Entity mask)
    {
        bool enter = !Selection.Solo.Value || Selection.PrimaryLayer != mask;
        Select(mask, false);
        Selection.Solo.Value = enter;
    }

    internal void Edit<T>(
        string name,
        IEnumerable<Entity> layers,
        Func<CommonLayerSetting, ReactiveProperty<T>> property,
        T value,
        CommitPolicy policy = default
    )
    {
        var cmd = Begin(name);
        foreach (var layer in layers.Where(e => !e.IsMask()))
            cmd.Set(property(layer.Get<CommonLayerSetting>()), value);
        cmd.Commit(policy);
    }

    internal void SetMarkEnabled(Vector4? color)
    {
        using var cmd = Begin("Layer Mark Color");
        foreach (var layer in Selection.SelectedLayers.Value.Where(e => !e.IsMask()))
        {
            var mark = layer.Get<CommonLayerSetting>().MarkColor;
            cmd.Set(mark, color.HasValue ? mark.Value ?? color : null);
        }
        cmd.Commit(CommitPolicy.Separate);
    }

    internal void Visible(IEnumerable<Entity> layers, bool value) =>
        Edit(
            "Layer Visibility",
            layers,
            s => s.IsVisible,
            value,
            CommitPolicy.Group("Layer Visibility")
        );

    internal BindingExpressionBase BindRename(TextBox editor, Entity layer) =>
        UndoField.Bind<string, string?>(editor, TextBox.TextProperty, layer.Get<CommonLayerSetting>().Name,
            History, "Rename Layer", name => name, text => text ?? "", CommitPolicy.Separate, UpdateSourceTrigger.Explicit);

    internal void Move(Entity[] orderedRoots, Entity target, LayerDropZone zone)
    {
        var buffer = Begin("Move Layers");
        // Rows are displayed in reverse document order.
        switch (zone)
        {
            case LayerDropZone.Above: buffer.PlaceAfter(target, orderedRoots); break;
            case LayerDropZone.Below: buffer.PlaceBefore(target, orderedRoots); break;
            case LayerDropZone.Inside: buffer.PlaceAt(target, orderedRoots, remainingIndex: 0); break;
        }
        buffer.Commit();
    }

    internal (Entity Parent, int Index) Position(Entity target) =>
        target.IsNull || target == document ? (document, -1)
        : target.Has<FolderLayerSetting>() ? (target, -1)
        : (target.ParentLayer(), target.LayerIndex() + 1);

    internal void Add(
        Entity target,
        bool folder = false,
        bool track = false,
        bool toolbar = false
    )
    {
        target = target.OwnerOrSelf();
        var (parent, at) = Position(target);
        using var cmd = Begin(
            track ? "New Cel Folder"
            : folder ? "New Folder Layer"
            : "New Paint Layer"
        );
        Entity layer;
        if (folder || track)
        {
            var ancestor = target.Track();
            if (track && !ancestor.IsNull)
                (parent, at) = (ancestor.ParentLayer(), toolbar ? -1 : ancestor.LayerIndex() + 1);
            else if (track && toolbar)
                at = -1;
            cmd.AddFolderLayer(out layer, parent, track, at);
        }
        else
        {
            string name = $"{Localizer.Current["PaintLayer"]} {_layerNumber++}";
            if (target.IsTrack())
            {
                var cels = target.Node().Children.Where(c => c.Has<FolderLayerSetting>()).ToArray();
                if (cels.Length == 0)
                {
                    NewCel(target, Frame);
                    return;
                }
                foreach (var c in cels)
                {
                    cmd.AddShapeLayer(out var added, c)
                        .Set(added.Get<CommonLayerSetting>().Name, name);
                    if (target.Exposed(Frame) == c)
                        cmd.SelectLayers([added], true);
                }
                cmd.Commit();
                return;
            }
            var cel = target.ContainingCel();
            if (!cel.IsNull && cel.Has<FolderLayerSetting>())
            {
                (parent, at) = (cel, -1);
                if (cel.ParentLayer().Node().Children.Count > 1)
                    name = "_" + name;
            }
            cmd.AddShapeLayer(out layer, parent, at)
                .Set(layer.Get<CommonLayerSetting>().Name, name);
        }
        cmd.SelectLayers(
                [layer],
                !folder && !track && !target.ContainingCel().IsNull
            )
            .Commit();
    }

    internal bool CanGroup(ImmutableArray<Entity> layers)
    {
        if (layers.Any(LayerOwnership.IsMask)) return false;
        var roots = document.OperationRoots(layers);
        return roots.Length == 1
            || roots.Length > 1
                && roots.All(e => !e.ParentLayer().IsTrack())
                && roots.Select(e => e.ContainingCel()).Distinct().Count() == 1;
    }

    internal static bool CanMerge(ImmutableArray<Entity> layers) =>
        layers.Length >= 2
        && layers.All(e => !e.IsMask())
        && layers.Count(e => !e.Mask().IsNull) <= 1
        && layers.All(e =>
            e.Has<ShapeLayerSetting>()
            && e.ParentLayer() == layers[0].ParentLayer()
            && !e.ParentLayer().IsTrack()
        );

    internal static Entity Wrap(CommandBuffer cmd, Entity layer)
    {
        var parent = layer.ParentLayer();
        cmd.AddFolderLayer(out var folder, parent, at: layer.LayerIndex())
            .Set(folder.Get<CommonLayerSetting>().Name, layer.LayerName());
        if (parent.IsTrack())
        {
            var map = parent.Get<FolderLayerSetting>().Exposures!;
            foreach (var (key, value) in map)
                if (value == layer)
                    cmd.Put(map, key, folder);
        }
        cmd.Place(folder, layer);
        return folder;
    }

    internal Entity Group(CommandBuffer cmd, ImmutableArray<Entity> layers)
    {
        var roots = document.OperationRoots(layers);
        if (roots.Length == 1)
            return Wrap(cmd, roots[0]);
        var parent = roots[0]
            .Node()
            .EnumerateAncestors()
            .First(p => roots.All(e => e.Node().EnumerateAncestors().Contains(p)));
        int index = roots.Max(e =>
            e.Node()
                .EnumerateAncestors()
                .Prepend(e)
                .First(c => c.ParentLayer() == parent)
                .LayerIndex()
        );
        cmd.AddFolderLayer(out var folder, parent, at: index + 1)
            .Set(folder.Get<CommonLayerSetting>().Name, layers[0].LayerName());
        cmd.Place(folder, roots);
        return folder;
    }

    internal static Entity Merge(CommandBuffer cmd, ImmutableArray<Entity> layers)
    {
        var primary = layers[0];
        var shapes = layers
            .OrderBy(e => e.LayerIndex())
            .SelectMany(e => e.Node().Children)
            .ToArray();
        var masked = layers.FirstOrDefault(e => !e.Mask().IsNull);
        if (!masked.IsNull && masked != primary) cmd.MoveLayerMask(masked, primary);
        cmd.Place(primary, shapes).SelectLayers([primary]).Delete(layers.Skip(1));
        return primary;
    }

    internal static void Ungroup(CommandBuffer cmd, Entity folder) =>
        cmd.PlaceBefore(folder, folder.Node().Children).Delete(folder);

    internal static void Split(CommandBuffer cmd, Entity layer)
    {
        var parent = layer.ParentLayer();
        int at = layer.LayerIndex();
        if (parent.IsTrack())
        {
            parent = Wrap(cmd, layer);
            at = 0;
        }
        cmd.AddShapeLayer(out var fill, parent, at, layer)
            .Set(fill.Get<CommonLayerSetting>().Name, layer.LayerName() + " fill");
        cmd.Set(layer.Get<CommonLayerSetting>().Name, layer.LayerName() + " stroke");
        var polygons = layer.Node().Children.Where(e => e.Has<FilledPolygonSetting>()).ToArray();
        cmd.Place(fill, polygons);
        cmd.InDocument(d =>
            CommandBuffer
                .Group()
                .SelectShapes([.. d.Get<SelectionManager>().SelectedShapes.Value.Except(polygons)])
        );
    }

    internal void Structure(string action, ImmutableArray<Entity> layers)
    {
        if (layers.IsEmpty)
            return;
        using var cmd = Begin(action);
        var roots = document.OperationRoots(layers);
        switch (action)
        {
            case "Delete Layers":
                cmd.Delete(layers);
                break;
            case "Group Layers":
                cmd.SelectLayers([Group(cmd, layers)], true);
                break;
            case "Merge Layers":
                cmd.SelectLayers([Merge(cmd, layers)], true);
                break;
            case "Split Stroke and Fill":
                foreach (var e in roots.Reverse())
                    Split(cmd, e);
                cmd.SelectLayers(layers, true);
                break;
            case "Ungroup Folder":
                cmd.SelectLayers([.. roots.Reverse().SelectMany(e => e.Node().Children.Reverse())]);
                foreach (var e in roots.Reverse())
                    cmd.Then(b => Ungroup(b, e));
                break;
            case "Wrap Children in Folders":
                foreach (var e in roots.SelectMany(e => e.Node().Children))
                    cmd.Then(b =>
                    {
                        Wrap(b, e);
                    });
                break;
            case "Rename Cels by Exposure":
                foreach (var e in layers)
                {
                    int n = 1;
                    foreach (
                        var cel in e.Get<FolderLayerSetting>()
                            .Exposures!.Values.Where(c => c != e)
                            .Distinct()
                    )
                        cmd.Set(cel.Get<CommonLayerSetting>().Name, (n++).ToString());
                }
                break;
        }
        cmd.Commit();
    }
}
