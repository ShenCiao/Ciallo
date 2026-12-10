using Avalonia;
using Avalonia.Data;
using R3;

namespace Ciallo;

internal static class BindingHelpers
{
    internal static TControl BindObservable<TControl, TValue>(TControl control, AvaloniaProperty targetProperty,
        Observable<TValue> source, CompositeDisposable? bindings)
        where TControl : AvaloniaObject
    {
        BindObservable(control, targetProperty, source, out var binding);
        bindings?.Add(binding);
        return control;
    }

    internal static TControl BindObservable<TControl, TValue>(TControl control, AvaloniaProperty targetProperty,
        Observable<TValue> source, out IDisposable binding)
        where TControl : AvaloniaObject
    {
        // ToBinding uses Avalonia's weak observer, so the source does not keep the control alive.
        binding = control.Bind(targetProperty, source.AsSystemObservable().ToBinding());
        return control;
    }

    internal static TControl BindValue<TControl, TValue>(TControl control, AvaloniaProperty targetProperty,
        BindableReactiveProperty<TValue> property, BindingMode mode, CompositeDisposable? bindings)
        where TControl : AvaloniaObject
    {
        BindValue(control, targetProperty, property, mode, out var binding);
        bindings?.Add(binding);
        return control;
    }

    internal static TControl BindValue<TControl, TValue>(TControl control, AvaloniaProperty targetProperty,
        BindableReactiveProperty<TValue> property, BindingMode mode, out IDisposable binding)
        where TControl : AvaloniaObject
    {
        // Avalonia owns the binding. The handle only provides explicit early removal.
        binding = control.Bind(targetProperty, CompiledBinding.Create(
            (BindableReactiveProperty<TValue> source) => source.Value, source: property, mode: mode));
        return control;
    }
}
