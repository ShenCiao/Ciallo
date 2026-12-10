using System.Globalization;
using System.Numerics;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Ciallo.Widget;

// This display preference is stored as an Avalonia color, unlike document colors.
public sealed class PreferenceColorBinding : IValueConverter
{
    public static PreferenceColorBinding Instance { get; } = new();

    public object? Convert(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => (Color?)value is {} c ? PickerColorMath.FromAvalonia(c) : null;

    public object? ConvertBack(
        object? value,
        Type targetType,
        object? parameter,
        CultureInfo culture
    ) => (Vector4?)value is {} c ? PickerColorMath.ToAvalonia(c) : null;
}
