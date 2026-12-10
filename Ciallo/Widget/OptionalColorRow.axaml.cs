using System.Numerics;
using Avalonia;
using Avalonia.Data;

namespace Ciallo.Widget;

internal sealed partial class OptionalColorRow : PropertyRow
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<OptionalColorRow, string?>(nameof(Label));
    public static readonly StyledProperty<Vector4?> ValueProperty = AvaloniaProperty.Register<OptionalColorRow, Vector4?>(
        nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public Vector4? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    protected override Type StyleKeyOverride => typeof(PropertyRow);

    public OptionalColorRow()
    {
        InitializeComponent();
        ShowValue(Value);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ValueProperty) ShowValue(Value);
        };
        Gate.IsCheckedChanged += (_, _) =>
        {
            bool on = Gate.IsChecked == true;
            if (on != Value.HasValue) SetCurrentValue(ValueProperty, on ? Vector4.One : null);
        };
        Picker.PropertyChanged += (_, e) =>
        {
            if (e.Property == ColorPickerButton.ColorProperty && Value is { } current && Picker.Color != current)
                SetCurrentValue(ValueProperty, Picker.Color);
        };
    }

    private void ShowValue(Vector4? color)
    {
        if (!color.HasValue) Picker.CloseEditor();
        Gate.IsChecked = color.HasValue;
        Picker.Color = color ?? Vector4.One;
    }
}
