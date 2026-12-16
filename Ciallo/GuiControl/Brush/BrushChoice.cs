using Ciallo.Data;
using Ciallo.Rendering;
using Frent;
using R3;

namespace Ciallo.GuiControl;

internal sealed record BrushChoice(
    Entity Document,
    Entity Brush,
    BindableReactiveProperty<string> Name,
    StrokeBrushSetting? Library = null
)
{
    public BindableReactiveProperty<bool>? Visibility => Document.IsNull ? null : Brush.Get<CommonBrushSetting>().IsVisible;
    public BrushPreview Preview => Brush.Get<BrushPreview>();
}
