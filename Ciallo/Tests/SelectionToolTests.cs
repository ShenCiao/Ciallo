using System.ComponentModel;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Tool;
using Ciallo.UserData;
using Frent;
using R3;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class SelectionToolTests
{
    private sealed class Editor : IDisposable
    {
        public readonly DataWorld World = DataWorld.CreateEmpty();
        public Entity Doc => World.Document;
        public readonly CommandManager History;
        public readonly Entity Layer;
        private readonly TestToolViewport _input;
        public DocumentCanvas Canvas => _input.Canvas;
        public PolylineSelectTool Tool => (PolylineSelectTool)InteractionManager.CurrentTool!;

        public Editor()
        {
            History = new(Doc);
            Doc.Add(History);
            CommandBuffer
                .Begin(Doc, "Layer")
                .AddShapeLayer(out Layer, Doc)
                .SelectLayers([Layer])
                .Commit();
            _input = new(Doc, ToolId.Select);
        }

        public Entity ShapeAt(Vector2 p) => Canvas.Picking.First(HitQuery.At(p, HitChannel.Document))?.Target is Entity e ? e : Entity.Null;

        public Entity Line(float y, float radius)
        {
            CommandBuffer
                .Begin(Doc, "Line")
                .AddStroke(out var e, Layer)
                .SetSamples(e, [new(-150, y), new(150, y)], [radius, radius])
                .Commit();
            return e;
        }

        public void Pointer(PointerUpdateKind kind, float x, float y, KeyModifiers mods = 0)
        {
            var leftDown = kind == PointerUpdateKind.LeftButtonPressed || (kind == PointerUpdateKind.Other && InteractionManager.IsCapturing);
            var cursor = new ToolCursor { Position = new(x, y), Pixel = new(x, y), Modifiers = mods,
                Properties = new(leftDown ? RawInputModifiers.LeftMouseButton : RawInputModifiers.None, kind) };
            if (kind == PointerUpdateKind.Other) InteractionManager.DispatchMotion([cursor]);
            else InteractionManager.DispatchMouseButton(kind.GetMouseButton(), kind == PointerUpdateKind.LeftButtonPressed, cursor);
        }

        public Segment[] OverlayInk() =>
            PaintScene.FromViews(Canvas.Scene.ForegroundViews, _ => { }).LinePages.SelectMany(page => page).ToArray();

        public void Click(float x, float y, KeyModifiers mods = 0)
        {
            Pointer(PointerUpdateKind.LeftButtonPressed, x, y, mods);
            Pointer(PointerUpdateKind.LeftButtonReleased, x, y, mods);
        }

        public void Dispose()
        {
            _input.Dispose();
            History.Dispose();
            World.Dispose();
        }
    }

    [AvaloniaFact]
    public void PickingFollowsTheMaskBetweenOwnersAcrossUndoAndRedo()
    {
        using var e = new Editor();
        CommandBuffer.Begin(e.Doc, "Setup").AddShapeLayer(out var middle, e.Doc).AddShapeLayer(out var top, e.Doc)
            .AddLayerMask(out var mask, e.Layer).AddStroke(out var coverage, mask)
            .SetSamples(coverage, [new(-20, 50), new(20, 50)], [3, 3])
            .AddStroke(out var ink, middle).SetSamples(ink, [new(-20, 50), new(20, 50)], [3, 3]).Commit();
        using var picker = new ShapePicker(e.Doc, [middle, mask], _ => ShapePickMode.Coverage);
        var picking = new ViewportPicking(() => 1);
        using var hits = picking.Register(ShapePicker.Content, HitChannel.Document, picker.Submit);
        object? Hit() => picking.First(HitQuery.At(new(0, 50)))?.Target;
        Assert.Equal(ink, Hit());
        CommandBuffer.Begin(e.Doc, "Transfer").MoveLayerMask(e.Layer, top).Commit();
        Assert.Equal(coverage, Hit());
        e.History.Undo();
        Assert.Equal(ink, Hit());
        e.History.Redo();
        Assert.Equal(coverage, Hit());
    }

    [AvaloniaFact]
    public void HiddenBrushLetsPointAndMarqueeHitsThroughWithoutDroppingTheSelection()
    {
        using var e = new Editor();
        var bottom = e.Line(50, 3);
        var top = e.Line(50, 3);
        CommandBuffer.Begin(e.Doc, "Assign").AddStrokeBrush(out var brush).Set(top.Get<StrokeSetting>().Brush, brush).Commit();
        Assert.Equal(top, e.ShapeAt(new(0, 50)));
        e.Tool.Shapes = [top];
        BrushEdits.ToggleVisibility(e.Doc, brush);
        Assert.Equal(bottom, e.ShapeAt(new(0, 50)));
        var hits = e.Canvas.Picking.Hits(HitQuery.Crossing(new(new(-20, 40), new(20, 60))).From(ShapePicker.Content));
        Assert.Equal(bottom, Assert.Single(hits).Target);
        Assert.Contains(top, e.Tool.Shapes);
        e.History.Undo();
        Assert.Equal(top, e.ShapeAt(new(0, 50)));
    }

    [AvaloniaFact]
    public void IndependentlyRegisteredGuideWinsWithoutStartingASelectionDrag()
    {
        using var e = new Editor();
        var stroke = e.Line(50, 2);
        e.Tool.Shapes = [stroke];
        var corner = new Vector2(-150, 50);
        var picking = e.Canvas.Picking;
        using (picking.Register(new(120, "guide"), HitChannel.Guides, t => t.ScreenBox("guide", corner, 6)))
        {
            var hits = picking.Hits(HitQuery.At(corner));
            Assert.Equal("guide", hits[0].Target);
            Assert.Contains(hits, h => h.Target is Grip.Corner0);
            Assert.Equal(stroke, hits[^1].Target);
            e.Pointer(PointerUpdateKind.LeftButtonPressed, corner.X, corner.Y);
            Assert.False(InteractionManager.IsCapturing);
        }
        e.Pointer(PointerUpdateKind.LeftButtonPressed, corner.X, corner.Y);
        Assert.Equal(SelectionGesture.Scale, e.Tool.Drag.Gesture);
        InteractionManager.Cancel();
    }

    [AvaloniaFact]
    public void PressQueriesCurrentStackCoverageAndGeometryWithoutWaitingForHoverOrRedraw()
    {
        using var e = new Editor();
        var lower = e.Line(20, 1);
        var upper = e.Line(0, 30);
        Assert.Equal(upper, e.ShapeAt(new(0, 20)));
        e.Click(0, 20);
        Assert.Equal([upper], e.Tool.Shapes.ToArray());
        e.Tool.PickByPath.Value = true;
        e.Click(0, 20);
        Assert.Equal([lower], e.Tool.Shapes.ToArray());
        e.Click(0, 0, KeyModifiers.Shift);
        Assert.Equal([lower, upper], e.Tool.Shapes.ToArray());
        e.Tool.PickByPath.Value = false;
        e.Tool.SendToBack();
        e.Tool.Shapes = [lower];
        e.Tool.BringToFront();
        Assert.Equal(lower, e.ShapeAt(new(0, 20)));
        e.Tool.DeleteSelected();
        Assert.True(lower.IsAlive);
        Assert.Equal(upper, e.ShapeAt(new(0, 20)));
        e.History.Undo();
        Assert.Equal(lower, e.ShapeAt(new(0, 20)));
        CommandBuffer
            .Begin(e.Doc, "Move")
            .SetSamples(lower, [new(-150, 90), new(150, 90)])
            .Commit();
        Assert.Equal(upper, e.ShapeAt(new(0, 20)));
        e.Tool.PickByPath.Value = true;
        e.Canvas.Viewport!.Size = new(500, 500); e.Canvas.SetCamera(new(default, 2));
        Assert.Equal(Entity.Null, e.ShapeAt(new(0, 4)));
        Assert.Equal(upper, e.ShapeAt(new(0, 3)));
    }

    [AvaloniaFact]
    public void PathRadiusIsSharedByStrokeAndFillAndLetsClicksThroughTheFillInterior()
    {
        using var e = new Editor();
        var stroke = e.Line(0, 2);
        CommandBuffer.Begin(e.Doc, "Cover stroke").AddFilledPolygon(out var fill, e.Layer)
            .SetSamples(fill, [new(-50,-50), new(50,-50), new(50,50), new(-50,50)]).Commit();
        e.Click(0, 0);
        Assert.Equal([fill], e.Tool.Shapes.ToArray());
        e.Tool.PickByPath.Value = true;
        e.Click(0, 0); // on a triangulation diagonal, far from the outline and transform handles
        Assert.Equal([stroke], e.Tool.Shapes.ToArray());
        e.Tool.Deselect();
        e.Pointer(PointerUpdateKind.Other, 0, 58);
        Assert.Equal(StandardCursorType.Arrow, e.Tool.PointerShape);
        Assert.Equal(Entity.Null, e.ShapeAt(new(100, 8)));
        e.Tool.PathRadiusPixels.Value = 8;
        Assert.Equal(StandardCursorType.SizeAll, e.Tool.PointerShape); // stationary hover on the fill
        Assert.Equal(stroke, e.ShapeAt(new(100, 8)));
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 0, 58);
        Assert.Equal(SelectionGesture.Move, e.Tool.Drag.Gesture);
        Assert.Equal([fill], e.Tool.Shapes.ToArray());
        InteractionManager.Cancel();
    }

    [AvaloniaFact]
    public void StationaryHoverTracksPickPolicyOnlyWhileHoverOwnsThePointer()
    {
        using var e = new Editor();
        e.Line(0, 40);
        e.Pointer(PointerUpdateKind.Other, 0, 24);
        Assert.NotEmpty(e.OverlayInk());
        Assert.Equal(StandardCursorType.SizeAll, e.Tool.PointerShape);
        e.Tool.PickByPath.Value = true;
        Assert.Empty(e.OverlayInk());
        Assert.Equal(StandardCursorType.Arrow, e.Tool.PointerShape);
        e.Tool.PickByPath.Value = false;
        Assert.NotEmpty(e.OverlayInk());

        e.Pointer(PointerUpdateKind.LeftButtonPressed, 0, 24);
        e.Tool.PickByPath.Value = true;
        e.Tool.PickByPath.Value = false;
        Assert.Empty(e.OverlayInk());
        Assert.Equal(StandardCursorType.Arrow, e.Tool.PointerShape);
        InteractionManager.Cancel();
        e.Tool.Deselect();
        Assert.NotEmpty(e.OverlayInk());
        InteractionManager.PointerLeft();
        e.Tool.PickByPath.Value = true;
        e.Tool.PickByPath.Value = false;
        Assert.Empty(e.OverlayInk());
        Assert.Equal(StandardCursorType.Arrow, e.Tool.PointerShape);
    }

    [AvaloniaFact]
    public void MarqueeXorsAgainstPressSelectionAndCancellationRestoresItWithoutHistory()
    {
        using var e = new Editor();
        var top = e.Line(50, 2);
        var bottom = e.Line(100, 2);
        e.Tool.Shapes = [top];
        int count = e.History.Count;
        e.Pointer(PointerUpdateKind.LeftButtonPressed, -10, 30, KeyModifiers.Shift);
        e.Pointer(PointerUpdateKind.Other, 10, 110, KeyModifiers.Shift);
        Assert.Equal([bottom], e.Tool.Shapes.ToArray());
        InteractionManager.Cancel();
        Assert.Equal([top], e.Tool.Shapes.ToArray());
        Assert.Equal(count, e.History.Count);
        // Grab the ink away from the rotation handle of this zero-height transform box.
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 60, 50);
        e.Pointer(PointerUpdateKind.Other, 60, 70);
        Assert.Equal(50, top.Get<SampledPolyline>().Positions.Value[0].Y);
        Assert.True(e.Canvas.Scene.Fields.TryRead(top.Get<StrokeView>().Geometry, out _));
        InteractionManager.Cancel();
        Assert.False(e.Canvas.Scene.Fields.TryRead(top.Get<StrokeView>().Geometry, out _));
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 60, 50);
        e.Pointer(PointerUpdateKind.LeftButtonReleased, 60, 80);
        Assert.Equal(80, top.Get<SampledPolyline>().Positions.Value[0].Y);
        e.History.Undo();
        Assert.Equal(50, top.Get<SampledPolyline>().Positions.Value[0].Y);
    }

    [AvaloniaFact]
    public void StationaryMarqueeTracksShiftAndDoesNotRollBackAnExternalSelection()
    {
        using var e = new Editor();
        var first = e.Line(50, 2);
        var second = e.Line(100, 2);
        e.Tool.Shapes = [first];
        var historyBefore = e.History.Count;
        e.Pointer(PointerUpdateKind.LeftButtonPressed, -10, 30, KeyModifiers.Shift);
        e.Pointer(PointerUpdateKind.Other, 10, 110, KeyModifiers.Shift);
        Assert.Equal([second], e.Tool.Shapes.ToArray());
        InteractionManager.DispatchKey(new() { Key = Key.LeftShift, PhysicalKey = PhysicalKey.ShiftLeft, RoutedEvent = InputElement.KeyUpEvent, KeyModifiers = KeyModifiers.None });
        Assert.True(e.Tool.Shapes.ToHashSet().SetEquals([first, second]));

        e.Doc.Get<SelectionManager>().SelectedShapes.Value = [second];
        Assert.False(InteractionManager.IsCapturing);
        e.Pointer(PointerUpdateKind.LeftButtonReleased, 10, 110);
        Assert.Equal([second], e.Tool.Shapes.ToArray());
        Assert.Equal(historyBefore, e.History.Count);
    }

    [AvaloniaFact]
    public void LeavingLayersRollsBackTheMarqueeBeforePruningEvenWhenThereIsNoDestinationHover()
    {
        using var e = new Editor();
        var a = e.Line(50, 2);
        CommandBuffer.Begin(e.Doc, "Layers").AddShapeLayer(out var bLayer, e.Doc)
            .AddStroke(out var b, bLayer).SetSamples(b, [new(0, 100)], [3])
            .AddImageLayer(out var image, e.Doc).SelectLayers([e.Layer, bLayer]).SelectShapes(a, b).Commit();
        var s = e.Doc.Get<SelectionManager>();
        e.Pointer(PointerUpdateKind.LeftButtonPressed, -300, -300);
        Assert.True(InteractionManager.IsCapturing);
        Assert.Empty(s.SelectedShapes.Value);
        s.SelectedLayers.Value = [bLayer, image]; // Mixed layer types: the selection tool is unavailable.
        Assert.False(InteractionManager.IsCapturing);
        Assert.Null(InteractionManager.CurrentTool);
        Assert.Equal([bLayer, image], InteractionManager.SelectedLayers.ToArray());
        Assert.Equal([b], s.SelectedShapes.Value.ToArray());
        s.SelectedLayers.Value = [image];
        Assert.IsType<ImageLayerSelectTool>(InteractionManager.CurrentTool);
        Assert.Empty(s.SelectedShapes.Value);
    }

    [AvaloniaFact]
    public void CommitThatChangesTheLayerDoesNotWakeHoverOnTheOutgoingLayer()
    {
        using var e = new Editor();
        var line = e.Line(0, 2);
        CommandBuffer.Begin(e.Doc, "Other layer").AddShapeLayer(out var otherLayer, e.Doc)
            .AddStroke(out var otherLine, otherLayer).SetSamples(otherLine, [new(50, 60)], [4]).Commit();
        var selection = e.Doc.Get<SelectionManager>();
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 0, 0);
        e.Pointer(PointerUpdateKind.Other, 0, 15);
        Assert.True(e.Canvas.Scene.Fields.TryRead(line.Get<StrokeView>().Geometry, out _));
        bool betweenInteractions = false, previewRemoved = false;
        using var changeLayer = e.History.VersionChanged.Subscribe(version =>
        {
            betweenInteractions = InteractionManager.CurrentInteraction == null;
            previewRemoved = !e.Canvas.Scene.Fields.TryRead(line.Get<StrokeView>().Geometry, out _);
            selection.SelectedLayers.Value = [otherLayer];
            selection.SelectedShapes.Value = [otherLine];
        });
        var tool = e.Tool;
        List<Entity> shown = [];
        void Record(object? sender, PropertyChangedEventArgs args) => shown.Add(selection.PrimaryLayer);
        tool.PropertyChanged += Record;
        try { e.Pointer(PointerUpdateKind.LeftButtonReleased, 0, 20); }
        finally { tool.PropertyChanged -= Record; }
        Assert.NotEmpty(shown);
        Assert.All(shown, layer => Assert.Equal(otherLayer, layer));
        Assert.True(betweenInteractions);
        Assert.True(previewRemoved);
        Assert.Equal(20, line.Get<SampledPolyline>().Positions.Value[0].Y);
        Assert.Same(e.Tool.Hover, InteractionManager.CurrentInteraction);
        // The resumed hover must see the selection and picker of the incoming layer.
        Assert.Equal([otherLine], e.Tool.Shapes.ToArray());
        Assert.Equal(otherLine, e.ShapeAt(new(50, 60)));
    }

    [AvaloniaFact]
    public void SwitchingCanvasesKeepsEditedHandlesAndPicksUsingTheNewZoom()
    {
        using var e = new Editor();
        var line = e.Line(0, 2);
        var otherLine = e.Line(90, 2);
        e.Tool.Shapes = [line];
        e.Tool.Mode.Value = SelectMode.BezierDeform;
        e.Tool.PickByPath.Value = true;
        e.Pointer(PointerUpdateKind.LeftButtonPressed, -150, 0);
        e.Pointer(PointerUpdateKind.LeftButtonReleased, -152, 25);
        var edited = e.Tool.Hover.Curve!.Points.ToArray();
        var query = HitQuery.At(new(0, 94), HitChannel.Document);
        Assert.Equal(otherLine, e.Canvas.Picking.First(query)!.Value.Target);

        using var other = new DocumentCanvas(e.Doc);
        using var binding = ToolRouter.Attach(other);
        other.SetCamera(new(default, 4));
        Assert.True(ToolRouter.AcceptInput(other));
        Assert.Equal(edited, e.Tool.Hover.Curve!.Points);
        Assert.Empty(e.Canvas.Scene.ForegroundViews);
        Assert.NotEmpty(other.Scene.ForegroundViews);
        Assert.Null(other.Picking.First(query)); // 4 document units are now 16 px, outside the 6 px tolerance.
        Assert.Equal(otherLine, other.Picking.First(HitQuery.At(new(0, 91), HitChannel.Document))!.Value.Target);
        Assert.Null(e.Canvas.Picking.First(query));
    }

    [AvaloniaFact]
    public void BooleanDifferenceRetainsHoleEntityOrderAndSelectionOnUndo()
    {
        using var e = new Editor();
        using var cmd = CommandBuffer.Begin(e.Doc, "Shapes");
        cmd.AddFilledPolygon(out var a, e.Layer)
            .SetSamples(a, [new(-80, -80), new(80, -80), new(80, 80), new(-80, 80)])
            .AddFilledPolygon(out var b, e.Layer)
            .SetSamples(b, [new(-30, -30), new(30, -30), new(30, 30), new(-30, 30)])
            .Commit();
        e.Tool.Shapes = [b, a];
        e.Tool.Subtract();
        var result = Assert.Single(e.Tool.Shapes);
        Assert.Equal(Entity.Null, e.ShapeAt(default));
        Assert.Equal(result, e.ShapeAt(new(50, 0)));
        e.History.Undo();
        Assert.Equal([a, b], e.Layer.Node().Children.ToArray());
        Assert.Equal([b, a], e.Tool.Shapes.ToArray());
        e.History.Redo();
        Assert.Equal([result], e.Tool.Shapes.ToArray());
    }

    [AvaloniaFact]
    public void BezierHandleDragsDeformTheShapeButNotItsRadiiAndUndoRestoresIt()
    {
        using var e = new Editor();
        var line = e.Line(0, 5);
        e.Tool.Shapes = [line];
        e.Tool.Mode.Value = SelectMode.BezierDeform;
        e.Pointer(PointerUpdateKind.LeftButtonPressed, -150, 0);
        e.Pointer(PointerUpdateKind.LeftButtonReleased, -152, 25);
        var s = line.Get<SampledPolyline>();
        Assert.Equal(new Vector2(-152, 25), s.Positions.Value[0]);
        Assert.Equal([5f, 5f], s.Radii.Value.ToArray());
        e.History.Undo();
        Assert.Equal(new Vector2(-150, 0), s.Positions.Value[0]);
        Assert.Equal(s.Positions.Value[0], e.Tool.Hover.Curve!.Points[0].P);
        e.History.Redo();
        Assert.Equal(new Vector2(-152, 25), e.Tool.Hover.Curve!.Points[0].P);
    }

    [AvaloniaFact]
    public void CanvasOnSelectedThickStrokeEdgeStartsMarqueeNotMove()
    {
        using var e = new Editor();
        var thick = e.Line(0, 40);
        var preferences = Global.AppPreference.Tools.SelectedTool;
        var previous = preferences.Value;
        preferences.Value = ToolId.Select;
        using var canvas = new DocumentCanvas(e.Doc);
        var window = new Window
        {
            Width = 360,
            Height = 200,
            Content = canvas,
        };
        var tool = (PolylineSelectTool)InteractionManager.CurrentTool!;
        bool pickByPath = tool.PickByPath.Value;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            canvas.SetCamera(new(default, 1));
            tool.PickByPath.Value = true;
            tool.Shapes = [thick];
            var edge = new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2 + 24);
            window.MouseDown(edge, MouseButton.Left);
            window.MouseMove(edge.WithX(edge.X + 35), RawInputModifiers.LeftMouseButton);
            Assert.Empty(tool.Shapes);
            Assert.False(canvas.Scene.Fields.TryRead(thick.Get<StrokeView>().Geometry, out _));
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.MouseUp(edge, MouseButton.Left);
            Assert.Equal([thick], tool.Shapes.ToArray());
            Assert.Equal(0, thick.Get<SampledPolyline>().Positions.Value[0].Y);
        }
        finally
        {
            tool.PickByPath.Value = pickByPath;
            window.Close();
            preferences.Value = previous;
        }
    }

    [AvaloniaFact]
    public void MovingAMixedSelectionPreviewsAndCommitsBothShapes()
    {
        using var e = new Editor(); var line = e.Line(35, 3);
        CommandBuffer.Begin(e.Doc, "Polygon").AddFilledPolygon(out var fill,e.Layer)
            .SetSamples(fill,[new(-30,-30),new(30,-30),new(0,20)]).Commit();
        var preference = Global.AppPreference.Tools.SelectedTool; var previous = preference.Value;
        preference.Value = ToolId.Select;
        using var canvas = new DocumentCanvas(e.Doc);
        var window = new Window { Width = 360, Height = 200, Content = canvas };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs(); canvas.SetCamera(new(default,1));
            var select = (PolylineSelectTool)InteractionManager.CurrentTool!; select.Shapes = [line,fill];
            var start = new Point(canvas.Bounds.Width/2,canvas.Bounds.Height/2+35);
            window.MouseDown(start,MouseButton.Left);
            window.MouseMove(start.WithX(start.X+3),RawInputModifiers.LeftMouseButton);
            Assert.Equal(SelectionGesture.Move,select.Drag.Gesture);
            foreach (int dx in new[] { 8, 12, 24 })
            {
                window.MouseMove(start.WithX(start.X+dx),RawInputModifiers.LeftMouseButton);
                var samples = line.Get<StrokeView>().Geometry.Read(canvas.Scene.Fields);
                var (mesh, transform) = fill.Get<PolygonFillView>().Geometry.Read(canvas.Scene.Fields);
                Assert.Equal(-150 + dx, Vector2.Transform(samples.Positions.Span[0], samples.Transform ?? Matrix3x2.Identity).X);
                Assert.Equal(-30 + dx, mesh.Vertices.Min(p => Vector2.Transform(p, transform).X));
            }
            window.MouseUp(start.WithX(start.X+24),MouseButton.Left);
            Assert.Equal(-126,line.Get<SampledPolyline>().Positions.Value[0].X);
            Assert.Equal(-6,fill.Get<SampledPolyline>().Positions.Value[0].X);
        }
        finally { window.Close(); preference.Value = previous; }
    }

    [AvaloniaFact]
    public void ImageMoveUsesTheOrientedImageBoundsAndOnlyCommitsOnRelease()
    {
        using var e = new Editor();
        CommandBuffer
            .Begin(e.Doc, "Image")
            .AddImageLayer(out var image, e.Doc, new ImageTexture(160, 100, new byte[160 * 100 * 4]))
            .SelectLayers([image])
            .Commit();
        var setting = image.Get<ImageLayerSetting>();
        var original = Matrix3x2.CreateRotation(.5f);
        setting.ImageTransform.Value = original;
        e.Pointer(PointerUpdateKind.Other, 0, 0);
        var tool = Assert.IsType<ImageLayerSelectTool>(InteractionManager.CurrentTool);
        Assert.Equal(StandardCursorType.SizeAll, tool.PointerShape);
        var texture = setting.Texture.Value;
        setting.Texture.Value = null;
        Assert.Equal(StandardCursorType.Arrow, tool.PointerShape);
        Assert.Empty(e.OverlayInk());
        setting.Texture.Value = texture;
        Assert.Equal(StandardCursorType.SizeAll, tool.PointerShape);
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 1000, 1000);
        Assert.False(InteractionManager.IsCapturing);
        Assert.NotEmpty(e.OverlayInk());
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 0, 0);
        Assert.Empty(e.OverlayInk());
        e.Pointer(PointerUpdateKind.Other, 12, 32);
        Assert.Empty(e.OverlayInk());
        Assert.Equal(original, setting.ImageTransform.Value);
        Assert.True(e.Canvas.Scene.Fields.TryRead(((ImageLayerView)image.Get<LayerView>()).Transform, out _));
        InteractionManager.Cancel();
        Assert.False(e.Canvas.Scene.Fields.TryRead(((ImageLayerView)image.Get<LayerView>()).Transform, out _));
        Assert.NotEmpty(e.OverlayInk());
        e.Pointer(PointerUpdateKind.LeftButtonPressed, 0, 0);
        e.Pointer(PointerUpdateKind.LeftButtonReleased, 12, 32);
        Assert.Equal(original * Matrix3x2.CreateTranslation(12, 32), setting.ImageTransform.Value);
        e.History.Undo();
        Assert.Equal(original, setting.ImageTransform.Value);

        e.Pointer(PointerUpdateKind.LeftButtonPressed, 0, 0);
        e.Pointer(PointerUpdateKind.Other, 10, 10);
        var external = Matrix3x2.CreateTranslation(60, 40);
        CommandBuffer.Begin(e.Doc, "Move image elsewhere").Set(setting.ImageTransform, external).Commit();
        Assert.IsType<ImageSelectHover>(InteractionManager.CurrentInteraction);
        e.Pointer(PointerUpdateKind.LeftButtonReleased, 30, 30);
        Assert.Equal(external, setting.ImageTransform.Value);
        Assert.False(e.Canvas.Scene.Fields.TryRead(((ImageLayerView)image.Get<LayerView>()).Transform, out _));
    }

    [AvaloniaFact]
    public void InactiveCelsAndMarkerFillRegionsDoNotInterceptSelection()
    {
        using var e = new Editor();
        var cmd = CommandBuffer.Begin(e.Doc, "Cels");
        cmd.AddFolderLayer(out var track, e.Doc, isCelFolder: true)
            .AddShapeLayer(out var first, track)
            .AddShapeLayer(out var second, track)
            .AddStroke(out var a, first)
            .SetSamples(a, [new(0, 0)], [10])
            .AddStroke(out var b, second)
            .SetSamples(b, [new(0, 0)], [10])
            .AddVectorFillLayer(out var fill, e.Doc)
            .AddVectorFillMarker(out var marker, fill)
            .SetSamples(marker, [new(60, 0)], [10]);
        cmd.SelectLayers([first, second, fill]).Commit();
        var exposures = track.Get<FolderLayerSetting>().Exposures!;
        exposures.Add(1, first);
        exposures.Add(2, second);
        exposures.Add(3, track);
        Assert.Equal(a, e.ShapeAt(default));
        e.Doc.Get<SelectionManager>().CurrentFrame.Value = 2;
        Assert.Equal(b, e.ShapeAt(default));
        e.Pointer(PointerUpdateKind.Other, 0, 0);
        Assert.Equal(StandardCursorType.SizeAll, e.Tool.PointerShape);
        e.Doc.Get<SelectionManager>().CurrentFrame.Value = 3;
        Assert.Equal(StandardCursorType.Arrow, e.Tool.PointerShape);
        Assert.True(e.ShapeAt(default).IsNull);
        e.Canvas.Viewport!.Size = new(400, 400); e.Canvas.SetCamera(new(default, 2));
        Assert.Equal(marker, e.ShapeAt(new(65, 5)));
        Assert.True(e.ShapeAt(new(66, 0)).IsNull);
    }

    [AvaloniaFact]
    public void MovingASeedShowsOnlyItsPreviewAndCancelRestoresTheOriginalMarker()
    {
        using var e = new Editor();
        CommandBuffer.Begin(e.Doc, "Seed").AddVectorFillLayer(out var fill, e.Doc)
            .AddVectorFillMarker(out var marker, fill).SetSamples(marker, [new(60, 0)], [10])
            .SelectLayers([fill]).Commit();
        Vector2 VisibleSeed() => Assert.Single(Assert.Single(e.Canvas.Scene.ForegroundViews.OfType<VectorFillMarkerView>()).Positions.Read(e.Canvas.Scene.Fields));

        e.Pointer(PointerUpdateKind.LeftButtonPressed, 60, 0);
        Assert.Equal(new Vector2(60, 0), VisibleSeed());
        e.Pointer(PointerUpdateKind.Other, 80, 10);
        Assert.Equal(new Vector2(80, 10), VisibleSeed());
        InteractionManager.Cancel();
        Assert.Equal(new Vector2(60, 0), VisibleSeed());
    }

    [AvaloniaFact]
    public async Task ClipboardSurvivesSourceDocumentAndPastesInPaintOrderWithoutForeignBrushes()
    {
        var window = new Window();
        var clipboard = window.Clipboard!;
        try
        {
            using (var source = new Editor())
            {
                var bottom = source.Line(20, 2);
                var top = source.Line(40, 3);
                CommandBuffer
                    .Begin(source.Doc, "Brush")
                    .AddStrokeBrush(out var brush)
                    .Set(bottom.Get<StrokeSetting>().Brush, brush)
                    .Commit();
                source.Tool.Shapes = [top, bottom];
                await source.Tool.Hover.CopyAsync(clipboard, cut: true);
                Assert.Empty(source.Layer.Node().Children);
                source.History.Undo();
                Assert.Equal([bottom, top], source.Layer.Node().Children.ToArray());
                await source.Tool.Hover.PasteAsync(clipboard);
                Assert.Equal(brush, source.Tool.Shapes[0].Get<StrokeSetting>().Brush.Value);
            }
            using var dest = new Editor();
            await dest.Tool.Hover.PasteAsync(clipboard);
            var pasted = dest.Tool.Shapes;
            Assert.Equal(pasted.ToArray(), dest.Layer.Node().Children.ToArray());
            Assert.Equal(2, pasted.Length);
            Assert.Equal(20, pasted[0].Get<SampledPolyline>().Positions.Value[0].Y);
            Assert.Equal(40, pasted[1].Get<SampledPolyline>().Positions.Value[0].Y);
            Assert.True(pasted[0].Get<StrokeSetting>().Brush.Value.IsNull);
            dest.History.Undo();
            Assert.Empty(dest.Layer.Node().Children);
            dest.History.Redo();
            Assert.Equal(pasted, dest.Tool.Shapes);

            await clipboard.SetTextAsync("#ff0000");
            var count = dest.History.Count;
            await dest.Tool.Hover.PasteAsync(clipboard);
            Assert.Equal(count, dest.History.Count);
            Assert.Equal(pasted.ToArray(), dest.Layer.Node().Children.ToArray());
        }
        finally { window.Close(); }
    }
}
