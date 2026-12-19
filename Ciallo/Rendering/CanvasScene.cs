using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Rendering;

// One coherent set of prepared views. Explicit reads never advance the live publication.
internal readonly record struct SceneSample(CanvasSceneVersion Content, CanvasSceneVersion? Foreground, CanvasSceneVersion? Underlay,
    PaintFrame ContentFrame, PaintFrame? FrontFrame, PaintFrame? BackFrame, int Frame);

internal enum ScenePosition { Bottom, Top }

// Placements belong to the scene, not the drawable or the viewport looking at it.
internal sealed class CanvasScene : IDisposable
{
    private static int _nextId;
    internal int SceneId { get; } = Interlocked.Increment(ref _nextId);
    private readonly CanvasUpdates _updates = CanvasUpdates.Current;
    private readonly LinkedList<CanvasItemView> _roots = new();
    private LinkedListNode<CanvasItemView>? _documentNode;
    private DocumentView? Document => (DocumentView?)_documentNode?.Value;
    private Dictionary<(Entity, ScenePosition), LinkedList<CanvasItemView>> _layers = [];
    internal SceneFields Fields { get; }
    private readonly SceneFields.Frame _docFrame = new(), _backFrame = new(), _frontFrame = new();
    private readonly SceneDependencies _localEdits;
    private readonly RootBatch _before, _after;
    private readonly Action _publish;
    private bool _needsPrepare;
    private bool _dirtyContent, _dirtyPlayback, _queued, _closed;
    public event Action? Changed;

    public Entity ContentRoot
    {
        get;
        set { if (field != value) { field = value; DocumentChanged(RenderChange.Composition); } }
    }

    public CanvasScene()
    {
        Fields = new(Schedule);
        _before = new(Schedule); _after = new(Schedule);
        _localEdits = new(Schedule);
        _publish = Publish;
    }

    public IDisposable Add(CanvasItemView view, ScenePosition at = ScenePosition.Top)
    {
        if (view is DocumentView && Document != null) throw new InvalidOperationException("A canvas scene can contain only one document.");
        var node = at == ScenePosition.Bottom ? _roots.AddFirst(view) : _roots.AddLast(view);
        if (view is DocumentView document)
        {
            _documentNode = node;
            document.ResourceChanged += ResourceChanged;
            document.Published += DocumentChanged;
            _dirtyContent = _before.Structure = _after.Structure = true;
        }
        else BatchOf(node).Structure = true;
        Schedule();
        return Disposable.Create(() =>
        {
            if (view is DocumentView doc)
            {
                doc.ResourceChanged -= ResourceChanged;
                doc.Published -= DocumentChanged;
                _documentNode = null;
                ContentRoot = Entity.Null;
                _layers = []; Fields.Clear();
                _dirtyContent = _before.Structure = _after.Structure = true;
            }
            else BatchOf(node).Structure = true;
            _roots.Remove(node);
            Schedule();
        });
    }

    public IDisposable Add(CanvasItemView view, Entity layer, ScenePosition at = ScenePosition.Top)
    {
        if (Document == null) throw new ArgumentException("Cannot place into a layer without a document.", nameof(layer));
        Document.RequireLayer(layer);
        if (view is DocumentView) throw new ArgumentException("A document belongs at the scene root.", nameof(view));
        var table = _layers; var key = (layer, at);
        if (!table.TryGetValue(key, out var list)) table.Add(key, list = new());
        var node = at == ScenePosition.Bottom ? list.AddFirst(view) : list.AddLast(view);
        DocumentChanged(RenderChange.Structure);
        return Disposable.Create(() =>
        {
            list.Remove(node); if (list.Count == 0) table.Remove(key);
            if (table == _layers) DocumentChanged(RenderChange.Structure);
        });
    }

    internal IReadOnlyCollection<CanvasItemView> At(Entity layer, ScenePosition at) => _layers.TryGetValue((layer, at), out var list) ? list : [];
    internal HashSet<Entity> PlacementPaths()
    {
        var paths = new HashSet<Entity>();
        foreach (var (layer, _) in _layers.Keys)
            DocumentView.IncludeLayerPath(layer, paths);
        return paths;
    }
    private void ResourceChanged(RenderResource resource, RenderChange change)
    { if (HasLayerEdits) _localEdits.OnChange(resource, change); }
    internal bool HasLayerEdits => _layers.Count != 0;

    private RootBatch BatchOf(LinkedListNode<CanvasItemView> node)
    {
        if (_documentNode != null)
            for (var n = node.Next; n != null; n = n.Next) if (n == _documentNode) return _before;
        return _after;
    }
    internal IEnumerable<CanvasItemView> ForegroundViews => Between(_documentNode == null ? _roots.First : _documentNode.Next, null);
    private static IEnumerable<CanvasItemView> Between(LinkedListNode<CanvasItemView>? first, LinkedListNode<CanvasItemView>? end)
    { for (var n = first; n != end; n = n!.Next) yield return n!.Value; }

    private sealed class RootBatch(Action schedule) : IDisposable
    {
        private readonly SceneDependencies _edits = new(schedule);
        internal bool Structure;
        internal CanvasSceneVersion? Version;
        internal void Refresh(LinkedListNode<CanvasItemView>? first, LinkedListNode<CanvasItemView>? end)
        {
            if (!Structure && (_edits.Changes & RenderChange.Structure) == 0)
            {
                if (_edits.Changes != RenderChange.None) _edits.PublishDrawing(Version!.Scene);
                return;
            }
            Version = first == end ? null : new(PaintScene.FromViews(Between(first, end), _edits.Read));
            _edits.Finish(); Structure = false;
        }
        public void Dispose() => _edits.Dispose();
    }
    private CanvasSceneVersion? _content;
    private static readonly CanvasSceneVersion Empty = new(PaintScene.FromViews([], _ => { }));
    internal CanvasSceneVersion Content => _content ?? _after.Version ?? Empty;
    internal CanvasSceneVersion? Underlay => _before.Version;
    internal CanvasSceneVersion? Foreground => _content == null ? null : _after.Version;
    internal PaintFrame ContentFrame => (_content == null ? _frontFrame.Value : _docFrame.Value) ?? Empty.Scene.Edits.Initial;
    internal PaintFrame? FrontFrame => _content == null ? null : _frontFrame.Value;
    internal PaintFrame? BackFrame => _backFrame.Value;
    internal int Frame { get; private set; }
    private void DocumentChanged(RenderChange changes)
    {
        _dirtyContent |= (changes & RenderChange.Structure) != 0;
        _dirtyPlayback |= (changes & RenderChange.Composition) != 0;
        Schedule();
    }
    private void Schedule()
    {
        _needsPrepare = true;
        if (_queued || _closed) return;
        _queued = true; _updates.Schedule(_publish);
    }
    internal SceneSample Published { get; private set; } = new(Empty, null, null, Empty.Scene.Edits.Initial, null, null, 0);
    internal SceneSample Read()
    {
        Document?.FlushPending();
        if (_needsPrepare) Prepare();
        return new(Content, Foreground, Underlay, ContentFrame, FrontFrame, BackFrame, Frame);
    }
    private void Prepare()
    {
        _needsPrepare = false;
        var changes = _localEdits.Changes;
        bool rebuild = _dirtyContent || (changes & RenderChange.Structure) != 0;
        if (!rebuild && changes != RenderChange.None) _localEdits.PublishDrawing(_content!.Scene);
        if (rebuild || _dirtyPlayback || (changes & RenderChange.Composition) != 0)
        {
            _content = PrepareContent(rebuild);
            if (rebuild) _localEdits.Finish();
            _dirtyContent = _dirtyPlayback = false;
        }
        _before.Refresh(_documentNode == null ? null : _roots.First, _documentNode);
        _after.Refresh(_documentNode == null ? _roots.First : _documentNode.Next, null);
        Frame = Document?.Frame ?? 0;
        _docFrame.Publish(_content, Fields); _backFrame.Publish(_before.Version, Fields); _frontFrame.Publish(_after.Version, Fields);
        Fields.Finish();
    }
    private CanvasSceneVersion? PrepareContent(bool rebuild)
    {
        if (Document is not { } doc) return null;
        var resources = doc.Version.Resources;
        if (HasLayerEdits)
            resources = rebuild ? new(new PaintScene(doc.Scene, this, _localEdits.Read)) : _content!.Resources;
        var scene = resources.Scene;
        var root = ContentRoot.IsNull ? null : scene.Root.Find(ContentRoot);
        if (root == null && !HasLayerEdits) return doc.Version;
        return new(resources, new PaintPlayback(scene, null, doc.Frame, root));
    }
    private void Publish()
    {
        if (_closed) return;
        Published = Read();
        _queued = false;
        if (Diagnostics.AppLog.Tracing) Diagnostics.AppLog.Render.Information("ScenePublished {SceneId} {Frame}", SceneId, Frame);
        Changed?.Invoke();
    }
    public void Dispose()
    {
        _closed = true;
        if (Document is { } doc) { doc.Published -= DocumentChanged; doc.ResourceChanged -= ResourceChanged; }
        Fields.Clear(); _before.Dispose(); _after.Dispose(); _localEdits.Dispose(); Changed = null;
    }
}
