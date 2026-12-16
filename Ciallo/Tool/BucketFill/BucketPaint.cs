using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

internal sealed class BucketBoundaries : IDisposable
{
    private readonly Dictionary<Entity, IDisposable> _lines = [];
    private readonly IDisposable _tree;
    private BucketFillSolver? _solver;
    internal readonly Subject<Unit> Changed = new();

    public BucketBoundaries(Entity layer)
    {
        foreach (var line in layer.Node().Children.Where(e => e.Has<StrokeSetting>()))
            Add(line);
        _tree = layer
            .Node()
            .ObserveMutation()
            .Subscribe(m =>
            {
                if (!m.Target.Has<StrokeSetting>() || m.OldParent == m.NewParent)
                    return;
                if (m.NewParent == layer)
                    Add(m.Target);
                else if (m.OldParent == layer)
                {
                    _lines[m.Target].Dispose();
                    _lines.Remove(m.Target);
                }
                else
                    return;
                Invalidate();
            });
    }

    private void Add(Entity line) =>
        _lines.Add(
            line,
            line.Get<SampledPolyline>().Positions.Skip(1).Subscribe(_ => Invalidate())
        );

    private void Invalidate()
    {
        _solver?.Dispose();
        _solver = null;
        Changed.OnNext(Unit.Default);
    }

    public BucketFillRegion Query(Vector2 p, BucketFillTool tool)
    {
        if (_lines.Count == 0 || !float.IsFinite(p.X) || !float.IsFinite(p.Y))
            return BucketFillRegion.Empty;
        _solver ??= BucketFillSolver.Build([
            .. _lines.Keys.Select(e => e.Get<SampledPolyline>().Positions.Value),
        ]);
        return _solver.Query(p, tool.GapAware.Value, tool.GapFactor.Value, tool.IgnoreHoles.Value);
    }

    public void Dispose()
    {
        Changed.Dispose();
        _tree.Dispose();
        foreach (var b in _lines.Values)
            b.Dispose();
        _solver?.Dispose();
    }
}

[RegisterState]
internal sealed class BucketHover : Interaction
{
    [StateAccess]
    internal BucketFillTool Tool = null!;
    private StrokeView _line = null!;
    private IDisposable _placement = null!;
    private BucketFillRegion? _last;

    public override void Start(ToolCursor c)
    {
        _line = new(StrokeMaterial.DashedWireframe);
        _placement = Scene.Add(_line);
        if (InteractionManager.HasCursor) Update(c.Position);
        else Tool.SetRegion(null);
    }

    public override void RefreshCursor(CursorRefresh reason)
    {
        if (InteractionManager.HasCursor)
            Update(LatestCursor.Position);
    }

    private void Update(Vector2 p)
    {
        var region = Tool.Boundaries.Query(p, Tool);
        if (region == _last)
            return;
        Tool.SetRegion(region);
        _last = region;
        _line.SetPaths(region.Contours, AppPreference.StrokeWireframeRadius);
    }

    public override void PointerLeft()
    {
        Tool.SetRegion(null);
        _last = null;
        _line.SetPaths([], AppPreference.StrokeWireframeRadius);
    }

    public override void Moving(ToolCursor cursor) => Update(cursor.Position);


    public override Action? End(ToolCursor c)
    {
        _placement.Dispose();
        _line.Dispose();
        _last = null;
        return null;
    }
}

[RegisterState]
internal sealed class BucketPaint : CapturingInteraction
{
    [StateAccess]
    internal BucketFillTool Tool = null!;
    private readonly CompositeDisposable _lifetime = new();
    private PolygonFillView _preview = null!;
    private BucketFillRegion? _last;
    private ImmutableArray<Vector2>[] _rings = [];
    private Entity _brush;
    private Vector4 _color;
    private bool _bottom;

    public override void Start(ToolCursor c)
    {
        _brush = Document.Get<SelectionManager>().WorkingFillBrush.Value;
        FillMaterial.From(_brush).Shared?.PreviewPainting(_lifetime);
        _color = Document.Get<ColorManager>().CurrentColor.Value;
        _bottom = Tool.PlaceAtBottom.Value;
        _preview = new(FillMaterial.From(_brush)) { ShapeColor = _color };
        Scene.Add(_preview, PrimaryLayer, _bottom ? ScenePosition.Bottom : ScenePosition.Top).AddTo(_lifetime);
        _preview.AddTo(_lifetime);
        Tool.Boundaries.Changed.Subscribe(_ => InteractionManager.Cancel("BoundariesChanged")).AddTo(_lifetime);
        Update(c.Position);
    }

    internal void RefreshPreview() => Update(LatestCursor.Position);
    public override void RefreshCursor(CursorRefresh reason)
    {
        if (reason == CursorRefresh.ViewportChanged) RefreshPreview();
    }

    private void Update(Vector2 p)
    {
        var region = Tool.Boundaries.Query(p, Tool);
        if (region == _last)
            return;
        Tool.SetRegion(region);
        _last = region;
        _rings =
        [
            .. region.Polygons.Select(poly =>
            {
                var ring = poly.Select(r => (IReadOnlyList<Vector2>)r.RemoveAt(r.Length - 1))
                    .ToArray()
                    .ConnectHoles();
                return ImmutableArray.CreateRange(ring).Add(ring[0]);
            }),
        ];
        _preview.SetTriangles(PolygonMesh.FromRings(_rings), Matrix3x2.Identity);
    }

    public override void Moving(ToolCursor cursor) => Update(cursor.Position);

    public override Action? End(ToolCursor c)
    {
        Update(c.Position);
        var rings = _rings;
        var layer = PrimaryLayer;
        Cancel();
        return rings.Length == 0
            ? null
            : () =>
            {
                using var cmd = CommandBuffer.Begin(Document, "Bucket fill");
                BrushEdits.Reveal(cmd, _brush);
                for (int i = 0; i < rings.Length; i++)
                {
                    var ring = rings[i];
                    var ones = Enumerable.Repeat(1f, ring.Length).ToImmutableArray();
                    cmd.AddFilledPolygon(out var shape, layer, _brush, _color, _bottom ? i : -1)
                        .SetSamples(shape, ring, ones, ones, [.. new Vector2[ring.Length]]);
                }
                cmd.Commit();
            };
    }

    public override Action? Cancel()
    {
        _lifetime.Clear();
        _last = null;
        _rings = [];
        return null;
    }
}
