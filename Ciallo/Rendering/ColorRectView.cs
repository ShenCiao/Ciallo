using System.Numerics;

namespace Ciallo.Rendering;

internal sealed class ColorRectView : CanvasItemView, IImagePrimitives
{
    public Vector2 Min { get; set => Set(ref field, value, RenderChange.Parameters); }
    public Vector2 Max { get; set => Set(ref field, value, RenderChange.Parameters); }
    public Vector4 Color { get; set => Set(ref field, value, RenderChange.Parameters); }
    public int ImageCount => 1;
    public ImagePrimitive ReadImage(int slot) => new(ImagePrimitive.White,
        new((Min + Max) / 2, new(Max.X - Min.X, 0), new(0, Max.Y - Min.Y), 0, 0, Color.SrgbToLinear()));
}
