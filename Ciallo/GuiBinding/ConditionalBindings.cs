using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Ciallo.Widget;
using R3;

namespace Ciallo;

/// <summary>One-way conditions: true means enabled, editable or visible.</summary>
public static class ConditionalBindings
{
    public static TControl EnabledIf<TControl>(this TControl control, Observable<bool> condition,
        CompositeDisposable? bindings = null) where TControl : InputElement =>
        BindingHelpers.BindObservable(control, InputElement.IsEnabledProperty, condition, bindings);

    public static TControl EnabledIf<TControl>(this TControl control, Observable<bool> condition,
        out IDisposable binding) where TControl : InputElement =>
        BindingHelpers.BindObservable(control, InputElement.IsEnabledProperty, condition, out binding);

    public static TControl EnabledIf<TControl, TValue>(this TControl control, Observable<TValue> source,
        Predicate<TValue> predicate, CompositeDisposable? bindings = null) where TControl : InputElement =>
        control.EnabledIf(source.Select(value => predicate(value)), bindings);

    public static TControl EnabledIf<TControl, TValue>(this TControl control, Observable<TValue> source,
        Predicate<TValue> predicate, out IDisposable binding) where TControl : InputElement =>
        control.EnabledIf(source.Select(value => predicate(value)), out binding);

    public static TControl VisibleIf<TControl>(this TControl control, Observable<bool> condition,
        CompositeDisposable? bindings = null) where TControl : Visual =>
        BindingHelpers.BindObservable(control, Visual.IsVisibleProperty, condition, bindings);

    public static TControl VisibleIf<TControl>(this TControl control, Observable<bool> condition,
        out IDisposable binding) where TControl : Visual =>
        BindingHelpers.BindObservable(control, Visual.IsVisibleProperty, condition, out binding);

    public static TControl VisibleIf<TControl, TValue>(this TControl control, Observable<TValue> source,
        Predicate<TValue> predicate, CompositeDisposable? bindings = null) where TControl : Visual =>
        control.VisibleIf(source.Select(value => predicate(value)), bindings);

    public static TControl VisibleIf<TControl, TValue>(this TControl control, Observable<TValue> source,
        Predicate<TValue> predicate, out IDisposable binding) where TControl : Visual =>
        control.VisibleIf(source.Select(value => predicate(value)), out binding);

    // Read-only has no common Avalonia base property; each editor supplies its own.
    public static MappingCurveEditor EditableIf(this MappingCurveEditor control, Observable<bool> condition,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindObservable(control, MappingCurveEditor.IsReadOnlyProperty, condition.Select(value => !value), bindings);

    public static MappingCurveEditor EditableIf(this MappingCurveEditor control, Observable<bool> condition,
        out IDisposable binding) =>
        BindingHelpers.BindObservable(control, MappingCurveEditor.IsReadOnlyProperty, condition.Select(value => !value), out binding);

    public static MappingCurveEditor EditableIf<T>(this MappingCurveEditor control, Observable<T> source,
        Predicate<T> predicate, CompositeDisposable? bindings = null) =>
        control.EditableIf(source.Select(value => predicate(value)), bindings);

    public static MappingCurveEditor EditableIf<T>(this MappingCurveEditor control, Observable<T> source,
        Predicate<T> predicate, out IDisposable binding) =>
        control.EditableIf(source.Select(value => predicate(value)), out binding);

    public static NumberSlider EditableIf(this NumberSlider control, Observable<bool> condition,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindObservable(control, NumberSlider.IsReadOnlyProperty, condition.Select(value => !value), bindings);

    public static NumberSlider EditableIf(this NumberSlider control, Observable<bool> condition,
        out IDisposable binding) =>
        BindingHelpers.BindObservable(control, NumberSlider.IsReadOnlyProperty, condition.Select(value => !value), out binding);

    public static NumberSlider EditableIf<T>(this NumberSlider control, Observable<T> source,
        Predicate<T> predicate, CompositeDisposable? bindings = null) =>
        control.EditableIf(source.Select(value => predicate(value)), bindings);

    public static NumberSlider EditableIf<T>(this NumberSlider control, Observable<T> source,
        Predicate<T> predicate, out IDisposable binding) =>
        control.EditableIf(source.Select(value => predicate(value)), out binding);

    public static Vector2Editor EditableIf(this Vector2Editor control, Observable<bool> condition,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindObservable(control, Vector2Editor.IsReadOnlyProperty, condition.Select(value => !value), bindings);

    public static Vector2Editor EditableIf(this Vector2Editor control, Observable<bool> condition,
        out IDisposable binding) =>
        BindingHelpers.BindObservable(control, Vector2Editor.IsReadOnlyProperty, condition.Select(value => !value), out binding);

    public static Vector2Editor EditableIf<T>(this Vector2Editor control, Observable<T> source,
        Predicate<T> predicate, CompositeDisposable? bindings = null) =>
        control.EditableIf(source.Select(value => predicate(value)), bindings);

    public static Vector2Editor EditableIf<T>(this Vector2Editor control, Observable<T> source,
        Predicate<T> predicate, out IDisposable binding) =>
        control.EditableIf(source.Select(value => predicate(value)), out binding);

    public static TextBox EditableIf(this TextBox control, Observable<bool> condition,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindObservable(control, TextBox.IsReadOnlyProperty, condition.Select(value => !value), bindings);

    public static TextBox EditableIf(this TextBox control, Observable<bool> condition,
        out IDisposable binding) =>
        BindingHelpers.BindObservable(control, TextBox.IsReadOnlyProperty, condition.Select(value => !value), out binding);

    public static TextBox EditableIf<T>(this TextBox control, Observable<T> source,
        Predicate<T> predicate, CompositeDisposable? bindings = null) =>
        control.EditableIf(source.Select(value => predicate(value)), bindings);

    public static TextBox EditableIf<T>(this TextBox control, Observable<T> source,
        Predicate<T> predicate, out IDisposable binding) =>
        control.EditableIf(source.Select(value => predicate(value)), out binding);

    public static NumericUpDown EditableIf(this NumericUpDown control, Observable<bool> condition,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindObservable(control, NumericUpDown.IsReadOnlyProperty, condition.Select(value => !value), bindings);

    public static NumericUpDown EditableIf(this NumericUpDown control, Observable<bool> condition,
        out IDisposable binding) =>
        BindingHelpers.BindObservable(control, NumericUpDown.IsReadOnlyProperty, condition.Select(value => !value), out binding);

    public static NumericUpDown EditableIf<T>(this NumericUpDown control, Observable<T> source,
        Predicate<T> predicate, CompositeDisposable? bindings = null) =>
        control.EditableIf(source.Select(value => predicate(value)), bindings);

    public static NumericUpDown EditableIf<T>(this NumericUpDown control, Observable<T> source,
        Predicate<T> predicate, out IDisposable binding) =>
        control.EditableIf(source.Select(value => predicate(value)), out binding);
}
