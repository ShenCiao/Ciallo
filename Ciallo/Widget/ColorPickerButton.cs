using System.Numerics;
using Avalonia;
using Avalonia.Data;

namespace Ciallo.Widget;

public sealed class ColorPickerButton : ColorPickerButtonBase
{
    public static readonly StyledProperty<Vector4> ColorProperty = AvaloniaProperty.Register<
        ColorPickerButton,
        Vector4
    >(nameof(Color), Vector4.One, defaultBindingMode: BindingMode.TwoWay);
    public Vector4 Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }
    public static readonly StyledProperty<System.Windows.Input.ICommand?> ApplyColorProperty =
        AvaloniaProperty.Register<ColorPickerButton, System.Windows.Input.ICommand?>(
            nameof(ApplyColor)
        );
    public System.Windows.Input.ICommand? ApplyColor
    {
        get => GetValue(ApplyColorProperty);
        set => SetValue(ApplyColorProperty, value);
    }
    private protected override Vector4? SelectedColor => Color;

    private protected override void SetEdited(Vector4 color)
    {
        if (ApplyColor is { } command) command.Execute(color);
        else SetCurrentValue(ColorProperty, color);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColorProperty) Sync();
    }
}
