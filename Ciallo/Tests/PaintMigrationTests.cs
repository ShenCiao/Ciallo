using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ciallo.Editor;
using Ciallo.Input;
using Ciallo.Localization;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Geometry;
using Ciallo.GuiControl;
using Ciallo.Tool;
using Ciallo.Rendering;
using Ciallo.UserData;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public class PaintMigrationTests
{
    [AvaloniaFact]
    public void BrushPreviewsGrowWithTheirRowAndShrinkWhenAnotherColumnFits()
    {
        var doc = AppDocumentManager.Create("Resize brush grid");
        using var options = new DocumentBrushOptions(doc, stroke: true);
        var list = new BrushGridList { ItemsSource = options.Choices };
        var window = new Window { Content = list, Width = 420, Height = 400 };
        try
        {
            window.Show();
            window.SetRenderScaling(1.5);
            var preview = options.Choices[0].Preview;
            var frame = preview.SampleFrame;
            Dispatcher.UIThread.RunJobs();
            Size PreviewSize() => list.Grid.Children[0].GetVisualDescendants().OfType<BrushSwatch>().Single().Bounds.Size;
            var single = PreviewSize();
            var texture = preview.ImageForWidth(list.Grid.MaximumTileWidth * window.RenderScaling);
            Assert.True(texture.Width >= list.Grid.MaximumTileWidth * window.RenderScaling);
            Assert.Equal(frame.Width / frame.Height, texture.Size.Width / texture.Size.Height, 5);
            Assert.Same(texture, preview.ImageForWidth(single.Width));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(single, PreviewSize());

            CommandBuffer.Begin(doc, "Add brushes").AddStrokeBrush("B").AddStrokeBrush("C").Commit();

            double Resize(double width, int columns)
            {
                window.Width = width;
                Dispatcher.UIThread.RunJobs();
                var grid = list.Grid;
                var first = grid.Children[0];
                var row = grid.Children.TakeWhile(c => c.Bounds.Top == first.Bounds.Top).ToArray();
                Assert.Equal(columns, row.Length);
                Assert.InRange(Math.Abs(grid.Bounds.Width - row[^1].Bounds.Right), 0, 1);
                var size = PreviewSize();
                Assert.Equal(frame.Width / frame.Height, size.Width / size.Height, 5);
                var padding = first.Bounds.Size - size;
                Assert.InRange(Math.Abs(padding.Width - padding.Height), 0, 2);
                return size.Width;
            }

            // Adding neighbours fills empty slots without changing an existing preview's scale.
            Assert.Equal(single.Width, Resize(420, 2));
            var oneColumn = Resize(240, 1);
            var twoColumns = Resize(310, 2);
            Assert.True(oneColumn > twoColumns);
            var larger = preview.ImageForWidth(texture.Width * 2);
            Assert.Same(larger, preview.ImageForWidth(texture.Width));
            Assert.Equal(twoColumns, Resize(310, 2));
            var wide = Resize(420, 2);
            Assert.True(wide > twoColumns);
            Assert.True(Resize(480, 3) < wide);
            Assert.Equal(wide, Resize(420, 2));
        }
        finally { window.Close(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void BrushEyeChangesTheDocumentWithoutSelectingOrDraggingTheTile()
    {
        var doc = AppDocumentManager.Create("Visibility");
        using var options = new DocumentBrushOptions(doc, stroke: true);
        var editor = new DocumentBrushEditor { Stroke = true, Content = options };
        var window = new Window { Content = editor, Width = 330, Height = 480 };
        try
        {
            var working = doc.Get<SelectionManager>().WorkingStrokeBrush;
            var first = working.Value;
            CommandBuffer.Begin(doc, "Add brush").AddStrokeBrush(out var second, "Second").Commit();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var list = Assert.Single(editor.GetVisualDescendants().OfType<BrushGridList>());
            var eye = list.Grid.Children[1].GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("brushEye"));
            Assert.True(eye.IsEffectivelyVisible);
            var at = eye.TranslatePoint(new Point(eye.Bounds.Width / 2, eye.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.False(second.Get<CommonBrushSetting>().IsVisible.Value);
            Assert.Equal(first, working.Value);
            Assert.Equal(second, options.Choices[1].Brush);
            Assert.False(eye.Classes.Contains("shown"));
            options.History.Undo();
            Assert.True(second.Get<CommonBrushSetting>().IsVisible.Value);
            Assert.True(eye.Classes.Contains("shown"));
        }
        finally { window.Close(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void DraggingABrushKeepsTilesAndSelectionInSyncThroughUndoAndRedo()
    {
        var doc = AppDocumentManager.Create("Reorder brushes");
        using var options = new DocumentBrushOptions(doc, stroke: true);
        var editor = new DocumentBrushEditor { Stroke = true, Content = options };
        var window = new Window { Content = editor, Width = 700, Height = 480 };
        try
        {
            var working = doc.Get<SelectionManager>().WorkingStrokeBrush;
            var first = working.Value;
            CommandBuffer.Begin(doc, "Add brushes")
                .AddStrokeBrush(out var second, "B").AddStrokeBrush(out var third, "C").Commit();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var list = Assert.Single(editor.GetVisualDescendants().OfType<BrushGridList>());
            void Check(Frent.Entity[] order, Frent.Entity selected)
            {
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(order, options.Brushes.StrokeBrushes);
                var tiles = list.Grid.Children.Cast<ListBoxItem>().ToArray();
                Assert.Equal(order, tiles.Select(t => ((BrushChoice)t.DataContext!).Brush));
                Assert.Equal(selected, ((BrushChoice)Assert.Single(tiles, t => t.IsSelected).DataContext!).Brush);
                Assert.Equal(selected, working.Value);
            }
            Point TilePoint(int index, double fraction = .5)
            {
                var tile = list.Grid.Children[index];
                return tile.TranslatePoint(new Point(tile.Bounds.Width * fraction, tile.Bounds.Height * fraction), window)!.Value;
            }

            var begin = TilePoint(0);
            var drop = TilePoint(2, .8);
            window.MouseDown(begin, MouseButton.Left);
            window.MouseMove((begin + drop) / 2, RawInputModifiers.LeftMouseButton);
            window.MouseMove(drop, RawInputModifiers.LeftMouseButton);
            window.MouseUp(drop, MouseButton.Left);
            Check([second, third, first], first);
            options.History.Undo();
            Check([first, second, third], first);
            options.History.Redo();
            Check([second, third, first], first);

            var at = TilePoint(0);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Assert.Equal(second, working.Value);
            options.History.Undo();
            Check([first, second, third], second);
        }
        finally { window.Close(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public async Task ReplacingABrushNeedsBothSelectionsAndUndoesOnTheDocument()
    {
        var doc = AppDocumentManager.Create("Brush transfer");
        var owner = new Window();
        var library = new BrushLibraryDialog();
        owner.Show();
        var shown = library.Open(owner, doc);
        try
        {
            var view = library.GetVisualDescendants().OfType<BrushLibraryView>().Single();
            var replace = view.GetVisualDescendants().OfType<Button>().Single(b =>
                Equals(b.Content, Localizer.Current["← Replace document selection"]));
            var settings = doc.Get<SelectionManager>().WorkingStrokeBrush.Value.Get<StrokeBrushSetting>();
            settings.Name.Value = "My ink";
            settings.IndependentRadius.Value = 17;
            Assert.False(replace.IsEffectivelyEnabled);
            view.LibraryList.SelectedIndex = 0;
            var source = ((BrushChoice)view.LibraryList.SelectedItem!).Library!;
            Assert.True(replace.IsEffectivelyEnabled);
            view.DocumentList.SelectedIndex = -1;
            Assert.False(replace.IsEffectivelyEnabled);
            view.DocumentList.SelectedIndex = 0;
            replace.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(source.Name.Value, settings.Name.Value);
            Assert.Equal(source.IndependentRadius.Value, settings.IndependentRadius.Value);
            doc.Get<CommandManager>().Undo();
            Assert.Equal("My ink", settings.Name.Value);
            Assert.Equal(17f, settings.IndependentRadius.Value);
        }
        finally
        {
            library.Hide();
            await shown;
            library.Close();
            owner.Close();
            AppDocumentManager.Close();
        }
    }

    [Fact]
    public void LibraryRoundTripRetainsOrderFlagsIndependentRadiusAndStampPixels()
    {
        StrokeBrushSetting[] settings = [
            new()
            {
                Name = { Value = "Dry ink" },
                Labels = { BrushLabel.BuiltIn },
                Color = { Value = new(.1f, .3f, .5f, .7f) },
                Pressure2RadiusCurve = { Value = [new(0, 0), new(.5f, .8f), new(1, 1)] },
                ActiveStampFlags = { Value = StampFlags.StampTexture | StampFlags.MaskTexture },
                StampTexture = { Value = new ImageTexture(2, 1, [12,34,56,255, 80,90,100,255]) },
                MaskTexture = { Value = new ImageTexture(1, 1, [89,89,89,255]) },
            },
            new() { Name = { Value = "Broad ink" }, IndependentRadius = { Value = 17 } },
        ];
        var copy = StrokeBrushLibraryFile.Decode(StrokeBrushLibraryFile.Encode(settings));
        Assert.Equal(settings.Select(s => s.Name.Value), copy.Select(s => s.Name.Value));
        Assert.Equal(BrushLabel.BuiltIn, Assert.Single(copy[0].Labels));
        Assert.Equal(settings[0].Color.Value, copy[0].Color.Value);
        Assert.Equal(settings[0].Pressure2RadiusCurve.Value.ToArray(), copy[0].Pressure2RadiusCurve.Value.ToArray());
        Assert.Equal(settings[0].ActiveStampFlags.Value, copy[0].ActiveStampFlags.Value);
        Assert.Equal(settings[0].MaskTexture.Value!.Pixels.ToArray(), copy[0].MaskTexture.Value!.Pixels.ToArray());
        Assert.Equal(
            settings[0].StampTexture.Value!.Pixels.ToArray(),
            copy[0].StampTexture.Value!.Pixels.ToArray()
        );
        Assert.Equal(17f, copy[1].IndependentRadius.Value);
    }

    [Fact]
    public void EndpointGapCanBeSealedWithoutFillingTheExterior()
    {
        using var solver = BucketFillSolver.Build([
            [new(4.8f, 0), new(0, 0), new(0, 10), new(10, 10), new(10, 0), new(5.2f, 0)],
        ]);
        // Even with gap handling off, the reference solver still competes with exterior seeds.
        Assert.Single(solver.Query(new(3, 6), true, .5).Polygons);
        var outer = solver.Query(new(3, 6), true, .5).Polygons[0][0];
        Assert.All(outer, p => Assert.InRange(p.Y, 0, 10));
    }

    [AvaloniaFact]
    public void RationalBezierWeightDragKeepsThePreviouslyConfirmedEndpoint()
    {
        var doc = AppDocumentManager.Create("Curve");
        try
        {
            using var input = new TestToolViewport(doc, ToolId.PaintStroke);
            InteractionManager.States.PaintStrokeTool.Mode.Value = StrokeMode.Bezier;
            var layer = doc.Get<SelectionManager>().PrimaryLayer;
            ToolCursor At(float x, float y) =>
                new()
                {
                    Position = new(x, y),
                    Pixel = new(x, y),
                    Pressure = 1,
                };
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, At(0, 0));
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, At(50, 0));
            Assert.Empty(layer.Node().Children);
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, At(25, 18));
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, At(30, 26));
            var p = Assert.Single(layer.Node().Children).Get<SampledPolyline>().Positions.Value;
            Assert.Equal(new Vector2(50, 0), p[^1]);
            Assert.Contains(p, v => v.Y > 4);
        }
        finally
        {
            AppDocumentManager.Close();
        }
    }

    [AvaloniaFact]
    public async Task StationarySnapHintFollowsTheSettledTopologyWithoutAnotherPointerSample()
    {
        var doc = AppDocumentManager.Create("Snap hint");
        try
        {
            var layer = doc.Get<SelectionManager>().PrimaryLayer;
            using var input = new TestToolViewport(doc, ToolId.PaintStroke);
            var tool = InteractionManager.States.PaintStrokeTool;
            tool.SnapEnabled.Value = false;
            tool.SnapDistance.Value = 24;
            InteractionManager.DispatchMotion([new ToolCursor { Position = Vector2.Zero }]);
            CommandBuffer.Begin(doc, "Boundary").AddStroke(out var edge, layer)
                .SetSamples(edge, [new(-80, 3), new(80, 3)], [1, 1]).Commit();
            Segment[] Hint() => PaintScene.FromViews(input.Canvas.Scene.ForegroundViews, _ => { }).LinePages.SelectMany(page => page).ToArray();
            Assert.Empty(Hint());
            tool.SnapEnabled.Value = true;
            await LayerStrokeTopologyTests.Settled(layer);
            Assert.Equal(new Vector2(0, 3), Assert.Single(Hint()).Start);
            CommandBuffer.Begin(doc, "Move boundary").SetSamples(edge, [new(-80, 7), new(80, 7)]).Commit();
            Assert.Empty(Hint()); // There is no valid topology while the replacement is being built.
            await LayerStrokeTopologyTests.Settled(layer);
            Assert.Equal(new Vector2(0, 7), Assert.Single(Hint()).Start);
        }
        finally { AppDocumentManager.Close(); }
    }

    private static void Tap(Hotkey action)
    {
        var gesture = action.Gestures[0];
        InteractionManager.DispatchKey(new() { Key = gesture.Key, KeyModifiers = gesture.KeyModifiers, RoutedEvent = InputElement.KeyDownEvent });
        InteractionManager.DispatchKey(new() { Key = gesture.Key, KeyModifiers = gesture.KeyModifiers, RoutedEvent = InputElement.KeyUpEvent });
    }

    [AvaloniaTheory]
    [InlineData(ToolId.PaintStroke)]
    [InlineData(ToolId.PaintFill)]
    public void PolyCubicAnchorHistoryStaysLocalToTheGesture(ToolId toolId)
    {
        var doc = AppDocumentManager.Create("Path history");
        try
        {
            using var input = new TestToolViewport(doc, toolId);
            if (toolId == ToolId.PaintFill) InteractionManager.States.PaintFillTool.Mode.Value = FillMode.PolyCubicBezier;
            else InteractionManager.States.PaintStrokeTool.Mode.Value = StrokeMode.PolyCubicBezier;
            var a = new ToolCursor { Position = new(10, 10), Pixel = new(10, 10) };
            var b = a with { Position = new(70, 55), Pixel = new(70, 55) };
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, a);
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, a);
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, b);
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, b);
            Tap(AppHotkeys.Edit.Undo);
            Tap(AppHotkeys.Edit.Redo);
            Tap(AppHotkeys.Edit.Undo);
            Assert.True(InteractionManager.IsCapturing);
            Tap(AppHotkeys.Edit.Undo); // Last anchor cancels the path, not a document history entry.
            Assert.False(InteractionManager.IsCapturing);
            Assert.Equal(0, doc.Get<CommandManager>().Count);
            Assert.Empty(doc.Get<SelectionManager>().PrimaryLayer.Node().Children);
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void PanelAndShortcutRebuildTheSameStationaryStrokeWithoutAddingInput()
    {
        var doc = AppDocumentManager.Create("Live taper");
        try
        {
            using var input = new TestToolViewport(doc, ToolId.PaintStroke);
            var tool = InteractionManager.States.PaintStrokeTool;
            tool.Mode.Value = StrokeMode.Freehand;
            tool.PressureTaperStartEnabled.Value = false;
            using var panel = new ToolPropertyPanel(doc);
            var window = new Window { Content = panel };
            try
            {
                window.Show(); Dispatcher.UIThread.RunJobs();
                var taper = panel.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Name == "PressureTaperStartEnabled");
                var a = new ToolCursor { Position = new(10, 10), Pixel = new(10, 10), Timestamp = 1000, Pressure = .8f };
                var b = a with { Position = new(90, 20), Pixel = new(90, 20), Timestamp = 1060 };
                var layer = doc.Get<SelectionManager>().PrimaryLayer;
                InteractionManager.DispatchMouseButton(MouseButton.Left, true, a);
                InteractionManager.DispatchMotion([b]);
                var preview = Assert.IsType<StrokeView>(Assert.Single(input.Canvas.Scene.At(layer, ScenePosition.Top)));
                StrokeSamples Samples() => preview.Geometry.Read(null);
                var original = Samples().Positions.ToArray();
                var pressure = Samples().Pressures.Span[0];
                Assert.True(pressure > 0);
                taper.IsChecked = true;
                Assert.Equal(0, Samples().Pressures.Span[0]);
                Tap(AppHotkeys.Brush.StartTaper);
                Assert.False(taper.IsChecked);
                Assert.Equal(pressure, Samples().Pressures.Span[0]);
                Assert.Equal(original, Samples().Positions.ToArray());
                Assert.Empty(layer.Node().Children);
                InteractionManager.DispatchMouseButton(MouseButton.Left, false, b);
                Assert.Single(layer.Node().Children);
            }
            finally { window.Close(); }
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void BucketPreviewCommitsBelowBoundariesAndUndoRemovesOnlyTheFill()
    {
        var doc = AppDocumentManager.Create("Bucket");
        try
        {
            var selection = doc.Get<SelectionManager>();
            var layer = selection.PrimaryLayer;
            CommandBuffer
                .Begin(doc, "Boundary")
                .AddStroke(out var edge, layer, selection.WorkingStrokeBrush.Value)
                .SetSamples(
                    edge,
                    [new(0, 0), new(20, 0), new(20, 20), new(0, 20), new(0, 0)],
                    [1, 1, 1, 1, 1]
                )
                .Commit();
            using var input = new TestToolViewport(doc, ToolId.BucketFill);
            var c = new ToolCursor { Position = new(5, 12), Pixel = new(5, 12) };
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, c);
            Assert.Equal(edge, Assert.Single(layer.Node().Children));
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, c);
            var fill = layer.Node().Children[0];
            Assert.Equal(
                selection.WorkingFillBrush.Value,
                fill.Get<FilledPolygonSetting>().BrushE.Value
            );
            Assert.Equal(edge, layer.Node().Children[1]);
            doc.Get<CommandManager>().Undo();
            Assert.Equal(edge, Assert.Single(layer.Node().Children));
        }
        finally
        {
            AppDocumentManager.Close();
        }
    }

    [AvaloniaFact]
    public void StationaryBucketPreviewAndCommitAgreeWhenIgnoringAHoleMidGesture()
    {
        var doc = AppDocumentManager.Create("Live bucket");
        try
        {
            var layer = doc.Get<SelectionManager>().PrimaryLayer;
            var cmd = CommandBuffer.Begin(doc, "Two contours");
            foreach (var (lo, hi) in new[] { (0, 20), (5, 15) })
                cmd.AddStroke(out var line, layer).SetSamples(line, [new(lo,lo), new(hi,lo), new(hi,hi), new(lo,hi), new(lo,lo)], [1,1,1,1,1]);
            cmd.Commit();
            using var input = new TestToolViewport(doc, ToolId.BucketFill);
            var tool = InteractionManager.States.BucketFillTool;
            tool.PlaceAtBottom.Value = true;
            tool.IgnoreHoles.Value = false;
            var c = new ToolCursor { Position = new(2, 10), Pixel = new(2, 10) };
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, c);
            var preview = Assert.IsType<PolygonFillView>(Assert.Single(input.Canvas.Scene.At(layer, ScenePosition.Bottom)));
            static float Area(PolygonMesh mesh) => mesh.Indices.Chunk(3).Sum(t =>
            {
                var a = mesh.Vertices[t[1]] - mesh.Vertices[t[0]];
                var b = mesh.Vertices[t[2]] - mesh.Vertices[t[0]];
                return MathF.Abs(a.X * b.Y - a.Y * b.X) / 2;
            });
            Assert.Equal(300f, Area(preview.Mesh));
            tool.IgnoreHoles.Value = true; // No further cursor samples before inspecting the preview.
            Assert.Equal(400f, Area(preview.Mesh));
            Assert.Equal(2, layer.Node().Children.Count);
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, c);
            var fill = layer.Node().Children[0].Get<SampledPolyline>();
            Assert.Equal(400f, Area(PolygonMesh.FromRing(fill.Positions.Value.AsSpan())));
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(ToolId.PaintStroke)]
    [InlineData(ToolId.PaintFill)]
    public void FreehandCaptureIsTransientAndCommitsOneUndoableShape(ToolId toolId)
    {
        var doc = AppDocumentManager.Create("Paint");
        try
        {
            var selection = doc.Get<SelectionManager>();
            var brush = (toolId == ToolId.PaintStroke ? selection.WorkingStrokeBrush : selection.WorkingFillBrush).Value;
            var visible = brush.Get<CommonBrushSetting>().IsVisible;
            visible.Value = false;
            var layer = selection.PrimaryLayer;
            using var input = new TestToolViewport(doc, toolId);
            var a = new ToolCursor
            {
                Position = new(10, 10),
                Pixel = new(10, 10),
                Pressure = .7f,
                Timestamp = 1000,
            };
            var b = a with { Position = new(90, 10), Pixel = new(90, 10), Timestamp = 1040 };
            var c = b with { Position = new(50, 55), Pixel = new(50, 55), Timestamp = 1080 };
            void Draw()
            {
                InteractionManager.DispatchMouseButton(MouseButton.Left, true, a);
                InteractionManager.DispatchMotion([b, c]);
                Assert.Empty(layer.Node().Children);
            }
            Draw();
            InteractionManager.Cancel();
            Assert.False(visible.Value);
            Assert.Empty(layer.Node().Children);
            Draw();
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, c);
            var shape = Assert.Single(layer.Node().Children);
            var samples = shape.Get<SampledPolyline>();
            Assert.Equal(samples.Positions.Value.Length, samples.Pressures.Value.Length);
            if (toolId == ToolId.PaintFill)
                Assert.Equal(samples.Positions.Value[0], samples.Positions.Value[^1]);
            else
                Assert.Equal(
                    doc.Get<SelectionManager>().WorkingStrokeBrush.Value,
                    shape.Get<StrokeSetting>().Brush.Value
                );
            var history = doc.Get<CommandManager>();
            Assert.True(visible.Value);
            Assert.Equal(1, history.Count);
            history.Undo();
            Assert.False(visible.Value);
            Assert.Empty(layer.Node().Children);
            history.Redo();
            Assert.True(visible.Value);
            Assert.Equal(shape, Assert.Single(layer.Node().Children));
        }
        finally
        {
            AppDocumentManager.Close();
        }
    }
}
