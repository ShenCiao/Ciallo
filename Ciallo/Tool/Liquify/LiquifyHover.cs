using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class LiquifyHover : Interaction
{
    [StateAccess] internal LiquifyTool Tool = null!;
    private readonly CompositeDisposable _views = new();
    private static readonly Vector2[] UnitCircle = [.. Enumerable.Range(0, 64).Select(i =>
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * i / 64);
        return new Vector2(cos, sin);
    })];
    private readonly Vector2[] _ring = new Vector2[UnitCircle.Length + 1];
    private StrokeView _circle = null!;

    public override void Start(ToolCursor cursor)
    {
        _circle = Guide(StrokeMaterial.DashedWireframe);
        var targets = Tool.Targets();
        foreach (var target in targets) Tool.ShowMarkerOverlay(target, _views);
        if (Tool.ShowSelectionWireframe.Value && !Tool.Selection.SelectedShapes.Value.IsEmpty)
            Guide(StrokeMaterial.Wireframe).SetPaths(targets.Where(e => !e.Has<VectorFillMarkerSetting>()).Select(Outline),
                AppPreference.StrokeWireframeRadius);
        if (InteractionManager.HasCursor) DrawCircle(cursor);
    }

    private static ImmutableArray<Vector2> Outline(Entity shape)
    {
        var p = shape.Get<SampledPolyline>().Positions.Value;
        return shape.Has<FilledPolygonSetting>() && p[^1] != p[0] ? p.Add(p[0]) : p;
    }

    private StrokeView Guide(StrokeMaterial material)
    {
        var view = new StrokeView(material);
        Scene.Add(view).AddTo(_views);
        return view.AddTo(_views);
    }

    private void DrawCircle(ToolCursor cursor)
    {
        for (int i = 0; i < _ring.Length - 1; ++i)
            _ring[i] = cursor.Position + Tool.Radius.Value * UnitCircle[i];
        _ring[^1] = _ring[0];
        _circle.SetGeometry(_ring, AppPreference.StrokeWireframeRadius);
    }

    public override void Moving(ToolCursor cursor) => DrawCircle(cursor);
    public override void RefreshCursor(CursorRefresh reason)
    {
        if (reason == CursorRefresh.ViewportChanged && InteractionManager.HasCursor) DrawCircle(LatestCursor);
    }
    public override void PointerLeft() => _circle.Clear();
    public override Action? End(ToolCursor cursor)
    {
        _views.Clear();
        _circle = null!;
        return null;
    }
}
