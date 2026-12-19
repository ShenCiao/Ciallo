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
}

internal static class LayerOwnership
{
    public static bool IsMask(this Entity layer) => !layer.IsNull && layer.Has<LayerMaskSetting>();
    public static Entity OwnerOrSelf(this Entity layer) => layer.IsMask() ? layer.Get<LayerMaskSetting>().Owner : layer;
    public static Entity Mask(this Entity layer) => layer.Get<CommonLayerSetting>().Mask.Value;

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
