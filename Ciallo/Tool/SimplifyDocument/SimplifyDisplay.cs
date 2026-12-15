using System.Numerics;
using Ciallo.Data;
using Ciallo.Rendering;
using R3;

namespace Ciallo.Tool;

// Only the input scene receives overrides. The document remains available for comparison and export.
internal sealed class SimplifyDisplay(CanvasScene scene) : IDisposable
{
    private readonly CompositeDisposable _overrides = new();
    private readonly SelectionGuides _guides = new(scene);
    private SimplifyResult? _shown;

    internal void Show(SimplifyResult result, bool preview, bool nodes)
    {
        using var batch = CanvasUpdates.DeferScenePublication();
        ShowGeometry(preview ? result : null);
        if (nodes)
            _guides.Paths(result.Paths.Where(p => p.Source.Visible)
                .Select(p => preview ? p.Samples.Positions : p.Source.Samples.Positions));
        else _guides.Clear();
    }

    // Toggling the guides must not recreate the document overrides.
    private void ShowGeometry(SimplifyResult? result)
    {
        if (ReferenceEquals(_shown, result)) return;
        _overrides.Clear();
        _shown = result;
        if (result == null) return;

        foreach (var path in result.Paths)
        {
            if (!path.Source.Visible || !path.Changed) continue;
            var shape = path.Source.Owner;
            var samples = path.Samples;
            if (shape.Has<StrokeSetting>())
                shape.Get<StrokeView>().Geometry.In(scene).AddTo(_overrides).Value =
                    new(samples.Positions.AsMemory(), samples.Radii.AsMemory(), samples.Pressures.AsMemory());
            else if (path.Source.Polygon)
                shape.Get<PolygonFillView>().Geometry.In(scene).AddTo(_overrides).Value = (path.Mesh, Matrix3x2.Identity);
            else
                shape.Get<VectorFillMarkerView>().Positions.In(scene).AddTo(_overrides).Value = samples.Positions;
        }
    }

    public void Dispose()
    {
        _overrides.Dispose();
        _guides.Dispose();
        _shown = null;
    }
}
