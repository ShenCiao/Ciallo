using System.Collections.Immutable;
using System.Runtime.Serialization;
using Frent;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class SelectionManager
{
    [DataMember] public BindableReactiveProperty<int> CurrentFrame { get; } = new(1);
    // The first selected layer is the drawing target.
    [DataMember] public BindableReactiveProperty<ImmutableArray<Entity>> SelectedLayers { get; } = new([]);
    [DataMember] public BindableReactiveProperty<Entity> WorkingStrokeBrush { get; } = new(Entity.Null);
    [DataMember(Name = "WorkingVectorFillBrush")] public BindableReactiveProperty<Entity> WorkingFillBrush { get; } = new(Entity.Null);
    public BindableReactiveProperty<ImmutableArray<Entity>> SelectedShapes { get; } = new([]);

    internal BindableReactiveProperty<bool> Solo { get; } = new(false);
    internal BindableReactiveProperty<bool> IsPlayingOrScrubbing { get; } = new(false);
    internal event Action? LeavingLayerScope, LayerScopeChanged;

    public SelectionManager()
    {
        SelectedLayers.Skip(1).Where(_ => !IsPlayingOrScrubbing.Value).Subscribe(_ => ChangeLayerScope());
        IsPlayingOrScrubbing.Skip(1).Subscribe(_ => ChangeLayerScope());
    }

    private (Entity Mask, Entity Owner)[] _selectedMasks = [];

    private void ChangeLayerScope()
    {
        _selectedMasks = [.. SelectedLayers.Value.Where(LayerOwnership.IsMask).Select(mask => (mask, mask.OwnerOrSelf()))];
        if (Solo.Value && (SelectedLayers.Value.Length != 1 || !PrimaryLayer.IsMask())) Solo.Value = false;
        // An outgoing marquee can restore its press selection. Finish all exits before pruning or entering any viewport.
        LeavingLayerScope?.Invoke();
        if (!IsPlayingOrScrubbing.Value)
            SelectedShapes.Value = ShapesInLayers(SelectedShapes.Value, SelectedLayers.Value);
        LayerScopeChanged?.Invoke();
    }

    internal static ImmutableArray<Entity> ShapesInLayers(ImmutableArray<Entity> shapes, ImmutableArray<Entity> layers)
    {
        if (shapes.IsEmpty) return shapes;
        if (layers.IsEmpty) return [];
        if (layers.Length == 1) return shapes.RemoveAll(shape => Detached(shape) || shape.ParentLayer() != layers[0]);
        var scope = layers.ToHashSet();
        return shapes.RemoveAll(shape => Detached(shape) || !scope.Contains(shape.ParentLayer()));
    }

    private static bool Detached(Entity e) => !e.IsAlive || !e.Tagged<ToSerializeTag>();

    // Selection can also change outside history (e.g. by clicking a brush between undo and redo).
    internal void ReconcileAfterEdit()
    {
        if (!WorkingStrokeBrush.Value.IsNull && Detached(WorkingStrokeBrush.Value)) WorkingStrokeBrush.Value = Entity.Null;
        if (!WorkingFillBrush.Value.IsNull && Detached(WorkingFillBrush.Value)) WorkingFillBrush.Value = Entity.Null;
        if (SelectedLayers.Value.Any(Detached)) SelectedLayers.Value = [.. SelectedLayers.Value.Where(e => !Detached(e))];
        // Transfers detach and reattach in separate atoms. Only re-enter tools after both have run.
        if (!IsPlayingOrScrubbing.Value && _selectedMasks.Any(pair => pair.Mask.OwnerOrSelf() != pair.Owner))
            SelectedLayers.ForceNotify();
        // A command can reparent a selected shape without changing the layer selection.
        SelectedShapes.Value = IsPlayingOrScrubbing.Value
            ? SelectedShapes.Value.RemoveAll(Detached)
            : ShapesInLayers(SelectedShapes.Value, SelectedLayers.Value);
    }
    public Entity PrimaryLayer => SelectedLayers.Value.IsEmpty ? Entity.Null : SelectedLayers.Value[0];
}

