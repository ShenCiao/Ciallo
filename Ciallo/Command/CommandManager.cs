using Ciallo.Command;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo;

/// <summary>Editor-thread undo history. One instance per working document or independent editing scope.</summary>
public sealed class CommandManager(Entity document = default) : IDisposable
{
    private sealed class Entry(Recording recording, long before, long after)
    {
        public readonly Recording Recording = recording;
        public readonly long Before = before;
        public long After = after;
    }

    private readonly List<Entry> _entries = [];
    private readonly ReactiveProperty<bool> _modified = new(false);
    private static long _nextId;
    internal long HistoryId { get; } = Interlocked.Increment(ref _nextId);
    internal long Version => _current;
    private long _current, _saved;
    private CommitMode _lastMode;
    private object? _lastKey;
    private bool _mayAppend, _disposed;
    private readonly ReactiveProperty<bool> _writing = new(false);
    internal ReadOnlyReactiveProperty<bool> IsWriting => _writing;
    private Action? _cancelPreview;

    internal Entity Document
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return !document.IsNull ? document : throw new InvalidOperationException("This command requires a document-bound history.");
        }
    }

    public ReadOnlyReactiveProperty<bool> DocumentModified => _modified;
    internal Subject<Unit> VersionChanged { get; } = new();
    public Subject<bool> HistoryNavigated { get; } = new();
    public int Count => _entries.Count;
    public int Cursor { get; private set; }
    public bool HasUndo => Cursor > 0;
    public bool HasRedo => Cursor < Count;
    public long PersistenceEpoch { get; private set; }
    public string? this[int index] => _entries[index].Recording.Name;

    internal void Commit(CommandBuffer buffer, CommitPolicy policy)
    {
        BeginWrite();
        try { Store(buffer.Execute(this), policy.Mode, policy.Key); }
        finally { _writing.Value = false; }
    }

    private void Store(Recording recording, CommitMode mode, object? key)
    {
        if (recording.Changes.Count == 0) return;
        for (int i = Count - 1; i >= Cursor; --i) _entries[i].Recording.Discard(applied: false);
        _entries.RemoveRange(Cursor, Count - Cursor);

        var latest = HasUndo && _mayAppend ? _entries[Cursor - 1] : null;
        bool joined = false;
        if (latest is not null)
        {
            bool sameGroup = mode == _lastMode && Equals(_lastKey, key);
            if ((mode == CommitMode.Latest && _lastMode != CommitMode.Group) || (mode == CommitMode.Group && sameGroup))
            {
                latest.Recording.Append(recording);
                joined = true;
            }
            else if (mode == CommitMode.Coalesce && sameGroup) joined = latest.Recording.TryJoin(recording);
        }

        long version = ++PersistenceEpoch;
        if (joined) latest!.After = version;
        else { _entries.Add(new(recording, _current, version)); ++Cursor; }
        _lastMode = mode;
        _lastKey = key;
        _mayAppend = true;
        int excess = Count - AppPreference.CommandHistoryLimit.Value;
        if (excess > 0)
        {
            for (int i = 0; i < excess; i++) _entries[i].Recording.Discard(applied: true);
            _entries.RemoveRange(0, excess);
            Cursor -= excess;
        }
        Diagnostics.AppLog.History("Commit", recording.Name, HistoryId, version, document, joined, mode);
        SetVersion(version);
    }

    public void Undo() => Navigate(undo: true);
    public void Redo() => Navigate(undo: false);

    private void Navigate(bool undo)
    {
        BeginWrite();
        try
        {
            if (undo ? !HasUndo : !HasRedo) return;
            var entry = _entries[undo ? Cursor - 1 : Cursor];
            if (undo) { entry.Recording.Undo(); --Cursor; }
            else { entry.Recording.Redo(); ++Cursor; }
            _mayAppend = false;
            ++PersistenceEpoch;
            Diagnostics.AppLog.History(undo ? "Undo" : "Redo", entry.Recording.Name, HistoryId, undo ? entry.Before : entry.After, document);
            SetVersion(undo ? entry.Before : entry.After);
            HistoryNavigated.OnNext(undo);
        }
        finally { _writing.Value = false; }
    }

    public void OnSave()
    {
        EnsureIdle();
        _saved = _current;
        _mayAppend = false;
        _modified.Value = false;
    }

    /// <summary>The document has no corresponding saved version (new or recovered).</summary>
    public void MarkUnsaved()
    {
        EnsureIdle();
        _saved = -1;
        _mayAppend = false;
        _modified.Value = true;
    }
    private void SetVersion(long version)
    {
        if (!document.IsNull) document.Get<SelectionManager>().ReconcileAfterEdit();
        _current = version;
        _modified.Value = _current != _saved;
        VersionChanged.OnNext(Unit.Default);
    }

    internal void EnsureIdle()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_writing.Value || _cancelPreview is not null) throw new InvalidOperationException("Finish the current edit first.");
    }

    private void BeginWrite() { EnsureIdle(); _writing.Value = true; }

    public ValuePreview<T> Preview<T>(ReactiveProperty<T> property, string name)
    {
        EnsureIdle();
        var preview = new ValuePreview<T>(this, property, name);
        _cancelPreview = preview.Cancel;
        return preview;
    }

    internal void EndPreview() => _cancelPreview = null;
    internal void RecordPreview(string name, Change change)
    {
        BeginWrite();
        try
        {
            var recording = new Recording(this);
            recording.TrySetName(name, 0);
            recording.Changes.Add(change);
            Store(recording, CommitMode.Separate, null);
        }
        finally { _writing.Value = false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _cancelPreview?.Invoke();
        EnsureIdle();
        _disposed = true;
        for (int i = Count - 1; i >= 0; i--) _entries[i].Recording.Discard(i < Cursor);
        _entries.Clear();
        Cursor = 0;
        VersionChanged.Dispose();
        HistoryNavigated.Dispose();
        _modified.Dispose();
        _writing.Dispose();
    }
}
