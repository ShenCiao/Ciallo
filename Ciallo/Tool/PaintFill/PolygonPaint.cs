using System.Collections.Immutable;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.Rendering;
using Clipper2Lib;
using Frent;
using R3;

namespace Ciallo.Tool;

[RegisterState]
internal sealed class FillHover : Interaction;

[RegisterState] internal sealed class PaintFillInteractor : FreehandPaint;
[RegisterState] internal sealed class PaintFillPolyCubicBezierInteractor : PolyCubicBezierPaint;

internal sealed class PolygonPaint : PaintOutput
{
    internal override bool CloseOnConfirm => true;
    private readonly StrokeView _outline;
    private readonly Entity _document, _layer, _brush;
    private readonly Vector4 _color;
    private readonly FillOperation _operation;

    internal PolygonPaint(Entity document, Entity layer, FillOperation operation, CanvasScene scene, CompositeDisposable lifetime)
    {
        _document = document;
        _layer = layer;
        _brush = document.Get<SelectionManager>().WorkingFillBrush.Value;
        FillMaterial.From(_brush).Shared?.PreviewPainting(lifetime);
        _color = document.Get<ColorManager>().CurrentColor.Value;
        _operation = operation;
        _outline = new(StrokeMaterial.DashedWireframe);
        scene.Add(_outline).AddTo(lifetime);
        _outline.AddTo(lifetime);
    }

    internal override void Preview(PolylineSamples s) =>
        _outline.SetGeometry(s.Positions, AppPreference.StrokeWireframeRadius);

    internal override Action? Finish(PolylineSamples s)
    {
        if (s.Count < 3)
            return null;
        ImmutableArray<Vector2> ring = [.. s.Positions];
        var origin = ring[0];
        var axis = ring.Select(p => p - origin).MaxBy(p => p.LengthSquared());
        if (
            !ring.Any(p =>
                MathF.Abs(axis.X * (p.Y - origin.Y) - axis.Y * (p.X - origin.X))
                > 1e-6f * axis.LengthSquared()
            )
        )
            return null;
        ImmutableArray<float> pressures = [.. s.Pressures];
        ImmutableArray<Vector2> tilts = [.. s.Tilts];
        if (ring[^1] != ring[0])
        {
            ring = ring.Add(ring[0]);
            pressures = pressures.Add(pressures[0]);
            tilts = tilts.Add(tilts[0]);
        }
        return () => Commit(_layer, ring, pressures, tilts);
    }

    private void Commit(
        Entity layer,
        ImmutableArray<Vector2> ring,
        ImmutableArray<float> pressures,
        ImmutableArray<Vector2> tilts
    )
    {
        using var cmd = CommandBuffer.Begin(_document, "Paint fill");
        BrushEdits.Reveal(cmd, _brush);
        if (_operation == FillOperation.New)
        {
            cmd.AddFilledPolygon(out var shape, layer, _brush, _color)
                .SetSamples(
                    shape,
                    ring,
                    [.. Enumerable.Repeat(AppPreference.StrokeWireframeRadius, ring.Length)],
                    pressures,
                    tilts
                )
                .Commit();
            return;
        }
        var selection = _document.Get<SelectionManager>().SelectedShapes;
        var selected = selection
            .Value.Where(e => e.Has<FilledPolygonSetting>() && e.ParentLayer() == layer)
            .ToHashSet();
        ImmutableArray<Vector2> Points(Entity e) => e.Get<SampledPolyline>().Positions.Value;
        var targets = layer
            .Node()
            .Children.Where(e =>
                e.Has<FilledPolygonSetting>()
                && e.Get<FilledPolygonSetting>().BrushE.Value == _brush
                && (selected.Count == 0 || selected.Contains(e))
                && PolygonOperations.Combine([Points(e), ring], ClipType.Intersection).Count > 0
            )
            .ToArray();
        var op = _operation switch
        {
            FillOperation.Difference => ClipType.Difference,
            FillOperation.Intersection => ClipType.Intersection,
            FillOperation.Xor => ClipType.Xor,
            _ => ClipType.Union,
        };
        var next = selection.Value.Except(targets).ToList();
        if (op is ClipType.Intersection or ClipType.Difference)
        {
            if (targets.Length == 0)
                return;
            foreach (var target in targets)
                Replace([target], PolygonOperations.Combine([Points(target), ring], op));
        }
        else
        {
            var existing = PolygonOperations.Combine(targets.Select(Points), ClipType.Union);
            var clip = new ClipperD(6);
            clip.AddSubject(Clipper.PolyTreeToPathsD(existing));
            clip.AddClip(new PathD(ring.Select(p => new PointD(p.X, p.Y))));
            var tree = new PolyTreeD();
            clip.Execute(op, FillRule.EvenOdd, tree);
            Replace(targets, tree);
        }
        if (selected.Count > 0)
            cmd.Set(selection, next.ToImmutableArray());
        cmd.Commit();
        void Replace(Entity[] sources, PolyTreeD result)
        {
            foreach (var r in PolygonOperations.Regions(result))
            {
                cmd.CreateFilledPolygon(out var shape, _brush, _color);
                if (sources.Length == 0)
                    cmd.PlaceAt(layer, shape, -1);
                else
                    cmd.PlaceBefore(sources[0], shape);
                var ones = Enumerable.Repeat(1f, r.Length).ToImmutableArray();
                cmd.SetSamples(shape, r, ones, ones, [.. new Vector2[r.Length]]);
                next.Add(shape);
            }
            if (sources.Length > 0)
                cmd.Delete(sources);
        }
    }
}
