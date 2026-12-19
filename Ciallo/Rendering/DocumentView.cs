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
    internal event Action<bool>? Published;
    internal int Frame { get; private set; }
    public DocumentView(Entity document)
    {
        Document = document;
        _refresh = Refresh;
        _dependencies = new(Schedule, (r, c) => ResourceChanged?.Invoke(r, c));
        Version = Compile();
        var playhead = document.Get<SelectionManager>().CurrentFrame;
        Frame = playhead.Value;
        playhead.Skip(1).Subscribe(_ => Schedule()).AddTo(Bindings);
        document.Node().ObserveMutation(true).Merge(document.Get<DocumentSetting>().MaskEdits).Subscribe(change =>
        {
            _geometry.InvalidateChildren(change.OldParent);
            _geometry.InvalidateChildren(change.NewParent);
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
    private void NotifyPublished(bool rebuilt)
    {
        if (Diagnostics.AppLog.Tracing) Diagnostics.AppLog.Render.Information("DocumentViewUpdated {Rebuilt} {Frame}", rebuilt, Frame);
        Published?.Invoke(rebuilt);
    }
    internal static PaintScene CompileScene(Entity document, Action<RenderResource>? observe = null, DocumentGeometry? geometry = null) =>
        new(document, document.Get<SelectionManager>().CurrentFrame.Value, observe, geometry);

    private CanvasSceneVersion Compile()
    {
        var scene = CompileScene(Document, _dependencies.Read, _geometry);
        _dependencies.Finish();
        return new(scene, documentOwned: true);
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
        var previous = Scene.Edits.Current;
        if (!_structural && _dependencies.TryPublish(Scene))
        {
            if (Frame != previousFrame || !ReferenceEquals(previous, Scene.Edits.Current)) NotifyPublished(false);
            return;
        }
        _structural = false;
        Version.ReleaseDocument();
        Version = Compile();
        NotifyPublished(true);
    }
    public override void Dispose() { _closed = true; _dependencies.Dispose(); Version.ReleaseDocument(); Published = null; base.Dispose(); }
}
