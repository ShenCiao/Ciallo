using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Tool;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class TimelineGestureTests
{
    [AvaloniaFact]
    public void ZoomedCelFitsShortTrackAndRenamesBesideItsButton()
    {
        var doc = AppDocumentManager.Create("Cel name layout");
        using var panels = new DocumentPanels(doc);
        var timeline = panels.Timeline;
        var window = new Window { Width = 900, Height = 350, Content = timeline };
        try
        {
            timeline.OffsetFrame = -1;
            timeline.Scale = 96;
            timeline.ViewChanged();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var lane = panels.Tracks.GetVisualDescendants().OfType<TimelineLane>().First();
            lane.Height = 18;
            window.UpdateLayout();
            var button = lane.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("cel"));
            Assert.Equal(button.Bounds.Height, button.Bounds.Width, 1);
            var left = button.Bounds.Right + 2;
            var point = lane.TranslatePoint(new Point(left + 1, 5), window)!.Value;
            for (int i = 0; i < 2; ++i)
            {
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
            window.UpdateLayout();
            var editor = lane.GetVisualDescendants().OfType<TextBox>().Single();
            var text = editor.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
            var origin = text.TranslatePoint(default, lane)!.Value;
            Assert.Equal(left, origin.X, 1);
            Assert.Equal(1, origin.Y, 1);
            Assert.Equal(18, lane.Bounds.Height);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Empty(lane.GetVisualDescendants().OfType<TextBox>());
        }
        finally { window.Close(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void RulerAndTrackStayAlignedAndReachableInAShortDock()
    {
        var doc = AppDocumentManager.Create("Layout");
        var panels = new DocumentPanels(doc);
        var timeline = panels.Timeline;
        var window = new Window { Width = 900, Height = 350, Content = timeline };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var splitter = timeline.GetVisualDescendants().OfType<GridSplitter>().Single();
            double initial = timeline.HeaderWidth;
            Assert.True(splitter.Bounds.Width > 0);
            var grip = splitter.TranslatePoint(new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2), window)!.Value;
            window.MouseDown(grip, MouseButton.Left);
            window.MouseMove(grip + new Vector(45, 0), RawInputModifiers.LeftMouseButton);
            window.MouseUp(grip + new Vector(45, 0), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(timeline.HeaderWidth > initial);
            foreach (var size in new[] { new Size(900, 350), new Size(340, 100), new Size(650, 250) })
            {
                window.Width = size.Width;
                window.Height = size.Height;
                Dispatcher.UIThread.RunJobs();
                var lane = panels.Tracks.GetVisualDescendants().OfType<TimelineLane>().First();
                Assert.Equal(timeline.RulerHost.TranslatePoint(default, window)!.Value.X,
                    lane.TranslatePoint(default, window)!.Value.X, 1);
                Assert.True(timeline.Tracks.Bounds.Height >= lane.Bounds.Height && lane.Bounds.Height > 0);
                timeline.ScrollHost.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                Assert.True(timeline.ScrollHost.TranslatePoint(new Point(0, timeline.ScrollHost.Bounds.Height),
                    window)!.Value.Y <= window.ClientSize.Height + 1);
            }
        }
        finally { window.Close(); panels.Dispose(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void ScrollThumbPansAndItsEndsZoomAboutTheOppositeEdge()
    {
        var doc = AppDocumentManager.Create("Timeline scroll");
        var panels = new DocumentPanels(doc);
        var timeline = panels.Timeline;
        var window = new Window { Width = 900, Height = 350, Content = timeline };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var bar = Assert.IsType<TimelineScroll>(timeline.ScrollHost.Child);
            void Drag(double fraction, double dx)
            {
                var thumb = bar.ThumbBounds;
                var from = bar.TranslatePoint(new Point(thumb.X + thumb.Width * fraction, thumb.Center.Y), window)!.Value;
                var to = from + new Vector(dx, 0);
                window.MouseMove(from);
                window.MouseDown(from, MouseButton.Left);
                window.MouseMove(to, RawInputModifiers.LeftMouseButton);
                window.MouseUp(to, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }
            double RightFrame() => timeline.OffsetFrame + timeline.ScrollHost.Bounds.Width / timeline.Scale;
            var (scale, offset) = (timeline.Scale, timeline.OffsetFrame);
            // A single captured drag can cross the playback range in either direction, even outside the widget.
            Drag(.5, 2 * bar.Bounds.Width);
            Assert.True(timeline.OffsetFrame > timeline.End + bar.Bounds.Width / scale);
            Drag(.5, -2 * bar.Bounds.Width);
            Assert.True(timeline.OffsetFrame < offset - bar.Bounds.Width / scale);
            Assert.Equal(scale, timeline.Scale);
            offset = timeline.OffsetFrame;
            Drag(.97, 14);
            Assert.True(timeline.Scale < scale);
            Assert.Equal(offset, timeline.OffsetFrame, 6);
            var right = RightFrame();
            Drag(.03, 12);
            Assert.True(timeline.OffsetFrame > offset);
            Assert.Equal(right, RightFrame(), 6);
        }
        finally { window.Close(); panels.Dispose(); AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void RateEditsUndoTogetherWhilePlaybackTogglesPreserveRedo()
    {
        var doc = AppDocumentManager.Create("Timeline settings");
        var window = new Window();
        var panels = new DocumentPanels(doc);
        try
        {
            window.Content = panels.Timeline;
            window.Show();
            var timeline = panels.Timeline;
            var settings = panels.Actions.Timeline;
            var history = panels.Actions.History;
            settings.FrameRate.Value = 23.976f;
            Assert.Equal(23.976m.ToString(timeline.Rate.NumberFormat), timeline.Rate.Text);
            // Clearing a standalone numeric editor is an unfinished input, not a request to write zero.
            timeline.Rate.SetCurrentValue(NumericUpDown.ValueProperty, null);
            Assert.Equal(23.976f, settings.FrameRate.Value);
            Assert.Equal(0, history.Count);
            timeline.Rate.SetCurrentValue(NumericUpDown.ValueProperty, 12m);
            timeline.Rate.SetCurrentValue(NumericUpDown.ValueProperty, 12.1m);
            Assert.Equal(12.1f, settings.FrameRate.Value);
            Assert.Equal(1, history.Count);
            history.Undo();
            Assert.Equal(23.976f, settings.FrameRate.Value);
            Assert.Equal(23.976m.ToString(timeline.Rate.NumberFormat), timeline.Rate.Text);

            timeline.Loop.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            timeline.Onion.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Assert.True(settings.LoopPlaybackEnabled.Value);
            Assert.True(settings.OnionSkinEnabled.Value);
            Assert.True(history.HasRedo);
            history.Redo();
            Assert.Equal(12.1m.ToString(timeline.Rate.NumberFormat), timeline.Rate.Text);
            Assert.True(timeline.Loop.IsChecked);
            Assert.True(timeline.Onion.IsChecked);
        }
        finally
        {
            window.Close();
            panels.Dispose();
            AppDocumentManager.Close();
        }
    }

    [AvaloniaFact]
    public void RulerScrubsBetweenFramesOutsideItsBoundsAndSnapsOnReleaseOrCancel()
    {
        var document = AppDocumentManager.Create("Scrubbing");
        var window = new Window { Width = 900, Height = 350 };
        var panels = new DocumentPanels(document);
        try
        {
            var timeline = panels.Timeline;
            panels.Actions.Timeline.PlaybackEnd.Value = 10;
            panels.Actions.Selection.CurrentFrame.Value = 0;
            window.Content = timeline;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var ruler = timeline.GetVisualDescendants().OfType<TimelineRuler>().Single();
            var head = timeline.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Playhead");
            Point OnRuler(double x, double y = 15) => ruler.TranslatePoint(new Point(x, y), window)!.Value;
            double HeadLeft() => head.TranslatePoint(default, ruler)!.Value.X;

            var start = OnRuler(timeline.X(0) + 16);
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            var x = timeline.X(2) + 5.125;
            window.MouseMove(OnRuler(x, 52), RawInputModifiers.LeftMouseButton);
            Assert.Equal(2, timeline.Display.Frame);
            Assert.Equal(2, panels.Actions.Frame);
            Assert.Equal(x - timeline.Scale / 2, HeadLeft(), 4);
            // Pen input can move within the same physical pixel and the same animation frame.
            var nextX = x + 0.25 / window.RenderScaling;
            var outside = OnRuler(nextX, 52);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            Assert.Equal(2, timeline.Display.Frame);
            Assert.Equal(2, panels.Actions.Frame);
            Assert.Equal(nextX - timeline.Scale / 2, HeadLeft(), 4);
            window.MouseUp(outside, MouseButton.Left);
            Assert.Equal(timeline.X(2), HeadLeft(), 4);
            Assert.Equal(2, panels.Actions.Frame);
            panels.Actions.History.Undo();
            Assert.Equal(0, panels.Actions.Frame);

            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(OnRuler(timeline.X(5) + 22), RawInputModifiers.LeftMouseButton);
            Assert.Equal(5, timeline.Display.Frame);
            Assert.Equal(5, panels.Actions.Frame);
            Assert.NotEqual(timeline.X(0), HeadLeft());
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal(timeline.X(0), HeadLeft(), 4);
            window.MouseUp(start, MouseButton.Left);
            panels.Actions.History.Redo();
            Assert.Equal(2, panels.Actions.Frame);
        }
        finally
        {
            window.Close();
            panels.Dispose();
            AppDocumentManager.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimelinePreviewKeepsTheSelectionUntilTheDestinationFrameIsConfirmed(bool playback)
    {
        var doc = AppDocumentManager.Create("Tool properties during timeline preview");
        try
        {
            using var panels = new DocumentPanels(doc);
            var timeline = panels.Timeline;
            var a = panels.Actions;
            var ink = a.Selection.PrimaryLayer;
            a.NewCel(a.ActiveTrack, 4);
            var finalInk = a.Selection.PrimaryLayer;
            a.Navigate(0);
            a.Begin("Layer only on the first cel").AddShapeLayer(out var local, ink.ParentLayer())
                .Set(local.Get<CommonLayerSetting>().Name, "First cel only").Commit();
            a.Select(local, true);
            a.Begin("Stroke").AddStroke(out var line, ink).SetSamples(line, [new(10, 10)], [5]).Commit();
            using var input = new TestToolViewport(doc, ToolButtonId.Select);
            var tool = Assert.IsType<PolylineSelectTool>(InteractionManager.CurrentTool);
            tool.Shapes = [line];
            using var panel = new ToolPropertyPanel(doc);
            var window = new Window { Content = new StackPanel { Children = { timeline, panel } }, Width = 1000, Height = 700 };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var ruler = timeline.GetVisualDescendants().OfType<TimelineRuler>().Single();
                Point At(int frame) => ruler.TranslatePoint(new Point(timeline.X(frame) + 10, 15), window)!.Value;
                var localRow = a.ActiveTrack.Get<LayerPresentation>().Archetypes[local.LayerName()];
                var localBlock = Assert.Single(localRow.Children.OfType<LayerBlock>());
                var localIcon = (Ciallo.Widget.AppIcon)localBlock.Working.Content!;
                Assert.Equal("check", localIcon.Glyph);
                var play = timeline.FindControl<Button>("Play")!;
                void TogglePlayback() => play.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                if (playback) TogglePlayback();
                else
                {
                    // Passing over a different cel must not permanently prune the original selection.
                    window.MouseDown(At(0), MouseButton.Left);
                    window.MouseMove(At(5), RawInputModifiers.LeftMouseButton);
                    TogglePlayback(); // A second input cannot take over the active scrub.
                    Assert.False(timeline.Playing);
                    window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    window.MouseUp(At(5), MouseButton.Left);
                    Assert.Equal(ink, a.Selection.PrimaryLayer);
                    Assert.Equal([line], tool.Shapes.ToArray());
                    window.MouseDown(At(0), MouseButton.Left);
                }
                foreach (var frame in new[] { 4, 1, 5 })
                {
                    if (playback) a.Selection.CurrentFrame.Value = frame;
                    else window.MouseMove(At(frame), RawInputModifiers.LeftMouseButton);
                    Assert.Equal(frame, a.Frame);
                    panels.Tracks.UpdateRows();
                    Assert.Equal("check", localIcon.Glyph);
                    Assert.Contains("selected", localBlock.Classes);
                    Assert.False(panel.IsEnabled);
                    Assert.Equal([line], tool.Shapes.ToArray());
                    Assert.Null(InteractionManager.CurrentTool);
                }
                if (playback) TogglePlayback();
                else window.MouseUp(At(5), MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(finalInk, a.Selection.PrimaryLayer);
                Assert.Null(localIcon.Glyph);
                Assert.DoesNotContain("selected", localBlock.Classes);
                Assert.True(panel.IsEnabled);
                Assert.Empty(tool.Shapes);
                Assert.Same(tool, InteractionManager.CurrentTool);
            }
            finally { window.Close(); }
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void LosingCaptureWhileDraggingStartDiscardsPreviewAndPreservesRedo()
    {
        var doc = AppDocumentManager.Create("Cancel playback range");
        var window = new Window { Width = 900, Height = 350 };
        var panels = new DocumentPanels(doc);
        try
        {
            var actions = panels.Actions;
            var timeline = panels.Timeline;
            actions.Begin("Go to frame 7").Set(actions.Selection.CurrentFrame, 7).Commit();
            actions.History.Undo();
            var initial = timeline.Display;
            window.Content = timeline;
            window.Show();
            var ruler = timeline.GetVisualDescendants().OfType<TimelineRuler>().Single();
            IPointer pointer = null!;
            ruler.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, handledEventsToo: true);
            Point OnRuler(double x) => ruler.TranslatePoint(new Point(x, 5), window)!.Value;
            window.MouseDown(OnRuler(timeline.X(initial.Start) - 1), MouseButton.Left);
            var destination = OnRuler(timeline.X(4) + 1);
            window.MouseMove(destination, RawInputModifiers.LeftMouseButton);
            Assert.Equal((4, 4), (timeline.Display.Start, timeline.Display.Frame));
            Assert.Equal((initial.Start, initial.Frame), (actions.Timeline.PlaybackStart.Value, actions.Frame));

            pointer.Capture(window);
            Assert.Equal(initial, timeline.Display);
            window.MouseUp(destination, MouseButton.Left);
            actions.History.Redo();
            Assert.Equal(7, actions.Frame);
        }
        finally
        {
            window.Close();
            panels.Dispose();
            AppDocumentManager.Close();
        }
    }

    [AvaloniaFact]
    public void DraggingThePlaybackEndPreviewsThenUndoesRangeFrameAndLayerTogether()
    {
        var document = AppDocumentManager.Create("Playback range");
        var window = new Window { Width = 900, Height = 350 };
        var panels = new DocumentPanels(document);
        try
        {
            var actions = panels.Actions;
            var track = actions.ActiveTrack;
            var oldInk = actions.Selection.PrimaryLayer;
            actions.NewCel(track, 5);
            var newInk = actions.Selection.PrimaryLayer;
            actions.Begin("Playback range").Set(actions.Timeline.PlaybackEnd, 10).Commit();
            window.Content = panels.Timeline;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var ruler = window.GetVisualDescendants().OfType<TimelineRuler>().Single();
            Point PointAt(int frame) =>
                ruler.TranslatePoint(new Point(panels.Timeline.X(frame) + 2, 5), window)!.Value;
            int cursor = actions.History.Cursor;
            window.MouseDown(PointAt(10), MouseButton.Left);
            window.MouseMove(PointAt(4), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((4, 3), (panels.Timeline.Display.End, panels.Timeline.Display.Frame));
            Assert.Equal((10, 5), (actions.Timeline.PlaybackEnd.Value, actions.Frame));
            Assert.Equal(cursor, actions.History.Cursor);
            Assert.Equal(newInk, actions.Selection.PrimaryLayer);
            window.MouseUp(PointAt(4), MouseButton.Left);
            Assert.Equal((4, 3), (actions.Timeline.PlaybackEnd.Value, actions.Frame));
            Assert.Equal(oldInk, actions.Selection.PrimaryLayer);
            Assert.Equal(cursor + 1, actions.History.Cursor);
            actions.History.Undo();
            Assert.Equal(10, actions.Timeline.PlaybackEnd.Value);
            Assert.Equal(5, actions.Frame);
            Assert.Equal(newInk, actions.Selection.PrimaryLayer);
            actions.History.Redo();
            Assert.Equal((4, 3, oldInk), (actions.Timeline.PlaybackEnd.Value, actions.Frame, actions.Selection.PrimaryLayer));
        }
        finally
        {
            window.Close();
            panels.Dispose();
            AppDocumentManager.Close();
        }
    }
}
