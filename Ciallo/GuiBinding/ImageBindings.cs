using Avalonia.Data;
using Ciallo.Data;
using Ciallo.Widget;
using R3;

namespace Ciallo;

public static class ImageBindings
{
    public static ImageEditor BindImage(this ImageEditor control, BindableReactiveProperty<ImageTexture?> property,
        CompositeDisposable? bindings = null) =>
        BindingHelpers.BindValue(control, ImageEditor.ValueProperty, property, BindingMode.TwoWay, bindings);

    public static ImageEditor BindImage(this ImageEditor control, BindableReactiveProperty<ImageTexture?> property,
        out IDisposable binding) =>
        BindingHelpers.BindValue(control, ImageEditor.ValueProperty, property, BindingMode.TwoWay, out binding);
}
