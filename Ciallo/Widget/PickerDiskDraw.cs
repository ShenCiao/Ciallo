using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Ciallo.UserData;

namespace Ciallo.Widget;

// Only immutable rendering inputs cross from the UI thread to the Skia canvas.
internal sealed record PickerDiskDraw(Rect Bounds, PickerShape Shape, float Parameter) : ICustomDrawOperation
{
    public bool HitTest(Point p) => Bounds.Contains(p);
    public bool Equals(ICustomDrawOperation? other) => Equals(other as PickerDiskDraw);
    public void Dispose() { }

    public void Render(ImmediateDrawingContext context)
    {
        using var lease = ((ISkiaSharpApiLeaseFeature)context.TryGetFeature(typeof(ISkiaSharpApiLeaseFeature))!).Lease();
        Draw(lease.SkCanvas);
    }

    internal void Draw(SKCanvas canvas)
    {
        using var restore = new SKAutoCanvasRestore(canvas, true);
        canvas.Translate((float)Bounds.Center.X, (float)Bounds.Center.Y);
        canvas.Scale((float)(Bounds.Width / 2)); // local radius = 1; Skia covers the contour in device pixels
        using var paint = new SKPaint { IsAntialias = true };
        if (Shape == PickerShape.Wheel)
        {
            const float inner = (float)PickerSurface.RingInner;
            using var ring = Shaders.Ring.ToShader();
            paint.Shader = ring;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1 - inner;
            canvas.DrawCircle(0, 0, (1 + inner) / 2, paint);

            float halfSide = inner / MathF.Sqrt(2);
            canvas.Scale(halfSide);
            using var square = WithParameter(Shaders.Square, Parameter);
            paint.Shader = square;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawRect(-1, -1, 2, 2, paint);
        }
        else
        {
            using var disk = WithParameter(Shape == PickerShape.OkhslCircle ? Shaders.Okhsl : Shaders.Hsv, Parameter);
            paint.Shader = disk;
            canvas.DrawCircle(0, 0, 1, paint);
        }
    }

    private static SKShader WithParameter(SKRuntimeEffect effect, float value)
    {
        using var uniforms = new SKRuntimeEffectUniforms(effect) { ["value"] = value };
        return effect.ToShader(uniforms);
    }

    private static class Shaders
    {
        private const string Hue = """
            float3 hue(float turns) {
                return saturate(abs(fract(turns + float3(0, 2./3., 1./3.)) * 6 - 3) - 1);
            }
            float turns(float2 p) { return atan(p.y, p.x) / 6.28318530718; }
            """;
        internal static readonly SKRuntimeEffect Hsv = Compile(Hue + """
            uniform float value;
            half4 main(float2 p) {
                float s = saturate(length(p));
                if (s == 0) return half4(value, value, value, 1);
                return half4(value * mix(float3(1), hue(turns(p)), s), 1);
            }
            """);
        internal static readonly SKRuntimeEffect Ring = Compile(Hue + "half4 main(float2 p) { return half4(hue(turns(p)), 1); }");
        internal static readonly SKRuntimeEffect Square = Compile(Hue + """
            uniform float value;
            half4 main(float2 p) {
                float2 uv = saturate(0.5 + 0.5 * p);
                return half4((1 - uv.y) * mix(float3(1), hue(value), uv.x), 1);
            }
            """);
        internal static readonly SKRuntimeEffect Okhsl = Compile(PickerOkhslShader.Source);
        private static SKRuntimeEffect Compile(string source) => SKRuntimeEffect.CreateShader(source, out var error)
            ?? throw new InvalidOperationException(error);
    }
}
