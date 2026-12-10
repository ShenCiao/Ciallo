using System.Numerics;
using Ciallo.Data;

namespace Ciallo.Rendering;

internal sealed class MarkerSwatch : CanvasItemView, IImagePrimitives
{
    private readonly FillBrushSetting _brush;
    public MarkerSwatch(FillBrushSetting brush) { _brush = brush; Watch(brush.MarkerTexture, RenderChange.Parameters); Watch(brush.MarkerColor, RenderChange.Parameters); }
    public int ImageCount => 1;
    public ImagePrimitive ReadImage(int slot) => _brush.MarkerTexture.Value is { } texture
        ? new(texture, new(default,new(32,0),new(0,32),QuadSpace.ScreenPixels,0,_brush.MarkerColor.Value.SrgbToLinear())) : default;
}
