using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class LayerMaskSetting
{
    [DataMember] public BindableReactiveProperty<bool> Enabled { get; } = new(true);
    [DataMember] public BindableReactiveProperty<bool> Invert { get; } = new(false);
    public Entity Owner { get; internal set; }

    private IDisposable? _children;
    internal void BindChildren(Entity mask, DocumentSetting document) =>
        _children = mask.Node().ObserveMutation().Subscribe(m => document.MaskChanges.OnNext((m.OldParent, m.NewParent)));
    partial void DisposeRuntime() => _children?.Dispose();
}

internal static class LayerOwnership
{
    public static bool IsMask(this Entity layer) => !layer.IsNull && layer.Has<LayerMaskSetting>();
    public static Entity OwnerOrSelf(this Entity layer) => layer.IsMask() ? layer.Get<LayerMaskSetting>().Owner : layer;
    public static Entity Mask(this Entity layer) => layer.Get<CommonLayerSetting>().Mask.Value;

    // Affected drawing containers, including independent mask roots. Mounts are not tree edits.
    internal static Observable<(Entity Before, Entity After)> ObserveDrawingChanges(this Entity document) =>
        document.Node().ObserveMutation(true).Select(m => (m.OldParent, m.NewParent))
            .Merge(document.Get<DocumentSetting>().MaskChanges);

    public static IEnumerable<Entity> LayerOrderWithMasks(this Entity document)
    {
        foreach (var layer in document.LayerOrder())
        {
            yield return layer;
            var mask = layer.Mask();
            if (!mask.IsNull) yield return mask;
        }
    }

    public static IEnumerable<Entity> OwnedSubtree(this Entity root)
    {
        var pending = new Stack<Entity>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            yield return node;
            var children = node.Node().Children;
            for (int i = children.Count - 1; i >= 0; i--) pending.Push(children[i]);
            if (node.Has<CommonLayerSetting>() && !node.Mask().IsNull) pending.Push(node.Mask());
        }
    }
}
