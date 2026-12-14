using Avalonia.Controls;
using Avalonia.Data;
using Ciallo.Widget;
using Ciallo.Command;
using R3;
using Avalonia.Headless.XUnit;
using Avalonia;
using Ciallo.GuiBinding;
using Ciallo.GuiControl;
using Ciallo.Data;

namespace Ciallo.Tests;

public class UndoBindingTests
{
    [AvaloniaFact]
    public void BrushEditorRestoresTheCurveAndNullableRadiusWithoutChangingOtherBrushSettings()
    {
        using var brush = new StrokeBrushSetting();
        using var history = new CommandManager();
        brush.ActiveBrushFlags.Value |= BrushFlags.Pressure2Radius;
        var fields = new StrokeBrushFields();
        fields.Bind(brush, default, history);
        var curve = fields.FindControl<MappingCurveEditor>("RadiusCurve")!;
        var original = brush.Pressure2RadiusCurve.Value;
        var next = original.SetItem(0, new(0, .5f));
        var radius = fields.FindControl<NumberSlider>("IndependentRadiusInput")!;
        var gate = fields.FindControl<CheckBox>("OwnRadius")!;
        Assert.Equal(0, history.Count);
        Assert.False(gate.IsChecked);
        Assert.Null(brush.IndependentRadius.Value);
        curve.SetCurrentValue(MappingCurveEditor.CurveProperty, next);
        Assert.Equal(next, brush.Pressure2RadiusCurve.Value);
        gate.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        Assert.Equal(BrushManager.DefaultStrokeRadius, brush.IndependentRadius.Value);
        radius.SetCurrentValue(NumberSlider.ValueProperty, 12d);
        gate.SetCurrentValue(CheckBox.IsCheckedProperty, false);
        Assert.Null(brush.IndependentRadius.Value);
        radius.SetCurrentValue(NumberSlider.ValueProperty, 24d); // A late edit cannot re-enable the override.
        Assert.Null(brush.IndependentRadius.Value);
        history.Undo();
        Assert.True(gate.IsChecked);
        Assert.Equal(12d, radius.Value);
        history.Redo();
        Assert.False(gate.IsChecked);
        gate.SetCurrentValue(CheckBox.IsCheckedProperty, true);
        Assert.Equal(BrushManager.DefaultStrokeRadius, brush.IndependentRadius.Value);
        Assert.Equal(next, curve.Curve);
    }

    [AvaloniaFact]
    public void OpeningBrushWithIndependentRadiusDoesNotEditIt()
    {
        using var brush = new StrokeBrushSetting();
        using var history = new CommandManager();
        brush.IndependentRadius.Value = 1.06f;
        var fields = new StrokeBrushFields();
        fields.Bind(brush, default, history);
        var gate = fields.FindControl<CheckBox>("OwnRadius")!;
        Assert.True(gate.IsChecked);
        Assert.Equal(1.06f, brush.IndependentRadius.Value);
        Assert.Equal(0, history.Count);

        gate.SetCurrentValue(CheckBox.IsCheckedProperty, false);
        Assert.Null(brush.IndependentRadius.Value);
        history.Undo();
        Assert.True(gate.IsChecked);
        Assert.Equal(1.06f, brush.IndependentRadius.Value);
    }

    [AvaloniaFact]
    public void ReusedEditorKeepsUndoWithOriginalFieldAndHistory()
    {
        using var first = new StrokeBrushSetting();
        using var second = new StrokeBrushSetting();
        using var historyA = new CommandManager();
        using var historyB = new CommandManager();
        var fields = new StrokeBrushFields { DataContext = first };
        var editor = fields.DashLengthInput;
        EditScope.SetHistory(fields, historyA);
        first.DashLength.Value = 5;
        Assert.Equal(5d, editor.Value);
        Assert.Equal(0, historyA.Count);
        editor.SetCurrentValue(NumberSlider.ValueProperty, 8d);
        editor.SetCurrentValue(NumberSlider.ValueProperty, 11d);
        Assert.Equal(11f, first.DashLength.Value);
        Assert.Equal(1, historyA.Count);
        fields.DataContext = null;
        editor.SetCurrentValue(NumberSlider.ValueProperty, 99d);
        Assert.Equal(11f, first.DashLength.Value);
        Assert.Equal(1, historyA.Count);
        fields.DataContext = second;
        EditScope.SetHistory(fields, historyB);
        second.DashLength.Value = 23;
        historyA.Undo();
        Assert.Equal(5f, first.DashLength.Value);
        Assert.Equal(23d, editor.Value);
        historyA.Redo();
        Assert.Equal(11f, first.DashLength.Value);
        editor.SetCurrentValue(NumberSlider.ValueProperty, 27d);
        Assert.Equal(1, historyB.Count);
        historyB.Undo();
        Assert.Equal(23d, editor.Value);
        Assert.Equal("Dash length", historyB[0]);
    }

    [AvaloniaFact]
    public void InlineRenameOnlyRecordsAcceptedText()
    {
        using var history = new CommandManager();
        using var name = new BindableReactiveProperty<string>("Layer");
        var editor = new TextBox();
        BindingExpressionBase Bind() => UndoField.Bind<string, string?>(editor, TextBox.TextProperty,
            name, history, "Rename Layer", s => s, s => s ?? "", CommitPolicy.Separate, UpdateSourceTrigger.Explicit);

        using (Bind())
        {
            editor.SetCurrentValue(TextBox.TextProperty, "discard");
            Assert.Equal("Layer", name.Value);
        }
        using var accepted = Bind();
        Assert.Equal("Layer", editor.Text);
        editor.SetCurrentValue(TextBox.TextProperty, "Ink");
        accepted.UpdateSource();
        Assert.Equal(1, history.Count);
        Assert.Equal("Ink", name.Value);
        history.Undo();
        Assert.Equal("Layer", editor.Text);
    }

}
