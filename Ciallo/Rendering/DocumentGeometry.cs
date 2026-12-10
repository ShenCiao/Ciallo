using Frent;

namespace Ciallo.Rendering;

// A document's structural plans share immutable per-layer geometry pages. Global draw numbers may
// move; neither that nor an insertion in another layer changes a page's data or its device buffer.
internal sealed class DocumentGeometry
{
    internal readonly LayerPages<Segment> Lines = new();
    internal readonly LayerPages<FillPatch> Fills = new();
    private Dictionary<Entity, (Entity Id, CanvasItemView View)[]> _children = [], _activeChildren = [];
    internal void InvalidateChildren(Entity parent) => _children.Remove(parent);
    internal (Entity Id, CanvasItemView View)[] ChildrenOf(Entity parent)
    {
        if (!_children.TryGetValue(parent, out var children)) children = [.. CanvasViews.ChildrenOf(parent)];
        _activeChildren.Add(parent, children);
        return children;
    }
    private Dictionary<BrushPrimitiveView, int> _previous = [], _next = [];
    private readonly Stack<int> _free = [];
    private int _end;
    internal int BrushSlot(BrushPrimitiveView brush)
    {
        int slot = _previous.TryGetValue(brush, out var old) ? old : _free.TryPop(out var hole) ? hole : _end++;
        _next.Add(brush, slot);
        return slot;
    }
    internal void Finish()
    {
        (_children, _activeChildren) = (_activeChildren, _children); _activeChildren.Clear();
        foreach (var (brush, slot) in _previous) if (!_next.ContainsKey(brush)) _free.Push(slot);
        (_previous, _next) = (_next, _previous); _next.Clear();
    }
}

internal readonly record struct PagePart(Entity Layer, RenderResource Source, int Draw, int Style);
internal sealed class LayerPages<T> where T : unmanaged
{
    private readonly record struct Member(RenderResource Source, long Revision, int Style);
    private readonly record struct Slice(int First, int Count, PaintBounds Bounds);
    private sealed record Page(Member[] Members, Slice[] Slices, T[] Data);
    private Dictionary<Entity, Page> _previous = [], _next = [];

    internal T[][] Build(List<PagePart> parts, PaintStep[] steps, PaintBounds[] bounds, List<PrimitiveRange> ranges, Measure<T> measure)
    {
        var pages = new List<T[]> { Array.Empty<T>() }; // slot zero is also valid for an empty or exclusively edited pass
        foreach (var layer in parts.GroupBy(p => p.Layer))
        {
            var sources = layer.ToArray();
            if (!_previous.TryGetValue(layer.Key, out var page) || !Matches(page.Members, sources))
                page = Pack(sources, measure);
            _next.Add(layer.Key, page);
            int slot = pages.Count; pages.Add(page.Data);
            for (int i = 0; i < sources.Length; i++)
            {
                var part = sources[i]; var slice = page.Slices[i];
                ref var step = ref steps[part.Draw];
                step = step with { Page = slot, First = step.Count == 0 ? slice.First : step.First, Count = step.Count + slice.Count };
                bounds[part.Draw] = bounds[part.Draw].Union(slice.Bounds);
                ranges.Add(new(part.Source, part.Draw, slice.First, slice.Count, part.Style, slice.Bounds));
            }
        }
        (_previous, _next) = (_next, _previous); _next.Clear();
        return [.. pages];
    }
    private static bool Matches(Member[] cached, PagePart[] sources)
    {
        if (cached.Length != sources.Length) return false;
        for (int i = 0; i < cached.Length; i++)
        {
            var p = sources[i];
            if (cached[i] != new Member(p.Source, p.Source.Revision, p.Style)) return false;
        }
        return true;
    }
    private static Page Pack(PagePart[] sources, Measure<T> measure)
    {
        var pieces = new Piece<T>[sources.Length]; var members = new Member[sources.Length];
        int count = 0;
        for (int i = 0; i < pieces.Length; i++)
        {
            var p = sources[i]; members[i] = new(p.Source, p.Source.Revision, p.Style);
            pieces[i] = ((IInstanceSource<T>)p.Source).Capture(p.Style, false); count += pieces[i].Count;
        }
        var data = new T[count]; var slices = new Slice[pieces.Length]; int first = 0;
        for (int i = 0; i < pieces.Length; i++)
        {
            var span = data.AsSpan(first, pieces[i].Count); pieces[i].Write(span);
            slices[i] = new(first, span.Length, measure(span)); first += span.Length;
        }
        return new(members, slices, data);
    }
}
