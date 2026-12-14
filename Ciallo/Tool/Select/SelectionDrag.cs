using Avalonia.Input;
using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

internal enum SelectionGesture { None, Marquee, Move, Rotate, Scale, Deform }

[RegisterState]
internal sealed class SelectionDrag : CapturingInteraction
{
    [StateAccess]
    internal PolylineSelectTool Tool = null!;
    private Vector2 _start, _curveGrab;
    private ImmutableArray<Entity> _base;
    private SelectionBox _box;
    private SelectionHit _hit;
    internal SelectionGesture Gesture { get; private set; }
    private bool _moved,
        _restoreSelection;

    private BezierPoint[]? OriginalCurve => Tool.Handles?.Points;
    private DeformCurve? _curve;
    private SelectionGuides? _guides;
    private readonly List<PickHit> _marqueeHits = [];
    private bool _writingSelection;
    private ShapePreview[] _previews = [];
    private CompositeDisposable _lifetime = null!;
    private StrokeView? _dash;

    public override void BeforeSourceExit(Interaction source, InteractionExit exit)
    {
        var hover = (SelectionHover)source;
        _box = hover.Box;
        _hit = hover.PressHit;
    }

    public override void Start(ToolCursor c)
    {
        _start = c.Position;
        _base = Tool.Shapes;
        Gesture = _hit switch
        {
            { Curve.Part: not CurvePart.None } => SelectionGesture.Deform,
            { Grip: Grip.Rotate } => SelectionGesture.Rotate,
            { Grip: >= Grip.Corner0 } => SelectionGesture.Scale,
            { Shape.IsNull: false } when OriginalCurve == null && !c.Modifiers.HasFlag(KeyModifiers.Shift) => SelectionGesture.Move,
            _ => SelectionGesture.Marquee,
        };
        if (Gesture == SelectionGesture.Deform)
            _curveGrab = _hit.Curve.Part == CurvePart.Line ? OriginalCurve!.Sample(_hit.Curve.T) : _start;
        _restoreSelection = true;
        _lifetime = new();
        _moved = false;
        Document.Get<CommandManager>().VersionChanged.Subscribe(_ => InteractionManager.Cancel("VersionChanged")).AddTo(_lifetime);
        Tool.Mode.Skip(1).Subscribe(_ => InteractionManager.Cancel("SelectionModeChanged")).AddTo(_lifetime);
        Tool.Selection.SelectedShapes.Skip(1).Subscribe(_ =>
        {
            if (_writingSelection) return;
            _restoreSelection = false;
            InteractionManager.Cancel("SelectionChanged");
        }).AddTo(_lifetime);
        foreach (var marker in Tool.VisibleMarkers)
            Scene.Add(marker.Get<VectorFillMarkerView>()).AddTo(_lifetime);
        if (Gesture == SelectionGesture.Marquee)
        {
            _guides = new SelectionGuides(Scene).AddTo(_lifetime);
            SetSelection(c.Modifiers.HasFlag(KeyModifiers.Shift)
                    ? Toggle(_base, _hit.Shape.IsNull ? [] : [_hit.Shape])
                : _hit.Shape.IsNull ? []
                : [_hit.Shape]);
            _guides.Shapes(Tool.Shapes);
            _dash = new StrokeView(StrokeMaterial.DashedWireframe);
            _dash.AddTo(_lifetime);
            Scene.Add(_dash).AddTo(_lifetime);
        }
        else if (Gesture == SelectionGesture.Move)
        {
            if (!_base.Contains(_hit.Shape))
                SetSelection([_hit.Shape]);
            _hit = _hit with { Grip = Grip.Move };
        }
        else if (Gesture == SelectionGesture.Scale)
        {
            _guides = new SelectionGuides(Scene).AddTo(_lifetime);
            _box.Draw(_guides);
        }
        else if (Gesture == SelectionGesture.Deform)
            _curve = new DeformCurve(OriginalCurve!, Scene).AddTo(_lifetime);
    }

    private void SetSelection(ImmutableArray<Entity> selection)
    {
        _writingSelection = true;
        try { Tool.Shapes = selection; }
        finally { _writingSelection = false; }
    }

    internal static ImmutableArray<Entity> Toggle(
        ImmutableArray<Entity> baseline,
        ImmutableArray<Entity> found
    )
    {
        var a = baseline.ToHashSet();
        var b = found.ToHashSet();
        return [.. baseline.Where(e => !b.Contains(e)), .. found.Where(e => !a.Contains(e))];
    }

    public override void Moving(ToolCursor cursor) => Preview(cursor);
    public override void RefreshCursor(CursorRefresh reason) => Preview(LatestCursor);

    private void Preview(ToolCursor c)
    {
        if (!_moved && c.Position == _start)
            return;
        _moved = true;
        if (Gesture == SelectionGesture.Marquee)
        {
            var r = new Bounds2D(Vector2.Min(_start, c.Position), Vector2.Max(_start, c.Position));
            _dash!.SetGeometry(
                [r.Min, new(r.Min.X, r.Max.Y), r.Max, new(r.Max.X, r.Min.Y), r.Min],
                AppPreference.StrokeWireframeRadius
            );
            Picking.Collect(HitQuery.Crossing(r).From(ShapePicker.Content), _marqueeHits);
            ImmutableArray<Entity> hits = [.. _marqueeHits.Select(h => (Entity)h.Target)];
            var selection = c.Modifiers.HasFlag(KeyModifiers.Shift) ? Toggle(_base, hits) : hits;
            if (!Tool.Shapes.AsSpan().SequenceEqual(selection.AsSpan()))
            {
                SetSelection(selection);
                _guides!.Shapes(selection);
            }
            return;
        }
        if (_previews.Length == 0)
        {
            _previews =
            [
                .. Tool.Shapes.Select(e => new ShapePreview(
                    e,
                    _hit.Curve.Part != CurvePart.None ? OriginalCurve : null,
                    Scene,
                    _lifetime
                )),
            ];
        }
        if (Gesture == SelectionGesture.Deform)
        {
            var curve = DeformCurve.Drag(
                OriginalCurve!,
                _hit.Curve,
                c.Position - _curveGrab,
                c.Modifiers.HasFlag(KeyModifiers.Alt)
            );
            _curve!.Update(curve);
            foreach (var v in _previews)
                v.Deform(curve);
        }
        else
        {
            var transform = _box.Delta(_hit.Grip, _start, c);
            foreach (var v in _previews)
                v.Transform(transform);
            if (Gesture == SelectionGesture.Scale)
                (_box with { Transform = _box.Transform * transform }).Draw(_guides!);
        }
    }

    public override Action? End(ToolCursor cursor)
    {
        var edits = _previews.Where(v => !v.Positions.AsSpan().SequenceEqual(v.Original.AsSpan()))
            .Select(v => (v.Owner, v.Positions)).ToArray();
        if (Gesture == SelectionGesture.Deform && _previews.Length > 0)
            Tool.Handles = new(_curve!.Points, _base, [.. _previews.Select(p => p.Positions)]);
        var name = Gesture == SelectionGesture.Deform ? "Deform selection" : "Transform selection";
        ClearPreview();
        return edits.Length == 0 ? null : () =>
        {
            using var cmd = CommandBuffer.Begin(Document, name);
            foreach (var (owner, positions) in edits) cmd.SetSamples(owner, positions);
            cmd.Commit();
        };
    }

    public override Action? Cancel()
    {
        if (!_restoreSelection) Tool.Handles = null;
        if (Gesture == SelectionGesture.Marquee && _restoreSelection)
            SetSelection(SelectionManager.ShapesInLayers(_base, SelectedLayers));
        ClearPreview();
        return null;
    }

    private void ClearPreview()
    {
        _lifetime.Dispose();
        _curve = null;
        _guides = null;
        _previews = [];
        _dash = null;
        _base = [];
        _marqueeHits.Clear();
        Gesture = SelectionGesture.None;
    }
}
