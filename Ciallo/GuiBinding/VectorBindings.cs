using System.Numerics;
using Avalonia.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class VectorBindings
{
    public static Vector2Editor BindVector2(this Vector2Editor control, BindableReactiveProperty<Vector2> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, Vector2Editor.ValueProperty, property, BindingMode.TwoWay, bindings);

    public static Vector2Editor BindVector2(this Vector2Editor control, BindableReactiveProperty<Vector2> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, Vector2Editor.ValueProperty, property, BindingMode.TwoWay, out binding);
}
