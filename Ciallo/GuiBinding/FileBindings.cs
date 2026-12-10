using Avalonia.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class FileBindings
{
    public static PathPicker BindPath(this PathPicker control, BindableReactiveProperty<string> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, PathPicker.PathProperty, property, BindingMode.TwoWay, bindings);

    public static PathPicker BindPath(this PathPicker control, BindableReactiveProperty<string> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, PathPicker.PathProperty, property, BindingMode.TwoWay, out binding);
}
