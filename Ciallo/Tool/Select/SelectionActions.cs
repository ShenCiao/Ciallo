using System.Collections.Immutable;
using System.ComponentModel;
using System.Numerics;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using Clipper2Lib;
using Frent;
using R3;

namespace Ciallo.Tool;

internal sealed record SelectionBrush(Entity Brush, BrushChoice? Preview = null);

internal sealed record UsedSelectionBrush(bool Selected, Action OnToggle, BrushChoice? Preview = null)
{
    public void Toggle() => OnToggle();
}

internal sealed partial class PolylineSelectTool : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private CommandBuffer Edit(string name) => CommandBuffer.Begin(Document, name);

    internal Entity[] OrderedSelection()
    {
        var selected = Shapes.ToHashSet();
        return [.. Picker.InPaintOrder().Where(selected.Contains)];
    }

    internal void DeleteSelected()
    {
        if (!Shapes.IsEmpty)
            Edit("Delete selection").SelectShapes([]).Delete(Shapes).Commit();
    }

    public void ApplySelectedColor(Vector4 value) => SelectedColor = value;

    public void BringToFront() => Stack(true);

    public void SendToBack() => Stack(false);

    private void Stack(bool top)
    {
        using var cmd = Edit(top ? "Bring to front" : "Send to back");
        foreach (var group in OrderedSelection().GroupBy(e => e.ParentLayer()))
            cmd.PlaceAt(group.Key, group, top ? -1 : 0);
        cmd.Commit();
    }

    public bool HasSelection => !Shapes.IsEmpty;
    public bool OnlyStrokes => HasSelection && Shapes.All(e => e.Has<StrokeSetting>());
    public bool HasPaths => Shapes.Any(e => e.Get<SampledPolyline>().Count > 1);
    public bool CanConvertToFill =>
        !Selection.WorkingFillBrush.Value.IsNull && Shapes.Any(e => e.Has<StrokeSetting>());
    public bool CanConvertToStroke =>
        !Selection.WorkingStrokeBrush.Value.IsNull
        && Shapes.Any(e => e.Has<FilledPolygonSetting>());
    public bool CanCombine =>
        Shapes
            .Where(e => e.Has<FilledPolygonSetting>())
            .GroupBy(e => e.ParentLayer())
            .Any(g => g.Skip(1).Any());
    public bool MixedColors =>
        Shapes.Select(e => e.Get<ShapeSetting>().Color.Value).Distinct().Skip(1).Any();
    public Vector4 SelectedColor
    {
        get =>
            HasSelection
                ? Shapes[0].Get<ShapeSetting>().Color.Value
                : Vector4.Zero;
        set
        {
            if (!HasSelection || value == SelectedColor && !MixedColors)
                return;
            using var cmd = Edit("Change selection color");
            foreach (var e in Shapes)
                cmd.Set(e.Get<ShapeSetting>().Color, value);
            cmd.Commit(CommitPolicy.Coalesce(Shapes));
        }
    }

    internal void UpdateControls()
    {
        StrokeBrushes = [.. Brushes(true)];
        FillBrushes = [.. Brushes(false)];
        var selected = Shapes.ToHashSet();
        UsedStrokeBrushes = Used(true, selected);
        UsedFillBrushes = Used(false, selected);
        PropertyChanged?.Invoke(this, new(null));
    }

    public void MultiplyRadii()
    {
        if (!OnlyStrokes || StrokeRadiusMultiplier.Value == 1)
            return;
        using var cmd = Edit("Scale stroke radii");
        foreach (var e in Shapes)
            cmd.SetSamples(
                e,
                radii:
                [
                    .. e.Get<SampledPolyline>()
                        .Radii.Value.Select(r => r * StrokeRadiusMultiplier.Value),
                ]
            );
        cmd.Commit();
    }

    public void Simplify()
    {
        using var cmd = Edit("Simplify paths");
        foreach (var e in Shapes)
        {
            var s = e.Get<SampledPolyline>();
            var pts = s.Positions.Value.SimplifyRdp(
                SimplificationTolerance.Value,
                out var keep,
                radii: s.Radii.Value.IsEmpty ? null : s.Radii.Value,
                pressures: s.Pressures.Value.IsEmpty ? null : s.Pressures.Value
            );
            if (keep.Count != s.Count)
                cmd.SetSamples(
                    e,
                    [.. pts],
                    Keep(s.Radii.Value, keep),
                    Keep(s.Pressures.Value, keep),
                    Keep(s.Tilts.Value, keep)
                );
        }
        cmd.Commit();
        static ImmutableArray<T> Keep<T>(ImmutableArray<T> a, List<int> indices) =>
            a.IsEmpty ? [] : [.. indices.Select(i => a[i])];
    }

    public void Smooth()
    {
        using var cmd = Edit("Smooth paths");
        foreach (var e in Shapes)
        {
            var s = e.Get<SampledPolyline>();
            if (s.Count >= 3)
                cmd.SetSamples(e, [.. s.Positions.Value.SmoothLaplacian(8, .5f)]);
        }
        cmd.Commit();
    }

    public void LinearSubdivide() => Subdivide(false);

    public void CurveSubdivide() => Subdivide(true);

    private void Subdivide(bool curve)
    {
        using var cmd = Edit(curve ? "Catmull–Rom subdivide" : "Linear subdivide");
        foreach (var e in Shapes)
        {
            var s = e.Get<SampledPolyline>();
            if (s.Count < 2)
                continue;
            cmd.SetSamples(
                e,
                Split(s.Positions.Value, Vector2.Lerp, CatmullRomExtension.CatmullRomInterpolation),
                Split(s.Radii.Value, float.Lerp, CatmullRomExtension.CatmullRomInterpolation)
                    .Select(r => Math.Max(0, r))
                    .ToImmutableArray(),
                Split(s.Pressures.Value, float.Lerp, CatmullRomExtension.CatmullRomInterpolation)
                    .Select(p => Math.Clamp(p, 0, 1))
                    .ToImmutableArray(),
                Split(s.Tilts.Value, Vector2.Lerp, CatmullRomExtension.CatmullRomInterpolation)
            );
        }
        cmd.Commit();
        ImmutableArray<T> Split<T>(
            ImmutableArray<T> a,
            Func<T, T, float, T> lerp,
            Func<T, T, T, T, float, T> cubic
        )
        {
            if (a.IsEmpty)
                return [];
            var b = ImmutableArray.CreateBuilder<T>(2 * a.Length - 1);
            for (int i = 0; i < a.Length - 1; i++)
            {
                b.Add(a[i]);
                b.Add(
                    curve
                        ? cubic(
                            a[Math.Max(0, i - 1)],
                            a[i],
                            a[i + 1],
                            a[Math.Min(a.Length - 1, i + 2)],
                            .5f
                        )
                        : lerp(a[i], a[i + 1], .5f)
                );
            }
            b.Add(a[^1]);
            return b.MoveToImmutable();
        }
    }

    public void Union() => Combine(ClipType.Union);

    public void Subtract() => Combine(ClipType.Difference);

    public void Intersect() => Combine(ClipType.Intersection);

    public void Exclude() => Combine(ClipType.Xor);

    private void Combine(ClipType operation)
    {
        using var cmd = Edit($"{operation} polygons");
        var after = Shapes.ToList();
        foreach (
            var group in OrderedSelection()
                .Where(e => e.Has<FilledPolygonSetting>())
                .GroupBy(e => e.ParentLayer())
                .Where(g => g.Count() >= 2)
        )
        {
            var source = group.First();
            var tree = PolygonOperations.Combine(
                group.Select(e => e.Get<SampledPolyline>().Positions.Value),
                operation
            );
            foreach (var ring in PolygonOperations.Regions(tree))
                after.Add(
                    CreatePath(
                        cmd,
                        source,
                        ring,
                        false,
                        source.Get<FilledPolygonSetting>().BrushE.Value
                    )
                );
            foreach (var e in group)
                after.Remove(e);
            cmd.Delete(group);
        }
        cmd.SelectShapes([.. after]).Commit();
    }

    public void ConvertToFill() => ConvertPaths(false);

    public void ConvertToStrokes() => ConvertPaths(true);

    private void ConvertPaths(bool toStroke)
    {
        var brush = toStroke
            ? Selection.WorkingStrokeBrush.Value
            : Selection.WorkingFillBrush.Value;
        if (brush.IsNull)
            return;
        using var cmd = Edit(toStroke ? "Convert fills to strokes" : "Convert strokes to fills");
        List<Entity> after = [];
        foreach (var e in Shapes)
        {
            if (!(toStroke ? e.Has<FilledPolygonSetting>() : e.Has<StrokeSetting>()))
            {
                after.Add(e);
                continue;
            }
            var p = e.Get<SampledPolyline>().Positions.Value;
            var tree = PolygonOperations.Combine([p], ClipType.Union);
            if (tree.Count == 0)
            {
                after.Add(e);
                continue;
            }
            IEnumerable<ImmutableArray<Vector2>> rings = toStroke
                ? PolygonOperations.Boundaries(tree)
                : [p[0] == p[^1] ? p : p.Add(p[0])];
            foreach (var ring in rings)
                after.Add(CreatePath(cmd, e, ring, toStroke, brush));
            cmd.Delete(e);
        }
        cmd.SelectShapes([.. after]).Commit();
    }

    private Entity CreatePath(
        CommandBuffer cmd,
        Entity source,
        ImmutableArray<Vector2> ring,
        bool stroke,
        Entity brush
    )
    {
        var color = source.Get<ShapeSetting>().Color.Value;
        Entity e;
        float radius = AppPreference.StrokeWireframeRadius;
        if (stroke)
        {
            cmd.CreateStroke(out e, brush, color);
            var b = brush.Get<StrokeBrushSetting>();
            radius =
                b.IndependentRadius.Value
                ?? Document.Get<BrushManager>().CurrentStrokeRadius.Value;
            if (b.ActiveBrushFlags.Value.HasFlag(BrushFlags.Pressure2Radius))
                radius *= new NaturalCubicSpline(b.Pressure2RadiusCurve.Value).Sample(1);
        }
        else
            cmd.CreateFilledPolygon(out e, brush, color);
        cmd.SetSamples(
                e,
                ring,
                [.. Enumerable.Repeat(radius, ring.Length)],
                [.. Enumerable.Repeat(1f, ring.Length)],
                [.. Enumerable.Repeat(Vector2.Zero, ring.Length)]
            )
            .PlaceBefore(source, e);
        return e;
    }

    private static ReactiveProperty<Entity> BrushOf(Entity e) =>
        e.Has<StrokeSetting>() ? e.Get<StrokeSetting>().Brush
        : e.Has<FilledPolygonSetting>() ? e.Get<FilledPolygonSetting>().BrushE
        : e.Get<VectorFillMarkerSetting>().BrushE;

    private IEnumerable<SelectionBrush> Brushes(bool stroke)
    {
        var b = Document.Get<BrushManager>();
        return (stroke ? b.StrokeBrushes : b.FillBrushes)
            .Select(e => new SelectionBrush(
                e,
                new BrushChoice(Document,e,stroke ? e.Get<StrokeBrushSetting>().Name : e.Get<FillBrushSetting>().Name)
            ))
            .Append(new(Entity.Null));
    }

    public SelectionBrush[] StrokeBrushes { get; private set; } = [];
    public SelectionBrush[] FillBrushes { get; private set; } = [];
    public UsedSelectionBrush[] UsedStrokeBrushes { get; private set; } = [];
    public UsedSelectionBrush[] UsedFillBrushes { get; private set; } = [];
    public bool HasUsedStrokeBrushes => UsedStrokeBrushes.Length != 0;
    public bool HasUsedFillBrushes => UsedFillBrushes.Length != 0;

    private UsedSelectionBrush[] Used(bool stroke, HashSet<Entity> selected)
    {
        var used = Picker
            .InPaintOrder()
            .Where(e => e.Has<StrokeSetting>() == stroke)
            .ToLookup(e => BrushOf(e).Value);
        return
        [
            .. (stroke ? StrokeBrushes : FillBrushes)
                .Where(b => used.Contains(b.Brush))
                .Select(b => new UsedSelectionBrush(
                    used[b.Brush].Any(selected.Contains),
                    () => ToggleBrush(b, stroke), b.Preview
                )),
        ];
    }

    private void ToggleBrush(SelectionBrush b, bool stroke)
    {
        var match = Picker
            .InPaintOrder()
            .Where(e => e.Has<StrokeSetting>() == stroke && BrushOf(e).Value == b.Brush)
            .ToHashSet();
        Shapes = Shapes.Any(match.Contains)
            ? [.. Shapes.Where(e => !match.Contains(e))]
            : [.. Shapes, .. match];
    }

    public void AssignStrokeBrush(SelectionBrush b) => AssignBrush(b, true);

    public void AssignFillBrush(SelectionBrush b) => AssignBrush(b, false);

    private void AssignBrush(SelectionBrush b, bool stroke)
    {
        using var cmd = Edit("Change selected brush");
        foreach (var e in Shapes.Where(e => e.Has<StrokeSetting>() == stroke))
            cmd.Set(BrushOf(e), b.Brush);
        cmd.Commit();
    }
}
