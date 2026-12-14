using System.Collections.Immutable;
using System.Numerics;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Prefab;
using Frent;

namespace Ciallo.Editor;

internal sealed class ShapeClipboard
{
    private static readonly DataFormat<ShapeClipboard> Format = DataFormat.CreateInProcessFormat<ShapeClipboard>("Ciallo.Shapes");
    private enum Kind { Stroke, Polygon, Marker }
    private sealed record Shape(Kind Kind, Entity Brush, Vector4 Color, ImmutableArray<Vector2> Positions,
        ImmutableArray<float> Radii, ImmutableArray<float> Pressures, ImmutableArray<Vector2> Tilts);

    private readonly Shape[] _shapes;
    private ShapeClipboard(IEnumerable<Entity> inPaintOrder) => _shapes = [.. inPaintOrder.Select(entity =>
    {
        var (kind, brush) = entity.Has<StrokeSetting>() ? (Kind.Stroke, entity.Get<StrokeSetting>().Brush.Value)
            : entity.Has<FilledPolygonSetting>() ? (Kind.Polygon, entity.Get<FilledPolygonSetting>().BrushE.Value)
            : (Kind.Marker, entity.Get<VectorFillMarkerSetting>().BrushE.Value);
        var samples = entity.Get<SampledPolyline>();
        return new Shape(kind, brush, entity.Get<ShapeSetting>().Color.Value, samples.Positions.Value,
            samples.Radii.Value, samples.Pressures.Value, samples.Tilts.Value);
    })];

    public static Task WriteAsync(IClipboard clipboard, IEnumerable<Entity> inPaintOrder)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(Format, new ShapeClipboard(inPaintOrder)));
        return clipboard.SetDataAsync(data);
    }

    public static async Task<ShapeClipboard?> ReadAsync(IClipboard clipboard) =>
        await clipboard.TryGetInProcessDataAsync() is { } owned ? await owned.TryGetValueAsync(Format) : null;

    public void Paste(Entity document, Entity layer)
    {
        var brushes = document.Get<BrushManager>();
        var available = brushes.StrokeBrushes.Concat(brushes.FillBrushes).ToHashSet();
        using var cmd = CommandBuffer.Begin(document, "Paste drawing objects");
        var pasted = ImmutableArray.CreateBuilder<Entity>();
        foreach (var item in _shapes)
        {
            if ((item.Kind == Kind.Marker) != layer.Has<VectorFillLayerSetting>()) continue;
            var brush = available.Contains(item.Brush) ? item.Brush : Entity.Null;
            ShapePrefab prefab = item.Kind switch {
                Kind.Stroke => new StrokePrefab(brush, item.Color),
                Kind.Polygon => new FilledPolygonPrefab(brush, item.Color),
                Kind.Marker => new VectorFillMarkerPrefab(brush, item.Color),
                _ => throw new ArgumentOutOfRangeException()
            };
            cmd.CreateEntity(out var shape, prefab, default).Place(layer, shape)
                .SetSamples(shape, item.Positions, item.Radii, item.Pressures, item.Tilts);
            pasted.Add(shape);
        }
        if (pasted.Count != 0) cmd.SelectShapes(pasted.ToImmutable()).Commit();
    }
}
