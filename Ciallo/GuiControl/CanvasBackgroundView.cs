using Ciallo.Geometry;
using System.Numerics;
using Ciallo.Rendering;

namespace Ciallo.GuiControl;

// The workspace stays viewport-sized. Checker and paper share one editable rectangle.
internal sealed class CanvasBackgroundView : CanvasItemView, IImagePrimitives
{
    public Bounds2D Bounds { get; set => Set(ref field, value, RenderChange.Parameters); }
    public Vector4 PaperColor { get; set => Set(ref field, value, RenderChange.Parameters); }
    public int ImageCount => 3;
    public ImagePrimitive ReadImage(int slot) => new(ImagePrimitive.White, slot == 0
        ? new(default, default, default, QuadSpace.Viewport, QuadPaint.Texture, new Vector4(.24f,.24f,.24f,1).SrgbToLinear())
        : new(Bounds.Center, new(Bounds.Size.X, 0), new(0, Bounds.Size.Y), QuadSpace.World,
            slot == 1 ? QuadPaint.Checker : QuadPaint.Texture, slot == 1 ? new(.45f, .65f, 12, 1) : PaperColor.SrgbToLinear()));
}
