using System.Numerics;
using Avalonia;
using Ciallo.UserData;
using Ciallo.Widget;
using SkiaSharp;

namespace Ciallo.Tests;

public sealed class PickerDiskDrawTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisplayedDiskMatchesPickedColorAcrossLightness(bool okhsl)
    {
        // Odd diameter includes the hue-independent center, where the polar angle is undefined.
        const int size = 129;
        using var bitmap = new SKBitmap(size, size);
        using var canvas = new SKCanvas(bitmap);
        foreach (float level in new[] { 0f, .02f, .25f, .5f, .8f, .98f, 1f })
        {
            canvas.Clear(SKColors.Transparent);
            new PickerDiskDraw(new Rect(0, 0, size, size), okhsl ? PickerShape.OkhslCircle : PickerShape.VhsCircle, level).Draw(canvas);
            for (int y = 0; y < size; y += 2)
            for (int x = 0; x < size; x += 2)
            {
                var p = new Vector2((2*x + 1 - size) / (float)size, (2*y + 1 - size) / (float)size);
                if (p.Length() > .98f) continue;
                float hue = (MathF.Atan2(p.Y, p.X) * 180 / MathF.PI + 360) % 360;
                var expected = PickerColorMath.ToAvalonia(PickerEditSession.CylinderColor(okhsl, new(hue, p.Length(), level)));
                var actual = bitmap.GetPixel(x, y);
                Assert.True(actual.Alpha == 255 && Math.Abs(expected.R - actual.Red) <= 2 &&
                    Math.Abs(expected.G - actual.Green) <= 2 && Math.Abs(expected.B - actual.Blue) <= 2,
                    $"({x},{y}), level {level}: picker {expected}, disk {actual}");
            }
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void WheelAntialiasesBothEdgesWithoutFillingTheGap(float scale)
    {
        const int diameter = 245;
        int size = (int)Math.Ceiling(scale * diameter);
        using var bitmap = new SKBitmap(size, size);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);
        new PickerDiskDraw(new(0, 0, diameter, diameter), PickerShape.Wheel, .5f).Draw(canvas);
        double radius = scale * diameter / 2;
        // Across an oblique scanline: transparent gap, inner coverage, opaque band, outer coverage.
        bool inner = false, outer = false;
        for (int y = (int)(radius * 1.16); y < radius * 1.35; y++)
        {
            Assert.Equal(0, bitmap.GetPixel((int)(radius * 1.68), y).Alpha);
            for (int x = (int)(radius * 1.7); x < size; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha is 0 or 255) continue;
                var r = Math.Sqrt(Math.Pow(x + .5 - radius, 2) + Math.Pow(y + .5 - radius, 2));
                inner |= Math.Abs(r - radius * PickerSurface.RingInner) < 1;
                outer |= Math.Abs(r - radius) < 1;
            }
        }
        Assert.True(inner && outer);
    }
}
