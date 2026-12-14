using Avalonia.Input;
using Avalonia.Input.Platform;
using System.Numerics;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

internal readonly record struct SelectionHit(Entity Shape, Grip Grip, CurveHit Curve);

[RegisterState]
internal sealed class SelectionHover : Interaction
{
    [StateAccess]
    internal PolylineSelectTool Tool = null!;

    internal SelectionHit PressHit { get; private set; }
    internal StandardCursorType PointerShape { get; private set; }
    internal SelectionBox Box { get; private set; }
    internal DeformCurve? Curve { get; private set; }
    private readonly HashSet<Entity> _curveOwners = [];
    private Entity _hovered;
    private CompositeDisposable _lifetime = null!;
    private SelectionGuides _highlight = null!, _wires = null!, _frame = null!;

    public override void Start(ToolCursor cursor)
    {
        _lifetime = new();
        _highlight = new SelectionGuides(Scene).AddTo(_lifetime);
        _wires = new SelectionGuides(Scene).AddTo(_lifetime);
        _frame = new SelectionGuides(Scene).AddTo(_lifetime);
        RegisterHitSource(SelectionBox.Handles, HitChannel.Controls, test => Box.SubmitHandles(test)).AddTo(_lifetime);
        RegisterHitSource(DeformCurve.Handles, HitChannel.Controls, test => Curve?.Submit(test)).AddTo(_lifetime);
        foreach (var marker in Tool.VisibleMarkers)
            Scene.Add(marker.Get<VectorFillMarkerView>()).AddTo(_lifetime);
        var keep = Tool.Handles?.Matches(Tool.Shapes) == true ? Tool.Handles : null;
        BuildTransform(keep?.Points);
        DrawGuides();
        Tool.Handles = Curve is { } curve ? keep ?? DeformHandles.FromDocument(curve.Points, Tool.Shapes) : null;
        Tool.UpdateControls();
        Tool.PickByPath.Skip(1).Subscribe(_ => RefreshHit(LatestCursor)).AddTo(_lifetime);
        Tool.PathRadiusPixels.Skip(1).Where(_ => Tool.PickByPath.Value)
            .Subscribe(_ => RefreshHit(LatestCursor)).AddTo(_lifetime);
        RefreshHit(cursor);
    }

    internal async Task CopyAsync(IClipboard clipboard, bool cut)
    {
        var activation = _lifetime;
        await ShapeClipboard.WriteAsync(clipboard, Tool.OrderedSelection());
        // The clipboard can respond after selection, tool, layer or document has changed.
        if (cut && !activation.IsDisposed) Tool.DeleteSelected();
    }

    internal async Task PasteAsync(IClipboard clipboard)
    {
        var activation = _lifetime;
        var shapes = await ShapeClipboard.ReadAsync(clipboard);
        if (!activation.IsDisposed) shapes?.Paste(Document, PrimaryLayer);
    }

    private void DrawGuides()
    {
        Box.Draw(_frame);
        if (Curve == null) _wires.Shapes(Tool.Shapes);
        else _wires.Clear();
    }

    private void BuildTransform(BezierPoint[]? keepCurve)
    {
        var shapes = Tool.Shapes;
        var lines = shapes
            .Select(e => (IReadOnlyList<Vector2>)e.Get<SampledPolyline>().Positions.Value)
            .Where(p => p.Count != 0)
            .ToArray();
        if (lines.Length == 0)
            return;
        var lo = lines[0][0];
        var hi = lo;
        foreach (var line in lines)
        foreach (var p in line)
        {
            lo = Vector2.Min(lo, p);
            hi = Vector2.Max(hi, p);
        }
        if (Tool.Mode.Value == SelectMode.BezierDeform && lo != hi)
        {
            if (keepCurve == null)
            {
                IReadOnlyList<Vector2> fit =
                    lines.Length == 1 ? lines[0]
                    : lines.All(l => l.Count == 1) ? lines.Select(l => l[0]).ToArray()
                    : Geometry.Geometry.ClusterPolylines(lines);
                keepCurve = fit.FitBezier(2);
            }
            _curveOwners.UnionWith(shapes);
            Curve = new(keepCurve, Scene);
        }
        else
        {
            Box = new(hi - lo, Matrix3x2.CreateTranslation((hi + lo) / 2));
        }
    }

    private bool Query(ToolCursor cursor, out SelectionHit selection)
    {
        var query = HitQuery.At(cursor.Position, cursor.Modifiers.HasFlag(KeyModifiers.Shift) ? HitChannel.Document : HitChannel.Pointer);
        var hit = Picking.First(query, Curve == null ? null : ExcludeCurveOwners);
        selection = default;
        if (hit is not { } h) return true; // Empty canvas starts a marquee; a foreign target does not.
        if (h.Source == ShapePicker.Content) selection = new((Entity)h.Target, default, default);
        else if (h.Source == SelectionBox.Handles) selection = new(default, (Grip)h.Target, default);
        else if (h.Source == DeformCurve.Handles)
        {
            var curveHit = (CurveHit)h.Target;
            selection = new(default, default, curveHit.Part == CurvePart.Line ? curveHit with { T = h.Parameter!.Value } : curveHit);
        }
        else return false;
        return true;
    }
    private bool ExcludeCurveOwners(PickHit hit) => hit.Source != ShapePicker.Content || !_curveOwners.Contains((Entity)hit.Target);
    internal bool CanBegin(ToolCursor cursor)
    {
        var ours = Query(cursor, out var hit);
        PressHit = hit;
        return ours;
    }

    public override void Moving(ToolCursor cursor) => RefreshHit(cursor);
    public override void RefreshCursor(CursorRefresh reason) => RefreshHit(LatestCursor);

    private void RefreshHit(ToolCursor c)
    {
        if (!InteractionManager.HasCursor)
        {
            PointerLeft();
            return;
        }
        Query(c, out var hit);
        var shape = hit.Shape;
        var highlight = shape.IsNull || Tool.Shapes.Contains(shape) ? Entity.Null : shape;
        if (highlight != _hovered)
        {
            _hovered = highlight;
            if (highlight.IsNull)
                _highlight.Clear();
            else
                _highlight.Paths([highlight.Get<SampledPolyline>().Positions.Value]);
        }
        SetPointer(
            hit.Grip != Grip.None ? hit.Grip.Pointer(Box.Transform)
            : hit.Curve.Part != CurvePart.None ? StandardCursorType.Hand
            : Curve == null && !shape.IsNull && !c.Modifiers.HasFlag(KeyModifiers.Shift) ? StandardCursorType.SizeAll
            : StandardCursorType.Arrow
        );
    }

    private void SetPointer(StandardCursorType value)
    {
        if (PointerShape == value)
            return;
        PointerShape = value;
        RefreshPointerShape();
    }

    public override void PointerLeft()
    {
        _highlight.Clear();
        _hovered = default;
        SetPointer(StandardCursorType.Arrow);
    }

    public override Action? End(ToolCursor cursor)
    {
        _lifetime.Dispose();
        _highlight = _wires = _frame = null!;
        Curve?.Dispose();
        Curve = null;
        Box = default;
        _curveOwners.Clear();
        _hovered = default;
        SetPointer(StandardCursorType.Arrow);
        return null;
    }
}
