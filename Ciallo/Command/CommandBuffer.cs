using Ciallo.Editor;
using Ciallo.Prefab;
using Frent;
using R3;

namespace Ciallo.Command;

/// <summary>A single-use tree of edits. Created entities have detached data immediately and join the document on execution.</summary>
public sealed partial class CommandBuffer : IDisposable
{
    private readonly string? _name;
    private readonly List<Action<Recording, int>> _steps = [];
    private CommandManager? _history;
    private HashSet<Entity>? _ownedEntities;
    private bool _claimed;

    private CommandBuffer(string? name, CommandManager? history = null) => (_name, _history) = (name, history);
    public static CommandBuffer Begin(string name) => Begin(AppDocumentManager.WorkingHistory, name);
    public static CommandBuffer Begin(Entity document, string name) => Begin(document.Get<CommandManager>(), name);
    public static CommandBuffer Begin(CommandManager history, string name) => new(name, history);

    /// <summary>Build a subtree without binding a history. Its optional name participates in history label selection.</summary>
    public static CommandBuffer Group(string? name = null) => new(name);

    public CommandBuffer Then(CommandBuffer child)
    {
        EnsureWritable();
        if (child == this) throw new InvalidOperationException("A buffer cannot contain itself.");
        if (_history is not null) child.RequireHistory(_history);
        child.Claim();
        _history ??= child._history;
        if (child._ownedEntities is { } owned)
        {
            if (_ownedEntities is null) _ownedEntities = owned;
            else _ownedEntities.UnionWith(owned);
            child._ownedEntities = null;
        }
        _steps.Add(child.Play);
        return this;
    }

    /// <summary>Build a dependent subtree once, when execution reaches it.</summary>
    public CommandBuffer Then(Func<CommandBuffer> build) => BuildChild(_ => build());

    internal CommandBuffer InDocument(Func<Entity, CommandBuffer> build) => BuildChild(recording => build(recording.History.Document));

    /// <summary>Record a dependent subtree at execution time using the same history as its parent.</summary>
    public CommandBuffer Then(Action<CommandBuffer> build) => Record((recording, depth) =>
    {
        using var child = new CommandBuffer(null, recording.History);
        build(child);
        child.Claim();
        child.Play(recording, depth);
    });

    private CommandBuffer BuildChild(Func<Recording, CommandBuffer> build) => Record((recording, depth) =>
    {
        using var child = build(recording);
        child.RequireHistory(recording.History);
        child.Claim();
        child.Play(recording, depth);
    });

    public CommandBuffer Set<T>(ReactiveProperty<T> property, T value) =>
        RecordAtom(() => PropertyChange<T>.Between(property, property.Value, value));

    public void Commit(CommitPolicy policy = default) => (_history ?? AppDocumentManager.WorkingHistory).Commit(this, policy);

    internal CommandBuffer RecordAtom(Func<Change?> prepare) => Record((recording, _) =>
    {
        if (prepare() is { } change) recording.Apply(change);
    });

    internal CommandBuffer Record(Action<Recording> step) => Record((recording, _) => step(recording));

    private CommandBuffer Record(Action<Recording, int> step)
    {
        EnsureWritable();
        _steps.Add(step);
        return this;
    }

    private void EnsureWritable()
    {
        if (_claimed) throw new InvalidOperationException("This buffer already belongs to a group or history.");
    }

    private void Claim() { EnsureWritable(); _claimed = true; }

    internal CommandBuffer CreateEntity(out Entity entity, EntityPrefab prefab, Entity copy, Func<Entity, Entity>? remap = null)
    {
        EnsureWritable();
        var history = _history ?? throw new InvalidOperationException("Use CommandBuffer.Begin to create entities in a document.");
        var document = history.Document;
        var created = entity = document.World.Create();
        (_ownedEntities ??= []).Add(created);
        prefab.CreateData(created, copy, remap);
        _steps.Add((_, _) => prefab.CreateRuntime(created, document));
        return this;
    }

    private void RequireHistory(CommandManager history)
    {
        if (_history is not null && _history != history)
            throw new InvalidOperationException("The buffer belongs to a different history.");
    }

    public void Dispose()
    {
        if (_claimed) return;
        _claimed = true;
        if (_ownedEntities is not null)
            foreach (var entity in _ownedEntities)
                if (entity.IsAlive) entity.Delete();
        _ownedEntities = null;
        _steps.Clear();
    }

    internal Recording Execute(CommandManager history)
    {
        RequireHistory(history);
        Claim();
        var recording = new Recording(history);
        try
        {
            Play(recording, 0);
            recording.Finish();
        }
        catch
        {
            // A later step can reject the operation after earlier leaves have acquired entities.
            recording.Abort();
            throw;
        }
        return recording;
    }

    private void Play(Recording recording, int depth)
    {
        if (_ownedEntities is not null)
        {
            recording.TakeOwnership(_ownedEntities);
            _ownedEntities = null;
        }
        if (_name is not null) recording.TrySetName(_name, depth);
        foreach (var step in _steps) step(recording, depth + 1);
        _steps.Clear();
    }
}
