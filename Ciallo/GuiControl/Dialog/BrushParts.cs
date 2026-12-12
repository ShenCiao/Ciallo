using System.Numerics;
using Avalonia.Markup.Xaml;
using Ciallo.Data;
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
    public override object ProvideValue(IServiceProvider serviceProvider) => flag switch
    {
        BrushFlags mask => UndoPart.Create<BrushFlags, bool>(
            bits => bits.HasFlag(mask) != Inverted,
            (bits, on) => on != Inverted ? bits | mask : bits & ~mask),
        StampFlags mask => UndoPart.Create<StampFlags, bool>(
            bits => bits.HasFlag(mask) != Inverted,
            (bits, on) => on != Inverted ? bits | mask : bits & ~mask),
        FillBrushFlags mask => UndoPart.Create<FillBrushFlags, bool>(
            bits => bits.HasFlag(mask) != Inverted,
            (bits, on) => on != Inverted ? bits | mask : bits & ~mask),
        _ => throw new NotSupportedException($"Unknown brush flags: {flag.GetType()}.")
    };
}
