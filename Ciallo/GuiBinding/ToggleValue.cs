using System.Globalization;
using Avalonia.Data.Converters;

namespace Ciallo.GuiBinding;

/// <summary>Maps a writable checkbox to a field; its enabled/disabled values belong to the caller.</summary>
internal sealed class ToggleValue(Func<object?, bool> read, object enabled, object? disabled) : IValueConverter
{
    public static ToggleValue Choice<T>(T on, T off) where T : struct, Enum => new(value => Equals(value, on), on, off);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => read(value);
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? enabled : disabled;
}
