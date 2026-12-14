using System.Numerics;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ciallo.UserData;

namespace Ciallo.Widget;

internal sealed partial class PickerSurface
{
    private WriteableBitmap? _image;
    private (PixelSize Size, PickerShape Shape, Vector3 Axes) _key;
    // Only the active shape owns a geometry cache. Cursor position and alpha are never baked in.
    private Okhsl.SaturationRamp[]? _hlRamps;

    private Vector3 RasterDependencies()
    {
        var c = Coordinates;
        if (!IsStrip)
            return Shape switch
            {
                PickerShape.Rectangle => new(c.X, 0, 0),
                PickerShape.OkHlRectangle => new(0, c.Y, 0),
                _ => new(0, 0, c.Z),
            };
        return Shape switch
        {
            PickerShape.Rectangle => default,
            PickerShape.OkHlRectangle => new(c.X, 0, c.Z),
            _ => new(c.X, c.Y, 0),
        };
    }

    private void UpdateRaster(Rect area)
    {
        int w = IsStrip ? 1 : Math.Clamp((int)Math.Ceiling(area.Width), 1, Ok ? 120 : 320);
        int h = Math.Clamp((int)Math.Ceiling(area.Height), 1, Ok ? 120 : 256);
        var size = new PixelSize(w, h);
        var key = (size, Shape, RasterDependencies());
        if (_image != null && _key == key) return;
        if (_key.Size != size || _key.Shape != Shape) _hlRamps = null;
        if (_image?.PixelSize != size)
        {
            _image?.Dispose();
            _image = new(size, new(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using var fb = _image.Lock();
        if (IsStrip) DrawStrip(fb);
        else if (Ok) DrawOkRectangle(fb);
        else DrawHsvSquare(fb);
        _key = key;
    }

    private static unsafe Span<uint> Row(ILockedFramebuffer fb, int y) =>
        new((byte*)fb.Address + y * fb.RowBytes, fb.Size.Width);

    private void DrawStrip(ILockedFramebuffer fb)
    {
        for (int y = 0; y < fb.Size.Height; y++)
        {
            var c = At(.5, (y + .5) / fb.Size.Height, false);
            if (Shape == PickerShape.Rectangle) c = new(c.X, 1, 1);
            Row(fb, y)[0] = PickerColorMath.ToAvalonia(PickerEditSession.CylinderColor(Ok, c)).ToUInt32();
        }
    }

    private void DrawHsvSquare(ILockedFramebuffer fb)
    {
        int w = fb.Size.Width, h = fb.Size.Height;
        Span<Vector4> columns = stackalloc Vector4[w];
        for (int x = 0; x < w; x++)
        {
            var c = At((x + .5) / w, .5, false);
            columns[x] = PickerColorMath.FromHsv(c.X, c.Y, 1, 1);
        }
        for (int y = 0; y < h; y++)
        {
            var row = Row(fb, y);
            float value = At(.5, (y + .5) / h, false).Z;
            for (int x = 0; x < w; x++)
                row[x] = PickerColorMath.ToAvalonia((columns[x] * value).WithAlpha(1)).ToUInt32();
        }
    }

    private void DrawOkRectangle(ILockedFramebuffer fb)
    {
        int w = fb.Size.Width, h = fb.Size.Height;
        var axes = Coordinates;
        bool hs = Shape == PickerShape.OkHsRectangle;
        // HS: one hue/lightness ramp per column. HL: the whole grid of ramps survives saturation changes.
        Span<Okhsl.SaturationRamp> columns = stackalloc Okhsl.SaturationRamp[hs ? w : 0];
        if (hs || _hlRamps == null)
        {
            if (!hs) _hlRamps = new Okhsl.SaturationRamp[w * h];
            for (int x = 0; x < w; x++)
            {
                var hue = new Okhsl.Hue(At((x + .5) / w, .5, false).X / 360);
                if (hs) columns[x] = hue.AtLightness(axes.Z);
                else for (int y = 0; y < h; y++) _hlRamps![y * w + x] = hue.AtLightness(1 - (float)((y + .5) / h));
            }
        }
        for (int y = 0; y < h; y++)
        {
            var row = Row(fb, y);
            float s = hs ? 1 - (float)((y + .5) / h) : axes.Y;
            var ramps = hs ? columns : _hlRamps.AsSpan(y * w, w);
            for (int x = 0; x < w; x++) row[x] = Pack(ramps[x].LinearRgb(s));
        }
    }

    // Output only: an 8-bit sRGB step is at least 1/(255*12.92) wide in linear space.
    // Each of these 4096 bins therefore contains at most one rounding boundary.
    private static class DisplaySrgb
    {
        private static readonly (uint Code, float Next)[] Bins = Build();
        private static (uint, float)[] Build()
        {
            var bins = new (uint, float)[4096];
            uint code = 0;
            float next = BoundaryAfter(code);
            for (int i = 0; i < bins.Length; i++)
            {
                if ((float)i / bins.Length >= next)
                    next = BoundaryAfter(++code);
                bins[i] = (code, next);
            }
            return bins;
        }

        // Snap the inverse curve to the same float and midpoint rounding used by the color readout.
        private static float BoundaryAfter(uint code)
        {
            if (code == 255) return float.PositiveInfinity;
            float next = ColorExtensions.Decode((code + .5f) / 255);
            while (PickerColorMath.Byte(ColorExtensions.Encode(next)) <= code) next = MathF.BitIncrement(next);
            while (PickerColorMath.Byte(ColorExtensions.Encode(MathF.BitDecrement(next))) > code) next = MathF.BitDecrement(next);
            return next;
        }

        internal static uint Byte(float linear)
        {
            if (linear <= 0) return 0;
            if (linear >= 1) return 255;
            var (code, next) = Bins[(int)(linear * Bins.Length)];
            return linear >= next ? code + 1 : code;
        }
    }

    private static uint Pack(Okhsl.RGB linear) => 0xff000000u
        | DisplaySrgb.Byte(linear.r) << 16 | DisplaySrgb.Byte(linear.g) << 8 | DisplaySrgb.Byte(linear.b);
}
