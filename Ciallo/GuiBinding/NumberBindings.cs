using System.Numerics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class NumberBindings
{
    public static NumberSlider BindNumber<T>(this NumberSlider control, BindableReactiveProperty<T> property,
        CompositeDisposable? bindings = null) where T : INumber<T> =>
        BindingHelpers.BindValue(control, NumberSlider.ValueProperty, property, BindingMode.TwoWay, bindings);

    public static NumberSlider BindNumber<T>(this NumberSlider control, BindableReactiveProperty<T> property,
        out IDisposable binding) where T : INumber<T> =>
        BindingHelpers.BindValue(control, NumberSlider.ValueProperty, property, BindingMode.TwoWay, out binding);

    public static Slider BindNumber<T>(this Slider control, BindableReactiveProperty<T> property,
        CompositeDisposable? bindings = null) where T : INumber<T> =>
        BindingHelpers.BindValue(control, RangeBase.ValueProperty, property, BindingMode.TwoWay, bindings);

    public static Slider BindNumber<T>(this Slider control, BindableReactiveProperty<T> property,
        out IDisposable binding) where T : INumber<T> =>
        BindingHelpers.BindValue(control, RangeBase.ValueProperty, property, BindingMode.TwoWay, out binding);

    public static NumericUpDown BindNumber<T>(this NumericUpDown control, BindableReactiveProperty<T> property,
        CompositeDisposable? bindings = null) where T : INumber<T> =>
        BindingHelpers.BindValue(control, NumericUpDown.ValueProperty, property, BindingMode.TwoWay, bindings);

    public static NumericUpDown BindNumber<T>(this NumericUpDown control, BindableReactiveProperty<T> property,
        out IDisposable binding) where T : INumber<T> =>
        BindingHelpers.BindValue(control, NumericUpDown.ValueProperty, property, BindingMode.TwoWay, out binding);
}
