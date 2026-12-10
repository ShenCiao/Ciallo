using Avalonia.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class LayoutBindings
{
    public static StackExpander BindExpanded(this StackExpander control, BindableReactiveProperty<bool> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, StackExpander.IsExpandedProperty, property, BindingMode.TwoWay, bindings);

    public static StackExpander BindExpanded(this StackExpander control, BindableReactiveProperty<bool> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, StackExpander.IsExpandedProperty, property, BindingMode.TwoWay, out binding);

    public static ReversibleStackPanel BindReverseOrder(this ReversibleStackPanel control, BindableReactiveProperty<bool> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, ReversibleStackPanel.ReverseOrderProperty, property, BindingMode.TwoWay, bindings);

    public static ReversibleStackPanel BindReverseOrder(this ReversibleStackPanel control, BindableReactiveProperty<bool> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, ReversibleStackPanel.ReverseOrderProperty, property, BindingMode.TwoWay, out binding);

    public static StackExpander BindReverseOrder(this StackExpander control, BindableReactiveProperty<bool> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, StackExpander.ReverseOrderProperty, property, BindingMode.TwoWay, bindings);

    public static StackExpander BindReverseOrder(this StackExpander control, BindableReactiveProperty<bool> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, StackExpander.ReverseOrderProperty, property, BindingMode.TwoWay, out binding);

    public static IndentGuide BindIndent(this IndentGuide control, BindableReactiveProperty<int> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, IndentGuide.CountProperty, property, BindingMode.OneWay, bindings);

    public static IndentGuide BindIndent(this IndentGuide control, BindableReactiveProperty<int> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, IndentGuide.CountProperty, property, BindingMode.OneWay, out binding);
}

