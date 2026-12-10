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
    public CanvasViewport Preview => Brush.Get<CanvasViewport>();
}
