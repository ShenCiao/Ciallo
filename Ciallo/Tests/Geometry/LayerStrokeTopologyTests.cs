using Avalonia.Headless.XUnit;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Frent;
using R3;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class LayerStrokeTopologyTests
{
    internal static async Task<StrokeArrangement> Settled(Entity layer) =>
        (await LayerStrokeTopology.For(layer).FirstAsync(map => map != null).WaitAsync(TimeSpan.FromSeconds(15)))!;

    [AvaloniaFact]
    public async Task AToolCanResolveHitSourcesAfterCoalescedEditsAndUndo()
    {
        using var data = DataWorld.CreateEmpty();
        var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "boundary").AddShapeLayer(out var layer, doc)
            .AddStroke(out var stroke, layer).SetSamples(stroke, [new(-2,0),new(2,0)]).Commit();
        var initial = await Settled(layer);
        var hit = initial.Intersections([new(0,-1),new(0,1)]).Single();
        Assert.Equal(stroke, LayerStrokeTopology.SourceEntity(hit.Source));
        var ready = LayerStrokeTopology.For(layer);
        CommandBuffer.Begin(doc, "move boundary").SetSamples(stroke, [new(4,0),new(8,0)]).Commit();
        Assert.Null(ready.CurrentValue);
        Assert.Throws<ObjectDisposedException>(() => initial.Locate(default));
        history.Undo();
        Assert.Equal(hit, (await Settled(layer)).Intersections([new(0,-1),new(0,1)]).Single());
    }

    [AvaloniaFact]
    public async Task ReferencesFollowMembershipNotReparentOrderAndEmptyLayersRemainQueryable()
    {
        using var data = DataWorld.CreateEmpty(); var doc = data.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc,"layers").AddShapeLayer(out var a,doc).AddShapeLayer(out var b,doc)
            .AddVectorFillLayer(out var fill,doc).AddStroke(out var stroke,a)
            .SetSamples(stroke,[new(0,0),new(2,0)]).Commit();
        var refs = fill.Get<VectorFillLayerSetting>().ReferenceLayers;
        refs.Add(a); refs.Add(b);
        await Settled(fill);
        CommandBuffer.Begin(doc,"change owner").PlaceAt(b,stroke,0).Commit();
        refs.Remove(a);
        Assert.Equal([LayerStrokeTopology.SourceId(stroke)], (await Settled(fill)).SourceIds);
        refs.Remove(b);
        var empty = await Settled(fill);
        Assert.Equal(0,empty.SourceCount); Assert.Same(empty.Exterior,empty.Locate(default));
        refs.Add(b);
        Assert.Equal([LayerStrokeTopology.SourceId(stroke)],(await Settled(fill)).SourceIds);
        stroke.Get<SampledPolyline>().Positions.Value = [new(1,1),new(1,1)];
        Assert.Empty((await Settled(fill)).SourceIds);
    }
}
