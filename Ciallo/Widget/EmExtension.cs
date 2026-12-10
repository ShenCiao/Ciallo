using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Markup.Xaml;
using static Avalonia.Markup.Xaml.MarkupExtensions.CompiledBindings.PropertyInfoAccessorFactory;

namespace Ciallo.Widget;

public sealed class EmExtension(double factor) : MarkupExtension
{
    private static readonly CompiledBindingPath FontSize = new CompiledBindingPathBuilder()
        .Self().Property(TextElement.FontSizeProperty, CreateAvaloniaPropertyAccessor).Build();

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new CompiledBinding(FontSize) { Mode = BindingMode.OneWay, Converter = ScaleByExtension.ConverterFor(factor) };
}
