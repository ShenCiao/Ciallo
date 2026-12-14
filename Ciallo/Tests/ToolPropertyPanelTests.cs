using Avalonia;
using Ciallo.Editor;
using Ciallo.Rendering;
using Ciallo.UserData;
using Ciallo.Widget;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ciallo.Command;
using Ciallo.Data;
using Ciallo.GuiControl;
using Ciallo.Input;
using Ciallo.Localization;
using Ciallo.Tool;

namespace Ciallo.Tests;

[Collection("Frent worlds")]
public sealed class ToolPropertyPanelTests
{
    [AvaloniaFact]
    public void EditingLiquifyFalloffChangesTheNextBrushDabWithoutChangingEarlierDabs()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Stroke").AddShapeLayer(out var layer, doc).AddStroke(out var line, layer)
            .SetSamples(line, [new(1,0), new(15,0)], [2,2]).SelectLayers([layer]).Commit();
        using var input = new TestToolViewport(doc, ToolId.Liquify);
        using var panel = new ToolPropertyPanel(doc); var window = new Window { Content = panel };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            var tool = Assert.IsType<LiquifyTool>(InteractionManager.CurrentTool);
            var editor = Assert.Single(panel.GetVisualDescendants().OfType<MappingCurveEditor>());
            var defaultCurve = tool.Falloff;
            for (int i = 0; i <= 100; i++)
            {
                float t = i / 100f;
                Assert.InRange(MathF.Abs(defaultCurve.Sample(t) - (1 - t*t*(3 - 2*t))), 0, .01f);
            }
            tool.Mode.Value = LiquifyMode.Push; tool.Strength.Value = 1; tool.Radius.Value = 10;
            editor.SetCurrentValue(MappingCurveEditor.CurveProperty, [new System.Numerics.Vector2(0,0)]);
            ToolCursor At(float x) => new() { Position = new(x,0), Pressure = 1 };
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, At(0));
            InteractionManager.DispatchMotion([At(1)]);
            editor.SetCurrentValue(MappingCurveEditor.CurveProperty, [new System.Numerics.Vector2(0,.5f)]);
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, At(3));
            var p = line.Get<SampledPolyline>().Positions.Value;
            Assert.Equal(2, p[0].X); Assert.Equal(15, p[1].X);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void FillFieldsExistOnlyForTheSelectedBrushAndKeepUndoOnTheOriginal()
    {
        var doc = AppDocumentManager.Create("Fill brush fields");
        try
        {
            var history = doc.Get<CommandManager>();
            var working = doc.Get<SelectionManager>().WorkingFillBrush;
            var first = working.Value;
            CommandBuffer.Begin(doc, "Add brush").AddFillBrush(out var second, "Other fill").Commit();
            var firstFlags = first.Get<FillBrushSetting>().ActiveBrushFlags;
            var secondFlags = second.Get<FillBrushSetting>().ActiveBrushFlags;
            var original = firstFlags.Value;
            var other = secondFlags.Value;
            using var input = new TestToolViewport(doc, ToolId.PaintFill);
            using var panel = new ToolPropertyPanel(doc);
            var window = new Window { Content = panel };
            try
            {
                window.Show();
                CheckBox[] Gates()
                {
                    Dispatcher.UIThread.RunJobs();
                    return panel.GetVisualDescendants().OfType<CheckBox>().Where(c => c.Name == "UseFillRgb" && c.IsEffectivelyVisible).ToArray();
                }
                working.Value = default;
                Assert.Empty(Gates());
                working.Value = first;
                var gate = Assert.Single(Gates());
                var row = gate.GetVisualAncestors().OfType<PropertyRow>().First();
                Assert.Equal(doc, ((ColorPickerButton)row.Content!).PaletteDocument);
                gate.SetCurrentValue(CheckBox.IsCheckedProperty, !gate.IsChecked);
                Assert.Equal(original ^ FillBrushFlags.UseShapeRgb, firstFlags.Value);
                working.Value = second;
                Assert.Equal(!other.HasFlag(FillBrushFlags.UseShapeRgb), Assert.Single(Gates()).IsChecked);
                history.Undo();
                Assert.Equal(original, firstFlags.Value);
                Assert.Equal(other, secondFlags.Value);
                Global.AppPreference.Tools.SelectedTool.Value = ToolId.PaintStroke;
                Assert.Empty(Gates());
            }
            finally { window.Close(); }
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void RadiusHistoryFollowsTheEditedFieldAcrossBrushSwitches()
    {
        var doc = AppDocumentManager.Create("Brush radius");
        try
        {
            var history = doc.Get<CommandManager>();
            var working = doc.Get<SelectionManager>().WorkingStrokeBrush;
            var regular = working.Value;
            var documentRadius = doc.Get<BrushManager>().CurrentStrokeRadius;
            float initial = documentRadius.Value;
            CommandBuffer.Begin(doc, "New brush").AddStrokeBrush(out var other, "Independent").Commit();
            var local = other.Get<StrokeBrushSetting>().IndependentRadius;
            local.Value = 18;
            int baseline = history.Count;
            using var input = new TestToolViewport(doc, ToolId.PaintStroke);
            using var panel = new ToolPropertyPanel(doc);
            var window = new Window { Content = panel };
            try
            {
                window.Show();
                NumberSlider Radius()
                {
                    Dispatcher.UIThread.RunJobs();
                    return panel.GetVisualDescendants().OfType<DocumentBrushEditor>().Single(editor => editor.IsEffectivelyVisible).GetVisualDescendants()
                        .OfType<NumberSlider>().Single(s => s.IsEffectivelyVisible);
                }
                void DragRadiusToMiddle() => Radius().GetVisualDescendants().OfType<Slider>().Single().Value = .5;
                working.Value = regular;
                Assert.Equal(initial, Radius().Value);
                DragRadiusToMiddle();
                Assert.Equal(1.6f, documentRadius.Value);
                Radius().SetCurrentValue(NumberSlider.ValueProperty, 14d);
                working.Value = other;
                Assert.Equal(18, Radius().Value);
                DragRadiusToMiddle();
                Assert.Equal(1.6f, local.Value);
                Radius().SetCurrentValue(NumberSlider.ValueProperty, 24d);
                Assert.Equal(24f, local.Value);
                Assert.Equal(14f, documentRadius.Value);
                working.Value = regular;
                Assert.Equal(baseline + 2, history.Count);
                history.Undo();
                Assert.Equal(18f, local.Value);
                Assert.Equal(14, Radius().Value);
                history.Undo();
                Assert.Equal(initial, Radius().Value);
                history.Redo(); history.Redo();
                working.Value = other;
                Assert.Equal(24, Radius().Value);
                CommandBuffer.Begin(doc, "Use document radius").Set(local, (float?)null).Commit();
                Assert.Equal(14, Radius().Value);
                Assert.Null(local.Value);
                history.Undo();
                Assert.Equal(24, Radius().Value);
            }
            finally { window.Close(); }
        }
        finally { AppDocumentManager.Close(); }
    }

    [AvaloniaFact]
    public void TemporaryToolKeepsTheSavedChoiceAndExitsDirectlyToTheRequestedMode()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc).SelectLayers([layer]).Commit();
        using var input = new TestToolViewport(doc, ToolId.PaintStroke);
        using var tools = new ToolPanel();
        using var panel = new ToolPropertyPanel(doc);
        var window = new Window { Content = new StackPanel { Children = { tools, panel } } };
        var map = Global.AppPreference.InputMap; var saved = map.Snapshot();
        var changes = new List<InteractionScope?>();
        void Record() => changes.Add(InteractionManager.CurrentTool);
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            ToolRouter.Select(TemporaryTools.ResizeDocument);
            Assert.True(tools.TemporaryButton.IsVisible);
            Assert.DoesNotContain("selected", tools.PaintStrokeButton.Classes);
            Assert.Equal(Localizer.Current["Resize document"], panel.ToolTitle.Text);
            Assert.Equal(ToolId.PaintStroke, Global.AppPreference.Tools.SelectedTool.Value);
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, new() { Position = doc.Get<DocumentSetting>().ArtboardBounds.Value.Center });
            Assert.True(InteractionManager.IsCapturing);
            tools.LiquifyButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(tools.TemporaryButton.IsVisible);
            Assert.DoesNotContain("selected", tools.LiquifyButton.Classes);
            InteractionManager.Cancel();

            map.Bind(AppHotkeys.Tools.Trim, [new(Key.F8)]);
            Assert.Contains("F8", (string)ToolTip.GetTip(tools.TopologyRepairButton)!);
            InteractionManager.StateChanged += Record;
            ToolShortcuts.Handle(new() { Key = Key.F8, RoutedEvent = InputElement.KeyDownEvent });
            ToolShortcuts.Handle(new() { Key = Key.F8, RoutedEvent = InputElement.KeyUpEvent });
            Assert.IsType<TrimTool>(Assert.Single(changes));
            Assert.Equal(Localizer.Current["TopologyRepair"], panel.ToolTitle.Text);
            Assert.True(panel.Selector.IsVisible);
            Assert.False(tools.TemporaryButton.IsVisible);
            Assert.Contains("selected", tools.TopologyRepairButton.Classes);

            ToolRouter.Select(TemporaryTools.ResizeDocument);
            Assert.False(panel.Selector.IsVisible);
            tools.LiquifyButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.IsType<LiquifyTool>(InteractionManager.CurrentTool);
            Assert.False(panel.Selector.IsVisible);
        }
        finally
        {
            InteractionManager.StateChanged -= Record;
            map.Restore(saved); window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RepairSelectorSurvivesMissingLayersAndCancelsTheOutgoingSubstate()
    {
        using var world = DataWorld.CreateEmpty(); var doc = world.Document;
        using var history = new CommandManager(doc); doc.Add(history);
        CommandBuffer.Begin(doc, "Setup").AddShapeLayer(out var layer, doc).AddStroke(out var line, layer)
            .SetSamples(line,[new(-10,0),new(10,0)],[1,1]).Commit();
        var layers = doc.Get<SelectionManager>().SelectedLayers;
        layers.Value = [];
        using var input = new TestToolViewport(doc, ToolId.TopologyRepair);
        using var panel = new ToolPropertyPanel(doc);
        var window = new Window { Content = panel };
        try
        {
            window.Show(); Dispatcher.UIThread.RunJobs();
            var selector = panel.GetVisualDescendants().OfType<ComboBox>().Single(box => box.IsEffectivelyVisible);
            bool Shows(string key) => panel.GetVisualDescendants().OfType<TextBlock>()
                .Any(text => text.IsEffectivelyVisible && text.Text == Localizer.Current[key]);
            void Choose(RepairChoice choice) => selector.SelectedItem = selector.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Tag, choice));
            Choose(RepairChoice.Trim);
            Assert.Equal(RepairChoice.Trim, Global.AppPreference.Tools.RepairMethod.Value);
            Assert.Null(InteractionManager.CurrentTool);
            layers.Value = [layer]; await LayerStrokeTopologyTests.Settled(layer); Dispatcher.UIThread.RunJobs();
            Assert.True(Shows("TrimDrag"));
            InteractionManager.DispatchMouseButton(MouseButton.Left, true, new());
            Dispatcher.UIThread.RunJobs();
            Assert.True(InteractionManager.IsCapturing);
            Assert.True(Shows("TrimRelease"));
            Choose(RepairChoice.GapRepair); Dispatcher.UIThread.RunJobs();
            Assert.Empty(input.Canvas.Scene.ForegroundViews);
            Assert.False(input.Canvas.Scene.HasLayerEdits);
            Assert.False(InteractionManager.IsCapturing);
            Assert.IsType<GapBridgeTool>(InteractionManager.CurrentTool);
            InteractionManager.DispatchMouseButton(MouseButton.Left, false, new());
            Assert.Equal(1, history.Count);
        }
        finally { window.Close(); }
    }
}
