using System.Globalization;
using System.Numerics;
using Avalonia.Media;

namespace Ciallo.Widget;

internal sealed class PickerEditSession
{
    public Vector4 Color { get; private set; } = Vector4.One;
    public Vector3 Hsv { get; private set; } = new(0, 0, 1);
    public Vector3 Hsl { get; private set; } = new(0, 0, 1);

    public void SetColor(Vector4 color)
    {
        Color = color;
        float hue = Hsv.X;
        PickerColorMath.ToHsv(color, ref hue, out var s, out var v);
        Hsv = new(hue, v == 0 ? Hsv.Y : s, v);
        var visible = Vector4.Clamp(color, Vector4.Zero, Vector4.One);
        var hsl = Okhsl.FromSrgb(new(visible.X, visible.Y, visible.Z));
        Hsl = new(hsl.s == 0 ? Hsl.X : hsl.h * 360, hsl.l is 0 or 1 ? Hsl.Y : hsl.s, hsl.l);
    }

    public void SetAlpha(float alpha) => Color = Color.WithAlpha(alpha);

    public void SetCylinder(bool okhsl, Vector3 coordinates)
    {
        var c = Vector3.Clamp(coordinates, Vector3.Zero, new(360, 1, 1));
        SetColor(CylinderColor(okhsl, c).WithAlpha(Color.W));
        if (okhsl)
            Hsl = c;
        else
            Hsv = c;
    }

    public static Vector4 CylinderColor(bool okhsl, Vector3 c)
    {
        if (!okhsl)
            return PickerColorMath.FromHsv(c.X, c.Y, c.Z, 1);
        var rgb = Okhsl.ToSrgb(new(c.X / 360, c.Y, c.Z));
        return Vector4.Clamp(new(rgb.r, rgb.g, rgb.b, 1), Vector4.Zero, Vector4.One);
    }
}

internal static class PickerColorMath
{
    internal static void ToHsv(
        Vector4 color,
        ref float hue,
        out float saturation,
        out float brightness
    )
    {
        float r = Math.Clamp(color.X, 0f, 1f),
            g = Math.Clamp(color.Y, 0f, 1f),
            b = Math.Clamp(color.Z, 0f, 1f);
        var maximum = Math.Max(r, Math.Max(g, b));
        var delta = maximum - Math.Min(r, Math.Min(g, b));
        brightness = maximum;
        saturation = maximum == 0f ? 0f : delta / maximum;
        if (delta == 0f)
            return;
        float sector =
            maximum == r ? (g - b) / delta
            : maximum == g ? (b - r) / delta + 2f
            : (r - g) / delta + 4f;
        hue = (60f * sector + 360f) % 360f;
    }

    internal static Vector4 FromHsv(float hue, float saturation, float brightness, float alpha)
    {
        var hsv = Math.Clamp(hue, 0f, 360f) / 60f;
        int sector = (int)MathF.Floor(hsv) % 6;
        float f = hsv - MathF.Floor(hsv),
            s = Math.Clamp(saturation, 0f, 1f),
            v = Math.Clamp(brightness, 0f, 1f);
        float p = v * (1f - s),
            q = v * (1f - s * f),
            t = v * (1f - s * (1f - f));
        return sector switch
        {
            0 => new(v, t, p, alpha),
            1 => new(q, v, p, alpha),
            2 => new(p, v, t, alpha),
            3 => new(p, q, v, alpha),
            4 => new(t, p, v, alpha),
            _ => new(v, p, q, alpha),
        };
    }

    internal static byte Byte(float channel) => (byte)MathF.Round(Math.Clamp(channel, 0, 1) * 255f);

    internal static string Hex(Vector4 value) =>
        $"{Byte(value.X):x2}{Byte(value.Y):x2}{Byte(value.Z):x2}"
        + (value.W == 1f ? "" : $"{Byte(value.W):x2}");

    internal static string Number(Vector4 value) =>
        string.Join(
            ", ",
            new[] { value.X, value.Y, value.Z, value.W }.Select(c =>
                c.ToString("G9", CultureInfo.InvariantCulture)
            )
        );

    internal static Vector4? ParseHex(string? text)
    {
        if (text is null)
            return null;
        string hex = text.Trim().TrimStart('#');
        if (!hex.All(Uri.IsHexDigit) || hex.Length == 0)
            return null;
        hex = hex.Length switch
        {
            1 => new string(hex[0], 6),
            2 => string.Concat(hex, hex, hex),
            _ => hex,
        };
        if (hex.Length == 5)
            hex = hex[..4];
        if (hex.Length == 7)
            hex = hex[..6];
        if (hex.Length is 3 or 4)
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        if (hex.Length == 6)
            hex += "ff";
        if (
            hex.Length != 8
            || !uint.TryParse(
                hex,
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out var rgba
            )
        )
            return null;
        return new Vector4((rgba >> 24) & 255, (rgba >> 16) & 255, (rgba >> 8) & 255, rgba & 255)
            / 255f;
    }

    internal static Avalonia.Media.Color ToAvalonia(Vector4 value) =>
        Avalonia.Media.Color.FromArgb(Byte(value.W), Byte(value.X), Byte(value.Y), Byte(value.Z));

    internal static Vector4 FromAvalonia(Avalonia.Media.Color value) =>
        new Vector4(value.R, value.G, value.B, value.A) / 255f;

    internal static string ToHtml(Vector4 value) => "#" + Hex(value);

    internal static System.Numerics.Vector4? ParseHtmlOrExpression(string? text)
    {
        if (text is null)
            return null;
        var input = text.Trim();
        var hex = ParseHex(input);
        if (hex is { } known)
            return known;
        // Use only an inert data grammar; do not execute submitted expressions.
        if (input.StartsWith("Color(", StringComparison.OrdinalIgnoreCase) && input.EndsWith(')'))
            input = input[6..^1];
        if (input.All(char.IsLetter) && Color.TryParse(input, out var named))
            return FromAvalonia(named);
        var parts = input.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length is 3 or 4)
        {
            var values = new float[] { 0, 0, 0, 1 };
            for (int i = 0; i < parts.Length; i++)
            {
                var token = parts[i].TrimEnd('f', 'F');
                if (
                    !float.TryParse(
                        token,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out values[i]
                    ) || !float.IsFinite(values[i])
                )
                    return null;
            }
            return new(values[0], values[1], values[2], values[3]);
        }
        return null;
    }
}
