using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Tool;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class LiquifyToolTests
{
    private static ToolCursor At(float x, float y = 0) => new() { Position = new(x, y), Device = PointerType.Mouse };
    private static void Press(float x) => InteractionManager.DispatchMouseButton(MouseButton.Left, true, At(x));
    private static void Release(float x) => InteractionManager.DispatchMouseButton(MouseButton.Left, false, At(x));

    [AvaloniaFact]
    public void PushUsesTheDeliveredDeltaAtTheEndpointAndIncludesReleaseInOneUndoablePreview()
    {
        using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc)
            .AddStroke(out var line, layer).SetSamples(line, [new(0, 0)], [2])
            .AddFilledPolygon(out var fill, layer).SetSamples(fill, [new(0, 0), new(60, 0), new(0, 60)])
            .SelectLayers([layer]).Commit();
        using var input = new TestToolViewport(doc, ToolButtonId.Liquify);
        using var other = new DocumentCanvas(doc);
        var tool = (LiquifyTool)InteractionManager.CurrentTool!;
        tool.Radius.Value = 5; tool.Strength.Value = 1; tool.Mode.Value = LiquifyMode.Push;
        var samples = line.Get<SampledPolyline>();
        var geometry = line.Get<StrokeView>().Geometry;
        var original = samples.Positions.Value;
        var originalRing = fill.Get<SampledPolyline>().Positions.Value;
        var polygon = fill.Get<PolygonFillView>().Geometry;
        Press(-8);
        InteractionManager.DispatchMotion([At(-1), At(6)]); // Only the intermediate brush footprint covers the origin.
        Release(6);
        Assert.Equal(1, history.Count);
        Press(-8);
        InteractionManager.DispatchMotion([At(-4), At(0)]);
        var beforeRelease = geometry.Read(input.Canvas.Scene.Fields).Positions;
        Assert.Equal(new Vector2(8, 0), beforeRelease.Span[0]);
        Assert.Contains(new Vector2(8, 0), polygon.Read(input.Canvas.Scene.Fields).Mesh.Vertices);
        Assert.Contains(originalRing[0], polygon.Read(other.Scene.Fields).Mesh.Vertices);
        Assert.Equal(original[0], geometry.Read(other.Scene.Fields).Positions.Span[0]);
        Assert.Equal(original, samples.Positions.Value);
        InteractionManager.Cancel();
        Assert.False(input.Canvas.Scene.Fields.TryRead(geometry, out _));
        Assert.False(input.Canvas.Scene.Fields.TryRead(polygon, out _));
        Assert.Equal(1, history.Count);

        Press(-8);
        InteractionManager.DispatchMotion([At(-4), At(0)]);
        Release(8);
        Assert.Equal(new Vector2(16, 0), samples.Positions.Value[0]);
        Assert.Equal(samples.Positions.Value[0], fill.Get<SampledPolyline>().Positions.Value[0]);
        Assert.Equal(2, history.Count);
        history.Undo();
        Assert.Equal(original, samples.Positions.Value);
        Assert.Equal(originalRing, fill.Get<SampledPolyline>().Positions.Value);
    }

    [AvaloniaTheory]
    [InlineData(LiquifyMode.Push)]
    [InlineData(LiquifyMode.Radial)]
    public async Task MovingASeedPreviewsOnlyTheMarkerUntilCommit(LiquifyMode mode)
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        using var setup = CommandBuffer.Begin(doc, "Two faces");
        setup.AddShapeLayer(out var edges, doc).AddVectorFillLayer(out var fill, doc)
            .AddStroke(out var box, edges).SetSamples(box, [new(-12,-10),new(12,-10),new(12,10),new(-12,10),new(-12,-10)], [1,1,1,1,1])
            .AddStroke(out var divider, edges).SetSamples(divider, [new(0,-10), new(0,10)], [1,1])
            .AddFillBrush(out var brush).AddVectorFillMarker(out var seed, fill, brush).SetSamples(seed, [new(-4,0)], [5], [.3f])
            .SelectLayers([fill]).Commit();
        fill.Get<VectorFillLayerSetting>().ReferenceLayers.Add(edges);
        var map = await LayerStrokeTopologyTests.Settled(fill);
        var left = map.Locate(new(-4,0))!.Mesh; var right = map.Locate(new(4,0))!.Mesh;
        using var input = new TestToolViewport(doc, ToolButtonId.Liquify);
        using var other = new DocumentCanvas(doc);
        var tool = Assert.IsType<LiquifyTool>(InteractionManager.CurrentTool);
        tool.Mode.Value = mode; tool.Radius.Value = 80; tool.Strength.Value = 1; tool.RadialStrength.Value = -1;
        tool.FalloffCurve.Value = [new(0,1)];
        var overlay = seed.Get<VectorFillMarkerView>(); var geometry = seed.Get<PolygonFillView>().Geometry;
        var data = seed.Get<SampledPolyline>(); var original = data.Positions.Value;
        float start = mode == LiquifyMode.Push ? -12 : -20, end = mode == LiquifyMode.Push ? -4 : 10;
        void Drag()
        {
            Press(start); InteractionManager.DispatchMotion([At(end)]);
            Assert.Contains(overlay, input.Canvas.Scene.ForegroundViews);
            Assert.InRange(overlay.Positions.Read(input.Canvas.Scene.Fields)[0].X, 1, 11);
            Assert.False(input.Canvas.Scene.Fields.TryRead(geometry, out _));
            Assert.Equal(left, geometry.Read(other.Scene.Fields).Mesh);
            Assert.Equal(original, data.Positions.Value);
        }
        Drag();
        if (mode == LiquifyMode.Push)
        {
            InteractionManager.DispatchMotion([At(30)]);
            Assert.False(input.Canvas.Scene.Fields.TryRead(geometry, out _));
        }
        InteractionManager.Cancel();
        Assert.Equal(left, geometry.Read(input.Canvas.Scene.Fields).Mesh);
        Assert.Equal(original, overlay.Positions.Read(input.Canvas.Scene.Fields));
        Drag(); Release(end);
        Assert.Equal(right, seed.Get<PolygonFillView>().Mesh);
        Assert.Equal(2, history.Count);
        history.Undo(); Assert.Equal(original, data.Positions.Value); Assert.Equal(left, seed.Get<PolygonFillView>().Mesh);
        history.Redo(); Assert.Equal(right, seed.Get<PolygonFillView>().Mesh);
    }

    [AvaloniaTheory]
    [InlineData(LiquifyMode.Thickness)]
    [InlineData(LiquifyMode.Pressure)]
    public void ScalarModesSkipMarkersButStillEditSelectedStrokes(LiquifyMode mode)
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Mixed targets").AddShapeLayer(out var shapes, doc).AddVectorFillLayer(out var fill, doc)
            .AddStroke(out var line, shapes).SetSamples(line, [new(0,0)], [2], [.5f])
            .AddVectorFillMarker(out var seed, fill).SetSamples(seed, [new(0,0)], [6], [.3f])
            .SelectLayers([shapes, fill]).Commit();
        using var input = new TestToolViewport(doc, ToolButtonId.Liquify);
        var tool = Assert.IsType<LiquifyTool>(InteractionManager.CurrentTool); tool.Mode.Value = mode;
        tool.Selection.SelectedShapes.Value = [seed];
        Press(0); Release(0); Assert.Equal(1, history.Count);
        tool.Selection.SelectedShapes.Value = [line, seed];
        Press(0); Release(0); Assert.Equal(2, history.Count);
        var stroke = line.Get<SampledPolyline>(); var marker = seed.Get<SampledPolyline>();
        Assert.True(mode == LiquifyMode.Thickness ? stroke.Radii.Value[0] > 2 : stroke.Pressures.Value[0] > .5f);
        Assert.Equal(6, marker.Radii.Value[0]); Assert.Equal(.3f, marker.Pressures.Value[0]);
        Assert.Equal(Vector2.Zero, marker.Positions.Value[0]);
    }

    [AvaloniaFact]
    public void ExplicitSelectionNeverFallsBackToAnExposedCelAndAWiderBrushOnlyAffectsFutureDabs()
    {
        using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddFolderLayer(out var track, doc, isCelFolder: true)
            .AddShapeLayer(out var first, track).AddShapeLayer(out var next, track)
            .AddStroke(out var a, first).SetSamples(a, [new(1, 0), new(20, 0)], [3, 3])
            .AddStroke(out var b, next).SetSamples(b, [new(1, 0)], [3])
            .SelectLayers([first, next]).Commit();
        var exposures = track.Get<FolderLayerSetting>().Exposures!;
        exposures.Add(1, first); exposures.Add(2, next);
        using var input = new TestToolViewport(doc, ToolButtonId.Liquify);
        var tool = (LiquifyTool)InteractionManager.CurrentTool!;
        tool.Radius.Value = 5; tool.Mode.Value = LiquifyMode.Thickness; tool.ThicknessStrength.Value = 1;
        tool.Selection.SelectedShapes.Value = [b];
        Press(0); Release(0);
        Assert.Equal(1, history.Count);
        tool.Selection.SelectedShapes.Value = [];
        Press(0);
        var field = a.Get<StrokeView>().Geometry;
        var click = field.Read(input.Canvas.Scene.Fields).Radii;
        Assert.True(click.Span[0] > 3); Assert.Equal(3, click.Span[1]);
        tool.Radius.Value = 50; tool.Mode.Value = LiquifyMode.Radial;
        Assert.Equal(click, field.Read(input.Canvas.Scene.Fields).Radii);
        Release(1);
        Assert.True(a.Get<SampledPolyline>().Radii.Value[1] > 3);
        Assert.Equal(3, b.Get<SampledPolyline>().Radii.Value[0]);
        Assert.Equal(3, click.Span[1]); // Old preview frames retain their samples.
        Press(0); Release(0);
        Assert.True(a.Get<SampledPolyline>().Positions.Value[0].X > 1);
    }

    [AvaloniaFact]
    public void PressureUsesEachStrokesOwnRadiusCurveAndUndoRestoresOmittedPressure()
    {
        using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc).AddStrokeBrush(out var brush)
            .AddStroke(out var a, layer, brush).SetSamples(a, [new(0, 0), new(100, 0)], [8, 4])
            .AddStroke(out var b, layer).SetSamples(b, [new(0, 0)], [8], [.8f])
            .SelectLayers([layer]).Commit();
        var settings = brush.Get<StrokeBrushSetting>();
        settings.ActiveBrushFlags.Value |= BrushFlags.Pressure2Radius;
        settings.Pressure2RadiusCurve.Value = [new(0, .2f), new(.6f, .4f), new(1, 1)];
        using var input = new TestToolViewport(doc, ToolButtonId.Liquify);
        var tool = (LiquifyTool)InteractionManager.CurrentTool!;
        tool.Mode.Value = LiquifyMode.Pressure; tool.PressureStrength.Value = -1;
        tool.Radius.Value = 12; tool.SyncPressureToThickness.Value = true;
        Press(0); InteractionManager.DispatchMotion([At(1), At(-1)]); Release(0);
        var samples = a.Get<SampledPolyline>();
        var p = samples.Pressures.Value[0];
        Assert.InRange(p, .01f, .99f);
        Assert.Equal(8 * new NaturalCubicSpline(settings.Pressure2RadiusCurve.Value).Sample(p), samples.Radii.Value[0], 5);
        Assert.Equal(1, samples.Pressures.Value[1]); Assert.Equal(4, samples.Radii.Value[1]);
        Assert.True(b.Get<SampledPolyline>().Pressures.Value[0] < .8f); Assert.Equal(8, b.Get<SampledPolyline>().Radii.Value[0]);
        history.Undo();
        Assert.Empty(samples.Pressures.Value); Assert.Equal(8, samples.Radii.Value[0]);
    }
}
