using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;

namespace Ciallo.Tool;

internal readonly record struct SimplifyStatistics(int Paths, long OriginalPoints, long ResultPoints)
{
    public double Reduction => OriginalPoints == 0 ? 0 : 1d - (double)ResultPoints / OriginalPoints;
}

internal sealed record SimplifyResult(SimplifyStatistics Statistics, SimplifyResult.Path[] Paths)
{
    internal readonly record struct Input(Entity Owner, PolylineSnapshot Samples, bool Visible, bool Polygon);
    internal readonly record struct Path(Input Source, PolylineSnapshot Samples, PolygonMesh Mesh)
    {
        public bool Changed => Samples != Source.Samples;
    }

    // Walk the owning tree, not the exposures or vector-fill references: each path occurs once.
    internal static Input[] Capture(Entity document, SimplifyScope scope)
    {
        var selection = document.Get<SelectionManager>();
        int frame = selection.CurrentFrame.Value;
        var layers = scope == SimplifyScope.SelectedLayers
            ? document.OperationRoots(selection.SelectedLayers.Value).SelectMany(root => root.LayerOrder().Prepend(root))
                .Concat(selection.SelectedLayers.Value.Where(LayerOwnership.IsMask))
            : document.LayerOrderWithMasks();
        var inputs = new List<Input>();
        foreach (var layer in layers)
        {
            if (layer.Has<FolderLayerSetting>()) continue;
            bool exposed = layer.IsExposedAt(frame);
            if (scope == SimplifyScope.CurrentFrame && !exposed) continue;
            bool visible = exposed && IsVisible(layer, document);
            foreach (var shape in layer.Node().Children)
                inputs.Add(new(shape, shape.Get<SampledPolyline>().Snapshot(), visible, shape.Has<FilledPolygonSetting>()));
        }
        return [.. inputs];
    }

    private static bool IsVisible(Entity layer, Entity document)
    {
        if (layer.IsMask() && !layer.Get<LayerMaskSetting>().Enabled.Value) return false;
        layer = layer.OwnerOrSelf();
        for (; layer != document; layer = layer.ParentLayer())
        {
            var settings = layer.Get<CommonLayerSetting>();
            if (!settings.IsVisible.Value || settings.Opacity.Value <= 0) return false;
        }
        return true;
    }

    // Worker thread: entity handles are opaque here. Only read immutable samples and captured flags.
    internal static SimplifyResult Calculate(Input[] inputs, float tolerance, CancellationToken token)
    {
        var paths = new Path[inputs.Length];
        long before = 0, after = 0;
        for (int i = 0; i < inputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var input = inputs[i];
            var samples = input.Samples.Simplify(tolerance);
            var mesh = input is { Visible: true, Polygon: true } && samples != input.Samples
                ? PolygonMesh.FromRing(samples.Positions.AsSpan()) : PolygonMesh.Empty;
            paths[i] = new(input, samples, mesh);
            before += input.Samples.Positions.Length;
            after += samples.Positions.Length;
        }
        return new(new(paths.Length, before, after), paths);
    }

    internal void Commit(Entity document)
    {
        using var cmd = CommandBuffer.Begin(document, "Simplify paths");
        foreach (var path in Paths)
            if (path.Changed) cmd.SetSamples(path.Source.Owner, path.Samples);
        cmd.Commit(CommitPolicy.Separate);
    }
}
