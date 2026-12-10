using System.Numerics;

namespace Ciallo;

/// <summary>RGBA uses XYZW. Document RGB is sRGB encoded and is not multiplied by alpha.</summary>
public static class ColorExtensions
{
    public static Vector4 SrgbToLinear(this Vector4 rgba) => new(
        Decode(rgba.X), Decode(rgba.Y), Decode(rgba.Z), rgba.W);

    public static Vector4 LinearToSrgb(this Vector4 rgba) => new(
        Encode(rgba.X), Encode(rgba.Y), Encode(rgba.Z), rgba.W);

    public static Vector4 WithAlpha(this Vector4 rgba, float alpha) => new(rgba.X, rgba.Y, rgba.Z, alpha);
    public static Vector4 PremultiplyAlpha(this Vector4 rgba) => new(new Vector3(rgba.X, rgba.Y, rgba.Z) * rgba.W, rgba.W);

    internal static float Decode(float value) => value <= .04045f
        ? value / 12.92f : MathF.Pow((value + .055f) / 1.055f, 2.4f);
    internal static float Encode(float value) => value <= .0031308f
        ? value * 12.92f : 1.055f * MathF.Pow(value, 1 / 2.4f) - .055f;
}
