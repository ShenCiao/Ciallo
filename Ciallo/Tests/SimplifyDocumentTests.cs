using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Localization;
using Ciallo.Rendering;
using Ciallo.Rendering.Vulkan;
using Ciallo.Tool;
using R3;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class SimplifyDocumentTests
{
    private static async Task Ready(SimplifyDocumentTool tool)
    {
        await tool.IsUpdating.FirstAsync(updating => !updating).WaitAsync(TimeSpan.FromSeconds(10));
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private static void Press(Key key)
    {
        ToolShortcuts.Handle(new() { Key = key, RoutedEvent = InputElement.KeyDownEvent });
        ToolShortcuts.Handle(new() { Key = key, RoutedEvent = InputElement.KeyUpEvent });
    }

    [AvaloniaFact]
    public async Task PreviewIsLocalAndEnterCommitsTheDisplayedSamplesInOneUndoStep()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc)
            .AddStroke(out var line, layer).SetSamples(line, [new(0,0),new(5,0),new(10,0)], [1,2,3], [.2f,.5f,.8f], [Vector2.UnitX,default,Vector2.UnitY])
            .AddFilledPolygon(out var polygon, layer).SetSamples(polygon, [new(0,0),new(5,0),new(10,0),new(10,10),new(0,10)])
            .SelectLayers([layer]).Commit();
        var original = line.Get<SampledPolyline>().Snapshot();
        using var input = new TestToolViewport(doc, ToolId.Select);
        using var other = new DocumentCanvas(doc);
        ToolRouter.Select(TemporaryTools.SimplifyDocument);
        var tool = Assert.IsType<SimplifyDocumentTool>(InteractionManager.CurrentTool);
        await Ready(tool);
        Assert.Equal(new SimplifyStatistics(2, 8, 6), tool.Statistics.Value);
        var geometry = line.Get<StrokeView>().Geometry;
        int VisiblePoints() => geometry.Read(input.Canvas.Scene.Fields).Positions.Length;
        Assert.Equal(2, VisiblePoints());
        Assert.Equal(3, geometry.Read(other.Scene.Fields).Positions.Length);
        Assert.Equal(original, line.Get<SampledPolyline>().Snapshot());
        using var panel = new ToolPropertyPanel(doc);
        var window = new Window { Content = panel, Width = 310, Height = 700 };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            var compare = panel.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, Localizer.Current["Hold to compare"]));
            var point = compare.TranslatePoint(new(compare.Bounds.Width / 2, compare.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            Assert.Equal(3, VisiblePoints());
            window.MouseUp(point, MouseButton.Left);
            Assert.Equal(2, VisiblePoints());
            tool.ShowNodes.Value = true;
            tool.ShowPreview.Value = false;
            Assert.Equal(3, VisiblePoints());
            tool.ShowPreview.Value = true;
            Assert.Equal(2, VisiblePoints());
            Assert.False(tool.IsUpdating.Value);
            Press(Key.Enter);
            Assert.IsType<PolylineSelectTool>(InteractionManager.CurrentTool);
            Assert.Equal(2, history.Count);
            var applied = line.Get<SampledPolyline>().Snapshot();
            Assert.Equal([new Vector2(0,0),new Vector2(10,0)], applied.Positions.ToArray());
            Assert.Equal([1f,3f], applied.Radii.ToArray());
            Assert.Equal([.2f,.8f], applied.Pressures.ToArray());
            Assert.Equal([Vector2.UnitX, Vector2.UnitY], applied.Tilts.ToArray());
            Assert.Equal(4, polygon.Get<SampledPolyline>().Count);
            history.Undo();
            Assert.Equal(original, line.Get<SampledPolyline>().Snapshot());
            Assert.Equal(5, polygon.Get<SampledPolyline>().Count);
            Assert.Equal(3, VisiblePoints());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task ChangingParametersAndHistoryCannotCommitAnOutdatedResult()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc)
            .AddStroke(out var line, layer).SetSamples(line, [new(0,0),new(5,.25f),new(10,0)], [1,1,1]).Commit();
        using var input = new TestToolViewport(doc, ToolId.PaintStroke);
        ToolRouter.Select(TemporaryTools.SimplifyDocument);
        var tool = Assert.IsType<SimplifyDocumentTool>(InteractionManager.CurrentTool);
        await Ready(tool);
        int VisiblePoints() => line.Get<StrokeView>().Geometry.Read(input.Canvas.Scene.Fields).Positions.Length;
        Assert.Equal(2, VisiblePoints());
        tool.Tolerance.Value = .1f;
        Assert.True(tool.IsUpdating.Value);
        Assert.False(tool.CanApply.Value);
        Assert.Equal(2, VisiblePoints());
        Press(Key.Enter);
        Assert.Same(tool, InteractionManager.CurrentTool);
        await Ready(tool);
        Assert.Equal(3, VisiblePoints());
        Assert.False(tool.CanApply.Value);
        tool.Tolerance.Value = 1;
        CommandBuffer.Begin(doc, "Change path").SetSamples(line, [new(0,0),new(5,3),new(10,0)]).Commit();
        await Ready(tool);
        Assert.False(tool.CanApply.Value);
        history.Undo();
        await Ready(tool);
        Assert.True(tool.CanApply.Value);
        Assert.Equal(2, VisiblePoints());
        tool.Scope.Value = SimplifyScope.SelectedLayers;
        Assert.False(tool.CanApply.Value);
        Press(Key.Escape);
        Assert.Equal(ToolId.PaintStroke, ToolRouter.ActiveTool.CurrentValue.Id);
        Assert.Equal(3, VisiblePoints());
        Assert.True(history.HasRedo);
    }

    [AvaloniaFact]
    public async Task ScopesFollowCelOwnershipAndExposureWithoutDuplicatingNestedSelection()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddFolderLayer(out var track, doc, isCelFolder: true)
            .AddShapeLayer(out var first, track).AddShapeLayer(out var next, track).AddShapeLayer(out var unused, track)
            .AddStroke(out var a, first).SetSamples(a, [new(0,0),new(5,0),new(10,0)], [1,1,1])
            .AddStroke(out var b, next).SetSamples(b, [new(0,0),new(5,0)], [1,1])
            .AddStroke(out var c, unused).SetSamples(c, [new(0,0),new(5,0),new(10,0)], [1,1,1])
            .AddVectorFillLayer(out var fill, doc).AddFillBrush(out var brush)
            .AddVectorFillMarker(out var marker, fill, brush).SetSamples(marker, [new(4,5)])
            .SelectLayers([track, first]).Commit();
        var keys = track.Get<FolderLayerSetting>().Exposures!;
        keys.Add(1, first); keys.Add(2, next); keys.Add(3, first);
        unused.Get<CommonLayerSetting>().IsVisible.Value = false;
        using var input = new TestToolViewport(doc, ToolId.Select);
        ToolRouter.Select(TemporaryTools.SimplifyDocument);
        var tool = Assert.IsType<SimplifyDocumentTool>(InteractionManager.CurrentTool);
        await Ready(tool);
        Assert.Equal(new SimplifyStatistics(4, 9, 7), tool.Statistics.Value);
        tool.Scope.Value = SimplifyScope.CurrentFrame;
        await Ready(tool);
        Assert.Equal(new SimplifyStatistics(2, 4, 3), tool.Statistics.Value);
        var selection = doc.Get<SelectionManager>();
        selection.CurrentFrame.Value = 2;
        Assert.False(tool.CanApply.Value);
        await Ready(tool);
        Assert.Equal(new SimplifyStatistics(2, 3, 3), tool.Statistics.Value);
        tool.Scope.Value = SimplifyScope.SelectedLayers;
        await Ready(tool);
        Assert.Equal(new SimplifyStatistics(3, 8, 6), tool.Statistics.Value);
        selection.SelectedLayers.Value = [unused];
        await Ready(tool);
        Assert.Equal(new SimplifyStatistics(1, 3, 2), tool.Statistics.Value);
        tool.Apply();
        Assert.Equal(3, a.Get<SampledPolyline>().Count);
        Assert.Equal(2, c.Get<SampledPolyline>().Count);
        Assert.Equal(1, marker.Get<SampledPolyline>().Count);
    }

    [AvaloniaFact(Skip = "Requires Vulkan", SkipType = typeof(CanvasViewportTests), SkipUnless = nameof(CanvasViewportTests.RunGpu))]
    public async Task PreviewAndCommitRenderIdenticalStrokesAndPolygonFills()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc).AddStrokeBrush(out var ink).AddFillBrush(out var fill)
            .AddStroke(out var line, layer, ink, new(1,0,0,1))
            .SetSamples(line, [new(-20,-8),new(0,-4),new(20,-8)], [2,2,2], [1,1,1])
            .AddFilledPolygon(out var polygon, layer, fill, new(0,1,0,1))
            .SetSamples(polygon, [new(-20,4),new(0,8),new(20,4),new(20,20),new(-20,20)]).Commit();
        using var input = new TestToolViewport(doc, ToolId.PaintStroke);
        using var gpu = VulkanGraphicsDevice.Create();
        using var editor = new CanvasViewport(input.Canvas.Scene, gpu) { Size = new(64,64) };
        byte[] Render() => editor.Render().Pixels.ToArray();
        var original = Render();
        ToolRouter.Select(TemporaryTools.SimplifyDocument);
        var tool = Assert.IsType<SimplifyDocumentTool>(InteractionManager.CurrentTool);
        tool.Tolerance.Value = 5;
        await Ready(tool);
        var preview = Render();
        Assert.False(original.AsSpan(0, original.Length / 2).SequenceEqual(preview.AsSpan(0, preview.Length / 2)));
        Assert.False(original.AsSpan(original.Length / 2).SequenceEqual(preview.AsSpan(preview.Length / 2)));
        tool.ShowPreview.Value = false;
        Assert.Equal(original, Render());
        tool.Apply();
        Assert.Equal(preview, Render());
        history.Undo();
        Assert.Equal(original, Render());
    }
}
