using System.Numerics;
using Avalonia.Input;
using Ciallo.Geometry;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class PaintStrokeBezierInteractor : CurvePaint
{
    internal static readonly Trigger Finished = new("Bezier finished");
    private enum Phase { Endpoint, Control, Weights }
    private Phase _phase;
    private ToolCursor _first;
    private Vector2 _end, _control;
    private bool _endpointReady;

    protected override void BeginPath(ToolCursor c)
    {
        base.BeginPath(c);
        _first = c;
        _end = _control = c.Position;
        _phase = Phase.Endpoint;
        _endpointReady = false;
    }
    public override void Moving(ToolCursor c)
    {
        if (_phase == Phase.Endpoint)
        {
            _end = c.Position;
            _control = (_first.Position + _end) / 2;
            _endpointReady |= Vector2.DistanceSquared(c.Pixel, _first.Pixel) >= 16;
        }
        else if (_phase == Phase.Control) _control = c.Position;
        RefreshPreview();
    }
    public override bool OnMouseButton(MouseButton button, bool pressed, ToolCursor c)
    {
        if (button != MouseButton.Left) return false;
        if (!pressed && _phase == Phase.Endpoint)
        {
            if (_endpointReady) _phase = Phase.Control;
            _endpointReady = true;
        }
        else if (pressed && _phase == Phase.Control)
        {
            _control = c.Position;
            _phase = Phase.Weights;
        }
        else if (!pressed && _phase == Phase.Weights) Fire(Finished);
        return true;
    }
    private PolylineSamples Samples()
    {
        float w1 = 1,
            w2 = 1,
            k = 0;
        var a = _control - _first.Position;
        var b = _control - _end;
        if (_phase == Phase.Weights && a.LengthSquared() > 0 && b.LengthSquared() > 0)
        {
            var n = Vector2.Normalize(a) + Vector2.Normalize(b);
            if (n.LengthSquared() > 1e-10f)
            {
                n = Vector2.Normalize(n);
                var t = new Vector2(-n.Y, n.X);
                if (Vector2.Dot(t, _end - _first.Position) < 0)
                    t = -t;
                float normal = Vector2.Dot(LatestCursor.Position - _control, n),
                    tangent = Vector2.Dot(LatestCursor.Position - _control, t);
                w1 = MathF.Max(
                    1e-6f,
                    MathF.Exp(Math.Clamp(.012f * (normal - tangent), -80, 80))
                );
                w2 = MathF.Max(
                    1e-6f,
                    MathF.Exp(Math.Clamp(.012f * (normal + tangent), -80, 80))
                );
                k = 1 - MathF.Exp(-MathF.Max(0, normal) * .018f);
            }
        }
        return PolylineSamples.Uniform(
            RationalCubicBezier.Tessellate(
                _first.Position,
                Vector2.Lerp(Vector2.Lerp(_first.Position, _control, 2f / 3), _control, k),
                Vector2.Lerp(Vector2.Lerp(_end, _control, 2f / 3), _control, k),
                _end,
                1,
                w1,
                w2,
                1,
                32
            ),
            Output.CurvePressure
        );
    }
    internal override void RefreshPreview()
    {
        Output.Preview(Samples());
        Handles.SetGeometry([_first.Position, _control, _end], 1);
        Dots.SetPoints([_first.Position, _control, _end], 3);
    }
    protected override Action? FinishPath(ToolCursor cursor) => Output.Finish(Samples());
}
