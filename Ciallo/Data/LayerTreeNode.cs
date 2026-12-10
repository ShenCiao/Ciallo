using System.Runtime.Serialization;
using Frent;
using Frent.Components;
using ObservableCollections;
using R3;

namespace Ciallo.Data;

[DataContract, ToSerialize]
public sealed partial class LayerTreeNode : IInitable
{
    [DataMember(Name = "Parent")] private readonly BindableReactiveProperty<Entity> _parent = new(Entity.Null);
    [DataMember(Name = "Children")] private readonly List<Entity> _children = [];

    private Subject<TreeMutationEvent>? _local, _subtree, _placement;
    private MoveOrReparentAsExitEnter? _exitEnter;

    /// <summary>Cross-parent moves propagate along both parent paths. A shared ancestor observing descendants receives the move twice.</summary>
    public Observable<TreeMutationEvent> ObserveMutation(bool includeDescendants = false) =>
        includeDescendants ? (_subtree ??= new()) : (_local ??= new());

    public Observable<CollectionAddEvent<Entity>> ObserveAddChild() => ObserveMutation()
        .Where(m => m.NewParent == Self && m.OldParent != Self)
        .Select(m => new CollectionAddEvent<Entity>(m.NewIndex, m.Target));

    public Observable<CollectionRemoveEvent<Entity>> ObserveRemoveChild() => ObserveMutation()
        .Where(m => m.OldParent == Self && m.NewParent != Self)
        .Select(m => new CollectionRemoveEvent<Entity>(m.OldIndex, m.Target));

    public Observable<CollectionMoveEvent<Entity>> ObserveMoveChild() => ObserveMutation()
        .Where(m => m.OldParent == Self && m.NewParent == Self)
        .Select(m => new CollectionMoveEvent<Entity>(m.OldIndex, m.NewIndex, m.Target));

    private Observable<TreeMutationEvent> Placement => _placement ??= new();
    public Observable<NodeInsertedEvent> Added => Placement.Where(m => m.Kind == TreeMutationKind.Add)
        .Select(m => new NodeInsertedEvent(m.NewIndex, m.NewParent));
    public Observable<NodeRemovedEvent> Removed => Placement.Where(m => m.Kind == TreeMutationKind.Remove)
        .Select(m => new NodeRemovedEvent(m.OldIndex, m.OldParent));
    public Observable<NodeMovedOrReparentedEvent> MovedOrReparented => Placement.Where(m => m.Kind == TreeMutationKind.Move)
        .Select(m => new NodeMovedOrReparentedEvent(m.OldIndex, m.OldParent, m.NewIndex, m.NewParent));
    public MoveOrReparentAsExitEnter MovedReparentedAsAddedRemoved => _exitEnter ??= new();

    public Entity Self { get; private set; }
    public ReadOnlyReactiveProperty<Entity> Parent => _parent;
    public Entity ParentValue => _parent.Value;
    public IReadOnlyList<Entity> Children => _children;
    public bool IsRoot => ParentValue.IsNull;

    public void Init(Entity self) => Self = self;

    public void AddChild(Entity child) => InsertChild(_children.Count, child);

    public void InsertChild(int index, Entity child)
    {
        _children.Insert(index, child);
        var target = child.Get<LayerTreeNode>();
        target._parent.Value = Self;
        Publish(target, new(TreeMutationKind.Add, child, Entity.Null, -1, Self, index));
    }

    public void RemoveChild(int index)
    {
        var child = _children[index];
        _children.RemoveAt(index);
        var target = child.Get<LayerTreeNode>();
        target._parent.Value = Entity.Null;
        Publish(target, new(TreeMutationKind.Remove, child, Self, index, Entity.Null, -1));
    }

    internal void MoveChildTo(int index, LayerTreeNode destination, int newIndex)
    {
        if (this == destination && index == newIndex) return;
        var child = _children[index];
        _children.RemoveAt(index);
        destination._children.Insert(newIndex, child);
        var target = child.Get<LayerTreeNode>();
        if (this != destination) target._parent.Value = destination.Self;
        Publish(target, new(TreeMutationKind.Move, child, Self, index, destination.Self, newIndex), destination);
    }

    private void Publish(LayerTreeNode target, TreeMutationEvent change, LayerTreeNode? destination = null)
    {
        _local?.OnNext(change);
        target._exitEnter?.Publish(change);
        target._placement?.OnNext(change);
        Bubble(change);
        if (destination is not null && destination != this)
        {
            destination._local?.OnNext(change);
            destination.Bubble(change);
        }
    }

    private void Bubble(TreeMutationEvent change)
    {
        var node = this;
        while (true)
        {
            node._subtree?.OnNext(change);
            if (node.IsRoot) return;
            node = node.ParentValue.Get<LayerTreeNode>();
        }
    }

    partial void DisposeRuntime()
    {
        _local?.Dispose();
        _subtree?.Dispose();
        _placement?.Dispose();
        _exitEnter?.Dispose();
    }

    public IEnumerable<Entity> EnumerateAncestors()
    {
        for (var parent = ParentValue; !parent.IsNull; parent = parent.Get<LayerTreeNode>().ParentValue)
            yield return parent;
    }
}
