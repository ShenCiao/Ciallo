using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using Ciallo.Data;
using Frent;
using Frent.Components;
using ObservableCollections;
using R3;

namespace Ciallo.Geometry;

/// <summary>Live stroke boundaries on a shape layer or the references of a vector-fill layer.</summary>
public sealed class LayerStrokeTopology(Entity layer) : IDestroyable
{
    private StrokeBoundaryIndex? _index;

    public static long SourceId(Entity stroke) => Unsafe.BitCast<Entity, long>(stroke);
    public static Entity SourceEntity(long id) => Unsafe.BitCast<long, Entity>(id);

    /// <summary>Observe and query on the document's dispatcher. Null means an update is pending;
    /// an empty, settled layer publishes a queryable exterior face. Use the borrowed arrangement
    /// only until the next notification and do not dispose it.</summary>
    public static ReadOnlyReactiveProperty<StrokeArrangement?> For(Entity layer) => layer.Get<LayerStrokeTopology>().Ready;
    private ReadOnlyReactiveProperty<StrokeArrangement?> Ready => (_index ??= new(layer)).Ready;
    internal void PrepareSnapshot() => _index = new(layer, snapshot: true);
    public void Destroy() => _index?.Dispose();
}

internal sealed class StrokeBoundaryIndex : IDisposable
{
    private static readonly SemaphoreSlim Workers = new(Math.Max(1, Environment.ProcessorCount - 3));
    private readonly Dispatcher _owner = Dispatcher.CurrentDispatcher;
    private readonly StrokeArrangement.Store _store = new();
    private readonly ReactiveProperty<StrokeArrangement?> _ready;
    private readonly Dictionary<Entity, IDisposable> _layers = [], _lines = [];
    private readonly HashSet<Entity> _boundaries = [];
    private readonly Dictionary<long, BoundaryStroke> _pending = [];
    private readonly IDisposable? _references;
    private bool _scheduled, _destroyed;
    private Task<int>? _writer;

    public ReadOnlyReactiveProperty<StrokeArrangement?> Ready => _ready;

    internal StrokeBoundaryIndex(Entity layer, bool snapshot = false)
    {
        _scheduled = snapshot;
        _ready = new(new StrokeArrangement(_store, 0));
        if (layer.Has<ShapeLayerSetting>()) WatchLayer(layer);
        else
        {
            var references = layer.Get<VectorFillLayerSetting>().ReferenceLayers;
            void SyncReferences()
            {
                foreach (var old in _layers.Keys.Where(e => !references.Contains(e)).ToArray()) UnwatchLayer(old);
                foreach (var current in references) if (!_layers.ContainsKey(current)) WatchLayer(current);
            }
            _references = references.ObserveChanged().Subscribe(_ => SyncReferences());
            SyncReferences();
        }
        if (snapshot)
        {
            if (_pending.Count != 0)
            {
                _ready.Value = new StrokeArrangement(_store, _store.Apply([.. _pending.Values]));
                _pending.Clear();
            }
            _scheduled = false;
        }
    }

    private void WatchLayer(Entity layer)
    {
        _layers.Add(layer, layer.Node().ObserveMutation().Subscribe(m =>
        {
            if (!m.Target.Has<StrokeSetting>()) return;
            bool before = _layers.ContainsKey(m.OldParent), after = _layers.ContainsKey(m.NewParent);
            if (before == after) return; // Includes moves between two observed parents.
            if (after) WatchLine(m.Target); else UnwatchLine(m.Target);
        }));
        foreach (var child in layer.Node().Children) if (child.Has<StrokeSetting>()) WatchLine(child);
    }

    private void UnwatchLayer(Entity layer)
    {
        _layers[layer].Dispose();
        _layers.Remove(layer);
        foreach (var child in layer.Node().Children) if (child.Has<StrokeSetting>()) UnwatchLine(child);
    }

    private void WatchLine(Entity line)
    {
        var positions = line.Get<SampledPolyline>().Positions;
        _lines.Add(line, positions.Skip(1).Subscribe(p => SyncLine(line, p)));
        SyncLine(line, positions.Value);
    }

    private void SyncLine(Entity line, ImmutableArray<Vector2> points)
    {
        for (int i = 1; i < points.Length; ++i)
        {
            if (points[i].IsEqualApprox(points[i-1])) continue;
            _boundaries.Add(line);
            Queue(line, points);
            return;
        }
        if (_boundaries.Remove(line)) Queue(line, []);
    }

    private void UnwatchLine(Entity line)
    {
        _lines[line].Dispose();
        _lines.Remove(line);
        if (_boundaries.Remove(line)) Queue(line, []);
    }

    private void Queue(Entity line, ImmutableArray<Vector2> points)
    {
        long id = LayerStrokeTopology.SourceId(line);
        _pending[id] = new(id, points);
        if (!_scheduled)
        {
            _scheduled = true;
            _owner.Post(Drain, DispatcherPriority.Background);
        }
        _ready.Value?.Dispose();
        _ready.Value = null;
    }

    // Only the dispatcher touches subscriptions, Frent or the pending dictionary. The worker gets
    // immutable sample arrays and exclusive use of the native store until its batch completes.
    private async void Drain()
    {
        while (!_destroyed)
        {
            await Workers.WaitAsync();
            if (_destroyed) { Workers.Release(); return; }
            var batch = _pending.Values.ToArray();
            _pending.Clear();
            _writer = Task.Run(() =>
            {
                try { return _store.Apply(batch); }
                finally { Workers.Release(); }
            });
            int count = await _writer;
            _writer = null;
            if (_destroyed) return;
            if (_pending.Count != 0) continue;
            _scheduled = false; // A synchronous subscriber can queue the next edit.
            _ready.Value = new StrokeArrangement(_store, count);
            return;
        }
    }

    public void Dispose()
    {
        _destroyed = true;
        _references?.Dispose();
        foreach (var subscription in _layers.Values) subscription.Dispose();
        foreach (var subscription in _lines.Values) subscription.Dispose();
        _pending.Clear();
        _ready.Value?.Dispose();
        _ready.Value = null;
        _ready.Dispose();
        // Even if the dispatcher stops pumping during shutdown, release after the last native call.
        if (_writer is { IsCompleted: false } writer)
            _ = writer.ContinueWith(_ => _store.Dispose(), TaskScheduler.Default);
        else _store.Dispose();
    }
}
