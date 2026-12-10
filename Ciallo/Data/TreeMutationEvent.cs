using Frent;
using R3;

namespace Ciallo.Data;

public enum TreeMutationKind { Add, Remove, Move }

public readonly record struct TreeMutationEvent(TreeMutationKind Kind, Entity Target,
    Entity OldParent, int OldIndex, Entity NewParent, int NewIndex);
public readonly record struct NodeInsertedEvent(int Index, Entity Parent);
public readonly record struct NodeRemovedEvent(int Index, Entity Parent);
public readonly record struct NodeMovedOrReparentedEvent(int OldIndex, Entity OldParent, int NewIndex, Entity NewParent);

public sealed class MoveOrReparentAsExitEnter
{
    private readonly Subject<NodeRemovedEvent> _removed = new();
    private readonly Subject<NodeInsertedEvent> _added = new();
    internal MoveOrReparentAsExitEnter() { }
    public Observable<NodeRemovedEvent> Removed => _removed;
    public Observable<NodeInsertedEvent> Added => _added;

    internal void Publish(TreeMutationEvent change)
    {
        if (change.Kind != TreeMutationKind.Add) _removed.OnNext(new(change.OldIndex, change.OldParent));
        if (change.Kind != TreeMutationKind.Remove) _added.OnNext(new(change.NewIndex, change.NewParent));
    }

    internal void Dispose()
    {
        _removed.Dispose();
        _added.Dispose();
    }
}
