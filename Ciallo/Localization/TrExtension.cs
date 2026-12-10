using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace Ciallo.Localization;

public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        CompiledBinding.Create((Localizer source) => source[key], source: Localizer.Current);
}
