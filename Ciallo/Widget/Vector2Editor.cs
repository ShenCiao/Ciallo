using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Ciallo.Widget;

[TemplatePart("PART_X", typeof(NumericUpDown), IsRequired = true)]
[TemplatePart("PART_Y", typeof(NumericUpDown), IsRequired = true)]
public class Vector2Editor : TemplatedControl
{
    public static readonly StyledProperty<string> XLabelProperty = AvaloniaProperty.Register<Vector2Editor, string>(nameof(XLabel), "X");
    public static readonly StyledProperty<string> YLabelProperty = AvaloniaProperty.Register<Vector2Editor, string>(nameof(YLabel), "Y");
    public string XLabel { get => GetValue(XLabelProperty); set => SetValue(XLabelProperty, value); }
    public string YLabel { get => GetValue(YLabelProperty); set => SetValue(YLabelProperty, value); }
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<Vector2Editor, double>(
        nameof(Minimum), 0, validate: Supported);
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<Vector2Editor, double>(
        nameof(Maximum), 100, validate: Supported, coerce: (owner, value) => Math.Max(((Vector2Editor)owner).Minimum, value));
    public static readonly StyledProperty<double> IncrementProperty = AvaloniaProperty.Register<Vector2Editor, double>(
        nameof(Increment), 0, validate: value => Supported(value) && value >= 0);
    public static readonly StyledProperty<bool> IsIntegerProperty = AvaloniaProperty.Register<Vector2Editor, bool>(nameof(IsInteger));
    public static readonly StyledProperty<bool> IsReadOnlyProperty = AvaloniaProperty.Register<Vector2Editor, bool>(nameof(IsReadOnly));
    public static readonly StyledProperty<Vector2> ValueProperty = AvaloniaProperty.Register<Vector2Editor, Vector2>(
        nameof(Value), default, defaultBindingMode: BindingMode.TwoWay,
        validate: value => Supported(value.X) && Supported(value.Y));

    private NumericUpDown? _x;
    private NumericUpDown? _y;
    private bool _updating;

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Increment { get => GetValue(IncrementProperty); set => SetValue(IncrementProperty, value); }
    public bool IsInteger { get => GetValue(IsIntegerProperty); set => SetValue(IsIntegerProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public Vector2 Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_x is not null) Detach(_x);
        if (_y is not null) Detach(_y);
        base.OnApplyTemplate(e);
        _x = e.NameScope.Get<NumericUpDown>("PART_X");
        _y = e.NameScope.Get<NumericUpDown>("PART_Y");
        Attach(_x);
        Attach(_y);
        UpdateEditors();
    }

    private void Attach(NumericUpDown editor)
    {
        editor.Spinned += Spinned;
        editor.LostFocus += EditorLostFocus;
        editor.AddHandler(KeyDownEvent, EditorKeyDown, RoutingStrategies.Tunnel);
    }

    private void Detach(NumericUpDown editor)
    {
        editor.Spinned -= Spinned;
        editor.LostFocus -= EditorLostFocus;
        editor.RemoveHandler(KeyDownEvent, EditorKeyDown);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MinimumProperty || change.Property == MaximumProperty ||
            change.Property == IncrementProperty || change.Property == IsIntegerProperty)
        {
            if (change.Property == MinimumProperty) CoerceValue(MaximumProperty);
            UpdateEditors();
        }
        else if (change.Property == ValueProperty || change.Property == IsReadOnlyProperty) UpdateEditors();
    }

    private static bool Supported(double value) => double.IsFinite(value) && Math.Abs((double)(float)value) < (double)decimal.MaxValue;
    private float Normalize(double value)
    {
        if (Increment > 0 && Math.Abs((value - Minimum) / Increment) < 1e15)
            value = Minimum + Math.Round((value - Minimum) / Increment, MidpointRounding.AwayFromZero) * Increment;
        if (IsInteger) value = Math.Round(value, MidpointRounding.AwayFromZero);
        return (float)Math.Clamp(value, Minimum, Maximum);
    }

    private void UpdateEditors()
    {
        if (_x is null || _y is null) return; // Template has not been applied yet.
        _updating = true;
        UpdateEditor(_x, Value.X);
        UpdateEditor(_y, Value.Y);
        _updating = false;
    }

    private void UpdateEditor(NumericUpDown editor, float value)
    {
        editor.Minimum = decimal.MinValue;
        editor.Maximum = decimal.MaxValue;
        editor.Minimum = (decimal)Minimum;
        editor.Maximum = (decimal)Maximum;
        editor.Increment = (decimal)(Increment > 0 ? Math.Max(Increment, IsInteger ? 1 : 0) : 1);
        editor.IsReadOnly = IsReadOnly;
        editor.SetCurrentValue(NumericUpDown.ValueProperty, (decimal)value);
        editor.SetCurrentValue(NumericUpDown.TextProperty, value.ToString(editor.NumberFormat));
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Commit((NumericUpDown)sender!);
        else if (e.Key == Key.Escape) UpdateEditors();
        else return;
        e.Handled = true;
    }

    private void EditorLostFocus(object? sender, RoutedEventArgs e)
    {
        var editor = (NumericUpDown)sender!;
        if (!editor.IsKeyboardFocusWithin) Commit(editor);
    }

    private void Commit(NumericUpDown editor)
    {
        float displayed = ReferenceEquals(editor, _x) ? Value.X : Value.Y;
        if (!IsReadOnly && IsEffectivelyVisible && double.TryParse(editor.Text, NumberStyles.Float | NumberStyles.AllowThousands,
                editor.NumberFormat, out var value) && Supported(value) && (float)value != displayed)
            SetComponent(editor, Normalize(value));
        UpdateEditors();
    }

    private void Spinned(object? sender, SpinEventArgs e)
    {
        if (_updating || IsReadOnly) return;
        var editor = (NumericUpDown)sender!;
        SetComponent(editor, Normalize((double)editor.Value!.Value));
        UpdateEditors();
    }

    private void SetComponent(NumericUpDown editor, float value) => SetCurrentValue(ValueProperty,
        ReferenceEquals(editor, _x) ? new Vector2(value, Value.Y) : new Vector2(Value.X, value));
}

