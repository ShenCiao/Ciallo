using System.Collections.Immutable;
using System.Numerics;
using Avalonia.Input;
using Ciallo.Geometry;
using Ciallo.Input;

namespace Ciallo.Tool;

internal abstract class PolyCubicBezierPaint : CurvePaint
{
    private readonly List<BezierPoint> _anchors = [];
    private readonly Stack<BezierPoint> _redo = [];
    private bool _held;
    internal bool Closing { get; private set; }
    private Vector2 _closurePress;

    public override void ConfigureStateMachine(InteractionMachine sm)
    {
        sm.Configure(this)
            .InternalTransition(Trigger.Press(MouseButton.Left), _ => PressAnchor(LatestCursor))
            .InternalTransitionIf(Trigger.Release(MouseButton.Left), _ => !Closing, () => { _held = false; RefreshPreview(); })
            .InternalTransitionIf(Trigger.Press(AppHotkeys.Edit.Undo), _ => !_held, UndoAnchor)
            .InternalTransitionIf(Trigger.Press(AppHotkeys.Edit.Redo), _ => !_held && _redo.Count != 0, RedoAnchor);
    }
    protected override void BeginPath(ToolCursor c)
    {
        base.BeginPath(c);
        _held = true;
        Closing = false;
        _anchors.Add(new(Output.AnchorPosition(c.Position), default, default));
    }
    private bool OverStart(Vector2 p) => _anchors.Count >= 2 && DistanceInPixels(p, _anchors[0].P) <= 8;
    private void PressAnchor(ToolCursor c)
    {
        Closing = OverStart(c.Position);
        _closurePress = c.Pixel;
        _held = true;
        _redo.Clear();
        if (Closing) _anchors[0] = _anchors[0] with { In = default };
        else _anchors.Add(new(Output.AnchorPosition(c.Position), default, default));
        RefreshPreview();
    }
    private void UndoAnchor()
    {
        if (_anchors.Count == 1) { InteractionManager.Cancel("LastAnchorRemoved"); return; }
        _redo.Push(_anchors[^1]);
        _anchors.RemoveAt(_anchors.Count - 1);
        RefreshPreview();
    }
    private void RedoAnchor()
    {
        _anchors.Add(_redo.Pop());
        RefreshPreview();
    }
    public override void Moving(ToolCursor c)
    {
        if (_held)
        {
            int i = Closing ? 0 : _anchors.Count - 1;
            var a = _anchors[i];
            var h = c.Position - a.P;
            if (!Closing) _anchors[i] = a with { In = -h, Out = h };
            else if (Vector2.DistanceSquared(c.Pixel, _closurePress) >= 9)
                _anchors[i] = a with { In = -h, Out = h == default ? a.Out : Vector2.Normalize(h) * a.Out.Length() };
        }
        RefreshPreview();
    }
    public override bool OnWheel(float delta, KeyModifiers modifiers)
    {
        if (_held || !modifiers.HasFlag(KeyModifiers.Alt)) return false;
        var a = _anchors[^1];
        _anchors[^1] = a with { Out = a.Out * MathF.Pow(1.15f, delta) };
        RefreshPreview();
        return true;
    }
    private PolylineSamples Samples(bool final)
    {
        List<Vector2> points = [_anchors[0].P];
        for (int i = 1; i < _anchors.Count; i++)
            Append(_anchors[i - 1], _anchors[i]);
        if (Closing || (!final && !_held && OverStart(LatestCursor.Position)) || final && Output.CloseOnConfirm)
            Append(
                final && !Closing ? _anchors[^1] with { Out = default } : _anchors[^1],
                _anchors[0] with
                {
                    In = Closing ? _anchors[0].In : default,
                }
            );
        else if (!final && !_held)
            Append(_anchors[^1], new(Output.AnchorPosition(LatestCursor.Position), default, default));
        return PolylineSamples.Uniform(points, Output.CurvePressure);
        void Append(BezierPoint a, BezierPoint b) =>
            CubicBezierSampler.AppendTo(points, a.P, a.POut, b.PIn, b.P, 8, 2, MathF.PI / 18);
    }

    internal override void RefreshPreview()
    {
        Output.Preview(Samples(false));
        Handles.SetPaths(_anchors.Select(a => ImmutableArray.Create(a.PIn, a.POut)), 1);
        Dots.SetPoints([.. _anchors.Select(a => a.P)], 3);
    }
    protected override Action? FinishPath(ToolCursor cursor) => _anchors.Count < 2 ? null : Output.Finish(Samples(true));
    protected override void ClearPath()
    {
        base.ClearPath();
        _anchors.Clear();
        _redo.Clear();
    }
}
