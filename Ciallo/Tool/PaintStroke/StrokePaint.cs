using System.Collections.Immutable;
using System.Numerics;
using Avalonia.Input;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class StrokeHover : Interaction
{
    [StateAccess]
    internal PaintStrokeTool Tool = null!;
    private readonly CompositeDisposable _life = new();
    private PointView _hint = null!;

    public override void Start(ToolCursor c)
    {
        _hint = new(StrokeMaterial.WireframeDots);
        Scene.Add(_hint).AddTo(_life);
        _hint.AddTo(_life);
        Update(c);
    }

    public override void Moving(ToolCursor cursor) => Update(cursor);

    public override void RefreshCursor(CursorRefresh reason) => Update(LatestCursor);

    public override void PointerLeft() => _hint.SetPoints([], 3);

    private void Update(ToolCursor c) =>
        _hint.SetPoints(
            InteractionManager.HasCursor && Tool.Find(c.Position) is { } p ? [p.HitPoint] : [],
            AppPreference.StrokeDotRadius
        );

    public override Action? End(ToolCursor c)
    {
        _life.Clear();
        return null;
    }
}

[RegisterState] internal sealed class PaintStrokeInteractor : FreehandPaint;
[RegisterState] internal sealed class PaintStrokePolyCubicBezierInteractor : PolyCubicBezierPaint;

internal sealed class StrokePaint : PaintOutput
{
    private readonly PaintStrokeTool _tool;
    private readonly Entity _document, _layer, _brush;
    private readonly Vector4 _color;
    private readonly StrokeView _view;
    private readonly PointView _hint;
    private readonly Func<float, float> _radius;
    private readonly PaintStrokeGeometryBuilder _builder = new();
    private readonly PaintStrokeSnapTarget? _start;
    internal override Vector2 AnchorPosition(Vector2 p) => _tool.Find(p)?.HitPoint ?? p;
    internal override float CurvePressure => _tool.CurvePressure.Value;

    internal StrokePaint(PaintStrokeTool tool, Entity document, CanvasScene scene, ToolCursor cursor, CompositeDisposable lifetime)
    {
        _tool = tool;
        _document = document;
        _layer = tool.Target;
        _brush = document.Get<SelectionManager>().WorkingStrokeBrush.Value;
        StrokeMaterial.From(_brush).Shared?.PreviewPainting(lifetime);
        _color = document.Get<ColorManager>().CurrentColor.Value;
        _view = new(StrokeMaterial.From(_brush)) { ShapeColor = _color };
        scene.Add(_view, _layer, ScenePosition.Top).AddTo(lifetime);
        _view.AddTo(lifetime);
        _hint = new(StrokeMaterial.WireframeDots);
        scene.Add(_hint).AddTo(lifetime);
        _hint.AddTo(lifetime);
        var s = _brush.Get<StrokeBrushSetting>();
        var r = s.IndependentRadius.Value ?? document.Get<BrushManager>().CurrentStrokeRadius.Value;
        if (s.ActiveBrushFlags.Value.HasFlag(BrushFlags.Pressure2Radius))
        {
            var curve = new NaturalCubicSpline(s.Pressure2RadiusCurve.Value);
            _radius = p => r * curve.Sample(p);
        }
        else _radius = _ => r;
        _start = tool.Find(cursor.Position);
    }

    private PaintStrokeGeometry Build(PolylineSamples samples) =>
        _builder.Build(
            samples,
            new(
                _tool.PressureTaperStartEnabled.Value ? _tool.PressureTaperStartLength.Value : 0,
                _tool.PressureTaperEndEnabled.Value ? _tool.PressureTaperEndLength.Value : 0
            ),
            _radius
        );

    internal override void Preview(PolylineSamples s)
    {
        var g = Build(s);
        _view.SetGeometry(g.Positions, g.Radii, g.Pressures);
        List<Vector2> points = [];
        if (_start is { } a)
            points.Add(a.HitPoint);
        if (s.Count > 0 && _tool.Find(s.Positions[^1]) is { } b)
            points.Add(b.HitPoint);
        _hint.SetPoints([.. points], AppPreference.StrokeDotRadius);
    }

    internal override Action Finish(PolylineSamples s)
    {
        var end = _tool.Find(s.Positions[^1]);
        if (_start != null || end != null)
            s = PaintStrokeSnap.BuildRepairedGeometry(
                _tool.Topology.CurrentValue,
                s,
                _start,
                end,
                _tool.SnapDistance.Value
            );
        var g = Build(s);
        ImmutableArray<Vector2> p = [.. g.Positions],
            t = [.. g.Tilts];
        ImmutableArray<float> r = [.. g.Radii],
            pressure = [.. g.Pressures];
        return () =>
        {
            using var cmd = CommandBuffer.Begin(_document, "Paint stroke");
            BrushEdits.Reveal(cmd, _brush);
            cmd.AddStroke(out var shape, _layer, _brush, _color)
                .SetSamples(shape, p, r, pressure, t)
                .Commit();
        };
    }
}
