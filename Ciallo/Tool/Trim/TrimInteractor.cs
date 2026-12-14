using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class TrimInteractor : CapturingInteraction
{
    [StateAccess] internal TrimTool Tool = null!;
    private readonly List<Vector2> _path = [];
    private readonly HashSet<CurveInterval> _hits = [];
    private StrokeView _trail = null!;
    private StrokeArrangement _arrangement = null!;
    private CompositeDisposable _lifetime = null!;
    public override void Start(ToolCursor cursor)
    {
        _path.Add(cursor.Position);
        _lifetime = new();
        var topology = Tool.Topology;
        _arrangement = topology.CurrentValue!;
        topology.Skip(1).Subscribe(_ => InteractionManager.Cancel("TopologyChanged")).AddTo(_lifetime);
        _trail = Overlay(_path);
    }

    private StrokeView Overlay(IReadOnlyList<Vector2> points)
    {
        var view = new StrokeView(StrokeMaterial.DashedWireframe);
        view.SetGeometry(points, AppPreference.StrokeWireframeRadius);
        Scene.Add(view).AddTo(_lifetime);
        view.AddTo(_lifetime);
        return view;
    }

    public override void Moving(ToolCursor cursor)
    {
        var previous = _path[^1];
        if (cursor.Position == previous) return;
        _path.Add(cursor.Position);
        foreach (var hit in _arrangement.TrimIntervals([previous, cursor.Position]))
            if (_hits.Add(hit))
                Overlay(LayerStrokeTopology.SourceEntity(hit.Source).Get<SampledPolyline>().Positions.Value.Slice(hit.FromT, hit.ToT));
        _trail.SetGeometry(_path, AppPreference.StrokeWireframeRadius);
    }

    public override Action? End(ToolCursor cursor)
    {
        var hits = _hits.ToArray();
        ClearPreview();
        return hits.Length == 0 ? null : () => Commit(hits);
    }

    public override Action? Cancel()
    {
        ClearPreview();
        return null;
    }

    private void ClearPreview()
    {
        _lifetime.Dispose();
        _arrangement = null!;
        _trail = null!;
        _path.Clear();
        _hits.Clear();
    }

    private void Commit(CurveInterval[] hits)
    {
        using var cmd = CommandBuffer.Begin(Document, "Trim");
        foreach (var group in hits.GroupBy(h => LayerStrokeTopology.SourceEntity(h.Source)))
        {
            var source = group.Key;
            var s = source.Get<SampledPolyline>();
            foreach (var (from, to) in TrimGeometry.KeptRanges(group, s.Positions.Value))
            {
                if (to - from < 1e-4f) continue;
                var positions = s.Positions.Value.Slice(from, to);
                var size = positions.GetBoundingBox().Size;
                if ((size.X < 1.5f && size.Y < 1.5f) || positions.GetLength() < 2f) continue;
                // Anchor to the original rather than computing indices into a changing sibling list.
                cmd.CreateStroke(out var piece, copy: source)
                    .SetSamples(piece, positions, s.Radii.Value.Slice(from, to),
                        s.Pressures.Value.Slice(from, to),
                        s.Tilts.Value.Slice(from, to))
                    .PlaceBefore(source, piece);
            }
            cmd.Delete(source);
        }
        cmd.Commit();
    }
}
