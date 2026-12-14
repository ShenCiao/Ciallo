using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

// The working arrays are immutable between brush dabs: an already published scene frame keeps its samples.
internal sealed class LiquifyTarget
{
    private readonly Entity _shape;
    private readonly SampledPolyline _source;
    private readonly NaturalCubicSpline? _response;
    private ImmutableArray<Vector2> _positions;
    private ImmutableArray<float> _radii, _pressures;
    private SceneValue<ImmutableArray<Vector2>>? _marker;
    private SceneValue<(PolygonMesh Mesh, Matrix3x2 Transform)>? _fill;
    private SceneValue<StrokeSamples>? _stroke;
    public Bounds2D Bounds { get; private set; }

    public LiquifyTarget(Entity shape, bool syncThickness)
    {
        _shape = shape;
        _source = shape.Get<SampledPolyline>();
        (_positions, _radii, _pressures) = (_source.Positions.Value, _source.Radii.Value, _source.Pressures.Value);
        Bounds = _positions.GetBoundingBox();
        if (syncThickness && !shape.Get<StrokeSetting>().Brush.Value.IsNull)
        {
            var brush = shape.Get<StrokeSetting>().Brush.Value.Get<StrokeBrushSetting>();
            if (brush.ActiveBrushFlags.Value.HasFlag(BrushFlags.Pressure2Radius))
                _response = new(brush.Pressure2RadiusCurve.Value);
        }
    }

    public void Apply(LiquifyMode mode, LiquifyDab dab, CanvasScene scene, CompositeDisposable lifetime)
    {
        ImmutableArray<Vector2>.Builder? positions = null;
        ImmutableArray<float>.Builder? radii = null, pressures = null;
        for (int i = 0; i < _positions.Length; ++i)
        {
            var p = _positions[i];
            if (mode is LiquifyMode.Push or LiquifyMode.Radial)
            {
                var moved = LiquifySculpt.ApplyPosition(mode, p, dab);
                if (moved != p) (positions ??= _positions.ToBuilder())[i] = moved;
            }
            else if (mode == LiquifyMode.Thickness)
            {
                float r = LiquifySculpt.ApplyThickness(p, _radii[i], dab);
                if (r != _radii[i]) (radii ??= _radii.ToBuilder())[i] = r;
            }
            else
            {
                // As in the renderer, an omitted pressure channel means full pressure at every point.
                float old = _pressures.IsEmpty ? 1 : _pressures[i];
                float pressure = LiquifySculpt.ApplyPressure(p, old, dab);
                if (pressure == old) continue;
                (pressures ??= _pressures.IsEmpty ? FullPressure(_positions.Length) : _pressures.ToBuilder())[i] = pressure;
                if (_response != null)
                {
                    var original = _source.Pressures.Value;
                    var r = LiquifySculpt.ApplyPressureToThickness(_source.Radii.Value[i], original.IsEmpty ? 1 : original[i], pressure, _response);
                    if (r != _radii[i]) (radii ??= _radii.ToBuilder())[i] = r;
                }
            }
        }
        if (positions == null && radii == null && pressures == null) return;
        if (positions != null)
        {
            _positions = positions.MoveToImmutable();
            Bounds = _positions.GetBoundingBox();
        }
        if (radii != null) _radii = radii.MoveToImmutable();
        if (pressures != null) _pressures = pressures.MoveToImmutable();
        if (_shape.Has<StrokeSetting>())
        {
            _stroke ??= _shape.Get<StrokeView>().Geometry.In(scene).AddTo(lifetime);
            _stroke.Value = new(_positions.AsMemory(), _radii.AsMemory(), _pressures.AsMemory());
        }
        else if (_shape.Has<VectorFillMarkerSetting>())
        {
            _marker ??= _shape.Get<VectorFillMarkerView>().Positions.In(scene).AddTo(lifetime);
            _marker.Value = _positions;
        }
        else
        {
            _fill ??= _shape.Get<PolygonFillView>().Geometry.In(scene).AddTo(lifetime);
            _fill.Value = (PolygonMesh.FromRing(_positions.AsSpan()), Matrix3x2.Identity);
        }
    }

    private static ImmutableArray<float>.Builder FullPressure(int count)
    {
        var values = ImmutableArray.CreateBuilder<float>(count);
        for (int i = 0; i < count; ++i) values.Add(1);
        return values;
    }

    private bool PositionsChanged => !_positions.AsSpan().SequenceEqual(_source.Positions.Value.AsSpan());
    private bool RadiiChanged => !_radii.AsSpan().SequenceEqual(_source.Radii.Value.AsSpan());
    private bool PressuresChanged => _source.Pressures.Value.IsEmpty ? _pressures.Any(p => p != 1)
        : !_pressures.AsSpan().SequenceEqual(_source.Pressures.Value.AsSpan());
    public bool HasEdits => PositionsChanged || RadiiChanged || PressuresChanged;
    public void Record(CommandBuffer cmd) => cmd.SetSamples(_shape,
        PositionsChanged ? _positions : null, RadiiChanged ? _radii : null, PressuresChanged ? _pressures : null);
}
