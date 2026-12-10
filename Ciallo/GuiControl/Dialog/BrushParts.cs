using System.Numerics;
using Avalonia.Markup.Xaml;
using Ciallo.GuiBinding;

namespace Ciallo.GuiControl;

internal static class BrushParts
{
    public const double MaxRotationNoise = 16 * MathF.PI; // radians

    public static UndoPart Rgb { get; } = UndoPart.Create<Vector4, Vector4>(c => c.WithAlpha(1), (c, rgb) => rgb.WithAlpha(c.W));
    public static UndoPart Alpha { get; } = UndoPart.Create<Vector4, float>(c => c.W, (c, alpha) => c.WithAlpha(alpha));
    // Only the checkbox enables an independent radius; an edit ending after switch-off must not recreate it.
    public static UndoPart EnabledRadius { get; } = UndoPart.Create<float?, float>(r => r.GetValueOrDefault(), (r, value) => r.HasValue ? value : null);
    public static UndoPart Degrees { get; } = UndoPart.Create<float, float>(float.RadiansToDegrees, (_, degrees) => float.DegreesToRadians(degrees));
}

internal sealed class BrushFlagExtension(Enum flag) : MarkupExtension
{
    public bool Inverted { get; set; }
    public override object ProvideValue(IServiceProvider serviceProvider) => ForFlag((dynamic)flag, Inverted);

    private static UndoPart ForFlag<T>(T flag, bool inverted) where T : struct, Enum
    {
        int mask = Convert.ToInt32(flag);
        return UndoPart.Create<T, bool>(bits => bits.HasFlag(flag) != inverted,
            (bits, on) => (T)Enum.ToObject(typeof(T), on != inverted ? Convert.ToInt32(bits) | mask : Convert.ToInt32(bits) & ~mask));
    }
}
