using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using Ciallo.Data;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

// Two resident, viewport-local draws regardless of how many shapes/samples are highlighted.
// Changing the hovered entity or marquee writes mesh data, not placements or the scene graph.
internal sealed class SelectionGuides : IDisposable
{
    private readonly StrokeView _lines = new(StrokeMaterial.Wireframe);
    private readonly PointView _dots = new(StrokeMaterial.WireframeDots);
    private readonly List<ImmutableArray<Vector2>> _paths = [];
    private readonly List<Vector2> _centers = [];
    private readonly CompositeDisposable _lifetime = new();

    public SelectionGuides(CanvasScene scene)
    {
        scene.Add(_lines).AddTo(_lifetime);
        scene.Add(_dots).AddTo(_lifetime);
        _lines.AddTo(_lifetime);
        _dots.AddTo(_lifetime);
    }

    public void Shapes(ImmutableArray<Entity> shapes) =>
        Paths(shapes.Select(e => e.Get<SampledPolyline>().Positions.Value));

    public void Paths(IEnumerable<ImmutableArray<Vector2>> paths)
    {
        _paths.AddRange(paths);
        foreach (var path in _paths) _centers.AddRange(path.AsSpan());
        _lines.SetPaths(_paths, AppPreference.StrokeWireframeRadius);
        _dots.SetPoints(CollectionsMarshal.AsSpan(_centers), AppPreference.StrokeDotRadius / 2);
        _paths.Clear();
        _centers.Clear();
    }

    public void Curve(IEnumerable<ImmutableArray<Vector2>> lines, ReadOnlySpan<Vector2> handles)
    {
        _lines.SetPaths(lines, AppPreference.StrokeWireframeRadius);
        _dots.SetPoints(handles, AppPreference.StrokeDotRadius / 2);
    }

    public void SetGuide(ImmutableArray<Vector2> line, ReadOnlySpan<Vector2> handles, float lineRadius, float dotDiameter)
    {
        _lines.SetGeometry(line, lineRadius);
        _dots.SetPoints(handles, dotDiameter / 2);
    }

    public void Clear()
    {
        _lines.Clear();
        _dots.Clear();
    }

    public void Dispose() => _lifetime.Dispose();
}
