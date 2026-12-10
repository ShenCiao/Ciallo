using System.Numerics;
using Avalonia.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class ColorBindings
{
    public static ColorPickerButton BindColor(this ColorPickerButton control, BindableReactiveProperty<Vector4> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, ColorPickerButton.ColorProperty, property, BindingMode.TwoWay, bindings);

    public static ColorPickerButton BindColor(this ColorPickerButton control, BindableReactiveProperty<Vector4> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, ColorPickerButton.ColorProperty, property, BindingMode.TwoWay, out binding);
}
