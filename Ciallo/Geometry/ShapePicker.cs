using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Data;
using Frent;
using R3;

namespace Ciallo.Geometry;

// Membership follows the document tree, not entity lifetime or the last rendered frame.
internal sealed class ShapePicker(
    Entity document,
    ImmutableArray<Entity> layers,
    Func<float, ShapePickMode> pickMode
) : IDisposable
{
    internal static readonly HitSource Content = new(0, "document.shapes");

    private sealed class Candidate(Entity owner)
    {
        public readonly Entity Owner = owner;
        private readonly object _target = owner; // Reused by every hit, including large marquee results.
        private readonly SampledPolyline _samples = owner.Get<SampledPolyline>();
        private readonly FilledPolygonGeometry? _fill = owner.Has<FilledPolygonSetting>()
            ? owner.Get<FilledPolygonGeometry>()
            : null;
        private readonly bool _marker = owner.Has<VectorFillMarkerSetting>();
        private ImmutableArray<Vector2> _points;
        private ImmutableArray<float> _radii;
        private PolygonMesh _mesh;
        private PickShape _geometry = null!;

        public void Submit(HitTest test, ShapePickMode mode)
        {
            if (_marker)
            {
                var p = _samples.Positions.Value;
                if (!p.IsEmpty) test.ScreenBox(_target, p[0], _samples.Radii.Value[0]);
                return;
            }
            if (_fill != null)
            {
                if (_mesh != _fill.Mesh.CurrentValue)
                    _geometry = PickShape.FilledPolygon(_mesh = _fill.Mesh.CurrentValue);
            }
            else if (_points != _samples.Positions.Value || _radii != _samples.Radii.Value)
                _geometry = PickShape.Stroke(
                    _points = _samples.Positions.Value,
                    _radii = _samples.Radii.Value
                );
            test.Shape(_target, _geometry, mode);
        }
    }

    private readonly HashSet<Entity> _scope = [.. layers];
    private (Entity Layer, Candidate[] Shapes)[] _order = [];
    private bool _dirty = true;
    private IDisposable? _tree;

    private void Prepare()
    {
        _tree ??= document.ObserveDrawingChanges().Subscribe(_ => _dirty = true);
        if (!_dirty)
            return;
        _order =
        [
            .. SelectedContainers()
                .Reverse()
                .Select(l =>
                    (l, l.Node().Children.Reverse().Select(e => new Candidate(e)).ToArray())
                ),
        ];
        _dirty = false;
    }

    private IEnumerable<Entity> SelectedContainers() =>
        layers.Length == 1 ? layers : document.LayerOrderWithMasks().Where(_scope.Contains);

    public void Submit(HitTest test)
    {
        Prepare();
        var frame = document.Get<SelectionManager>().CurrentFrame.Value;
        var mode = pickMode(test.Zoom);
        foreach (var (layer, shapes) in _order)
        {
            if (!layer.IsExposedAt(frame)) continue;
            foreach (var s in shapes)
            {
                if (!s.Owner.HasVisibleBrush()) continue;
                s.Submit(test, mode);
                if (test.Done) return;
            }
        }
    }

    public IEnumerable<Entity> InPaintOrder()
    {
        Prepare();
        var frame = document.Get<SelectionManager>().CurrentFrame.Value;
        foreach (var (layer, shapes) in _order.Reverse())
            if (layer.IsExposedAt(frame))
                for (int i = shapes.Length - 1; i >= 0; i--)
                    yield return shapes[i].Owner;
    }

    public void Dispose() => _tree?.Dispose();
}
