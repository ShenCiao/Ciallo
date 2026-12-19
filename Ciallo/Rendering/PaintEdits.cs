using System.Collections.Immutable;

namespace Ciallo.Rendering;

internal readonly record struct PrimitiveRange(RenderResource Source, int Draw, int First, int Count, int Style, PaintBounds Bounds);
internal readonly record struct ImageSlot(IImagePrimitives Source, int Slot, int Draw, int Index);
// Matches VkDrawIndirectCommand and MTLDrawPrimitivesIndirectArguments.
internal readonly record struct InstanceDraw(uint Vertices, uint Instances, uint FirstVertex, uint FirstInstance);
// A published piece is immutable. Sources already in indexed form can pack directly into the GPU upload span.
internal interface IInstanceWriter<T> where T : unmanaged { int Count { get; } void Write(Span<T> target); }
internal readonly record struct Piece<T>(ReadOnlyMemory<T> Packed, PaintBounds Bounds, IInstanceWriter<T>? Writer = null) where T : unmanaged
{
    public int Count => Writer?.Count ?? Packed.Length;
    public void Write(Span<T> target) { if (Writer != null) Writer.Write(target); else Packed.Span.CopyTo(target); }
}
internal interface IInstanceSource<T> where T : unmanaged { Piece<T> Capture(int style, bool measure, SceneFields? fields = null); }
internal sealed record GeometryBatch<T>(int First, int Capacity, int Count, ImmutableArray<Piece<T>> Parts) where T : unmanaged;

// Resident batches never move. Only edited batches take space in a viewport's writable buffer.
internal sealed record GeometryFrame<T>(ImmutableDictionary<int, GeometryBatch<T>> Batches, int Capacity) where T : unmanaged
{
    public static readonly GeometryFrame<T> Empty = new(ImmutableDictionary<int, GeometryBatch<T>>.Empty, 0);
    public void WriteRanges(GeometryFrame<T> previous, Span<InstanceDraw> ranges)
    {
        foreach (var (draw, batch) in Batches)
        {
            var old = previous.Batches.GetValueOrDefault(draw);
            if (old == null || old.First != batch.First || old.Count != batch.Count)
                ranges[draw] = new(4, (uint)batch.Count, 0, (uint)batch.First);
        }
    }
    // Return the written interval for devices that need a staging copy. A viewport may skip any number of revisions.
    public (int First, int Count) Upload(GeometryFrame<T> previous, Span<T> destination, bool reset)
    {
        int lo = Capacity, hi = 0;
        foreach (var (draw, batch) in Batches)
        {
            var old = reset ? null : previous.Batches.GetValueOrDefault(draw);
            if (ReferenceEquals(old, batch)) continue;
            int dest = batch.First, src = old?.First ?? -1;
            for (int i = 0; i < batch.Parts.Length; i++)
            {
                var part = batch.Parts[i]; int length = part.Count;
                if (length != 0 && (old == null || src != dest || !part.Equals(old.Parts[i])))
                {
                    part.Write(destination.Slice(dest,length)); lo = Math.Min(lo, dest); hi = Math.Max(hi, dest + length);
                }
                dest += length;
                if (old != null) src += old.Parts[i].Count;
            }
        }
        return hi > lo ? (lo, hi-lo) : default;
    }
}

internal delegate PaintBounds Measure<T>(ReadOnlySpan<T> values);
internal sealed class GeometryIndex<T> where T : unmanaged
{
    private readonly Dictionary<int, GeometryBatch<T>> _initial = [];
    private readonly ILookup<RenderResource, (int Draw, int Part, int Style)> _locations;
    public GeometryIndex(T[][] pages, PaintStep[] steps, List<PrimitiveRange> ranges)
    {
        var locations = new List<(RenderResource Source, int Draw, int Part, int Style)>(ranges.Count);
        foreach (var group in ranges.GroupBy(s => s.Draw))
        {
            var parts = ImmutableArray.CreateBuilder<Piece<T>>();
            int count = 0;
            foreach (var r in group)
            {
                locations.Add((r.Source, r.Draw, parts.Count, r.Style));
                var data = pages[steps[r.Draw].Page].AsMemory(r.First, r.Count);
                parts.Add(new(data, r.Bounds)); count += r.Count;
            }
            _initial.Add(group.Key, new(0, 0, count, parts.ToImmutable()));
        }
        _locations = locations.ToLookup(v => v.Source, v => (v.Draw, v.Part, v.Style));
    }
    public IEnumerable<RenderResource> Sources => _locations.Select(group => group.Key);
    public void Update(RenderResource source, ref GeometryFrame<T> geometry, PlanEdits plan)
    {
        var locations = _locations[source];
        var location = locations.First();
        var piece = ((IInstanceSource<T>)source).Capture(location.Style, locations.Any(r => plan.TracksBounds(r.Draw)), plan.Fields);
        foreach (var r in locations)
        {
            var batch = geometry.Batches.GetValueOrDefault(r.Draw) ?? _initial[r.Draw];
            var old = batch.Parts[r.Part];
            int count = batch.Count + piece.Count - old.Count;
            int first = batch.First, capacity = batch.Capacity, end = geometry.Capacity;
            if (capacity == 0 || count > capacity) { capacity = Math.Max(1, Math.Max(count, capacity * 2)); first = end; end = checked(end + capacity); }
            var parts = batch.Parts.SetItem(r.Part, piece);
            geometry = new(geometry.Batches.SetItem(r.Draw, new(first, capacity, count, parts)), end);
            plan.Geometry(r.Draw, old.Bounds, piece.Bounds, parts);
        }
    }
}

// Consecutive draws within one layer. Only the first transition to indirect drawing
// changes recorded commands. Subsequent edits normally just change the input buffers.
internal readonly record struct PaintRange(int First, int Count, int Skip, PaintBounds Bounds, int Revision = 0)
{
    private static int _sequence;
    public PaintRange Refresh(PaintBounds[] bounds, bool commands)
    {
        var box = PaintBounds.Empty;
        foreach (var part in bounds.AsSpan(First, Count)) box = box.Union(part);
        return this with { Bounds = box, Revision = commands ? Interlocked.Increment(ref _sequence) : Revision };
    }
}

// The command topology is fixed. Copy the step/bounds tables only if a draw actually changes range or extent.
internal class PlanEdits(PaintFrame before, HashSet<int> liveBounds, int[] rangeOf, SceneFields? fields)
{
    protected readonly PaintFrame Before = before;
    public PaintStep[] Steps = before.Steps;
    public PaintBounds[] Bounds = before.DrawBounds;
    private Dictionary<int, bool>? _dirtyRanges;
    private void Dirty(int range, bool commands)
    {
        _dirtyRanges ??= [];
        _dirtyRanges[range] = commands || _dirtyRanges.GetValueOrDefault(range);
    }
    protected PaintRange[] FinishRanges()
    {
        if (_dirtyRanges == null) return Before.Ranges;
        var ranges = (PaintRange[])Before.Ranges.Clone();
        foreach (var (slot, commands) in _dirtyRanges)
            ranges[slot] = ranges[slot].Refresh(Bounds, commands);
        return ranges;
    }
    public SceneFields? Fields => fields;
    public bool TracksBounds(int draw) => fields == null && !liveBounds.Contains(draw);
    public void Geometry<T>(int draw, PaintBounds old, PaintBounds next, ImmutableArray<Piece<T>> parts) where T : unmanaged
    {
        var step = Steps[draw];
        if (step.Edited == 0)
        {
            if (Steps == Before.Steps) Steps = (PaintStep[])Steps.Clone();
            Steps[draw] = step with { Edited = draw + 1 };
            Dirty(rangeOf[draw], true);
        }
        // A moving part can reach any point on the paper. Keep the composite commands stable during the gesture.
        if (fields != null) { SetBounds(draw, PaintBounds.Viewport); return; }
        if (old == next || step.Op == PaintOp.Erase || liveBounds.Contains(draw)) return;
        var box = Bounds[draw];
        if (box.MayShrink(old, next)) { box = PaintBounds.Empty; foreach (var part in parts) box = box.Union(part.Bounds); }
        else box = box.Union(next);
        SetBounds(draw, box);
    }
    public void SetBounds(int draw, PaintBounds box)
    {
        if (fields != null) box = PaintBounds.Viewport;
        if (box == Bounds[draw] || liveBounds.Contains(draw)) return;
        if (Bounds == Before.DrawBounds) Bounds = (PaintBounds[])Bounds.Clone();
        Bounds[draw] = box;
        Dirty(rangeOf[draw], false);
    }
}

internal readonly record struct FrameChanges(bool Lines, bool Fills, bool Styles, bool Images, bool Materials);
internal sealed record PaintFrame(PaintStep[] Steps, PaintBounds[] DrawBounds, PaintRange[] Ranges, GeometryFrame<Segment> Lines,
    GeometryFrame<FillPatch> Fills, ImmutableDictionary<int, BrushUniform> Styles, ImmutableDictionary<int, ImagePrimitive> Images,
    MaterialUniform[] Materials)
{
    internal bool SharesDrawingWith(PaintFrame other) =>
        Steps == other.Steps && DrawBounds == other.DrawBounds && Lines == other.Lines && Fills == other.Fills &&
        Styles == other.Styles && Images == other.Images;

    internal FrameChanges ChangesSince(PaintFrame previous) => new(Lines != previous.Lines, Fills != previous.Fills,
        Styles != previous.Styles, Images != previous.Images, Materials != previous.Materials);

    // Field edits can end without changing the scene. Restore any slots no longer overridden.
    internal IEnumerable<KeyValuePair<int, ImagePrimitive>> ImageChanges(PaintFrame previous, PaintScene scene)
    {
        foreach (var change in Images) yield return change;
        foreach (var slot in previous.Images.Keys)
            if (!Images.ContainsKey(slot)) yield return new(slot, scene.Images[slot]);
    }
    public void UploadStyles(PaintScene scene, PaintFrame previous, Span<BrushUniform> target, bool reset)
    {
        if (reset) scene.Brushes.CopyTo(target);
        foreach (var (slot, value) in Styles)
            if (reset || !previous.Styles.TryGetValue(slot, out var old) || old != value) target[slot] = value;
    }
}

// Per-scene source-to-slot index. Publish one immutable revision for both geometry and appearance.
internal sealed class PaintEditIndex
{
    private readonly PaintScene _scene;
    private readonly Dictionary<BrushPrimitiveView, int> _styles;
    private readonly Dictionary<MaterialState, int> _materials;
    private readonly record struct Input(RenderResource Owner, Action<Update, RenderResource> Write);
    private readonly ILookup<RenderResource, Input> _inputs;
    private readonly ILookup<IImagePrimitives, ImageSlot> _images;
    private readonly HashSet<int> _liveBounds;
    private readonly int[] _rangeOf;
    private readonly GeometryIndex<Segment> _lines;
    private readonly GeometryIndex<FillPatch> _fills;
    internal readonly PaintFrame Initial;
    private PaintFrame _current;
    internal PaintFrame Current => Volatile.Read(ref _current);

    public PaintEditIndex(PaintScene scene, List<PrimitiveRange> lines, List<PrimitiveRange> fills, List<ImageSlot> images,
        Dictionary<BrushPrimitiveView,int> styles, Dictionary<MaterialState, int> materials, HashSet<int> liveBounds, List<PaintRange> ranges)
    {
        _scene = scene; _styles = styles; _liveBounds = liveBounds;
        _images = images.ToLookup(i => i.Source);
        _lines = new(scene.LinePages, scene.Draws, lines); _fills = new(scene.FillPages, scene.Draws, fills);
        // Register the writer at slot creation. Notification dispatch has no list of supported view types.
        var inputs = new List<(RenderResource Trigger, Input Slot)>();
        foreach (var mesh in _lines.Sources) inputs.Add((mesh, new(mesh, static (u,r) => u.Index._lines.Update(r, ref u.Lines, u))));
        foreach (var mesh in _fills.Sources) inputs.Add((mesh, new(mesh, static (u,r) => u.Index._fills.Update(r, ref u.Fills, u))));
        foreach (var group in _images) { var r = (RenderResource)group.Key; inputs.Add((r, new(r, static (u,r) => u.Image((IImagePrimitives)r)))); }
        foreach (var primitive in styles.Keys)
        {
            var slot = new Input(primitive, static (u,r) => u.Brush((BrushPrimitiveView)r));
            inputs.Add((primitive,slot)); inputs.Add((primitive.Material!,slot));
        }
        _materials = materials;
        var shared = new MaterialUniform[1 + materials.Count];
        shared[0] = new(1);
        foreach (var (state, slot) in materials)
        {
            shared[slot] = state.Parameters;
            inputs.Add((state, new(state, static (u,r) => u.Material((MaterialState)r))));
        }
        _inputs = inputs.ToLookup(p => p.Trigger, p => p.Slot);
        _rangeOf = new int[scene.Draws.Length];
        var summaries = new PaintRange[ranges.Count];
        for (int i = 0; i < summaries.Length; i++)
        {
            var range = summaries[i] = ranges[i].Refresh(scene.DrawBounds, false);
            _rangeOf.AsSpan(range.First, range.Count).Fill(i);
        }
        Initial = _current = new(scene.Draws, scene.DrawBounds, summaries, GeometryFrame<Segment>.Empty, GeometryFrame<FillPatch>.Empty,
            ImmutableDictionary<int, BrushUniform>.Empty, ImmutableDictionary<int, ImagePrimitive>.Empty, shared);
    }
    public void Publish(HashSet<RenderResource> changes)
    {
        var update = new Update(this, _current);
        foreach (var resource in changes) Dispatch(update, resource, changes);
        if (update.Changed) Volatile.Write(ref _current, update.Finish());
    }

    internal PaintFrame ApplyFields(PaintFrame baseline, SceneFields fields, IEnumerable<RenderResource> owners)
    {
        var update = new Update(this, baseline, fields);
        foreach (var owner in owners)
            Dispatch(update, owner);
        return update.Changed ? update.Finish() : baseline;
    }

    private void Dispatch(Update update, RenderResource resource, HashSet<RenderResource>? changes = null)
    {
        foreach (var slot in _inputs[resource])
            if (slot.Owner == resource || changes == null || !changes.Contains(slot.Owner)) slot.Write(update, slot.Owner);
    }

    private sealed class Update(PaintEditIndex index, PaintFrame old, SceneFields? fields = null) : PlanEdits(old, index._liveBounds, index._rangeOf, fields)
    {
        internal PaintEditIndex Index => index;
        internal GeometryFrame<Segment> Lines = old.Lines;
        internal GeometryFrame<FillPatch> Fills = old.Fills;
        private ImmutableDictionary<int, BrushUniform> _styles = old.Styles;
        private ImmutableDictionary<int, ImagePrimitive> _images = old.Images;
        private MaterialUniform[] _materials = old.Materials;
        internal bool Changed => _materials != Before.Materials || !ReferenceEquals(Lines,Before.Lines) || !ReferenceEquals(Fills,Before.Fills) || _styles != Before.Styles || _images != Before.Images;
        internal PaintFrame Finish() => new(Steps, Bounds, FinishRanges(), Lines, Fills, _styles, _images, _materials);
        internal void Material(MaterialState state)
        {
            int slot = index._materials[state];
            var value = state.Parameters;
            if (_materials[slot] == value) return;
            // One compact snapshot per publication, independent of shape and triangle count.
            if (_materials == Before.Materials) _materials = (MaterialUniform[])_materials.Clone();
            _materials[slot] = value;
        }
        internal void Image(IImagePrimitives source)
        {
            foreach (var slot in index._images[source])
            {
                var value = source.ReadImage(slot.Slot, Fields);
                if (value == _images.GetValueOrDefault(slot.Index, index._scene.Images[slot.Index])) continue;
                _images = _images.SetItem(slot.Index, value); SetBounds(slot.Draw, value.Bounds);
            }
        }
        internal void Brush(BrushPrimitiveView primitive)
        {
            int slot = index._styles[primitive];
            var initial = index._scene.Brushes[slot];
            var value = primitive.Material!.Parameters(primitive.ShapeColor) with { CurveIndex = initial.CurveIndex, MaterialIndex = initial.MaterialIndex };
            if (value != _styles.GetValueOrDefault(slot, initial)) _styles = _styles.SetItem(slot,value);
        }
    }
}
