using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Tool;
using Ciallo.UserData;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class TrimToolTests
{
    [AvaloniaFact]
    public async Task CapturedSweepCutsReferenceStrokeAtJunctionsWithoutEditingOtherViewportsAndUndoesInOneStep()
    {
        using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        using var setup = CommandBuffer.Begin(doc, "Setup");
        setup.AddShapeLayer(out var layer, doc).AddVectorFillLayer(out var fill, doc)
            .AddStrokeBrush(out var brush).AddStroke(out var line, layer, brush, new Vector4(.1f,.2f,.3f,1))
            .SetSamples(line, [new(-30,0),new(30,0)], [1,7], [0,1], [new(-1,0),new(1,0)])
            .AddStroke(out var left, layer).SetSamples(left, [new(-10,-10),new(-10,10)], [1,1])
            .AddStroke(out var right, layer).SetSamples(right, [new(10,-10),new(10,10)], [1,1]).Commit();
        fill.Get<VectorFillLayerSetting>().ReferenceLayers.Add(layer);
        doc.Get<SelectionManager>().SelectedLayers.Value = [fill];
        doc.Add(new DocumentView(doc));
        using var other = new DocumentCanvas(doc);
        using var canvas = new DocumentCanvas(doc);
        var saved = Global.AppPreference.ToolSelection.Selected.Value;
        var savedRepair = Global.AppPreference.ToolSelection.Repair.Value;
        var views = new Grid { ColumnDefinitions = new("*,*"), Children = { canvas, other } };
        Grid.SetColumn(other, 1);
        var window = new Window { Width = 400, Height = 160, Content = views };
        try
        {
            Global.AppPreference.ToolSelection.Selected.Value = ToolButtonId.TopologyRepair;
            Global.AppPreference.ToolSelection.Repair.Value = RepairChoice.Trim;
            window.Show(); Dispatcher.UIThread.RunJobs();
            await LayerStrokeTopologyTests.Settled(fill);
            canvas.SetCamera(new CanvasCamera(default, 1));
            var a = new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2 - 8);
            var b = a.WithY(a.Y + 16);
            window.MouseDown(a, MouseButton.Left);
            Assert.IsType<TrimInteractor>(InteractionManager.CurrentInteraction);
            Assert.Equal(2, ToolShortcuts.Hints().Length);
            window.MouseMove(b, RawInputModifiers.LeftMouseButton);
            Assert.Equal(2, canvas.Viewport!.Presentation.Overlay!.Scene.Draws.Count(s => s.Op == PaintOp.Stroke));
            Assert.Null(other.Viewport!.Presentation.Overlay);
            var ownerSample = InteractionManager.LatestCursor;
            var otherCamera = other.Camera;
            // A routed event targeted at the other view must not reach navigation, the graph, or window shortcuts.
            var escape = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape };
            other.RaiseEvent(escape);
            Assert.True(escape.Handled);
            var wheel = new PointerWheelEventArgs(other, new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true),
                window, new Point(300, 80), 0, new PointerPointProperties(), KeyModifiers.None, new Avalonia.Vector(0, 1));
            other.RaiseEvent(wheel);
            Assert.True(wheel.Handled);
            Assert.Equal(otherCamera, other.Camera);
            Assert.Equal(ownerSample, InteractionManager.LatestCursor);
            Assert.True(InteractionManager.IsCapturing);
            Assert.Equal(1, history.Count);
            Global.AppPreference.ToolSelection.Repair.Value = RepairChoice.GapRepair;
            Assert.IsType<GapBridgeTool>(InteractionManager.CurrentTool);
            Assert.Empty(canvas.Scene.ForegroundViews);
            Assert.False(canvas.Scene.HasLayerEdits);
            window.MouseUp(b, MouseButton.Left);
            Assert.Equal(1, history.Count);
            Global.AppPreference.ToolSelection.Repair.Value = RepairChoice.Trim;
            window.MouseDown(a, MouseButton.Left);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Empty(canvas.Scene.ForegroundViews);
            Assert.False(canvas.Scene.HasLayerEdits);
            window.MouseUp(b, MouseButton.Left);
            Assert.Equal(1, history.Count);
            window.MouseDown(a, MouseButton.Left);
            window.MouseUp(a, MouseButton.Left); // A click does not create a history entry.
            Assert.Equal(1, history.Count);
            window.MouseDown(a, MouseButton.Left);
            window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
            Assert.True(InteractionManager.IsCapturing); // Tool capture consumes B rather than switching brushes.
            window.KeyRelease(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.MouseUp(b, MouseButton.Left);
            Assert.IsType<TrimTool>(InteractionManager.CurrentTool);
            Assert.False(InteractionManager.IsCapturing);
            Assert.Equal(1, history.Count);
            Global.AppPreference.ToolSelection.Selected.Value = ToolButtonId.TopologyRepair;
            window.MouseDown(a, MouseButton.Left);
            window.MouseUp(b, MouseButton.Left); // Release is the only sample crossing the stroke.
            Assert.Empty(canvas.Scene.ForegroundViews);
            Assert.False(canvas.Scene.HasLayerEdits);
            Assert.Equal(2, history.Count);
            var children = layer.Node().Children.ToArray();
            Assert.Equal(4, children.Length);
            Assert.Equal([left, right], children[2..]);
            var piece = children[0].Get<SampledPolyline>();
            Assert.Equal(-9.9f, piece.Positions.Value[^1].X, 3);
            Assert.Equal(3.01f, piece.Radii.Value[^1], 3);
            Assert.Equal(.335f, piece.Pressures.Value[^1], 3);
            Assert.Equal(-.33f, piece.Tilts.Value[^1].X, 3);
            Assert.Equal(brush, children[0].Get<StrokeSetting>().Brush.Value);
            Assert.Equal(line.Get<ShapeSetting>().Color.Value, children[1].Get<ShapeSetting>().Color.Value);
            history.Undo(); Assert.Equal([line, left, right], layer.Node().Children.ToArray());
            history.Redo(); Assert.Equal(children, layer.Node().Children.ToArray());
            await LayerStrokeTopologyTests.Settled(fill);
            // Confirm with the physical button still down: the later release must not commit again.
            window.MouseDown(a.WithX(a.X - 20), MouseButton.Left);
            window.MouseMove(b.WithX(b.X - 20), RawInputModifiers.LeftMouseButton);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.MouseUp(b.WithX(b.X - 20), MouseButton.Left);
            Assert.False(InteractionManager.IsCapturing);
            Assert.Equal(3, history.Count);
            Assert.Equal(children[1..], layer.Node().Children.ToArray());
            // After capture ends the second canvas can use the same tool and its own projection.
            var passiveCamera = other.Camera;
            other.RaiseEvent(new PointerWheelEventArgs(other, new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true),
                window, new Point(300, 80), 0, new PointerPointProperties(), KeyModifiers.None, new Avalonia.Vector(0, 1)));
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(passiveCamera, other.Camera);
            Assert.IsType<TrimTool>(InteractionManager.CurrentTool);
        }
        finally { window.Close(); Global.AppPreference.ToolSelection.Selected.Value = saved; Global.AppPreference.ToolSelection.Repair.Value = savedRepair; }
    }

    [AvaloniaFact]
    public async Task TrimSweepsBetweenDeliveredPositionsButNotAStationaryPointersReprojection()
    {
        using var world = DataWorld.CreateEmpty();
        var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Two lines").AddShapeLayer(out var layer, doc)
            .AddStroke(out var crossed, layer).SetSamples(crossed, [new(-10, 0), new(10, 0)], [1, 1])
            .AddStroke(out var untouched, layer).SetSamples(untouched, [new(-10, 20), new(10, 20)], [1, 1])
            .SelectLayers([layer]).Commit();
        using var input = new TestToolViewport(doc, ToolButtonId.TopologyRepair, RepairChoice.Trim);
        await LayerStrokeTopologyTests.Settled(layer);
        input.Canvas.Viewport!.Size = new(100, 100); input.Canvas.SetCamera(new(default, 1));
        var start = new ToolCursor { Position = new(0, -6), Pixel = new(50, 44) };
        InteractionManager.DispatchMouseButton(MouseButton.Left, true, start);
        InteractionManager.DispatchMotion([start with { Position = new(0, 26), Pixel = new(50, 76) },
            start with { Position = new(0, 6), Pixel = new(50, 56) }]);
        input.Canvas.Viewport!.Size = new(100, 100); input.Canvas.SetCamera(new(new(0, 40), 1));
        InteractionManager.DispatchKey(new() { Key = Key.LeftShift, PhysicalKey = PhysicalKey.ShiftLeft, RoutedEvent = InputElement.KeyDownEvent, KeyModifiers = KeyModifiers.Shift });
        InteractionManager.DispatchKey(new() { Key = Key.Enter, PhysicalKey = PhysicalKey.Enter, RoutedEvent = InputElement.KeyDownEvent, KeyModifiers = KeyModifiers.None });
        Assert.Equal([untouched], layer.Node().Children.ToArray());
        Assert.Empty(input.Canvas.Scene.ForegroundViews);
        Assert.False(input.Canvas.Scene.HasLayerEdits);
        history.Undo();
        Assert.Equal([crossed, untouched], layer.Node().Children.ToArray());
    }

    [AvaloniaFact]
    public async Task TopologyInvalidationDropsTrimHitsAndOnlyEnablesTheNextSweepWhenReady()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc).AddStroke(out var line, layer)
            .SetSamples(line,[new(-10,0),new(10,0)],[1,1]).SelectLayers([layer]).Commit();
        using var input = new TestToolViewport(doc, ToolButtonId.TopologyRepair, RepairChoice.Trim);
        await LayerStrokeTopologyTests.Settled(layer);
        InteractionManager.DispatchMouseButton(MouseButton.Left, true, new() { Position = new(0,-5) });
        Assert.True(InteractionManager.IsCapturing);
        InteractionManager.DispatchMotion([new ToolCursor { Position = new(0,5) }]);
        CommandBuffer.Begin(doc, "Move stroke").SetSamples(line, [new(1,0),new(20,0)]).Commit();
        var tool = Assert.IsType<TrimTool>(InteractionManager.CurrentTool);
        Assert.False(InteractionManager.IsCapturing);
        Assert.False(tool.HasBoundaries.Value);
        Assert.Equal(StandardCursorType.Arrow, tool.PointerShape);
        InteractionManager.DispatchMouseButton(MouseButton.Left, false, new() { Position = new(0,5) });
        Assert.Empty(input.Canvas.Scene.ForegroundViews);
        Assert.False(input.Canvas.Scene.HasLayerEdits);
        Assert.Equal(2, history.Count);
        Assert.False(InteractionManager.DispatchMouseButton(MouseButton.Left, true, new()));
        await LayerStrokeTopologyTests.Settled(layer);
        Assert.True(tool.HasBoundaries.Value);
        Assert.Equal(StandardCursorType.Cross, tool.PointerShape);
        Assert.True(InteractionManager.DispatchMouseButton(MouseButton.Left, true, new()));
        InteractionManager.Cancel();
    }
}
