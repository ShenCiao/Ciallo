namespace Ciallo.Rendering;

// An editable field on the original view. A scene can give that field a temporary value
// without rebinding the view, changing the document or allocating another draw slot.
internal abstract class ViewFieldBase(RenderResource owner) { internal RenderResource Owner => owner; }
internal sealed class ViewField<T>(RenderResource owner, Func<T> read) : ViewFieldBase(owner)
{
    internal T Read(SceneFields? fields) => fields != null && fields.TryRead(this, out var value) ? value : read();
    public SceneValue<T> In(CanvasScene scene) => scene.Fields.Open(this, read());
}

internal sealed class SceneValue<T>(ViewField<T> key, SceneFields fields, T initial) : IDisposable
{
    private bool _closed;
    public T Value
    {
        get;
        set
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value; fields.Changed(key);
        }
    } = initial;
    public void Dispose()
    {
        if (_closed) return;
        _closed = true; fields.Close(key, this);
    }
}

internal sealed class SceneFields(Action schedule)
{
    private readonly Dictionary<ViewFieldBase, object> _values = [];
    private readonly HashSet<RenderResource> _dirty = [];
    private bool _removed;
    internal SceneValue<T> Open<T>(ViewField<T> key, T initial)
    {
        var value = new SceneValue<T>(key, this, initial);
        _values.Add(key, value); Changed(key);
        return value;
    }
    internal bool TryRead<T>(ViewField<T> key, out T value)
    {
        if (_values.TryGetValue(key, out var entry)) { value = ((SceneValue<T>)entry).Value; return true; }
        value = default!; return false;
    }
    internal void Changed(ViewFieldBase key) { _dirty.Add(key.Owner); schedule(); }
    internal void Close(ViewFieldBase key, object value)
    {
        if (_values.GetValueOrDefault(key) != value) return; // The document can leave and re-enter this scene.
        _values.Remove(key); _removed = true; schedule();
    }
    internal void Clear() { _values.Clear(); _dirty.Clear(); _removed = true; }
    internal void Finish() { _dirty.Clear(); _removed = false; }

    // A scene forks only the immutable frame deltas, never the scene geometry or playback plans.
    internal sealed class Frame
    {
        private PaintFrame? _base;
        internal PaintFrame? Value { get; private set; }
        internal void Publish(CanvasSceneVersion? version, SceneFields fields)
        {
            var baseline = version?.Scene.Edits.Current;
            if (baseline == null || fields._values.Count == 0) Value = baseline;
            else if (fields._removed || _base == null || !baseline.SharesDrawingWith(_base))
                Value = version!.Scene.Edits.ApplyFields(baseline, fields, fields._values.Keys.Select(f => f.Owner).Distinct());
            else
            {
                // Material state is independent of the temporary geometry in this canvas.
                if (baseline.Materials != _base.Materials) Value = Value! with { Materials = baseline.Materials };
                if (fields._dirty.Count != 0) Value = version!.Scene.Edits.ApplyFields(Value!, fields, fields._dirty);
            }
            _base = baseline;
        }
    }
}
