using Avalonia.Controls.Primitives;
using Avalonia.Data;
using R3;

namespace Ciallo;

public static class ToggleBindings
{
    public static TControl BindBool<TControl>(this TControl control, BindableReactiveProperty<bool> property,
        CompositeDisposable? bindings = null) where TControl : ToggleButton =>
        BindingHelpers.BindValue(control, ToggleButton.IsCheckedProperty, property, BindingMode.TwoWay, bindings);

    public static TControl BindBool<TControl>(this TControl control, BindableReactiveProperty<bool> property,
        out IDisposable binding) where TControl : ToggleButton =>
        BindingHelpers.BindValue(control, ToggleButton.IsCheckedProperty, property, BindingMode.TwoWay, out binding);
}
