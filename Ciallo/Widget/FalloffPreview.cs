using System.Collections.Immutable;
using System.Numerics;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Ciallo.Geometry;

namespace Ciallo.Widget;

// Use the same normalized distance and spline as the liquify dab, including its outer plateau.
public sealed record FalloffPreview(RadialGradientBrush Mask, string HalfStrength)
{
    public static readonly FuncValueConverter<ImmutableArray<Vector2>, FalloffPreview> FromCurve = new(nodes =>
    {
        var spline = new NaturalCubicSpline(nodes);
        var mask = new RadialGradientBrush();
        const int steps = 48;
        for (int i = 0; i <= steps; i++)
        {
            float distance = (float)i / steps;
            var alpha = (byte)MathF.Round(spline.Sample(distance) * 255);
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 255, 255, 255), distance));
        }
        return new(mask, $"{spline.Sample(.5f):0.#%}");
    });
}
