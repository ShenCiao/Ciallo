using Avalonia.Threading;

namespace Ciallo.Rendering;

// Editor-thread change delivery. A batch coalesces notifications, never explicit reads.
internal sealed class CanvasUpdates
{
    [ThreadStatic] private static CanvasUpdates? _current;
    internal static CanvasUpdates Current => _current ??= new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Queue<Action> _pending = new();
    private readonly Action _dispatch;
    private int _depth;
    private bool _posted, _draining;
    public CanvasUpdates() => _dispatch = () => { _posted = false; if (_depth == 0) Drain(); };
    internal readonly struct Batch(CanvasUpdates updates) : IDisposable
    {
        public void Dispose() { if (--updates._depth == 0) updates.Drain(); }
    }
    public static Batch DeferScenePublication()
    {
        var updates = Current;
        updates._depth++;
        return new(updates);
    }
    public void Schedule(Action refresh)
    {
        _pending.Enqueue(refresh);
        if (_depth != 0 || _posted || _draining) return;
        _posted = true;
        _dispatcher.Post(_dispatch, DispatcherPriority.Default);
    }
    private void Drain()
    {
        if (_pending.Count == 0 || _draining) return;
        _draining = true;
        try { while (_pending.TryDequeue(out var refresh)) refresh(); }
        finally { _draining = false; }
    }
}

// Discover dependencies while compiling the plan, including visually empty layers and materials.
internal sealed class SceneDependencies(Action schedule, Action<RenderResource, RenderChange>? forward = null) : IDisposable
{
    private HashSet<RenderResource> _current = [], _next = [];
    private readonly Dictionary<RenderResource, RenderChange> _dirty = [];
    internal void OnChange(RenderResource resource, RenderChange change)
    {
        if (!_dirty.TryGetValue(resource, out var previous) || previous < change) _dirty[resource] = change;
        forward?.Invoke(resource, change);
        schedule();
    }
    public bool HasChanges => _dirty.Count != 0;
    public bool TryPublish(PaintScene scene)
    {
        bool done = scene.Edits.TryPublish(_dirty);
        _dirty.Clear();
        return done;
    }
    public void Read(RenderResource resource)
    {
        if (_next.Add(resource) && !_current.Contains(resource)) resource.Changed += OnChange;
    }
    public void Finish()
    {
        foreach (var r in _current) if (!_next.Contains(r)) r.Changed -= OnChange;
        (_current, _next) = (_next, _current);
        _next.Clear();
        _dirty.Clear();
    }
    public void Dispose() { foreach (var r in _current) r.Changed -= OnChange; _current.Clear(); }
}
