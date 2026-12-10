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
public sealed class ResizeDocumentTests
{
    [AvaloniaFact]
    public void DragChangesOnlyTheInputPaperAndCommitsOneUndoableBoundsEdit()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        var saved = doc.Get<DocumentSetting>().ArtboardBounds;
        var initial = saved.Value = new(new(20, 40), new(420, 240));
        using var input = new TestToolViewport(doc, ToolButtonId.PaintStroke);
        using var other = new DocumentCanvas(doc);
        var selected = Global.AppPreference.ToolSelection;
        var stroke = selected.ActiveButton;
        selected.Select(ToolButton.ResizeDocument);
        var tool = Assert.IsType<ResizeDocumentTool>(InteractionManager.CurrentTool);
        tool.LockRatio.Value = false;
        var commands = doc.Get<DocumentView>().Version;
        ToolCursor At(Vector2 p, KeyModifiers mods = default) => new() { Position = p, Modifiers = mods };
        void Press(Vector2 p) => InteractionManager.DispatchMouseButton(MouseButton.Left, true, At(p));
        var corner = initial.Max;
        Press(corner);
        var next = corner + new Vector2(75, 30);
        InteractionManager.DispatchMotion([At(next)]);
        var resized = new Bounds2D(initial.Min, next);
        Assert.Equal(resized, input.Canvas.BackgroundView.Bounds);
        Assert.Equal(initial, other.BackgroundView.Bounds);
        Assert.Equal(initial, saved.Value);
        Assert.Equal(resized.Size, tool.Size);
        Assert.Same(commands, input.Canvas.Scene.Read().Content);
        selected.Select(stroke);
        Assert.True(InteractionManager.IsCapturing);
        InteractionManager.DispatchMouseButton(MouseButton.Left, false, At(next));
        Assert.Equal(resized, saved.Value);
        Assert.Equal(resized, other.BackgroundView.Bounds);
        Assert.Same(commands, other.Scene.Read().Content);
        history.Undo(); Assert.Equal(initial, saved.Value); Assert.False(history.HasUndo);
        history.Redo(); Assert.Equal(resized, saved.Value);
        Press(resized.Center);
        InteractionManager.DispatchMotion([At(resized.Center + new Vector2(500, -300))]);
        Assert.Equal(resized.Min + new Vector2(500, -300), input.Canvas.BackgroundView.Bounds.Min);
        InteractionManager.Cancel();
        Assert.Equal(resized, input.Canvas.BackgroundView.Bounds);
        Press(resized.Max);
        InteractionManager.DispatchMotion([At(resized.Max + new Vector2(30, 0), KeyModifiers.Alt | KeyModifiers.Shift)]);
        Assert.Equal(resized.Center, input.Canvas.BackgroundView.Bounds.Center);
        Assert.InRange(MathF.Abs(resized.Size.X / resized.Size.Y - tool.Size.X / tool.Size.Y), 0, .01f);
        InteractionManager.Cancel();
        tool.Anchor.Value = 8; tool.LockRatio.Value = true;
        tool.Size = new(resized.Size.X * 2, resized.Size.Y);
        Assert.Equal(resized.Max, saved.Value.Max);
        Assert.Equal(2 * resized.Size, saved.Value.Size);
        selected.Select(stroke);
        Assert.Null(selected.Temporary.Value); // Even with no layer to accept the ordinary tool.
        Assert.Null(InteractionManager.CurrentTool);
    }
}
