using System.Collections.Immutable;
using System.Numerics;
using R3;

namespace Ciallo.Geometry;

[Flags]
internal enum HitChannel { Document = 1, Controls = 2, Guides = 4, Snap = 8, Pointer = Document | Controls | Guides, All = -1 }
internal enum HitRule { Point, Crossing, Window, Near }

// Positions and rectangles are in document coordinates; proximity is in physical viewport pixels.
internal readonly record struct HitQuery
{
    public HitRule Rule { get; private init; }
    public Bounds2D Area { get; private init; }
    public float RadiusPixels { get; private init; }
    public HitChannel Channels { get; init; }
    public HitSource? OnlySource { get; init; }
    public HitQuery From(HitSource source) => this with { OnlySource = source };
    public static HitQuery At(Vector2 p, HitChannel channels = HitChannel.Pointer) => new() { Area = new(p, p), Channels = channels };
    // A forgiving click still ranks by front order, not by proximity.
    public static HitQuery At(Vector2 p, float tolerancePixels, HitChannel channels = HitChannel.Pointer) =>
        Near(p, tolerancePixels, channels) with { Rule = HitRule.Point };
    public static HitQuery Crossing(Bounds2D area, HitChannel channels = HitChannel.Document) => new() { Rule = HitRule.Crossing, Area = area, Channels = channels };
    public static HitQuery Window(Bounds2D area, HitChannel channels = HitChannel.Document) => Crossing(area, channels) with { Rule = HitRule.Window };
    public static HitQuery Near(Vector2 p, float radiusPixels, HitChannel channels = HitChannel.Snap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radiusPixels);
        return At(p, channels) with { Rule = HitRule.Near, RadiusPixels = radiusPixels };
    }
}

// Frontmost priority first. Names distinguish independent producers at equal priority without using registration time.
internal readonly record struct HitSource(int Priority, string Name) : IComparable<HitSource>
{
    public int CompareTo(HitSource other) => other.Priority != Priority ? other.Priority.CompareTo(Priority) : string.CompareOrdinal(Name, other.Name);
}
internal readonly record struct PickHit(HitSource Source, object Target, Vector2? Position, float DistancePixels, float? Parameter)
{
    internal int FrontIndex { get; init; }
}

internal sealed class ViewportPicking(Func<float> zoom)
{
    private readonly SortedList<HitSource, (HitChannel Channels, Action<HitTest> Visit)> _sources = [];

    public IDisposable Register(HitSource source, HitChannel channels, Action<HitTest> visit)
    {
        _sources.Add(source, (channels, visit));
        return Disposable.Create(() => _sources.Remove(source));
    }

    public ImmutableArray<PickHit> Hits(HitQuery query, Predicate<PickHit>? accept = null)
    {
        List<PickHit> hits = [];
        Collect(query, hits, accept);
        return [.. hits];
    }

    // Replaces, rather than appends to, a caller-owned buffer. Suitable for every pointer sample of a marquee.
    public void Collect(HitQuery query, List<PickHit> hits, Predicate<PickHit>? accept = null)
    {
        hits.Clear();
        Run(query, hits, accept);
        if (query.Rule == HitRule.Near && hits.Count > 1)
        {
            // List.Sort is not stable. Preserve front order when two targets are equally near.
            hits.Sort(static (a, b) => a.DistancePixels != b.DistancePixels
                ? a.DistancePixels.CompareTo(b.DistancePixels) : a.FrontIndex.CompareTo(b.FrontIndex));
        }
    }
    public PickHit? First(HitQuery query, Predicate<PickHit>? accept = null) => Run(query, null, accept).Best;

    private HitTest Run(HitQuery query, List<PickHit>? hits, Predicate<PickHit>? accept)
    {
        var test = new HitTest(query, zoom(), hits, accept);
        for (int i = 0; i < _sources.Count && !test.Done; i++)
        {
            var s = _sources.GetValueAtIndex(i);
            if ((query.Channels & s.Channels) == 0) continue;
            var key = _sources.GetKeyAtIndex(i);
            if (query.OnlySource is { } only && key != only) continue;
            test.Source = key;
            s.Visit(test);
        }
        return test;
    }
}

// A source supplies geometry/opaque targets front to back, optionally culling by SearchBounds first.
internal sealed class HitTest
{
    private int _accepted;
    private readonly Predicate<PickHit>? _accept;
    private readonly List<PickHit>? _hits;
    public HitQuery Query { get; }
    public float Zoom { get; }
    public Bounds2D SearchBounds { get; }
    internal HitSource Source { get; set; }
    internal PickHit? Best { get; private set; }
    public bool Done => _hits == null && Best.HasValue && (Query.Rule != HitRule.Near || Best.Value.DistancePixels == 0);

    internal HitTest(HitQuery query, float zoom, List<PickHit>? hits, Predicate<PickHit>? accept)
    {
        Query = query; Zoom = zoom; _accept = accept;
        _hits = hits;
        var margin = new Vector2(query.RadiusPixels / zoom);
        SearchBounds = new(query.Area.Min - margin, query.Area.Max + margin);
    }

    // Radius zero represents a mathematical point (e.g. an endpoint offered for snapping).
    public void Point<T>(T target, Vector2 center, float radiusPixels = 0) where T : notnull
    {
        float r = radiusPixels / Zoom;
        if (!Overlaps(new(center - new Vector2(r), center + new Vector2(r)))) return;
        if (Query.Rule is HitRule.Crossing or HitRule.Window)
        {
            if (Query.Rule == HitRule.Window || PickIntersections.Disk(Query.Area, center, r)) Add(target, default, null);
            return;
        }
        var delta = Query.Area.Min - center;
        float d = delta.Length();
        if (d <= r + Query.RadiusPixels / Zoom)
            Add(target, d <= r ? Query.Area.Min : center + delta * (r / d), null);
    }

    public void ScreenBox<T>(T target, Vector2 center, float halfSizePixels) where T : notnull
    {
        var h = new Vector2(halfSizePixels / Zoom);
        Box(target, new(center - h, center + h));
    }

    public void Box<T>(T target, Bounds2D bounds) where T : notnull
    {
        if (!Overlaps(bounds)) return;
        var p = Query.Area.Min;
        var nearest = Vector2.Clamp(p, bounds.Min, bounds.Max);
        Add(target, nearest, null);
    }

    // An infinite guide: no artificial endpoints or canvas-size limit. The center line can be a snap-only source.
    public void GuideLine<T>(T target, Vector2 origin, Vector2 direction, float halfWidthPixels = 0) where T : notnull
    {
        if (Done || Query.Rule == HitRule.Window) return;
        if (direction == Vector2.Zero) throw new ArgumentException("A line needs a nonzero direction.", nameof(direction));
        var n = Vector2.Normalize(new Vector2(-direction.Y, direction.X));
        float width = halfWidthPixels / Zoom;
        if (Query.Rule == HitRule.Crossing)
        {
            var half = Query.Area.Size * .5f;
            var center = Query.Area.Min + half;
            if (MathF.Abs(Vector2.Dot(center - origin, n)) <= width + Vector2.Dot(half, Vector2.Abs(n)))
                Add(target, default, null);
            return;
        }
        var p = Query.Area.Min;
        float d = Vector2.Dot(p - origin, n);
        if (MathF.Abs(d) <= width + Query.RadiusPixels / Zoom)
            Add(target, p - n * (d - Math.Clamp(d, -width, width)), null);
    }

    public void Shape<T>(T target, PickShape geometry, ShapePickMode mode = default) where T : notnull
    {
        if (geometry.Bounds(mode) is not { } bounds || !Overlaps(bounds)) return;
        if (Query.Rule == HitRule.Near || Query.RadiusPixels > 0)
        {
            var contact = geometry.Closest(Query.Area.Min, mode);
            Add(target, contact.Point, contact.Parameter);
        }
        else if (Query.Rule == HitRule.Window || geometry.Intersects(Query.Area, mode))
        {
            var p = Query.Area.Min;
            float? t = Query.Rule == HitRule.Point && geometry.Parameterized ? geometry.Closest(p, mode).Parameter : null;
            Add(target, p, t);
        }
    }

    private bool Overlaps(Bounds2D b) => !Done && (Query.Rule == HitRule.Window
        ? Query.Area.Contains(b.Min) && Query.Area.Contains(b.Max) : SearchBounds.Intersects(b));

    private void Add<T>(T target, Vector2 p, float? t) where T : notnull
    {
        float distance = Query.Rule == HitRule.Near || Query.RadiusPixels > 0 ? Vector2.Distance(Query.Area.Min, p) * Zoom : 0;
        if (distance > Query.RadiusPixels) return;
        var hit = new PickHit(Source, target, Query.Rule is HitRule.Window or HitRule.Crossing ? null : p, distance, t);
        if (_accept?.Invoke(hit) == false) return;
        hit = hit with { FrontIndex = _accepted++ };
        if (Best is not { } best || distance < best.DistancePixels) Best = hit;
        _hits?.Add(hit);
    }
}
