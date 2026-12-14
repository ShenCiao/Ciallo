using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Ciallo.Command;
using Ciallo.Editor;
using Ciallo.GuiControl;
using Ciallo.Rendering;
using Ciallo.Tool;
using Ciallo.UserData;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class CanvasNavigationTests
{
    [AvaloniaFact]
    public void SpaceDragOwnsThePointerUntilButtonUpWithoutPaintingOrFinishingAnInterruptedZoom()
    {
        var doc = AppDocumentManager.Create("Pan");
        var selected = Global.AppPreference.ToolSelection.Selected;
        var previous = selected.Value;
        selected.Value = ToolButtonId.PaintStroke;
        var canvas = new DocumentCanvas(doc) { NavigationTransitionDuration = TimeSpan.FromSeconds(20) };
        var window = new Window { Width = 320, Height = 200, Content = canvas };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs(); canvas.Focus();
            var history = doc.Get<CommandManager>(); var edits = history.Count;
            var start = new CanvasCamera(new(10, 20), 2, .4f, MirrorX: true);
            canvas.SetCamera(start);
            var a = new Point(40, 50); var b = new Point(80, 74);
            window.MouseMove(a);
            window.MouseWheel(a, new(0, 1));
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.MouseDown(a, MouseButton.Left);
            Assert.False(InteractionManager.IsCapturing);
            var held = canvas.Camera;
            window.MouseMove(b, RawInputModifiers.LeftMouseButton);
            window.KeyRelease(Key.Space, RawInputModifiers.LeftMouseButton, PhysicalKey.Space, null);
            var end = new Point(90, 88);
            window.MouseUp(end, MouseButton.Left);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Dispatcher.UIThread.RunJobs();
            Assert.Equal(held.Zoom, canvas.Camera.Zoom);
            Assert.InRange(Vector2.Distance(held.Pan(new(50, 38)).Center, canvas.Camera.Center), 0, .001f);
            Assert.Equal(edits, history.Count);
            // The next ordinary press belongs to the brush again, at the displayed document position.
            window.MouseDown(b, MouseButton.Left);
            Assert.True(InteractionManager.IsCapturing);
            Assert.Equal(canvas.Camera.ToDocument(new(80, 74), canvas.ViewSize), InteractionManager.LatestCursor.Position);
            window.MouseUp(b, MouseButton.Left);
        }
        finally { window.Close(); canvas.Dispose(); AppDocumentManager.Close(); selected.Value = previous; }
    }

    [AvaloniaTheory]
    [InlineData(0, 1024f)]
    [InlineData(-10, 1.5f)]
    public void WheelStepsAccumulateAtTheVisibleAnchorAndNonpositiveDurationsApplyInline(int milliseconds, float initialZoom)
    {
        var doc = AppDocumentManager.Create("Zoom");
        var canvas = new DocumentCanvas(doc) { NavigationTransitionDuration = TimeSpan.FromMilliseconds(milliseconds) };
        var window = new Window { Width = 320, Height = 200, Content = canvas };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            var original = new CanvasCamera(new(12, -36), initialZoom, .6f, MirrorY: true);
            canvas.SetCamera(original);
            var point = new Point(45, 75); var anchor = new Vector2(45, 75);
            var documentPoint = original.ToDocument(anchor, canvas.ViewSize);
            var scale = 1 + Global.AppPreference.MouseWheelZoomFactor.Value;
            canvas.ViewChanged += () => Assert.InRange(Vector2.Distance(documentPoint, canvas.Camera.ToDocument(anchor, canvas.ViewSize)), 0, .001f);
            window.MouseWheel(point, new(0, 1)); window.MouseWheel(point, new(0, 1));
            window.MouseWheel(point, new(0, -1)); window.MouseWheel(point, new(0, 1), RawInputModifiers.Alt);
            Assert.Equal(original.Zoom * scale, canvas.Camera.Zoom, 5);
            Assert.Equal(original.Rotation + Global.AppPreference.MouseWheelRotateFactor.Value, canvas.Camera.Rotation, 5);
        }
        finally { window.Close(); canvas.Dispose(); AppDocumentManager.Close(); }
    }
}
