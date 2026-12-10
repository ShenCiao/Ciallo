using System.Numerics;
using Avalonia;
using Avalonia.Data;

namespace Ciallo.Widget;

internal sealed class NullableColorPickerButton : ColorPickerButtonBase
{
    public static readonly StyledProperty<Vector4?> ValueProperty =
        AvaloniaProperty.Register<NullableColorPickerButton, Vector4?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public Vector4? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    private protected override Vector4? SelectedColor => Value;

    private protected override void ConfigureEditor(ColorPicker editor)
    {
        editor.ColorEnabled.IsVisible = true;
        editor.ColorEnabled.IsCheckedChanged += (_, _) =>
        {
            bool enabled = editor.ColorEnabled.IsChecked == true;
            if (enabled != Value.HasValue) SetCurrentValue(ValueProperty, enabled ? editor.Working : null);
        };
    }

    private protected override void SyncEditor(ColorPicker editor)
    {
        base.SyncEditor(editor);
        editor.ColorEnabled.IsChecked = Value.HasValue;
    }

    private protected override void SetEdited(Vector4 color) => SetCurrentValue(ValueProperty, color);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty) Sync();
    }
}
