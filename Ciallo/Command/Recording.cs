using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Command;

internal abstract class Change
{
    public abstract void Redo();
    public abstract void Undo();
    public virtual void Discard(bool applied) { }
}

internal sealed class Reversible(Action redo, Action undo, Action<bool>? discard = null) : Change
{
    public override void Redo() => redo();
    public override void Undo() => undo();
    public override void Discard(bool applied) => discard?.Invoke(applied);
}

internal interface IPropertyChange
{
    bool CanJoin(Change next);
    void Join(Change next);
}

internal sealed class PropertyChange<T> : Change, IPropertyChange
{
    private readonly ReactiveProperty<T> _property;
    private readonly T _before;
    private T _after;
    private PropertyChange(ReactiveProperty<T> property, T before, T after) => (_property, _before, _after) = (property, before, after);
    public static Change? Between(ReactiveProperty<T> property, T before, T after) =>
        EqualityComparer<T>.Default.Equals(before, after) ? null : new PropertyChange<T>(property, before, after);
    public override void Redo() => _property.Value = _after;
    public override void Undo() => _property.Value = _before;
    public bool CanJoin(Change next) => next is PropertyChange<T> other && ReferenceEquals(_property, other._property)
        && EqualityComparer<T>.Default.Equals(_after, other._before);
    public void Join(Change next) => _after = ((PropertyChange<T>)next)._after;
}

// Materialize the tree into replay order on the first execution. Redo never runs user factories again.
internal sealed class Recording(CommandManager history)
{
    public CommandManager History => history;

    // Until activation, the first execution owns the entity. Undo history takes ownership at activation.
    private HashSet<Entity>? _unplaced;

    public void TakeOwnership(HashSet<Entity> entities)
    {
        if (_unplaced is null) _unplaced = entities;
        else _unplaced.UnionWith(entities);
    }

    public void Activate(Entity entity)
    {
        if (_unplaced is null || !_unplaced.Contains(entity))
            throw new InvalidOperationException("Only an unplaced entity created by this command can be placed.");
        Apply(new Reversible(() => entity.Tag<ToSerializeTag>(), () => entity.Untag<ToSerializeTag>(),
            applied => { if (!applied) entity.Delete(); }));
        _unplaced.Remove(entity);
    }

    public void Finish()
    {
        if (_unplaced is { Count: > 0 }) throw new InvalidOperationException("Place every created entity before committing.");
        _unplaced = null;
    }

    public void Abort()
    {
        Undo();
        Discard(applied: false);
        if (_unplaced is not null)
            foreach (var entity in _unplaced) entity.Delete();
    }

    private int _nameDepth = int.MaxValue;
    public string? Name { get; private set; }
    public List<Change> Changes { get; } = [];

    public void TrySetName(string name, int depth)
    {
        if (depth >= _nameDepth) return;
        Name = name;
        _nameDepth = depth;
    }

    public void Apply(Change change) { change.Redo(); Changes.Add(change); }
    public void Undo() { for (int i = Changes.Count - 1; i >= 0; --i) Changes[i].Undo(); }
    public void Redo() { foreach (var change in Changes) change.Redo(); }
    public void Discard(bool applied)
    {
        foreach (var change in Changes) change.Discard(applied);
    }

    public void Append(Recording next)
    {
        if (next.Name is not null) TrySetName(next.Name, next._nameDepth);
        Changes.AddRange(next.Changes);
    }

    public bool TryJoin(Recording next)
    {
        if (Changes.Count != next.Changes.Count) return false;
        for (int i = 0; i < Changes.Count; ++i)
            if (Changes[i] is not IPropertyChange property || !property.CanJoin(next.Changes[i])) return false;
        for (int i = 0; i < Changes.Count; ++i) ((IPropertyChange)Changes[i]).Join(next.Changes[i]);
        return true;
    }
}
