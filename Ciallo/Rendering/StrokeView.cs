using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Rendering;

internal sealed class StrokeView(StrokeMaterial? material = null) : BrushPrimitiveView(material)
{
    public ViewField<StrokeSamples> Geometry => Mesh.Geometry;
    public void SetGeometry(ImmutableArray<Vector2> positions, ImmutableArray<float> radii, ImmutableArray<float> pressures, Matrix3x2? transform = null) =>
        Mesh.Set(positions, radii, pressures, transform);
    public void SetGeometry(IReadOnlyList<Vector2> positions, IReadOnlyList<float> radii, IReadOnlyList<float> pressures) =>
        Mesh.Set(positions, radii, pressures);

    public void SetGeometry(IReadOnlyList<Vector2> positions, float radius) => Mesh.Set(positions, radius);

    public void SetPaths(IEnumerable<ImmutableArray<Vector2>> paths, float radius) => Mesh.SetPaths(paths, radius);

    internal void BindAppearance(Entity shape)
    {
        BindColor(shape);
        shape.Get<StrokeSetting>().Brush.Subscribe(b => Material = StrokeMaterial.From(b)).AddTo(Bindings);
    }
    internal void Bind(Entity shape)
    {
        BindAppearance(shape);
        var s = shape.Get<SampledPolyline>();
        void Read() => SetGeometry(s.Positions.Value, s.Radii.Value, s.Pressures.Value);
        Read();
        s.Positions.Skip(1).Subscribe(_ => Read()).AddTo(Bindings);
        s.Radii.Skip(1).Subscribe(_ => Read()).AddTo(Bindings);
        s.Pressures.Skip(1).Subscribe(_ => Read()).AddTo(Bindings);
    }
}

// A tool can pass its reusable builder lists. Copy them before returning and grow storage
// geometrically. A document publication already owns immutable arrays and needs no copy.
internal sealed class StrokeMesh : RenderResource, IInstanceSource<Segment>
{
    public StrokeSamples Samples { get; private set; }
    internal ViewField<StrokeSamples> Geometry => field ??= new(this, () => Samples);
    private bool _immutable;
    private Vector2[] _positions = [];
    private float[] _radii = [], _pressures = [];
    private Segment[] _prepared = [], _packed = [];
    private Segment[][] _previousPages = [];

    Piece<Segment> IInstanceSource<Segment>.Capture(int brush, bool measure, SceneFields? fields)
    {
        if (fields != null && fields.TryRead(Geometry, out var samples))
            return new(default, PaintBounds.Empty, new SampleWriter(samples, brush, samples.Count));
        // Immutable document/drag samples can be packed straight into the upload buffer.
        if (_immutable && !measure) return new(default, PaintBounds.Empty, new SampleWriter(Samples, brush, Samples.Count));
        int capacity = Samples.Capacity;
        if (_packed.Length < capacity) Array.Resize(ref _packed, Math.Max(capacity, _packed.Length * 2));
        var packed = _packed.AsSpan(0, Samples.Write(_packed, brush));
        var bounds = measure ? PaintBounds.Of(packed) : PaintBounds.Empty;
        if (packed.Length <= PageSize) return new(packed.ToArray(), bounds);
        // Guides and mutable brush builders often resubmit a long unchanged prefix. Keep immutable
        // pages across revisions: queued frames remain readable without copying the entire selection.
        var pages = new Segment[(packed.Length + PageSize - 1) / PageSize][];
        for (int i = 0; i < pages.Length; i++)
        {
            var page = packed.Slice(i * PageSize, Math.Min(PageSize, packed.Length - i * PageSize));
            pages[i] = i < _previousPages.Length && System.Runtime.InteropServices.MemoryMarshal.AsBytes(page).SequenceEqual(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(_previousPages[i].AsSpan())) ? _previousPages[i] : page.ToArray();
        }
        _previousPages = pages;
        return new(default, bounds, new PageWriter(pages, packed.Length));
    }
    private const int PageSize = 256;
    private sealed class SampleWriter(StrokeSamples samples, int brush, int count) : IInstanceWriter<Segment>
    {
        public int Count => count;
        public void Write(Span<Segment> target) => samples.Write(target, brush);
    }
    private sealed class PageWriter(Segment[][] pages, int count) : IInstanceWriter<Segment>
    {
        public int Count => count;
        public void Write(Span<Segment> target)
        {
            foreach (var page in pages) { page.CopyTo(target); target = target[page.Length..]; }
        }
    }
    public void SetPoints(ReadOnlySpan<Vector2> centers, float radius)
    {
        ReserveInstances(centers.Length);
        for (int i = 0; i < centers.Length; ++i) _prepared[i] = Segment.Dot(centers[i], radius, 1, 0);
        PublishInstances(centers.Length);
    }
    public void SetPaths(IEnumerable<ImmutableArray<Vector2>> paths, float radius)
    {
        int count = 0;
        foreach (var path in paths)
        {
            var samples = new StrokeSamples(path.AsMemory(), default, default, UniformRadius: radius);
            ReserveInstances(count + samples.Capacity);
            count += samples.Write(_prepared.AsSpan(count), 0);
        }
        PublishInstances(count);
    }
    private void ReserveInstances(int count)
    {
        if (_prepared.Length < count) Array.Resize(ref _prepared, Math.Max(count, 2 * _prepared.Length));
    }
    private void PublishInstances(int count)
    {
        if (count == 0) Clear();
        else Set(new(default, default, default, _prepared.AsMemory(0, count)), false);
    }
    public void Clear()
    {
        if (Samples.Capacity != 0) Set(default, false);
    }
    private void Set(StrokeSamples samples, bool immutable)
    {
        Samples = samples; _immutable = immutable;
        Change(RenderChange.Geometry);
    }
    public void Set(ImmutableArray<Vector2> positions, ImmutableArray<float> radii, ImmutableArray<float> pressures, Matrix3x2? transform) =>
        Set(new(positions.AsMemory(), radii.AsMemory(), pressures.AsMemory(), Transform: transform is { IsIdentity: false } ? transform : null), true);
    public void Set(IReadOnlyList<Vector2> positions, IReadOnlyList<float> radii, IReadOnlyList<float> pressures)
    {
        int n = positions.Count; Reserve(n);
        for (int i = 0; i < n; i++) (_positions[i], _radii[i], _pressures[i]) = (positions[i], radii[i], pressures[i]);
        Set(new(_positions.AsMemory(0,n), _radii.AsMemory(0,n), _pressures.AsMemory(0,n)), false);
    }
    public void Set(IReadOnlyList<Vector2> positions, float radius)
    {
        int n = positions.Count; Reserve(n);
        for (int i = 0; i < n; i++) _positions[i] = positions[i];
        Set(new(_positions.AsMemory(0,n), default, default, UniformRadius: radius), false);
    }
    private void Reserve(int n)
    {
        if (_positions.Length >= n) return;
        int capacity = Math.Max(n, Math.Max(64, _positions.Length * 2));
        _positions = new Vector2[capacity]; _radii = new float[capacity]; _pressures = new float[capacity];
    }
}
internal readonly record struct StrokeSamples(ReadOnlyMemory<Vector2> Positions, ReadOnlyMemory<float> Radii, ReadOnlyMemory<float> Pressures, ReadOnlyMemory<Segment> Prepared = default, Matrix3x2? Transform = null, float? UniformRadius = null)
{
    public int Capacity => !Prepared.IsEmpty ? Prepared.Length : Positions.IsEmpty ? 0 : Math.Max(1, Positions.Length - 1);
    public int Count
    {
        get
        {
            if (!Prepared.IsEmpty) return Prepared.Length;
            int n = Positions.Length;
            if (n == 0) return 0;
            if (n == 1) return 1;
            var start = Point(0);
            int count = 0;
            for (int i = 1; i < n; i++) { var end = Point(i); if (end != start) count++; start = end; }
            return count;
        }
    }
    private Vector2 Point(int i) => Transform is { } m ? Vector2.Transform(Positions.Span[i], m) : Positions.Span[i];
    private float Radius(int i) => UniformRadius ?? Radii.Span[i];
    public int Write(Span<Segment> segments, int brush)
    {
        if (!Prepared.IsEmpty)
        {
            var source = Prepared.Span;
            for (int i=0; i<source.Length; ++i) segments[i] = source[i] with { Brush = brush };
            return source.Length;
        }
        if (Positions.IsEmpty) return 0;
        var start = Point(0);
        var pressures = Pressures.Span;
        if (Positions.Length == 1)
        {
            segments[0] = Segment.Dot(start, Radius(0), pressures.IsEmpty ? 1 : pressures[0], brush);
            return 1;
        }
        int count = 0;
        float distance = 0;
        for (int i = 0; i + 1 < Positions.Length; i++)
        {
            int j = i + 1;
            var end = Point(j);
            if (end == start) continue;
            var radii = new Vector2(Radius(i), Radius(j));
            float length = Vector2.Distance(start, end), r0 = MathF.Max(radii.X, 1e-7f), r1 = MathF.Max(radii.Y, 1e-7f);
            float next = distance + (MathF.Abs(r0-r1) < 1e-5f ? 2*length/(r0+r1) : length*MathF.Log(r0/r1)/(r0-r1));
            segments[count++] = new(start, end, radii, pressures.IsEmpty ? Vector2.One : new(pressures[i], pressures[j]), brush, distance, next);
            distance = next; start = end;
        }
        return count;
    }
}
