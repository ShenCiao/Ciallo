using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace Ciallo.Widget;

// Scale a theme metric (e.g. an em), without watching any control's arranged Bounds.
public sealed class ScaleByExtension(double factor) : MarkupExtension
{
    internal static IValueConverter ConverterFor(double factor) => new FuncValueConverter<double, double>(value => value * factor);

    public override object ProvideValue(IServiceProvider serviceProvider) => ConverterFor(factor);
}
