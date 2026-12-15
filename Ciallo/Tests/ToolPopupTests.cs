using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Tool;
using Ciallo.UserData;
using R3;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class ToolPopupTests
{
    [AvaloniaFact]
    public void StrokePickerWorksWithoutThePropertyDockAndChangesOnlyTheNextStroke()
    {
        var doc = AppDocumentManager.Create("Brush picker");
        var selected = Global.AppPreference.Tools.SelectedTool;
        var previous = selected.Value;
        selected.Value = ToolId.PaintStroke;
        var window = new Window { Width = 720, Height = 480 };
        try
        {
            var selection = doc.Get<SelectionManager>();
            var working = selection.WorkingStrokeBrush;
            var original = working.Value;
            CommandBuffer.Begin(doc, "New brush").AddStrokeBrush(out var other, "Other").Commit();
            var history = doc.Get<CommandManager>();
            int edits = history.Count;
            using var workspace = new WorkspacePanels();
            workspace.ShowDocument(doc);
            window.Content = workspace.Page;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var point = new Point(80, 70);
            BrushGridList Open()
            {
                window.MouseDown(point, MouseButton.Right);
                Dispatcher.UIThread.RunJobs();
                var opened = Assert.Single(window.OpenedPopups);
                window.MouseUp(point, MouseButton.Right);
                Dispatcher.UIThread.RunJobs();
                Assert.Same(opened, Assert.Single(window.OpenedPopups));
                return Assert.Single(opened.Child!.GetVisualDescendants().OfType<BrushGridList>());
            }

            var list = Open();
            Assert.Equal(original, ((BrushChoice)list.SelectedItem!).Brush);
            var popup = TopLevel.GetTopLevel(list)!;
            popup.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Assert.Equal(other, ((BrushChoice)list.SelectedItem!).Brush);
            popup.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OpenedPopups);
            Assert.Equal(original, working.Value);

            list = Open();
            Assert.Equal(original, ((BrushChoice)list.SelectedItem!).Brush);
            popup = TopLevel.GetTopLevel(list)!;
            var tile = list.GetVisualDescendants().OfType<ListBoxItem>().Single(i => ((BrushChoice)i.DataContext!).Brush == other);
            var at = tile.TranslatePoint(new Rect(tile.Bounds.Size).Center, popup)!.Value;
            popup.MouseDown(at, MouseButton.Left);
            popup.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(window.OpenedPopups);
            Assert.Equal(other, working.Value);
            Assert.Equal(edits, history.Count);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(new Point(150, 100), MouseButton.Left);
            var stroke = Assert.Single(selection.PrimaryLayer.Node().Children);
            Assert.Equal(other, stroke.Get<StrokeSetting>().Brush.Value);
            history.Undo();
            Assert.Empty(selection.PrimaryLayer.Node().Children);
            Assert.Equal(other, working.Value);
            // Refreshing Hover keeps the picker, but changing layers reactivates the very same tool instance.
            Open();
            InteractionManager.ParametersChanged();
            Assert.Single(window.OpenedPopups);
            CommandBuffer.Begin(doc, "Switch layers").AddShapeLayer(out var layer, doc).SelectLayers([layer]).Commit();
            Assert.Empty(window.OpenedPopups);
        }
        finally { window.Close(); AppDocumentManager.Close(); selected.Value = previous; }
    }

    [AvaloniaFact]
    public void RightPressDuringDrawingDoesNotOpenThePickerWhenReturningToHover()
    {
        var doc = AppDocumentManager.Create("Brush picker during drawing");
        try
        {
            using var input = new TestToolViewport(doc, ToolId.PaintStroke);
            var requests = new List<ToolPopupRequest>();
            using var subscription = InteractionManager.PopupRequested.Subscribe(requests.Add);
            var cursor = new ToolCursor { Pixel = new(10, 10), Position = new(10, 10), PointerId = 1 };
            void Button(MouseButton button, bool pressed) => InteractionManager.DispatchMouseButton(button, pressed, cursor);
            Button(MouseButton.Left, true);
            Assert.True(InteractionManager.IsCapturing);
            Button(MouseButton.Right, true);
            Button(MouseButton.Left, false);
            Button(MouseButton.Right, false);
            Assert.Empty(requests);

            Button(MouseButton.Right, true);
            Assert.IsType<StrokeBrushPopup>(Assert.Single(requests).Content);
            Button(MouseButton.Right, false);
            Assert.Single(requests);
        }
        finally { AppDocumentManager.Close(); }
    }
}
