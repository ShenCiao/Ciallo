using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Rendering;

internal sealed class DocumentView : CanvasItemView
{
    internal Entity Document { get; }
    private readonly CanvasUpdates _updates = CanvasUpdates.Current;
    private readonly SceneDependencies _dependencies;
    private readonly DocumentGeometry _geometry = new();
    private readonly Action _refresh;
    private bool _queued, _closed, _structural;
    public CanvasSceneVersion Version { get; private set; }
    public PaintScene Scene => Version.Scene;
    internal event Action<RenderResource, RenderChange>? ResourceChanged;
    internal event Action<RenderChange>? Published;
    internal int SceneCompilations { get; private set; }
    internal int PlaybackCompilations { get; private set; }
    internal int Frame { get; private set; }
    public DocumentView(Entity document)
    {
        Document = document;
        _refresh = Refresh;
        _dependencies = new(Schedule, (r, c) => ResourceChanged?.Invoke(r, c));
        var playhead = document.Get<SelectionManager>().CurrentFrame;
        Frame = playhead.Value;
        Version = Compile();
        playhead.Skip(1).Subscribe(_ => Schedule()).AddTo(Bindings);
        document.ObserveDrawingChanges().Subscribe(change =>
        {
            _geometry.InvalidateChildren(change.Before);
            _geometry.InvalidateChildren(change.After);
            Invalidate();
        }).AddTo(Bindings);
    }
    internal void RequireLayer(Entity layer)
    {
        var root = layer.OwnerOrSelf();
        while (root.Node().ParentValue is var parent && !parent.IsNull) root = parent;
        if (root != Document || (layer != root && !layer.Has<LayerView>()))
            throw new ArgumentException("Target is not a layer in this document.", nameof(layer));
    }
    internal static void IncludeLayerPath(Entity layer, HashSet<Entity> paths)
    {
        if (layer.IsMask()) paths.Add(layer);
        for (var n = layer.OwnerOrSelf(); !n.IsNull && paths.Add(n); n = n.Node().ParentValue) { }
    }

    internal void FlushPending()
    {
        if (_queued) Refresh();
    }
    internal static PaintScene CompileScene(Entity document, Action<RenderResource>? observe = null, DocumentGeometry? geometry = null) =>
        new(document, observe, geometry);

    private CanvasSceneVersion Compile()
    {
        SceneCompilations++;
        PlaybackCompilations++;
        var scene = CompileScene(Document, _dependencies.Read, _geometry);
        _dependencies.Finish();
        return new(scene, Frame, documentOwned: true);
    }
    private void Invalidate() { _structural = true; Schedule(); }
    private void Schedule()
    {
        if (_queued) return;
        _queued = true;
        _updates.Schedule(_refresh);
    }
    private void Refresh()
    {
        if (_closed || !_queued) return;
        _queued = false;
        int previousFrame = Frame; Frame = Document.Get<SelectionManager>().CurrentFrame.Value;
        var changes = _dependencies.Changes;
        if (_structural) changes |= RenderChange.Structure;
        if ((changes & RenderChange.Structure) != 0)
        {
            _structural = false;
            Version.Resources.ReleaseDocument();
            Version = Compile();
        }
        else
        {
            var previous = Scene.Edits.Current;
            _dependencies.PublishDrawing(Scene);
            if ((changes & RenderChange.Composition) != 0)
            {
                PlaybackCompilations++;
                Version = new(Version.Resources, new PaintPlayback(Scene, null, Frame));
            }
            else if (previousFrame == Frame && ReferenceEquals(previous, Scene.Edits.Current)) return;
        }
        if (Diagnostics.AppLog.Tracing) Diagnostics.AppLog.Render.Information("DocumentViewUpdated {Changes} {Frame}", changes, Frame);
        Published?.Invoke(changes);
    }
    public override void Dispose() { _closed = true; _dependencies.Dispose(); Version.Resources.ReleaseDocument(); Published = null; base.Dispose(); }
}
